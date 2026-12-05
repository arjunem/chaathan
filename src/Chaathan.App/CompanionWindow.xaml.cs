using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using Chaathan.Core;

namespace Chaathan.App;

/// <summary>What to say and how to arrive. Reminder is null for greetings and previews.</summary>
public sealed record Appearance(
    string Message,
    Mood Mood,
    Pose Pose,
    bool AsksToDrink,
    ReminderDefinition? Reminder = null);

/// <summary>
/// The see-through, always-on-top window that carries Chaathan along the top of the taskbar.
/// One appearance at a time: arrive, talk, wait for an answer, react, leave.
/// </summary>
public partial class CompanionWindow : Window
{
    private const double WalkSpeed = 220; // DIPs per second
    private const double RunSpeed = 560;

    private static readonly string[] DoneLines =
        ["Adipoli! See you in a bit.", "Kollam! Nice one.", "Shabash! Keep it up."];

    private readonly Random _random = new();
    private readonly DispatcherTimer _blinkTimer = new();
    private readonly TranslateTransform _bob = new();
    private readonly ScaleTransform _facing = new(); // ScaleX -1 mirrors him
    private readonly List<Swinger> _swingers = [];
    private CharacterRig? _rig;
    private TaskCompletionSource<ReminderOutcome>? _answer;

    public CompanionWindow()
    {
        InitializeComponent();
        CharacterHost.RenderTransform = _bob;
        CharacterBox.RenderTransform = _facing;
        _blinkTimer.Tick += OnBlinkTimer;
        SourceInitialized += (_, _) => Native.MakeToolWindowThatNeverStealsFocus(this);
    }

    public bool IsPresenting { get; private set; }

    public void SetCharacter(FrameworkElement root)
    {
        CharacterHost.Content = root;
        _rig = new CharacterRig(root);
        _rig.ShowPose("stand");
        _rig.ResetFace();
        _swingers.Clear();
        AddSwinger(_rig.LegLeft, 18);
        AddSwinger(_rig.LegRight, -18); // opposite phase to the left leg
        AddSwinger(_rig.Tail, 10);
        AddSwinger(_rig.Head, 6);
    }

    /// <summary>Runs one full appearance and returns what the user did.</summary>
    public async Task<ReminderOutcome> PresentAsync(Appearance a, int staySeconds, ScreenSide side, int stopPercent)
    {
        IsPresenting = true;
        try
        {
            var area = CurrentWorkArea();
            // A peek hugs the edge; every other arrival stops 10-20% in from it.
            var plan = a.Pose == Pose.Peek
                ? StagePlan.AtEdge(area.Left, area.Width, side)
                : StagePlan.For(area.Left, area.Width, side, stopPercent);
            Width = plan.WindowWidth;
            Left = plan.WindowLeft;
            Top = area.Bottom - Height;

            HideBubble();
            _rig?.ResetFace();
            await ArriveAsync(a.Pose, side, plan);

            _blinkTimer.Interval = TimeSpan.FromSeconds(3);
            _blinkTimer.Start();

            _answer = new TaskCompletionSource<ReminderOutcome>(); // clicks count while he talks
            ShowBubble(a.Message, a.AsksToDrink);
            await TalkAsync(TimeSpan.FromSeconds(2.4), _answer.Task);
            _rig?.ApplyMood(a.Mood);

            var timeout = Task.Delay(TimeSpan.FromSeconds(Math.Max(5, staySeconds)));
            var outcome = await Task.WhenAny(_answer.Task, timeout) == _answer.Task
                ? await _answer.Task
                : ReminderOutcome.Missed;
            _answer = null;

            await ReactAsync(outcome, a);
            HideBubble();
            await LeaveAsync(a.Pose, side, plan);
            return outcome;
        }
        finally
        {
            _blinkTimer.Stop();
            StopWalking();
            Hide();
            IsPresenting = false;
        }
    }

