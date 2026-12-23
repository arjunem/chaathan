using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Shell;
using System.Windows.Threading;
using Chaathan.Core;
using Microsoft.Win32;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.Wpf;

namespace Chaathan.Dashboard;

/// <summary>
/// The dashboard: full screen on one monitor, or a floating window that can be resized and
/// dragged to any monitor by the page's top bar. A WebView2 shows the page in web\, served from
/// the app folder as https://chaathan.dashboard/. It is made when the window opens and let go
/// when it closes, so it costs no memory the rest of the time.
/// </summary>
public sealed class DashboardWindow : Window
{
    public const string HostName = "chaathan.dashboard";
    private const string Origin = "https://" + HostName + "/";

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);
    private static readonly Color Backdrop = Color.FromRgb(0x1A, 0x16, 0x36);

    private readonly IDashboardHost _host;
    private readonly string _webFolder;
    private readonly string _dataFolder;
    private readonly DispatcherTimer _clock = new() { Interval = TimeSpan.FromSeconds(20) };
    private readonly Grid _root = new();
    private WebView2? _web;
    private int _weekOffset;
    private DateOnly? _day; // the day opened from the calendar, if any
    private bool _ready;
    /// <summary>Settings was asked for before the page had loaded: open it once it has.</summary>
    private bool _settingsAsked;
    /// <summary>Floating rather than full screen.</summary>
    private bool _floating;
    /// <summary>The monitor the full-screen window fills.</summary>
    private ScreenArea _fullOn;

    /// <param name="webFolder">The folder holding index.html.</param>
    /// <param name="dataFolder">Where WebView2 keeps its cache.</param>
    public DashboardWindow(IDashboardHost host, string webFolder, string dataFolder)
    {
        _host = host;
        _webFolder = webFolder;
        _dataFolder = dataFolder;

        Title = "Chaathan dashboard";
        WindowStyle = WindowStyle.None;
        ResizeMode = ResizeMode.NoResize;
        Background = new SolidColorBrush(Backdrop);
        ShowInTaskbar = true;
        Content = _root;
        try
        {
            Icon = new System.Windows.Media.Imaging.BitmapImage(new Uri("pack://application:,,,/Assets/chaathan.ico"));
        }
        catch (Exception)
        {
            // the icon is the app's; the window works without it
        }

        // No title bar: the page's top bar moves the window. WindowChrome gives the floating
        // window its resize edges, in the thin margin left around the page.
        WindowChrome.SetWindowChrome(this, new WindowChrome
        {
            CaptionHeight = 0,
            ResizeBorderThickness = new Thickness(ResizeEdge),
            GlassFrameThickness = new Thickness(0),
            CornerRadius = new CornerRadius(0),
            UseAeroCaptionButtons = false,
        });
        MinWidth = 560;
        MinHeight = 380;

        SourceInitialized += (_, _) => PlaceAtStart();
        StateChanged += OnStateChanged;
        SystemEvents.DisplaySettingsChanged += OnDisplaysChanged;
        Closing += (_, _) => RememberPlace();
        Loaded += async (_, _) => await StartAsync();
        PreviewKeyDown += (_, e) =>
        {
            // The page handles Esc itself; this covers the moments before it has loaded.
            if (e.Key == Key.Escape && !_ready) Close();
        };
        _clock.Tick += (_, _) => Send();
        _host.Changed += OnHostChanged;
        Closed += (_, _) => Stop();
    }

    private async Task StartAsync()
    {
        if (!File.Exists(Path.Combine(_webFolder, "index.html")))
        {
            ShowProblem("The dashboard's files are missing. Reinstall Chaathan.");
            _host.Log("Dashboard: no index.html in " + _webFolder);
            return;
        }
        try
        {
            Directory.CreateDirectory(_dataFolder);
            var env = await CoreWebView2Environment.CreateAsync(null, _dataFolder);
            _web = new WebView2 { DefaultBackgroundColor = System.Drawing.Color.FromArgb(Backdrop.R, Backdrop.G, Backdrop.B) };
            _root.Children.Add(_web);
            await _web.EnsureCoreWebView2Async(env);
            if (!IsLoaded) return; // closed while starting

            var core = _web.CoreWebView2;
            var s = core.Settings;
            s.AreDevToolsEnabled = Debugger.IsAttached;
            s.AreDefaultContextMenusEnabled = false;
            s.AreBrowserAcceleratorKeysEnabled = false;
            s.IsStatusBarEnabled = false;
            s.IsZoomControlEnabled = false;
            s.IsPasswordAutosaveEnabled = false;
            s.IsGeneralAutofillEnabled = false;
            s.IsBuiltInErrorPageEnabled = false;

            core.SetVirtualHostNameToFolderMapping(HostName, _webFolder, CoreWebView2HostResourceAccessKind.DenyCors);
            core.NavigationStarting += (_, e) =>
            {
                if (!e.Uri.StartsWith(Origin, StringComparison.OrdinalIgnoreCase)) e.Cancel = true;
            };
            core.NewWindowRequested += (_, e) => e.Handled = true; // no pop-ups; meeting links go through C#
            core.DownloadStarting += (_, e) => e.Cancel = true;
            core.PermissionRequested += (_, e) => e.State = CoreWebView2PermissionState.Deny;
            core.WebMessageReceived += OnMessage;
            core.ProcessFailed += (_, e) =>
            {
                _host.Log($"Dashboard: the page stopped ({e.ProcessFailedKind}).");
                ShowProblem("The dashboard stopped working. Close it and open it again.");
            };
            core.Navigate(Origin + "index.html");
            _web.Focus();
        }
        catch (WebView2RuntimeNotFoundException)
        {
            _host.Log("Dashboard: the WebView2 Runtime isn't installed.");
            ShowProblem("The dashboard needs the Microsoft Edge WebView2 Runtime. Install it from Microsoft (search for \"WebView2 Runtime\"), then open the dashboard again.");
        }
        catch (Exception ex) when (ex is COMException or InvalidOperationException or UnauthorizedAccessException or IOException)
        {
            _host.Log("Dashboard: could not start WebView2: " + ex.Message);
            ShowProblem("The dashboard couldn't start. Details are in log.txt in the settings folder.");
        }
    }

    private async void OnMessage(object? sender, CoreWebView2WebMessageReceivedEventArgs e)
    {
        if (!e.Source.StartsWith(Origin, StringComparison.OrdinalIgnoreCase)) return;
        string message;
        try
        {
            message = e.TryGetWebMessageAsString();
        }
        catch (ArgumentException)
        {
            return; // the page only sends strings
        }

        var result = _host.Handle(message);
        switch (result.Effect)
        {
            case CommandEffect.Ready:
                _ready = true;
                _clock.Start();
                Send();
                SendWindow();
                if (_settingsAsked) OpenSettings();
                break;
            case CommandEffect.Window:
                OnWindowAction(result.Window);
                break;
            case CommandEffect.Journal:
            case CommandEffect.Layout:
            case CommandEffect.Look:
            case CommandEffect.Setting:
                Send();
                break;
            case CommandEffect.Join when result.MeetingId is { } id:
                _host.Join(id);
                break;
            case CommandEffect.OpenLink when result.Link is { } link:
                _host.OpenLink(link);
                break;
            case CommandEffect.SyncNotion:
                _host.SyncNotion();
                break;
            case CommandEffect.ShowWeek:
                _weekOffset = result.WeekOffset;
                Send();
                await _host.LoadWeekAsync(_weekOffset);
                Send();
                break;
            case CommandEffect.ShowDay:
                _day = result.Day;
                Send();
                if (_day is { } day)
                {
                    await _host.LoadDayAsync(day);
                    if (_day == day) Send(); // unless another day was opened meanwhile
                }
                break;
            case CommandEffect.Close:
                Close();
                break;
        }
    }

    private void OnHostChanged() => Send();

    /// <summary>Sends the page a fresh snapshot.</summary>
    private void Send()
    {
        if (!_ready || _web?.CoreWebView2 is not { } core) return;
        try
        {
            var json = JsonSerializer.Serialize(new { type = "snapshot", data = _host.Build(_weekOffset, _day) }, Json);
            core.PostWebMessageAsJson(json);
        }
        catch (Exception ex) when (ex is InvalidOperationException or COMException)
        {
            _host.Log("Dashboard: could not update the page: " + ex.Message);
        }
    }

    private void ShowProblem(string text)
    {
        _root.Children.Clear();
        var close = new Button { Content = "Close", Padding = new Thickness(18, 6, 18, 6), Margin = new Thickness(0, 18, 0, 0), HorizontalAlignment = HorizontalAlignment.Center };
        close.Click += (_, _) => Close();
        _root.Children.Add(new StackPanel
        {
            VerticalAlignment = VerticalAlignment.Center,
            HorizontalAlignment = HorizontalAlignment.Center,
            MaxWidth = 520,
            Children =
            {
                new TextBlock { Text = text, Foreground = Brushes.White, FontSize = 16, TextWrapping = TextWrapping.Wrap, TextAlignment = TextAlignment.Center },
                close,
            },
        });
    }

    private void Stop()
    {
        _clock.Stop();
        _host.Changed -= OnHostChanged;
        SystemEvents.DisplaySettingsChanged -= OnDisplaysChanged; // a static event: it would keep the window alive
        _ready = false;
        _web?.Dispose(); // lets go of the Edge processes and their memory
        _web = null;
    }

    // ---- full screen or floating -------------------------------------------------------------------

    /// <summary>The resize edge around the floating window, in device-independent pixels.</summary>
    private const double ResizeEdge = 6;

    private nint Handle => new WindowInteropHelper(this).Handle;

    /// <summary>Opens the page's Settings panel, from the tray's "Settings...". Waits for the page if it is still loading.</summary>
    public void OpenSettings()
    {
        if (!_ready || _web?.CoreWebView2 is not { } core)
        {
            _settingsAsked = true;
            return;
        }
        _settingsAsked = false;
        try
        {
            core.PostWebMessageAsJson(JsonSerializer.Serialize(new { type = "settings" }, Json));
        }
        catch (Exception ex) when (ex is InvalidOperationException or COMException)
        {
            _host.Log("Dashboard: could not open Settings: " + ex.Message);
        }
    }

    /// <summary>Tells the page how the window is, for its buttons.</summary>
    private void SendWindow()
    {
        if (!_ready || _web?.CoreWebView2 is not { } core) return;
        try
        {
            core.PostWebMessageAsJson(JsonSerializer.Serialize(new { type = "window", floating = _floating, screens = Screens().Count }, Json));
        }
        catch (Exception ex) when (ex is InvalidOperationException or COMException)
        {
            _host.Log("Dashboard: could not update the page: " + ex.Message);
        }
    }

    /// <summary>Opens as it was last time: floating where it was, or full screen on the monitor under the pointer.</summary>
    private void PlaceAtStart()
    {
        var screens = Screens();
        if (screens.Count == 0) return;
        var here = screens[PointerScreen(screens)];
        if (_host.Place.Floating) Float(WindowGeometry.Restore(_host.Place.Bounds, screens, here));
        else Fill(here);
    }

    private void OnWindowAction(WindowAction action)
    {
        var screens = Screens();
        if (screens.Count == 0) return;
        switch (action)
        {
            case WindowAction.Drag:
                if (!_floating)
                {
                    // Pulled off by the bar, as Windows does with a maximised window.
                    if (!GetCursorPos(out var p)) return;
                    var size = WindowGeometry.Restore(_host.Place.Bounds, screens, _fullOn);
                    Float(WindowGeometry.PullOut(_fullOn.Bounds, size, p.X, p.Y));
                    SaveMode();
                }
                DragWithPointer();
                break;

            case WindowAction.Toggle:
                if (_floating)
                {
                    RememberPlace();
                    Fill(screens[WindowGeometry.ScreenOf(screens, Current())]);
                }
                else
                {
                    // Float on the monitor it fills now, even if it last floated on another one.
                    var r = WindowGeometry.Restore(_host.Place.Bounds, screens, _fullOn);
                    var on = screens[WindowGeometry.ScreenOf(screens, r)];
                    if (on != _fullOn) r = WindowGeometry.MoveTo(r, on.Work, _fullOn.Work);
                    Float(r);
                }
                SaveMode();
                break;

            case WindowAction.NextScreen:
                if (screens.Count < 2) return;
                var from = WindowGeometry.ScreenOf(screens, _floating ? Current() : _fullOn.Bounds);
                var to = screens[(from + 1) % screens.Count];
                if (_floating) Float(WindowGeometry.MoveTo(Current(), screens[from].Work, to.Work));
                else Fill(to);
                RememberPlace();
                break;

            case WindowAction.Minimize:
                WindowState = WindowState.Minimized;
                break;
        }
    }

    private void Fill(ScreenArea screen)
    {
        _floating = false;
        _fullOn = screen;
        ResizeMode = ResizeMode.NoResize;
        _root.Margin = new Thickness(0);
        Corners(round: false);
        Move(screen.Bounds);
        SendWindow();
    }

    private void Float(ScreenRect r)
    {
        _floating = true;
        ResizeMode = ResizeMode.CanResize;
        _root.Margin = new Thickness(ResizeEdge - 1); // the page leaves the edges to the resize border
        Corners(round: true);
        Move(r);
        SendWindow();
    }

    /// <summary>Moves the window with the pointer until the button is let go (Windows' own move, across monitors and with snapping).</summary>
    private void DragWithPointer()
    {
        if ((GetAsyncKeyState(VkLButton) & 0x8000) == 0) return; // let go already
        ReleaseCapture();
        SendMessage(Handle, WmNcLButtonDown, HtCaption, 0); // returns when the drag ends
        if (_floating && WindowState == WindowState.Normal) RememberPlace();
    }

    /// <summary>Snapping to a screen's top edge (or Win+Up) fills that screen, the dashboard's own way.</summary>
    private void OnStateChanged(object? sender, EventArgs e)
    {
        Idle(WindowState == WindowState.Minimized);
        if (WindowState != WindowState.Maximized) return;
        Dispatcher.BeginInvoke(() =>
        {
            if (WindowState != WindowState.Maximized) return;
            var screens = Screens();
            WindowState = WindowState.Normal;
            if (screens.Count == 0) return;
            Fill(screens[WindowGeometry.ScreenOf(screens, Current())]);
            SaveMode();
        });
    }

    /// <summary>Minimised, nobody sees the page: stop redrawing it every 20 seconds and let Edge
    /// trim its memory. Back on screen it catches up at once.</summary>
    private void Idle(bool idle)
    {
        if (_web?.CoreWebView2 is { } core)
        {
            try
            {
                core.MemoryUsageTargetLevel = idle ? CoreWebView2MemoryUsageTargetLevel.Low : CoreWebView2MemoryUsageTargetLevel.Normal;
            }
            catch (Exception ex) when (ex is InvalidOperationException or COMException)
            {
                // an older WebView2 runtime: it just keeps its memory
            }
        }
        if (!_ready) return;
        if (idle) _clock.Stop();
        else if (!_clock.IsEnabled)
        {
            _clock.Start();
            Send();
        }
    }

    /// <summary>A monitor was added, removed or changed: stay on a screen that is still there.</summary>
    private void OnDisplaysChanged(object? sender, EventArgs e) => Dispatcher.BeginInvoke(() =>
    {
        var screens = Screens();
        if (screens.Count == 0 || WindowState == WindowState.Minimized) return;
        if (_floating) Float(WindowGeometry.Restore(Current(), screens, screens[PointerScreen(screens)]));
        else Fill(screens[WindowGeometry.ScreenOf(screens, _fullOn.Bounds)]);
    });

    private void RememberPlace()
    {
        if (_floating && WindowState == WindowState.Normal) _host.Place.Remember(Current());
        SaveMode();
    }

    private void SaveMode()
    {
        _host.Place.Floating = _floating;
        _host.SavePlace();
    }

    private ScreenRect Current()
    {
        GetWindowRect(Handle, out var r);
        return new ScreenRect(r.Left, r.Top, r.Right - r.Left, r.Bottom - r.Top);
    }

    private void Move(ScreenRect r)
    {
        if (WindowState != WindowState.Normal) WindowState = WindowState.Normal;
        SetWindowPos(Handle, 0, r.Left, r.Top, r.Width, r.Height, SwpNoZOrder | SwpNoActivate);
    }

    /// <summary>Windows 11 rounds a floating window's corners; full screen stays square. Older Windows ignores it.</summary>
    private void Corners(bool round)
    {
        var preference = round ? DwmCornerRound : DwmCornerSquare;
        _ = DwmSetWindowAttribute(Handle, DwmWindowCornerPreference, ref preference, sizeof(int));
    }

    private static int PointerScreen(IReadOnlyList<ScreenArea> screens) =>
        GetCursorPos(out var p) ? WindowGeometry.ScreenAt(screens, p.X, p.Y) : 0;

    private static IReadOnlyList<ScreenArea> Screens()
    {
        var list = new List<ScreenArea>();
        EnumDisplayMonitors(0, 0, (monitor, _, _, _) =>
        {
            var info = new MonitorInfo { Size = Marshal.SizeOf<MonitorInfo>() };
            if (GetMonitorInfo(monitor, ref info)) list.Add(new ScreenArea(info.Monitor.ToRect(), info.Work.ToRect()));
            return true;
        }, 0);
        return WindowGeometry.Ordered(list);
    }

    private const uint SwpNoZOrder = 0x0004, SwpNoActivate = 0x0010;
    private const uint WmNcLButtonDown = 0x00A1;
    private const nint HtCaption = 2;
    private const int VkLButton = 0x01;
    private const int DwmWindowCornerPreference = 33, DwmCornerSquare = 1, DwmCornerRound = 2;

    [StructLayout(LayoutKind.Sequential)]
    private struct NativePoint { public int X, Y; }

    [StructLayout(LayoutKind.Sequential)]
    private struct NativeRect
    {
        public int Left, Top, Right, Bottom;
        public readonly ScreenRect ToRect() => new(Left, Top, Right - Left, Bottom - Top);
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct MonitorInfo
    {
        public int Size;
        public NativeRect Monitor, Work;
        public uint Flags;
    }

    private delegate bool MonitorEnumProc(nint monitor, nint hdc, nint rect, nint data);

    [DllImport("user32.dll")]
    private static extern bool GetCursorPos(out NativePoint point);

    [DllImport("user32.dll")]
    private static extern bool EnumDisplayMonitors(nint hdc, nint clip, MonitorEnumProc callback, nint data);

    [DllImport("user32.dll", EntryPoint = "GetMonitorInfoW")]
    private static extern bool GetMonitorInfo(nint monitor, ref MonitorInfo info);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool SetWindowPos(nint hWnd, nint after, int x, int y, int cx, int cy, uint flags);

    [DllImport("user32.dll")]
    private static extern bool GetWindowRect(nint hWnd, out NativeRect rect);

    [DllImport("user32.dll")]
    private static extern short GetAsyncKeyState(int key);

    [DllImport("user32.dll")]
    private static extern bool ReleaseCapture();

    [DllImport("user32.dll", EntryPoint = "SendMessageW")]
    private static extern nint SendMessage(nint hWnd, uint msg, nint wParam, nint lParam);

    [DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(nint hWnd, int attribute, ref int value, int size);
}
