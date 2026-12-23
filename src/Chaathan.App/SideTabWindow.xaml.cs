using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using Chaathan.Core;
using Microsoft.Win32;

namespace Chaathan.App;

/// <summary>
/// The tab on the right edge of the screen, the everyday way in: tucked in, a thin strip; with the
/// pointer on it, it slides out and shows his face. Click opens the dashboard, right-click the quick
/// actions; drag it up or down. Like his own window it stays on top, never takes focus, and is not
/// in Alt+Tab. It hides while something is full screen and during calls.
/// </summary>
public partial class SideTabWindow : Window
{
    /// <summary>How far the tab is slid past the edge when tucked in: 16 of its 58 pixels show.</summary>
    private const double Tucked = 42;

    private readonly DispatcherTimer _watch = new() { Interval = TimeSpan.FromSeconds(2) };
    private readonly DispatcherTimer _tuckLater = new() { Interval = TimeSpan.FromMilliseconds(500) };
    private double? _position;
    private bool _fullScreen;
    private bool _onCall;
    private bool _hiddenFromCapture;
    private CharacterRig? _rig;
    private Point? _pressed;   // where the mouse went down, in screen pixels
    private double _pressedTop;
    private bool _dragged;

    /// <param name="position">How far down the edge it was, 0 to 1; null for the usual place.</param>
    public SideTabWindow(double? position)
    {
        InitializeComponent();
        _position = position;

        SourceInitialized += (_, _) =>
        {
            CompanionWindow.Native.MakeToolWindowThatNeverStealsFocus(this);
            ApplyCaptureSetting();
            Place();
        };
        Loaded += (_, _) => Place();

        _watch.Tick += (_, _) => Refresh();
        _watch.Start();
        _tuckLater.Tick += (_, _) => TuckIfIdle();

        SystemParameters.StaticPropertyChanged += OnSystemParameterChanged;
        SystemEvents.DisplaySettingsChanged += OnDisplayChanged;

        Tab.MouseEnter += (_, _) => SlideOut();
        Tab.MouseLeave += (_, _) => _tuckLater.Start();
        Tab.MouseLeftButtonDown += OnPress;
        Tab.MouseMove += OnDrag;
        Tab.MouseLeftButtonUp += OnRelease;
        ContextMenuClosing += (_, _) => _tuckLater.Start();
    }

    /// <summary>Clicked without dragging: open the dashboard.</summary>
    public event Action? Clicked;

    /// <summary>Dragged to a new place: how far down the edge, 0 to 1, to save.</summary>
    public event Action<double>? Moved;

    /// <summary>A call app has the microphone: the tab keeps out of the way until it is over.</summary>
    public bool OnCall
    {
        get => _onCall;
        set
        {
            _onCall = value;
            UpdateShown();
        }
    }

    /// <summary>Left out of screen sharing, screenshots and recordings, like Chaathan himself.</summary>
    public bool HiddenFromCapture
    {
        get => _hiddenFromCapture;
        set
        {
            _hiddenFromCapture = value;
            ApplyCaptureSetting();
        }
    }

    /// <summary>Puts this character's face in the tab.</summary>
    public void SetCharacter(FrameworkElement root)
    {
        _rig = new CharacterRig(root);
        _rig.ShowPose("stand");
        _rig.ResetFace();

        var crop = _rig.FaceArea();
        FaceCrop.Children.Clear();
        FaceCrop.Width = crop.Width;
        FaceCrop.Height = crop.Height;
        Canvas.SetLeft(root, -crop.X);
        Canvas.SetTop(root, -crop.Y);
        FaceCrop.Children.Add(root);
    }

    protected override void OnClosed(EventArgs e)
    {
        _watch.Stop();
        _tuckLater.Stop();
        SystemParameters.StaticPropertyChanged -= OnSystemParameterChanged;
        SystemEvents.DisplaySettingsChanged -= OnDisplayChanged; // a static event: it would keep the window alive
        base.OnClosed(e);
    }

    // ---- where it is, and whether it shows ------------------------------------------------

