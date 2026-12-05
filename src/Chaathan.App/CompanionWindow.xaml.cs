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
    private const double WalkSpeed = 170; // DIPs per second
    private const double RunSpeed = 560;
    private const double SadSpeed = 65;
    private const double DashSpeed = 1800; // the "shazam" exit
    private const double SlowingDistance = 70; // he eases to a stop over this far

    /// <summary>How he moves: time per step, bounce height, limb swing (1 = normal), head droop.</summary>
    private sealed record Gait(int StepMs, double Bounce, double Swing, double HeadDroop = 0);

    private static readonly Gait Stroll = new(260, 4, 1);
    private static readonly Gait Running = new(110, 6, 1);
    private static readonly Gait Trudge = new(520, 1.5, 0.45, HeadDroop: 4);

    private static readonly string[] DoneLines =
        ["Adipoli! See you in a bit.", "Kollam! Nice one.", "Shabash! Keep it up."];

    private readonly Random _random = new();
    private readonly DispatcherTimer _blinkTimer = new();
    private readonly TranslateTransform _bob = new();
    private readonly ScaleTransform _facing = new(); // ScaleX -1 mirrors him
    private readonly List<Swinger> _swingers = [];
    private Swinger? _head;
    private readonly List<Bender> _benders = [];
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
        _head = null;
        _benders.Clear();
        AddSwinger(_rig.LegLeft, 18);
        AddSwinger(_rig.LegRight, -18); // opposite phase to the left leg
        AddSwinger(_rig.Tail, 10);
        _head = AddSwinger(_rig.Head, 4);
        AddSwinger(_rig.ArmLeft, -24); // each arm swings against the leg on its side
        AddSwinger(_rig.ArmRight, 24);
        // A knee folds while its leg comes forward; an elbow folds as its hand comes forward.
        AddBender(_rig.KneeLeft, 42, secondStep: false, folds: true);
        AddBender(_rig.KneeRight, 42, secondStep: true, folds: true);
        AddBender(_rig.ElbowLeft, -28, secondStep: false, folds: false);
        AddBender(_rig.ElbowRight, -28, secondStep: true, folds: false);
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
            ResetPosture();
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

            _blinkTimer.Stop();
            Buttons.Visibility = Visibility.Collapsed;
            if (outcome == ReminderOutcome.Done)
                await ShazamAwayAsync(a, side, plan);
            else if (a.AsksToDrink)
                await TrudgeAwayAsync(outcome, side, plan);
            else // an unanswered greeting just leaves quietly
            {
                HideBubble();
                await LeaveAsync(a.Pose, side, plan);
            }
            return outcome;
        }
        finally
        {
            _blinkTimer.Stop();
            ResetPosture();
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
                await MoveToAsync(plan.StandX, pose == Pose.Run ? RunSpeed : WalkSpeed,
                    pose == Pose.Run ? Running : Stroll, easeToStop: true);
                _rig?.ShowPose("stand");
                break;

            case Pose.Peek:
                // Slides in from behind the screen edge.
                Slide.X = plan.HiddenX;
                _rig?.ShowPose("peek");
                Show();
                await MoveToAsync(plan.StandX, 160);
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

    /// <summary>The quiet exit: he goes back the way he came.</summary>
    private async Task LeaveAsync(Pose pose, ScreenSide side, StagePlan plan)
    {
        switch (pose)
        {
            case Pose.Walk:
            case Pose.Run:
                await TurnAsync(side, 220);
                _rig?.ResetFace();
                _rig?.ShowPose(pose == Pose.Run ? "run" : "stand");
                await MoveToAsync(plan.HiddenX, pose == Pose.Run ? RunSpeed : WalkSpeed,
                    pose == Pose.Run ? Running : Stroll);
                break;
            case Pose.Peek:
                await MoveToAsync(plan.HiddenX, 160);
                break;
            default:
                await FadeToAsync(0, TimeSpan.FromMilliseconds(700));
                break;
        }
    }

    /// <param name="gait">Walking animation to play on the way; null just slides him.</param>
    private async Task MoveToAsync(double x, double speed, Gait? gait = null, bool easeToStop = false)
    {
        var from = Slide.X;
        var distance = Math.Abs(x - from);
        var slowing = easeToStop ? Math.Min(SlowingDistance, distance) : 0;
        var cruise = TimeSpan.FromSeconds((distance - slowing) / speed);
        // Slowing down evenly from full speed takes twice as long as cruising the same distance.
        var total = cruise + TimeSpan.FromSeconds(Math.Max(0.05, 2 * slowing / speed));

        var move = new DoubleAnimationUsingKeyFrames { FillBehavior = FillBehavior.Stop };
        move.KeyFrames.Add(new LinearDoubleKeyFrame(from, TimeSpan.Zero));
        move.KeyFrames.Add(new LinearDoubleKeyFrame(x - Math.Sign(x - from) * slowing, cruise));
        move.KeyFrames.Add(new EasingDoubleKeyFrame(x, total, new QuadraticEase { EasingMode = EasingMode.EaseOut }));

        if (gait is not null) StartWalking(gait);
        await RunAsync(Slide, TranslateTransform.XProperty, move, () => Slide.X = x);
        if (gait is not null) StopWalking();
    }

    /// <summary>Plays an animation and completes when it ends.</summary>
    private static Task RunAsync(IAnimatable target, DependencyProperty property, AnimationTimeline animation,
        Action? completed = null)
    {
        var done = new TaskCompletionSource();
        animation.Completed += (_, _) =>
        {
            completed?.Invoke();
            done.TrySetResult();
        };
        target.BeginAnimation(property, animation);
        return done.Task;
    }

    /// <summary>Turns round smoothly instead of flipping in one frame.</summary>
    private Task TurnAsync(ScreenSide direction, int milliseconds)
    {
        var to = direction == ScreenSide.Right ? 1.0 : -1.0;
        var turn = new DoubleAnimation(_facing.ScaleX, to, TimeSpan.FromMilliseconds(milliseconds))
        {
            FillBehavior = FillBehavior.Stop,
            EasingFunction = new SineEase { EasingMode = EasingMode.EaseInOut },
        };
        return RunAsync(_facing, ScaleTransform.ScaleXProperty, turn, () => _facing.ScaleX = to);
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

    /// <summary>A knee or elbow: folds one way from rest, in time with the steps.</summary>
    private sealed record Bender(RotateTransform Rotate, double Angle, double Rest, bool SecondStep, bool Folds);

    private void AddBender(FrameworkElement? part, double degrees, bool secondStep, bool folds)
    {
        if (part?.RenderTransform is not RotateTransform existing) return; // needs its own pivot
        var rotate = existing.IsFrozen ? existing.Clone() : existing;
        part.RenderTransform = rotate;
        _benders.Add(new Bender(rotate, degrees * CharacterRig.SwingAmount(part), rotate.Angle, secondStep, folds));
    }

    private static AnimationTimeline Bending(Bender b, TimeSpan step, double swing)
    {
        var bent = b.Rest + b.Angle * swing;
        if (!b.Folds) // elbow: eases in and out once per stride
            return new DoubleAnimation(b.Rest, bent, step)
            {
                AutoReverse = true,
                RepeatBehavior = RepeatBehavior.Forever,
                EasingFunction = new SineEase { EasingMode = EasingMode.EaseInOut },
                BeginTime = b.SecondStep ? -step * 1.5 : -step / 2,
            };

        // Knee: straight while the foot is on the ground, folded half way through its swing.
        var ease = new SineEase { EasingMode = EasingMode.EaseInOut };
        var knee = new DoubleAnimationUsingKeyFrames
        {
            RepeatBehavior = RepeatBehavior.Forever,
            BeginTime = b.SecondStep ? step / 2 : -step / 2,
        };
        knee.KeyFrames.Add(new LinearDoubleKeyFrame(b.Rest, TimeSpan.Zero));
        knee.KeyFrames.Add(new LinearDoubleKeyFrame(b.Rest, step));
        knee.KeyFrames.Add(new EasingDoubleKeyFrame(bent, step * 1.5, ease));
        knee.KeyFrames.Add(new EasingDoubleKeyFrame(b.Rest, step * 2, ease));
        return knee;
    }

    private void StartWalking(Gait gait)
    {
        var step = TimeSpan.FromMilliseconds(gait.StepMs);
        _bob.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(0, -gait.Bounce, step / 2)
        {
            AutoReverse = true,
            RepeatBehavior = RepeatBehavior.Forever,
            EasingFunction = new SineEase { EasingMode = EasingMode.EaseOut },
        });
        foreach (var s in _swingers)
        {
            var rest = s.Rest + (s == _head ? gait.HeadDroop : 0);
            var angle = s.Angle * gait.Swing;
            var swing = new DoubleAnimation(rest - angle, rest + angle, step)
            {
                AutoReverse = true,
                RepeatBehavior = RepeatBehavior.Forever,
                EasingFunction = new SineEase { EasingMode = EasingMode.EaseInOut },
                // Starting mid-swing means the limbs set off from rest without a jump.
                BeginTime = -step / 2,
            };
            s.Rotate.BeginAnimation(RotateTransform.AngleProperty, swing);
        }
        foreach (var b in _benders)
            b.Rotate.BeginAnimation(RotateTransform.AngleProperty, Bending(b, step, gait.Swing));
    }

    /// <summary>Lets the bounce and limbs settle back gently.</summary>
    private void StopWalking()
    {
        var settle = TimeSpan.FromMilliseconds(180);
        _bob.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(0, settle) { FillBehavior = FillBehavior.Stop });
        foreach (var s in _swingers)
            s.Rotate.BeginAnimation(RotateTransform.AngleProperty,
                new DoubleAnimation(s.Rest, settle) { FillBehavior = FillBehavior.Stop });
        foreach (var b in _benders)
            b.Rotate.BeginAnimation(RotateTransform.AngleProperty,
                new DoubleAnimation(b.Rest, settle) { FillBehavior = FillBehavior.Stop });
    }

    /// <summary>Drops every movement and effect at once, ready for the next appearance.</summary>
    private void ResetPosture()
    {
        _bob.BeginAnimation(TranslateTransform.YProperty, null);
        foreach (var s in _swingers)
            s.Rotate.BeginAnimation(RotateTransform.AngleProperty, null);
        foreach (var b in _benders)
            b.Rotate.BeginAnimation(RotateTransform.AngleProperty, null);
        Burst.BeginAnimation(OpacityProperty, null);
        BurstScale.BeginAnimation(ScaleTransform.ScaleXProperty, null);
        BurstScale.BeginAnimation(ScaleTransform.ScaleYProperty, null);
        CharacterBox.BeginAnimation(OpacityProperty, null);
    }

    /// <summary>
    /// Uses the part's own RotateTransform when it has one (its CenterX/CenterY is the pivot,
    /// as svg2xaml.py writes it). Otherwise pivots at the top centre, which needs the part to
    /// have a Width and Height. Parts with neither are left still rather than spun wildly.
    /// </summary>
    private Swinger? AddSwinger(FrameworkElement? part, double degrees)
    {
        if (part is null) return null;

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
            return null;
        }
        var swinger = new Swinger(rotate, degrees * CharacterRig.SwingAmount(part), rotate.Angle);
        _swingers.Add(swinger);
        return swinger;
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

    /// <summary>"Yes": he is delighted, hops twice, and vanishes in a flash.</summary>
    private async Task ShazamAwayAsync(Appearance a, ScreenSide side, StagePlan plan)
    {
        MessageText.Text = a.AsksToDrink ? DoneLines[_random.Next(DoneLines.Length)] : "Hehe!";
        _rig?.ShowPose("stand");
        _rig?.ApplyMood(Mood.Laugh);

        var hop = new DoubleAnimation(0, -28, TimeSpan.FromMilliseconds(190))
        {
            AutoReverse = true,
            RepeatBehavior = new RepeatBehavior(2),
            EasingFunction = new QuadraticEase { EasingMode = EasingMode.EaseOut },
            FillBehavior = FillBehavior.Stop,
        };
        await RunAsync(_bob, TranslateTransform.YProperty, hop);
        await Task.Delay(600);

        HideBubble();
        FlashBurst(plan.StandX);
        await Task.Delay(220);

        Face(side);
        _rig?.ShowPose("run");
        CharacterBox.BeginAnimation(OpacityProperty, new DoubleAnimation(0.35, TimeSpan.FromMilliseconds(250)));
        // He pulls back a touch, then shoots off.
        var distance = Math.Abs(plan.HiddenX - Slide.X);
        var dash = new DoubleAnimation(plan.HiddenX, TimeSpan.FromSeconds(Math.Max(0.25, distance / DashSpeed) + 0.1))
        {
            EasingFunction = new BackEase { Amplitude = 0.35, EasingMode = EasingMode.EaseIn },
            FillBehavior = FillBehavior.Stop,
        };
        await RunAsync(Slide, TranslateTransform.XProperty, dash, () => Slide.X = plan.HiddenX);
        await Task.Delay(300); // let the flash fade out
    }

    private void FlashBurst(double x)
    {
        BurstSlide.X = x;
        var life = TimeSpan.FromMilliseconds(700);
        var grow = new DoubleAnimation(0.2, 1.1, life)
        {
            EasingFunction = new QuadraticEase { EasingMode = EasingMode.EaseOut },
        };
        BurstScale.BeginAnimation(ScaleTransform.ScaleXProperty, grow);
        BurstScale.BeginAnimation(ScaleTransform.ScaleYProperty, grow);

        var fade = new DoubleAnimationUsingKeyFrames();
        fade.KeyFrames.Add(new LinearDoubleKeyFrame(1, TimeSpan.FromMilliseconds(80)));
        fade.KeyFrames.Add(new LinearDoubleKeyFrame(1, TimeSpan.FromMilliseconds(380)));
        fade.KeyFrames.Add(new LinearDoubleKeyFrame(0, life));
        Burst.BeginAnimation(OpacityProperty, fade);
    }

    /// <summary>Skipped or ignored: his face falls, his head droops and he plods away.</summary>
    private async Task TrudgeAwayAsync(ReminderOutcome outcome, ScreenSide side, StagePlan plan)
    {
        MessageText.Text = outcome == ReminderOutcome.NextTime
            ? "Sheri... adutha thavana varaam."
            : "Okay... njan pinne varaam.";
        _rig?.ShowPose("stand");
        _rig?.SetMouth("MouthSad");
        _rig?.SetEyes("EyesSleepy");
        _head?.Rotate.BeginAnimation(RotateTransform.AngleProperty,
            new DoubleAnimation(_head.Rest + Trudge.HeadDroop, TimeSpan.FromMilliseconds(700))
            {
                EasingFunction = new SineEase { EasingMode = EasingMode.EaseInOut },
            });
        await Task.Delay(1800);

        HideBubble();
        await TurnAsync(side, 600);
        await MoveToAsync(plan.HiddenX, SadSpeed, Trudge);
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
