using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using Chaathan.Core;

namespace Chaathan.App;

/// <summary>Which buttons the speech bubble offers.</summary>
public enum BubbleKind
{
    /// <summary>Just "OK": greetings, alerts, the agenda.</summary>
    Info,
    /// <summary>The water question: "Yes, I will" and "Remind me next time".</summary>
    Drink,
    /// <summary>A meeting: "Join" (when it has a link), "OK" and "Snooze 2 min".</summary>
    Meeting,
}

/// <summary>What to say and how to arrive. Reminder is null for greetings and previews;
/// Meeting is set for meeting reminders. Requested is set when you called him yourself, so he
/// comes even during a call.</summary>
public sealed record Appearance(
    string Message,
    Mood Mood,
    Pose Pose,
    BubbleKind Kind,
    ReminderDefinition? Reminder = null,
    Meeting? Meeting = null,
    bool Requested = false)
{
    public bool AsksToDrink => Kind == BubbleKind.Drink;
}

/// <summary>
/// The see-through, always-on-top window that carries Chaathan along the top of the taskbar.
/// One appearance at a time: arrive, talk, wait for an answer, react, leave.
/// </summary>
public partial class CompanionWindow : Window
{
    private const double WalkSpeed = 170; // DIPs per second
    private const double RunSpeed = 560;
    private const double SadSpeed = 65;
    private const double CharacterHeight = 180; // at Medium size
    private const double BubbleSpace = 150;     // room above him for the speech bubble
    private const double DashSpeed = 1800; // the "shazam" exit
    private const double SlowingDistance = 70; // he eases to a stop over this far

    /// <summary>How he moves: time per step, bounce height, limb swing (1 = normal), head droop.</summary>
    private sealed record Gait(int StepMs, double Bounce, double Swing, double HeadDroop = 0);

    private static readonly Gait Stroll = new(260, 4, 1);
    private static readonly Gait Running = new(110, 6, 1);
    private static readonly Gait Trudge = new(520, 1.5, 0.45, HeadDroop: 4);
    private static readonly Gait Stomp = new(210, 7, 1.2);

    private static readonly string[] DoneLines =
        ["Adipoli! See you in a bit.", "Kollam! Nice one.", "Shabash! Keep it up."];

    private readonly Random _random = new();
    private readonly CompanionSound _sound = new();
    private readonly DispatcherTimer _blinkTimer = new();
    private readonly TranslateTransform _bob = new();
    private readonly ScaleTransform _facing = new(); // ScaleX -1 mirrors him
    private readonly List<Swinger> _swingers = [];
    private Swinger? _head;
    private readonly ScaleTransform _squash = new();
    private FluidWalker? _walker; // set for jointed characters, which are posed frame by frame
    private TimeSpan _lastFrame;
    private double _lastX;
    private double _size = 1; // 1 = Medium
    private double _bodyAxis; // how far his body sits right of the middle, in character units
    private CharacterRig? _rig;
    private CharacterVoice _voice = new();
    private TaskCompletionSource<ReminderOutcome>? _answer;
    private readonly VoiceAnswers _voiceAnswers;

    public CompanionWindow()
    {
        InitializeComponent();
        _voiceAnswers = new VoiceAnswers(Dispatcher);
        Closed += (_, _) => _voiceAnswers.Dispose();
        CharacterHost.RenderTransform = new TransformGroup { Children = { _squash, _bob } };
        CharacterBox.RenderTransform = _facing;
        _blinkTimer.Tick += OnBlinkTimer;
        SourceInitialized += (_, _) =>
        {
            Native.MakeToolWindowThatNeverStealsFocus(this);
            ApplyCaptureSetting();
        };
    }

    private bool _hiddenFromCapture;

    /// <summary>Leaves him out of screen sharing, screenshots and recordings: the people on a
    /// call never see him, even if he comes while you share.</summary>
    public bool HiddenFromCapture
    {
        get => _hiddenFromCapture;
        set
        {
            _hiddenFromCapture = value;
            ApplyCaptureSetting();
        }
    }

    private void ApplyCaptureSetting()
    {
        var handle = new WindowInteropHelper(this).Handle;
        if (handle != 0 && !Native.ExcludeFromCapture(handle, _hiddenFromCapture))
            App.Log("Could not change whether he shows in screen sharing.");
    }

    public bool IsPresenting { get; private set; }

    /// <summary>"Dashboard" was said while a bubble waited.</summary>
    public event Action? DashboardRequested;

    public bool SoundOn
    {
        get => _sound.Enabled;
        set => _sound.Enabled = value;
    }

