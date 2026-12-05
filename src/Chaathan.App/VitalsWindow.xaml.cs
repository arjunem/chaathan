using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using Chaathan.Core;

namespace Chaathan.App;

/// <summary>
/// The small vitals widget: CPU, RAM, processes, threads and the heaviest apps, in a speech
/// bubble from the character's head, whose face shows how hard the PC is working. It stays on
/// top, never steals focus, can be dragged anywhere and only measures while it is showing.
/// </summary>
public partial class VitalsWindow : Window
{
    private const int TopCount = 3;

    private readonly VitalsSampler _sampler = new();
    private readonly VitalsPeaks _peaks = new();
    private readonly Queue<double> _recentCpu = new(); // smooths the face over short spikes
    private readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromSeconds(2) };
    private readonly AppSettings _settings;
    private readonly Action _save;
    private CharacterRig? _rig;
    private VitalsSnapshot? _last;
    private LoadLevel _level = LoadLevel.Calm;
    private bool _reading;
    private Point? _pressed;      // where the mouse went down, in screen pixels
    private Point _pressedAnchor; // the bottom-right corner at that moment
    private bool _dragged;
    private Point _anchor;        // bottom-right corner: he stays put while the card changes size

    /// <param name="save">Called after the widget changes something in the settings.</param>
    public VitalsWindow(AppSettings settings, Action save)
    {
        InitializeComponent();
        _settings = settings;
        _save = save;

        var area = SystemParameters.WorkArea;
        _anchor = settings.VitalsRight is { } right && settings.VitalsBottom is { } bottom && IsOnScreen(right, bottom)
            ? new Point(right, bottom)
            : new Point(area.Right - 8, area.Bottom - 8);

        _timer.Tick += async (_, _) => await RefreshAsync();
        SourceInitialized += (_, _) => CompanionWindow.Native.MakeToolWindowThatNeverStealsFocus(this);
        SizeChanged += (_, _) => PlaceAtAnchor();
        IsVisibleChanged += async (_, _) =>
        {
            if (!IsVisible)
            {
                _timer.Stop();
                return;
            }
            _timer.Start();
            await RefreshAsync();
        };

        MouseLeftButtonDown += OnPress;
        MouseMove += OnDrag;
        MouseLeftButtonUp += OnRelease;
        ContextMenu = BuildMenu();
        ApplyCompact();
        MetricButton.Content = MetricName(settings.VitalsMetric);
    }

    /// <summary>The user closed the widget from the widget itself.</summary>
    public event Action? Dismissed;

    /// <summary>Puts this character's head beside the card.</summary>
    public void SetCharacter(FrameworkElement root)
    {
        _rig = new CharacterRig(root);
        _rig.ShowPose("stand");
        _rig.ResetFace();

        root.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        root.Arrange(new Rect(root.DesiredSize));
        root.UpdateLayout();

        // Characters with a separate head show just that; others show all of themselves.
        var crop = new Rect(root.DesiredSize);
        if (_rig.Head is { } head)
        {
            var bounds = VisualTreeHelper.GetDescendantBounds(head);
            if (!bounds.IsEmpty)
                crop = head.TransformToAncestor(root).TransformBounds(bounds);
        }

        FaceCrop.Children.Clear();
        FaceCrop.Width = crop.Width;
        FaceCrop.Height = crop.Height;
        Canvas.SetLeft(root, -crop.X);
        Canvas.SetTop(root, -crop.Y);
        FaceCrop.Children.Add(root);
        ShowFace();
    }

    private async Task RefreshAsync()
    {
        if (_reading) return;
        _reading = true;
        try
        {
            var snapshot = await Task.Run(_sampler.Read);
            var first = _last is null;
            _last = snapshot;
            _peaks.Observe(snapshot);

            _recentCpu.Enqueue(snapshot.CpuPercent);
            while (_recentCpu.Count > 3) _recentCpu.Dequeue();
            _level = Vitals.Assess(_recentCpu.Average(), snapshot.MemoryPercent);

            Render(snapshot);
            // CPU needs two readings, so don't leave zeros up for a whole interval.
            _timer.Interval = TimeSpan.FromSeconds(first ? 0.7 : 2);
        }
        catch (Exception ex)
        {
            _timer.Stop();
            StatusText.Text = "Can't read the vitals";
            App.Log("Vitals failed: " + ex);
        }
        finally
        {
            _reading = false;
        }
    }

    private void Render(VitalsSnapshot s)
    {
        StatusText.Text = _level switch
        {
            LoadLevel.Strained => "Ayyo! Heavy load",
            LoadLevel.Busy => "Getting busy...",
            _ => "All calm",
        };
        ShowFace();

        SummaryText.Text = $"CPU {s.CpuPercent:0}%  ·  RAM {s.MemoryPercent:0}%";

        CpuText.Text = $"CPU {s.CpuPercent:0}%";
        CpuPeakText.Text = $"peak {_peaks.CpuPercent:0}%";
        SetMeter(CpuBar, s.CpuPercent, Vitals.Assess(s.CpuPercent, 0));

        RamText.Text = $"RAM {s.MemoryPercent:0}%  ·  {Vitals.FormatBytes(s.MemoryUsedBytes)} of " +
                       Vitals.FormatBytes(s.MemoryTotalBytes);
        RamPeakText.Text = $"peak {_peaks.MemoryPercent:0}%";
        SetMeter(RamBar, s.MemoryPercent, Vitals.Assess(0, s.MemoryPercent));

        ProcessText.Text = s.ProcessCount.ToString("N0");
        ProcessPeakText.Text = $"peak {_peaks.Processes:N0}";
        ThreadText.Text = s.ThreadCount.ToString("N0");
        ThreadPeakText.Text = $"peak {_peaks.Threads:N0}";

        RenderTop(s);

        SelfText.Text = s.Processes.FirstOrDefault(p => p.Id == Environment.ProcessId) is { } me
            ? $"Chaathan himself: {Vitals.FormatBytes(me.MemoryBytes)}  ·  {me.Threads} threads"
            : "";
    }

    private void RenderTop(VitalsSnapshot s)
    {
        var metric = _settings.VitalsMetric;
        TopList.Children.Clear();
        foreach (var app in Vitals.Top(s.Processes, metric, TopCount))
        {
            var row = new DockPanel { Margin = new Thickness(0, 1, 0, 0) };
            var value = new TextBlock
            {
                Text = metric switch
                {
                    VitalsMetric.Cpu => $"{app.CpuPercent:0.0}%",
                    VitalsMetric.Threads => $"{app.Threads:N0}",
                    _ => Vitals.FormatBytes(app.MemoryBytes),
                },
                FontWeight = FontWeights.SemiBold,
                Margin = new Thickness(6, 0, 0, 0),
            };
            DockPanel.SetDock(value, Dock.Right);
            row.Children.Add(value);
            row.Children.Add(new TextBlock
            {
                Text = app.Processes > 1 ? $"{app.Name} ×{app.Processes}" : app.Name,
                TextTrimming = TextTrimming.CharacterEllipsis,
            });
            TopList.Children.Add(row);
        }
    }

    private static void SetMeter(ProgressBar bar, double percent, LoadLevel level)
    {
        bar.Value = percent;
        bar.Foreground = new SolidColorBrush(level switch
        {
            LoadLevel.Strained => Color.FromRgb(0xD9, 0x48, 0x2B),
            LoadLevel.Busy => Color.FromRgb(0xF5, 0xA9, 0x2B),
            _ => Color.FromRgb(0x5E, 0x9E, 0x5A),
        });
    }

    private void ShowFace()
    {
        if (_rig is null) return;
        switch (_level)
        {
            case LoadLevel.Strained:
                _rig.SetEyes("Eyes");
                _rig.SetMouth("MouthSad");
                break;
            case LoadLevel.Busy:
                _rig.ApplyMood(Mood.Surprised);
                break;
            default:
                _rig.ApplyMood(Mood.Happy);
                break;
        }
    }

    // ---- controls ------------------------------------------------------------------------

    private ContextMenu BuildMenu()
    {
        var menu = new ContextMenu();
        var reset = new MenuItem { Header = "Reset peaks" };
        reset.Click += (_, _) =>
        {
            _peaks.Reset();
            if (_last is null) return;
            _peaks.Observe(_last);
            Render(_last);
        };
        menu.Items.Add(reset);
        var hide = new MenuItem { Header = "Hide vitals" };
        hide.Click += (_, _) => Dismissed?.Invoke();
        menu.Items.Add(hide);
        return menu;
    }

    private void OnCloseClick(object sender, RoutedEventArgs e) => Dismissed?.Invoke();

    private void OnSizeClick(object sender, RoutedEventArgs e) => ToggleCompact();

    private void OnMetricClick(object sender, RoutedEventArgs e)
    {
        _settings.VitalsMetric = (VitalsMetric)(((int)_settings.VitalsMetric + 1) % Enum.GetValues<VitalsMetric>().Length);
        MetricButton.Content = MetricName(_settings.VitalsMetric);
        if (_last is not null) RenderTop(_last);
        _save();
    }

    private static string MetricName(VitalsMetric metric) => metric switch
    {
        VitalsMetric.Cpu => "by CPU",
        VitalsMetric.Threads => "by threads",
        _ => "by RAM",
    };

    private void ToggleCompact()
    {
        _settings.VitalsCompact = !_settings.VitalsCompact;
        ApplyCompact();
        _save();
    }

    private void ApplyCompact()
    {
        var compact = _settings.VitalsCompact;
        Details.Visibility = compact ? Visibility.Collapsed : Visibility.Visible;
        SummaryText.Visibility = compact ? Visibility.Visible : Visibility.Collapsed;
        SizeButton.Content = compact ? "+" : "–";
        SizeButton.ToolTip = compact ? "Show details" : "Shrink";
    }

    // ---- dragging ------------------------------------------------------------------------

    // Done by hand: a window that never takes focus shouldn't enter Windows' own move loop.
    private void OnPress(object sender, MouseButtonEventArgs e)
    {
        _pressed = PointToScreen(e.GetPosition(this));
        _pressedAnchor = _anchor;
        _dragged = false;
        CaptureMouse();
    }

    private void OnDrag(object sender, MouseEventArgs e)
    {
        if (_pressed is not { } from || e.LeftButton != MouseButtonState.Pressed) return;
        var moved = PointToScreen(e.GetPosition(this)) - from;
        if (!_dragged && moved.Length < 4) return;
        _dragged = true;
        var dpi = VisualTreeHelper.GetDpi(this);
        _anchor = _pressedAnchor + new Vector(moved.X / dpi.DpiScaleX, moved.Y / dpi.DpiScaleY);
        PlaceAtAnchor();
    }

    private void OnRelease(object sender, MouseButtonEventArgs e)
    {
        if (_pressed is null) return;
        var onFace = FaceBox.IsMouseOver;
        _pressed = null;
        ReleaseMouseCapture();
        if (_dragged)
        {
            (_settings.VitalsRight, _settings.VitalsBottom) = (_anchor.X, _anchor.Y);
            _save();
        }
        else if (onFace)
        {
            ToggleCompact();
        }
    }

    private void PlaceAtAnchor()
    {
        Left = _anchor.X - ActualWidth;
        Top = _anchor.Y - ActualHeight;
    }

    /// <summary>False when the saved spot was on a monitor that is no longer there.</summary>
    private static bool IsOnScreen(double right, double bottom) =>
        new Rect(SystemParameters.VirtualScreenLeft, SystemParameters.VirtualScreenTop,
            SystemParameters.VirtualScreenWidth, SystemParameters.VirtualScreenHeight)
            .Contains(new Point(right - 30, bottom - 30));
}