    // ---- arriving and leaving -------------------------------------------------------------

    /// <summary>The screen the mouse pointer is on, minus its taskbar, in DIPs.</summary>
    private Rect CurrentWorkArea()
    {
        new WindowInteropHelper(this).EnsureHandle();
        if (Native.WorkAreaUnderPointer() is not { } pixels)
            return SystemParameters.WorkArea; // primary screen
        var dpi = VisualTreeHelper.GetDpi(this);
        return new Rect(pixels.X / dpi.DpiScaleX, pixels.Y / dpi.DpiScaleY,
            pixels.Width / dpi.DpiScaleX, pixels.Height / dpi.DpiScaleY);
    }

    /// <summary>The art faces right (the peek pose is drawn for the right edge).</summary>
    private void Face(ScreenSide direction) => _facing.ScaleX = direction == ScreenSide.Right ? 1 : -1;

    private static ScreenSide Opposite(ScreenSide side) =>
        side == ScreenSide.Left ? ScreenSide.Right : ScreenSide.Left;

    private async Task ArriveAsync(Pose pose, ScreenSide side, StagePlan plan)
    {
        BeginAnimation(OpacityProperty, null);
        Opacity = 1;
        Slide.BeginAnimation(TranslateTransform.XProperty, null);
        Face(pose == Pose.Peek ? side : Opposite(side)); // look into the screen
        switch (pose)
        {
            case Pose.Walk:
            case Pose.Run:
                Slide.X = plan.HiddenX;
                _rig?.ShowPose(pose == Pose.Run ? "run" : "stand");
                Show();
                await MoveToAsync(plan.StandX, pose == Pose.Run ? RunSpeed : WalkSpeed, walking: true);
                _rig?.ShowPose("stand");
                break;

            case Pose.Peek:
                // Slides in from behind the screen edge.
                Slide.X = plan.HiddenX;
                _rig?.ShowPose("peek");
                Show();
                await MoveToAsync(plan.StandX, 160, walking: false);
                break;

            default: // Meditate, Rest: appear calmly where Chaathan will stand
                Slide.X = plan.StandX;
                Opacity = 0;
                _rig?.ShowPose(pose == Pose.Meditate ? "meditate" : "rest");
                Show();
                await FadeToAsync(1, TimeSpan.FromMilliseconds(700));
                break;
        }
    }

    /// <summary>He goes back the way he came.</summary>
    private async Task LeaveAsync(Pose pose, ScreenSide side, StagePlan plan)
    {
        switch (pose)
        {
            case Pose.Walk:
            case Pose.Run:
                Face(side); // turn around
                _rig?.ResetFace();
                _rig?.ShowPose(pose == Pose.Run ? "run" : "stand");
                await MoveToAsync(plan.HiddenX, pose == Pose.Run ? RunSpeed : WalkSpeed, walking: true);
                break;
            case Pose.Peek:
                await MoveToAsync(plan.HiddenX, 160, walking: false);
                break;
            default:
                await FadeToAsync(0, TimeSpan.FromMilliseconds(700));
                break;
        }
    }

    private Task MoveToAsync(double x, double speed, bool walking)
    {
        var seconds = Math.Max(0.2, Math.Abs(x - Slide.X) / speed);
        if (walking) StartWalking(speed > WalkSpeed);

        var done = new TaskCompletionSource();
        var move = new DoubleAnimation(Slide.X, x, TimeSpan.FromSeconds(seconds)) { FillBehavior = FillBehavior.Stop };
        move.Completed += (_, _) =>
        {
            Slide.X = x;
            if (walking) StopWalking();
            done.TrySetResult();
        };
        Slide.BeginAnimation(TranslateTransform.XProperty, move);
        return done.Task;
    }