    /// <summary>Answer the bubble by saying "yes", "next time", "join"... as well as clicking.</summary>
    public bool VoiceOn
    {
        get => _voiceAnswers.Enabled;
        set => _voiceAnswers.Enabled = value;
    }

    /// <param name="characterFile">Where the character came from, to find its recordings.</param>
    public void SetCharacter(FrameworkElement root, CharacterVoice? voice = null, string? characterFile = null)
    {
        _voice = voice ?? new CharacterVoice();
        _sound.UseCharacter(characterFile, _voice.SkipStyle);
        CharacterHost.Content = root;
        _rig = new CharacterRig(root);
        _rig.ShowPose("stand");
        _rig.ResetFace();
        _swingers.Clear();
        _head = null;
        _squash.CenterX = Half(root.Width);
        _squash.CenterY = double.IsNaN(root.Height) ? 0 : root.Height;
        _bodyAxis = _rig.Head?.RenderTransform is RotateTransform neck && !double.IsNaN(root.Width)
            ? neck.CenterX - root.Width / 2
            : 0;
        _walker = FluidWalker.TryCreate(_rig);
        if (_walker is not null)
        {
            _bodyAxis = 0; // jointed characters are drawn centred
            return;
        }
        AddSwinger(_rig.LegLeft, 18);
        AddSwinger(_rig.LegRight, -18); // opposite phase to the left leg
        AddSwinger(_rig.Tail, 10);
        _head = AddSwinger(_rig.Head, 4);
        AddSwinger(_rig.ArmLeft, -24); // each arm swings against the leg on its side
        AddSwinger(_rig.ArmRight, 24);

        static double Half(double length) => double.IsNaN(length) ? 0 : length / 2;
    }

    /// <summary>Runs one full appearance and returns what the user did.</summary>
    public async Task<ReminderOutcome> PresentAsync(Appearance a, int staySeconds, ScreenSide side, int stopPercent,
        CharacterSize size = CharacterSize.Medium)
    {
        IsPresenting = true;
        try
        {
            var area = CurrentWorkArea();
            SetSize(AppSettings.ScaleFor(size));
            // A peek hugs the edge; every other arrival stops 10-20% in from it.
            var plan = a.Pose == Pose.Peek
                ? StagePlan.AtEdge(area.Left, area.Width, side, _size)
                : StagePlan.For(area.Left, area.Width, side, stopPercent, _size);
            Width = plan.WindowWidth;
            Left = plan.WindowLeft;
            Top = area.Bottom - Height;

            HideBubble();
            ResetPosture();
            CompositionTarget.Rendering += OnFrame;
            _rig?.ResetFace();
            await ArriveAsync(a.Pose, side, plan);

            _blinkTimer.Interval = TimeSpan.FromSeconds(3);
            _blinkTimer.Start();

            _answer = new TaskCompletionSource<ReminderOutcome>(); // clicks count while he talks
            var canJoin = MeetingLinks.IsSafe(a.Meeting?.JoinUrl);
            ShowBubble(a.AsksToDrink ? _voice.Ask ?? a.Message : a.Message, a.Kind, canJoin);
            // A greeting isn't the water question, so it gets the effect, not the recorded question.
            var asked = _sound.PlayAsync(SoundCue.Ask, ownWords: a.AsksToDrink);
            await TalkAsync(TimeSpan.FromSeconds(2.4), asked, _answer.Task);
            _rig?.ApplyMood(a.Mood);
            // Listen only once he has stopped talking, so his own voice can't answer for you.
            if (!_answer.Task.IsCompleted) StartListening(a.Kind, canJoin);

            var timeout = Task.Delay(TimeSpan.FromSeconds(Math.Max(5, staySeconds)));
            var outcome = await Task.WhenAny(_answer.Task, timeout) == _answer.Task
                ? await _answer.Task
                : ReminderOutcome.Missed;
            _answer = null;
            StopListening();

            _blinkTimer.Stop();
            Buttons.Visibility = Visibility.Collapsed;
            if (outcome is ReminderOutcome.Done or ReminderOutcome.Join)
                await ShazamAwayAsync(a, outcome, side, plan);
            else if (a.AsksToDrink)
                if (_voice.SkipStyle == SkipStyle.Angry)
                    await HuffAwayAsync(side, plan);
                else
                    await TrudgeAwayAsync(outcome, side, plan);
            else if (a.Kind == BubbleKind.Meeting && outcome == ReminderOutcome.NextTime)
            {
                MessageText.Text = "Okay, I'll come back in 2 minutes.";
                await Task.Delay(1500);
                HideBubble();
                await LeaveAsync(a.Pose, side, plan);
            }
            else // an unanswered greeting just leaves quietly
            {
                HideBubble();
                await LeaveAsync(a.Pose, side, plan);
            }
            return outcome;
        }
        finally
        {
            StopListening();
            _blinkTimer.Stop();
            CompositionTarget.Rendering -= OnFrame;
            ResetPosture();
            Hide();
            IsPresenting = false;
        }
    }