    /// <summary>On the right edge of the main screen's free area, at the saved height.</summary>
    private void Place()
    {
        var area = SystemParameters.WorkArea;
        Left = area.Right - Width;
        Top = SideTab.TopFor(_position, area.Top, area.Height, Height);
    }

    private void OnSystemParameterChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(SystemParameters.WorkArea)) Place(); // the taskbar moved or resized
    }

    // Raised on another thread.
    private void OnDisplayChanged(object? sender, EventArgs e) => Dispatcher.BeginInvoke(Place);

    /// <summary>Shows the tab, unless something is full screen or a call is on. Call it instead of Show.</summary>
    public void Refresh()
    {
        _fullScreen = Native.FullScreenInFront();
        UpdateShown();
    }

    private void UpdateShown()
    {
        var show = SideTab.ShouldShow(true, _fullScreen, _onCall);
        if (show == IsVisible) return;
        if (show)
        {
            Show(); // ShowActivated is off, so this never takes focus
            Place();
        }
        else
        {
            if (ContextMenu is { IsOpen: true } menu) menu.IsOpen = false;
            Hide();
        }
    }

    // ---- sliding out and back -------------------------------------------------------------

    private void SlideOut()
    {
        _tuckLater.Stop();
        SlideTo(0);
        _rig?.ApplyMood(Mood.Happy);
    }

    private void TuckIfIdle()
    {
        _tuckLater.Stop();
        if (Tab.IsMouseOver || _pressed is not null || ContextMenu is { IsOpen: true }) return;
        SlideTo(Tucked);
        _rig?.ResetFace();
    }

    private void SlideTo(double x) =>
        Slide.BeginAnimation(TranslateTransform.XProperty, new DoubleAnimation(x, TimeSpan.FromMilliseconds(160))
        {
            EasingFunction = new QuadraticEase { EasingMode = EasingMode.EaseOut },
        });

    // ---- clicking and dragging ------------------------------------------------------------

    // Done by hand: a window that never takes focus shouldn't enter Windows' own move loop.
    private void OnPress(object sender, MouseButtonEventArgs e)
    {
        _pressed = PointToScreen(e.GetPosition(this));
        _pressedTop = Top;
        _dragged = false;
        Tab.CaptureMouse();
        e.Handled = true;
    }

    private void OnDrag(object sender, MouseEventArgs e)
    {
        if (_pressed is not { } from || e.LeftButton != MouseButtonState.Pressed) return;
        var moved = PointToScreen(e.GetPosition(this)) - from;
        if (!_dragged && Math.Abs(moved.Y) < 4) return;
        _dragged = true;
        var area = SystemParameters.WorkArea;
        var top = _pressedTop + moved.Y / VisualTreeHelper.GetDpi(this).DpiScaleY;
        Top = Math.Clamp(top, area.Top, Math.Max(area.Top, area.Bottom - Height)); // only up and down
    }

    private void OnRelease(object sender, MouseButtonEventArgs e)
    {
        if (_pressed is null) return;
        _pressed = null;
        Tab.ReleaseMouseCapture();
        e.Handled = true;
        if (_dragged)
        {
            var area = SystemParameters.WorkArea;
            _position = SideTab.PositionOf(Top, area.Top, area.Height, Height);
            Moved?.Invoke(_position.Value);
        }
        else
        {
            Clicked?.Invoke();
        }
        _tuckLater.Start();
    }

    private void ApplyCaptureSetting()
    {
        var handle = new WindowInteropHelper(this).Handle;
        if (handle != 0 && !CompanionWindow.Native.ExcludeFromCapture(handle, _hiddenFromCapture))
            App.Log("Could not change whether the side tab shows in screen sharing.");
    }

    private static class Native
    {
        [DllImport("shell32.dll")]
        private static extern int SHQueryUserNotificationState(out int state);

        /// <summary>A full-screen app, game or presentation is in front.</summary>
        public static bool FullScreenInFront() =>
            SHQueryUserNotificationState(out var state) == 0 && SideTab.IsFullScreen(state);
    }
}