    private Task FadeToAsync(double opacity, TimeSpan duration)
    {
        var done = new TaskCompletionSource();
        var fade = new DoubleAnimation(opacity, duration) { FillBehavior = FillBehavior.Stop };
        fade.Completed += (_, _) =>
        {
            Opacity = opacity;
            done.TrySetResult();
        };
        BeginAnimation(OpacityProperty, fade);
        return done.Task;
    }

    // ---- walking: a little bounce, plus leg swing when the character has separate legs ----

    /// <summary>One part that rocks back and forth while walking.</summary>
    private sealed record Swinger(RotateTransform Rotate, double Angle, double Rest);

    private void StartWalking(bool fast)
    {
        var step = TimeSpan.FromMilliseconds(fast ? 110 : 190);
        _bob.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(0, -5, step)
        {
            AutoReverse = true,
            RepeatBehavior = RepeatBehavior.Forever,
            EasingFunction = new SineEase(),
        });
        foreach (var s in _swingers)
        {
            s.Rotate.BeginAnimation(RotateTransform.AngleProperty, new DoubleAnimation(s.Rest - s.Angle, s.Rest + s.Angle, step)
            {
                AutoReverse = true,
                RepeatBehavior = RepeatBehavior.Forever,
            });
        }
    }

    private void StopWalking()
    {
        _bob.BeginAnimation(TranslateTransform.YProperty, null);
        foreach (var s in _swingers)
            s.Rotate.BeginAnimation(RotateTransform.AngleProperty, null);
    }

    /// <summary>
    /// Uses the part's own RotateTransform when it has one (its CenterX/CenterY is the pivot,
    /// as svg2xaml.py writes it). Otherwise pivots at the top centre, which needs the part to
    /// have a Width and Height. Parts with neither are left still rather than spun wildly.
    /// </summary>
    private void AddSwinger(FrameworkElement? part, double degrees)
    {
        if (part is null) return;

        RotateTransform rotate;
        if (part.RenderTransform is RotateTransform existing)
        {
            rotate = existing.IsFrozen ? existing.Clone() : existing;
            part.RenderTransform = rotate;
        }
        else if (!double.IsNaN(part.Width) && !double.IsNaN(part.Height))
        {
            rotate = new RotateTransform();
            part.RenderTransformOrigin = new Point(0.5, 0);
            part.RenderTransform = rotate;
        }
        else
        {
            return;
        }
        _swingers.Add(new Swinger(rotate, degrees * CharacterRig.SwingAmount(part), rotate.Angle));
    }

    // ---- talking and reacting ------------------------------------------------------------

    private async Task TalkAsync(TimeSpan duration, Task interrupted)
    {
        if (_rig is null) return;
        var end = DateTime.UtcNow + duration;
        var open = false;
        while (DateTime.UtcNow < end && !interrupted.IsCompleted)
        {
            open = !open;
            _rig.SetMouth(open ? "MouthOpenSmall" : "MouthClosed");
            await Task.Delay(open ? 140 : 110);
        }
    }

    private async Task ReactAsync(ReminderOutcome outcome, Appearance a)
    {
        Buttons.Visibility = Visibility.Collapsed;
        switch (outcome)
        {
            case ReminderOutcome.Done:
                MessageText.Text = a.Reminder is null ? "Hehe!" : DoneLines[_random.Next(DoneLines.Length)];
                _rig?.ApplyMood(Mood.Laugh);
                await Task.Delay(1800);
                break;
            case ReminderOutcome.NextTime:
                MessageText.Text = "Sheri, adutha thavana varaam!";
                _rig?.ApplyMood(Mood.Thinking);
                await Task.Delay(1600);
                break;
            default:
                if (a.Reminder is null) break; // greetings just leave quietly
                MessageText.Text = "Okay... njan pinne varaam.";
                _rig?.ApplyMood(Mood.Sleepy);
                await Task.Delay(1600);
                break;
        }
    }

    private void ShowBubble(string message, bool asksToDrink)
    {
        MessageText.Text = message;
        Buttons.Visibility = Visibility.Visible;
        NextTimeButton.Visibility = asksToDrink ? Visibility.Visible : Visibility.Collapsed;
        YesButton.Content = asksToDrink ? "Yes, I will" : "OK";
        Bubble.IsHitTestVisible = true;
        Bubble.BeginAnimation(OpacityProperty, new DoubleAnimation(1, TimeSpan.FromMilliseconds(200)));
    }

    private void HideBubble()
    {
        Bubble.IsHitTestVisible = false;
        Bubble.BeginAnimation(OpacityProperty, null);
        Bubble.Opacity = 0;
    }

    private void OnBlinkTimer(object? sender, EventArgs e)
    {
        _blinkTimer.Interval = TimeSpan.FromSeconds(2.5 + _random.NextDouble() * 3.5);
        var rig = _rig;
        if (rig is null || !rig.CanBlink) return;
        rig.SetEyes("EyesBlink");
        var reopen = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(140) };
        reopen.Tick += (_, _) =>
        {
            reopen.Stop();
            rig.SetEyes(rig.CurrentEyes);
        };
        reopen.Start();
    }

    // ---- input ---------------------------------------------------------------------------

    private void OnYesClick(object sender, RoutedEventArgs e) => _answer?.TrySetResult(ReminderOutcome.Done);

    private void OnNextTimeClick(object sender, RoutedEventArgs e) => _answer?.TrySetResult(ReminderOutcome.NextTime);

    private void OnCharacterClick(object sender, MouseButtonEventArgs e) => _answer?.TrySetResult(ReminderOutcome.Done);

    // ---- Win32 ---------------------------------------------------------------------------

    private static class Native
    {
        private const int GwlExStyle = -20;
        private const long WsExToolWindow = 0x00000080;  // not in Alt+Tab
        private const long WsExNoActivate = 0x08000000;  // clicking never steals focus from your work

        [DllImport("user32.dll", EntryPoint = "GetWindowLongPtrW")]
        private static extern nint GetWindowLongPtr(nint hWnd, int index);

        [DllImport("user32.dll", EntryPoint = "SetWindowLongPtrW")]
        private static extern nint SetWindowLongPtr(nint hWnd, int index, nint value);

        private const uint MonitorDefaultToNearest = 2;

        [StructLayout(LayoutKind.Sequential)]
        private struct NativePoint { public int X, Y; }

        [StructLayout(LayoutKind.Sequential)]
        private struct NativeRect { public int Left, Top, Right, Bottom; }

        [StructLayout(LayoutKind.Sequential)]
        private struct MonitorInfo
        {
            public int Size;
            public NativeRect Monitor, Work;
            public uint Flags;
        }

        [DllImport("user32.dll")]
        private static extern bool GetCursorPos(out NativePoint point);

        [DllImport("user32.dll")]
        private static extern nint MonitorFromPoint(NativePoint point, uint flags);

        [DllImport("user32.dll", EntryPoint = "GetMonitorInfoW")]
        private static extern bool GetMonitorInfo(nint monitor, ref MonitorInfo info);

        /// <summary>Work area, in pixels, of the monitor the mouse pointer is on.</summary>
        public static Rect? WorkAreaUnderPointer()
        {
            if (!GetCursorPos(out var point)) return null;
            var info = new MonitorInfo { Size = Marshal.SizeOf<MonitorInfo>() };
            if (!GetMonitorInfo(MonitorFromPoint(point, MonitorDefaultToNearest), ref info)) return null;
            var w = info.Work;
            return new Rect(w.Left, w.Top, w.Right - w.Left, w.Bottom - w.Top);
        }

        public static void MakeToolWindowThatNeverStealsFocus(Window window)
        {
            var handle = new WindowInteropHelper(window).Handle;
            var style = (long)GetWindowLongPtr(handle, GwlExStyle);
            SetWindowLongPtr(handle, GwlExStyle, (nint)(style | WsExToolWindow | WsExNoActivate));
        }
    }
}