    private void SetSize(double scale)
    {
        _size = scale;
        CharacterRow.Height = new GridLength(CharacterHeight * scale);
        Height = BubbleSpace + CharacterHeight * scale;
        BurstSize.ScaleX = BurstSize.ScaleY = scale;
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
                await TurnAsync(side, 420);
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
        if (_walker is not null && gait is not null && gait != Running)
            speed = WalkStyle(gait).Speed * _size; // longer legs, same step rhythm
        var from = Slide.X;
        var distance = Math.Abs(x - from);
        // Arriving he starts off screen already walking; leaving he sets off from a standstill.
        var slowing = easeToStop ? Math.Min(SlowingDistance, distance) : 0;
        var starting = !easeToStop && gait is not null ? Math.Min(SlowingDistance / 2, distance) : 0;
        // Changing speed evenly takes twice as long as cruising the same distance.
        var setOff = TimeSpan.FromSeconds(2 * starting / speed);
        var cruise = setOff + TimeSpan.FromSeconds((distance - slowing - starting) / speed);
        var total = cruise + TimeSpan.FromSeconds(Math.Max(0.05, 2 * slowing / speed));
        var direction = Math.Sign(x - from);

        var move = new DoubleAnimationUsingKeyFrames { FillBehavior = FillBehavior.Stop };
        move.KeyFrames.Add(new LinearDoubleKeyFrame(from, TimeSpan.Zero));
        move.KeyFrames.Add(new EasingDoubleKeyFrame(from + direction * starting, setOff,
            new QuadraticEase { EasingMode = EasingMode.EaseIn }));
        move.KeyFrames.Add(new LinearDoubleKeyFrame(x - direction * slowing, cruise));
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

    /// <summary>
    /// Turns round the way a cartoon does: a look back, a dip, the body comes round at the
    /// bottom of the dip, and up again. Squashing him flat and flipping looked like a spinning card.
    /// </summary>
    private async Task TurnAsync(ScreenSide direction, int milliseconds)
    {
        var half = TimeSpan.FromMilliseconds(milliseconds / 2.0);
        if (_walker is not null)
        {
            _walker.LookBack = true;
            await Task.Delay(half);
            _walker.CrouchTarget = 7;
            await Task.Delay(half / 2);
            ComeRound(direction);
            _walker.LookBack = false;
            _walker.CrouchTarget = 0;
            await Task.Delay(half);
            return;
        }

        await Squash(1, 0.9, EasingMode.EaseOut);
        ComeRound(direction);
        await Squash(0.9, 1, EasingMode.EaseIn);

        Task Squash(double from, double to, EasingMode mode)
        {
            DoubleAnimation Make(double a, double b) => new(a, b, half)
            {
                FillBehavior = FillBehavior.Stop,
                EasingFunction = new SineEase { EasingMode = mode },
            };
            _squash.BeginAnimation(ScaleTransform.ScaleXProperty, Make(2 - from, 2 - to));
            return RunAsync(_squash, ScaleTransform.ScaleYProperty, Make(from, to), () => _squash.ScaleY = 1);
        }
    }

    /// <summary>Mirrors him about his own body, so he doesn't jump sideways as he turns.</summary>
    private void ComeRound(ScreenSide direction)
    {
        var before = _facing.ScaleX;
        Face(direction);
        Slide.X += (before - _facing.ScaleX) * _bodyAxis * CharacterScale;
    }

    /// <summary>Screen units per character unit.</summary>
    private double CharacterScale =>
        CharacterHost.Content is FrameworkElement { Height: > 0 } root && CharacterBox.ActualHeight > 0
            ? CharacterBox.ActualHeight / root.Height
            : _size;

    private void OnFrame(object? sender, EventArgs e)
    {
        var now = ((RenderingEventArgs)e).RenderingTime;
        if (now == _lastFrame) return;
        var seconds = Math.Min(0.05, (now - _lastFrame).TotalSeconds);
        _lastFrame = now;

        var moved = Math.Abs(Slide.X - _lastX);
        _lastX = Slide.X;
        if (moved > 40) moved = 0; // placed somewhere new, not walked there
        _walker?.Update(seconds, moved / CharacterScale);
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

    private static FluidWalker.Style WalkStyle(Gait gait) =>
        gait == Trudge ? FluidWalker.Sad : gait == Stomp ? FluidWalker.Huff : FluidWalker.Stroll;

    private void StartWalking(Gait gait)
    {
        if (_walker is not null)
        {
            _walker.BeginWalk(WalkStyle(gait));
            return;
        }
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
    }

    /// <summary>Lets the bounce and limbs settle back gently.</summary>
    private void StopWalking()
    {
        _walker?.EndWalk();
        var settle = TimeSpan.FromMilliseconds(180);
        _bob.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(0, settle) { FillBehavior = FillBehavior.Stop });
        foreach (var s in _swingers)
            s.Rotate.BeginAnimation(RotateTransform.AngleProperty,
                new DoubleAnimation(s.Rest, settle) { FillBehavior = FillBehavior.Stop });
    }

    /// <summary>Drops every movement and effect at once, ready for the next appearance.</summary>
    private void ResetPosture()
    {
        _bob.BeginAnimation(TranslateTransform.YProperty, null);
        foreach (var s in _swingers)
            s.Rotate.BeginAnimation(RotateTransform.AngleProperty, null);
        _walker?.Reset();
        _squash.BeginAnimation(ScaleTransform.ScaleXProperty, null);
        _squash.BeginAnimation(ScaleTransform.ScaleYProperty, null);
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

    /// <summary>Moves his mouth for at least this long, and for as long as a recording lasts.</summary>
    private async Task TalkAsync(TimeSpan duration, Task speech, Task interrupted)
    {
        if (_rig is null) return;
        var end = DateTime.UtcNow + duration;
        var open = false;
        while ((DateTime.UtcNow < end || !speech.IsCompleted) && !interrupted.IsCompleted)
        {
            open = !open;
            _rig.SetMouth(open ? "MouthOpenSmall" : "MouthClosed");
            await Task.Delay(open ? 140 : 110);
        }
    }

    /// <summary>"Yes": he is delighted, hops twice, and vanishes in a flash.</summary>
    private async Task ShazamAwayAsync(Appearance a, ReminderOutcome outcome, ScreenSide side, StagePlan plan)
    {
        MessageText.Text = a.AsksToDrink ? _voice.YesReply ?? DoneLines[_random.Next(DoneLines.Length)]
            : a.Kind == BubbleKind.Meeting
                ? outcome == ReminderOutcome.Join ? "Go go go! All the best!" : "Okay! Don't be late!"
            : "Hehe!";
        _rig?.ShowPose("stand");
        _rig?.ApplyMood(Mood.Laugh);
        var said = _sound.PlayAsync(SoundCue.Yes, ownWords: a.AsksToDrink);

        var hop = new DoubleAnimation(0, -28, TimeSpan.FromMilliseconds(190))
        {
            AutoReverse = true,
            RepeatBehavior = new RepeatBehavior(2),
            EasingFunction = new QuadraticEase { EasingMode = EasingMode.EaseOut },
            FillBehavior = FillBehavior.Stop,
        };
        if (_walker is not null)
        {
            _walker.CrouchTarget = 8; // gathers himself before jumping
            await Task.Delay(170);
            _walker.CrouchTarget = 0;
        }
        await RunAsync(_bob, TranslateTransform.YProperty, hop);
        await Task.WhenAll(Task.Delay(600), said);

        HideBubble();
        _ = _sound.PlayAsync(SoundCue.Shazam);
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
        MessageText.Text = _voice.SkipReply ?? (outcome == ReminderOutcome.NextTime
            ? "Sheri... adutha thavana varaam."
            : "Okay... njan pinne varaam.");
        _rig?.ShowPose("stand");
        _rig?.SetMouth("MouthSad");
        _rig?.SetEyes("EyesSleepy");
        _head?.Rotate.BeginAnimation(RotateTransform.AngleProperty,
            new DoubleAnimation(_head.Rest + Trudge.HeadDroop, TimeSpan.FromMilliseconds(700))
            {
                EasingFunction = new SineEase { EasingMode = EasingMode.EaseInOut },
            });
        if (_walker is not null) _walker.SlumpTarget = 1;
        await Task.WhenAll(Task.Delay(1800), _sound.PlayAsync(SoundCue.Skip));

        HideBubble();
        await TurnAsync(side, 800);
        await MoveToAsync(plan.HiddenX, SadSpeed, Trudge);
    }

    /// <summary>The cute temper: a cross face, two little stomps, then off with her nose up.</summary>
    private async Task HuffAwayAsync(ScreenSide side, StagePlan plan)
    {
        MessageText.Text = _voice.SkipReply ?? "Hmph!";
        _rig?.ShowPose("stand");
        _rig?.ShowAngry();
        var said = _sound.PlayAsync(SoundCue.Skip);

        var stomp = new DoubleAnimation(0, -11, TimeSpan.FromMilliseconds(130))
        {
            AutoReverse = true,
            RepeatBehavior = new RepeatBehavior(2),
            EasingFunction = new QuadraticEase { EasingMode = EasingMode.EaseOut },
            FillBehavior = FillBehavior.Stop,
        };
        await RunAsync(_bob, TranslateTransform.YProperty, stomp);
        await Task.WhenAll(Task.Delay(1900), said);

        HideBubble();
        await TurnAsync(side, 320);
        await MoveToAsync(plan.HiddenX, WalkSpeed, Stomp);
    }

    private void StartListening(BubbleKind kind, bool canJoin)
    {
        var canSkip = kind != BubbleKind.Info;
        canJoin &= kind == BubbleKind.Meeting;
        var drink = kind == BubbleKind.Drink;
        // A character's own words belong to the water question; meetings keep the standard ones.
        var dashboard = DashboardRequested is not null;
        var phrases = drink
            ? VoiceCommands.For(canSkip, canJoin, [_voice.YesButton, .. _voice.YesWords],
                [_voice.SkipButton, .. _voice.SkipWords], dashboard)
            : VoiceCommands.For(canSkip, canJoin, canOpenDashboard: dashboard);
        var answer = _answer;
        if (!_voiceAnswers.Start(phrases, outcome =>
            {
                if (outcome == ReminderOutcome.Dashboard) DashboardRequested?.Invoke(); // the bubble keeps waiting
                else answer?.TrySetResult(outcome);
            }))
            return;
        VoiceHint.Text = "\U0001F3A4 " + VoiceCommands.Hint(canSkip, canJoin);
        VoiceHint.Visibility = Visibility.Visible;
    }

    private void StopListening()
    {
        _voiceAnswers.Stop();
        VoiceHint.Visibility = Visibility.Collapsed;
    }

    private void ShowBubble(string message, BubbleKind kind, bool canJoin)
    {
        MessageText.Text = message;
        Buttons.Visibility = Visibility.Visible;
        NextTimeButton.Visibility = kind == BubbleKind.Info ? Visibility.Collapsed : Visibility.Visible;
        JoinButton.Visibility = kind == BubbleKind.Meeting && canJoin ? Visibility.Visible : Visibility.Collapsed;
        YesButton.Content = kind == BubbleKind.Drink ? _voice.YesButton ?? "Yes, I will" : "OK";
        NextTimeButton.Content = kind == BubbleKind.Meeting ? "Snooze 2 min"
            : _voice.SkipButton ?? "Remind me next time";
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

    private void OnJoinClick(object sender, RoutedEventArgs e) => _answer?.TrySetResult(ReminderOutcome.Join);

    private void OnCharacterClick(object sender, MouseButtonEventArgs e) => _answer?.TrySetResult(ReminderOutcome.Done);

    // ---- Win32 ---------------------------------------------------------------------------

    internal static class Native
    {
        private const int GwlExStyle = -20;
        private const long WsExToolWindow = 0x00000080;  // not in Alt+Tab
        private const long WsExNoActivate = 0x08000000;  // clicking never steals focus from your work

        [DllImport("user32.dll", EntryPoint = "GetWindowLongPtrW")]
        private static extern nint GetWindowLongPtr(nint hWnd, int index);

        [DllImport("user32.dll", EntryPoint = "SetWindowLongPtrW")]
        private static extern nint SetWindowLongPtr(nint hWnd, int index, nint value);

        private const uint WdaNone = 0;
        private const uint WdaExcludeFromCapture = 0x11; // Windows 10 2004 and later

        [DllImport("user32.dll", SetLastError = true)]
        private static extern bool SetWindowDisplayAffinity(nint hWnd, uint affinity);

        /// <summary>Screen sharing, screenshots and recordings leave the window out; you still see it.</summary>
        public static bool ExcludeFromCapture(nint hWnd, bool exclude) =>
            SetWindowDisplayAffinity(hWnd, exclude ? WdaExcludeFromCapture : WdaNone);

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
