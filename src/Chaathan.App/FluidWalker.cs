using System.Windows;
using System.Windows.Media;

namespace Chaathan.App;

/// <summary>
/// Poses a jointed character (legs with knees) frame by frame. The step cycle advances with the
/// distance he has actually covered, so a foot on the ground stays put while the body passes
/// over it. Everything else (hips, arms, head, tail) follows the same cycle, and every change
/// of state is smoothed, so he never snaps from one pose to another.
/// All lengths are in the character file's own units; the art faces right.
/// </summary>
internal sealed class FluidWalker
{
    /// <summary>How one kind of walk looks. Speed is in DIPs per second.</summary>
    internal sealed record Style(
        double Speed, double HalfStride, double Lift, double ArmSwing, double Lean, double Dip, double Droop);

    public static readonly Style Stroll = new(Speed: 105, HalfStride: 17, Lift: 9, ArmSwing: 24, Lean: 3, Dip: 3.6, Droop: 0);
    public static readonly Style Sad = new(Speed: 42, HalfStride: 10, Lift: 3.5, ArmSwing: 7, Lean: 7, Dip: 4, Droop: 6);

    public static readonly Style Huff = new(Speed: 125, HalfStride: 14, Lift: 14, ArmSwing: 32, Lean: -1, Dip: 4, Droop: -7);

    private const double Stance = 0.6; // share of each cycle a foot spends on the ground

    private sealed class Leg
    {
        public required RotateTransform Hip, Knee;
        public RotateTransform? Ankle;
        public double Thigh, Shin;
        public Point Standing; // ankle relative to the hip when standing still
    }

    private readonly Leg _left, _right;
    private readonly RotateTransform? _armLeft, _armRight, _elbowLeft, _elbowRight, _tail, _head;
    private readonly ScaleTransform _headMirror = new();
    private readonly FrameworkElement? _headPart;
    private readonly double _armLeftRest, _armRightRest, _elbowLeftRest, _elbowRightRest;
    private readonly TranslateTransform _hips = new();
    private readonly RotateTransform _lean = new();
    private readonly TranslateTransform _breath = new();

    private Style _style = Stroll;
    private bool _walking;
    private double _phase, _weight, _time, _crouch, _slump, _glance;

    /// <summary>How far to bend the knees while standing, e.g. before a hop or a turn.</summary>
    public double CrouchTarget { get; set; }

    /// <summary>How downcast he is: 0 = upright, 1 = head bowed and shoulders forward.</summary>
    public double SlumpTarget { get; set; }

    /// <summary>True turns his head round to look the other way, ahead of the body.</summary>
    public bool LookBack { get; set; }

    public static FluidWalker? TryCreate(CharacterRig rig)
    {
        var left = MakeLeg(rig.LegLeft, rig.KneeLeft, rig.AnkleLeft);
        var right = MakeLeg(rig.LegRight, rig.KneeRight, rig.AnkleRight);
        return left is null || right is null ? null : new FluidWalker(rig, left, right);
    }

    private FluidWalker(CharacterRig rig, Leg left, Leg right)
    {
        _left = left;
        _right = right;
        _armLeft = Own(rig.ArmLeft);
        _armRight = Own(rig.ArmRight);
        _elbowLeft = Own(rig.ElbowLeft);
        _elbowRight = Own(rig.ElbowRight);
        _tail = Own(rig.Tail);
        _armLeftRest = _armLeft?.Angle ?? 0;
        _armRightRest = _armRight?.Angle ?? 0;
        _elbowLeftRest = _elbowLeft?.Angle ?? 0;
        _elbowRightRest = _elbowRight?.Angle ?? 0;

        if (Own(rig.Head) is { } head)
        {
            _head = head;
            _headPart = rig.Head;
            _headMirror.CenterX = head.CenterX;
            rig.Head!.RenderTransform = new TransformGroup { Children = { _headMirror, head } };
        }

        // Everything above the legs moves with the hips and leans about them.
        _lean.CenterX = (Pivot(rig.LegLeft!).X + Pivot(rig.LegRight!).X) / 2;
        _lean.CenterY = Pivot(rig.LegLeft!).Y;
        var upper = new TransformGroup { Children = { _lean, _breath, _hips } };
        foreach (var part in new[] { rig.UpperBody, rig.UpperBack })
            if (part is not null) part.RenderTransform = upper;
        rig.LegLeft!.RenderTransform = new TransformGroup { Children = { left.Hip, _hips } };
        rig.LegRight!.RenderTransform = new TransformGroup { Children = { right.Hip, _hips } };
    }

    public void BeginWalk(Style style)
    {
        _style = style;
        _walking = true;
        _phase = 0.15;
    }

    public void EndWalk() => _walking = false;

    /// <summary>Straight back to the standing pose.</summary>
    public void Reset()
    {
        _walking = false;
        _style = Stroll;
        _weight = _crouch = _slump = _glance = CrouchTarget = SlumpTarget = 0;
        LookBack = false;
        Update(0, 0);
    }

    /// <param name="seconds">Time since the last frame.</param>
    /// <param name="travelled">Ground covered since the last frame, in character units.</param>
    public void Update(double seconds, double travelled)
    {
        _time += seconds;
        _weight = Approach(_weight, _walking ? 1 : 0, seconds, 0.11);
        _crouch = Approach(_crouch, CrouchTarget, seconds, 0.07);
        _slump = Approach(_slump, SlumpTarget, seconds, 0.22);
        _glance = LookBack ? 1 : 0;

        var cycle = 2 * _style.HalfStride / Stance;
        _phase = (_phase + travelled / cycle) % 1;

        var w = _weight;
        var turn = 2 * Math.PI * _phase;
        // Hips are lowest as a heel lands and highest as the body passes over the foot.
        var drop = w * (_style.Dip + 1.4 * Math.Cos(2 * turn)) + _crouch;
        _hips.Y = drop;
        _breath.Y = (1 - w) * 0.55 * Math.Sin(_time * 2.4);
        _lean.Angle = w * (_style.Lean + 0.8 * Math.Sin(2 * turn)) + (1 - w) * _slump * Sad.Lean;

        Step(_left, _phase, drop, w);
        Step(_right, (_phase + 0.5) % 1, drop, w);

        // Arms swing against the leg on their own side, a touch behind it.
        Swing(_armLeft, _elbowLeft, _armLeftRest, _elbowLeftRest, turn - 0.25, w);
        Swing(_armRight, _elbowRight, _armRightRest, _elbowRightRest, turn - 0.25 + Math.PI, w);

        if (_tail is not null)
            _tail.Angle = w * 9 * Math.Sin(2 * turn - 1.3) + 3.5 * Math.Sin(_time * 1.7) - 6 * _slump;
        if (_head is not null)
        {
            _head.Angle = w * (1.8 * Math.Sin(2 * turn - 1.0) - _style.Lean * 0.6 + (_style == Huff ? Huff.Droop : 0)) + _slump * Sad.Droop;
            if (_glance > 0) CentreGlance();
            _headMirror.ScaleX = _glance > 0 ? -1 : 1;
        }
    }

    /// <summary>Picks the mirror line that leaves a head looking back centred over the body.
    /// Measured here because the drawing has no size until it has been shown.</summary>
    private void CentreGlance()
    {
        var drawn = VisualTreeHelper.GetDescendantBounds(_headPart!);
        if (!drawn.IsEmpty)
            _headMirror.CenterX = (drawn.X + drawn.Width / 2 + _lean.CenterX) / 2;
    }

    private void Step(Leg leg, double p, double drop, double w)
    {
        var half = _style.HalfStride;
        double x, lift, pitch;
        if (p < Stance) // on the ground: slides back under the body at walking speed
        {
            var s = p / Stance;
            var pushOff = Math.Max(0, (s - 0.7) / 0.3);
            x = half - 2 * half * s;
            lift = 3 * pushOff * pushOff;
            pitch = -12 * Math.Max(0, 1 - s / 0.2) + 24 * pushOff * pushOff;
        }
        else // swinging forward through the air
        {
            var u = (p - Stance) / (1 - Stance);
            x = -half + 2 * half * Smooth(u);
            lift = 3 * (1 - u) + _style.Lift * Math.Sin(Math.PI * u);
            pitch = 24 - 36 * Smooth(u);
        }

        var ground = leg.Thigh + leg.Shin;
        var targetX = Mix(leg.Standing.X, x, w);
        var targetY = Mix(leg.Standing.Y, ground - lift, w) - drop;
        var (hip, knee) = Reach(leg.Thigh, leg.Shin, targetX, targetY);
        leg.Hip.Angle = hip;
        leg.Knee.Angle = knee;
        if (leg.Ankle is not null)
            leg.Ankle.Angle = -(hip + knee) + w * pitch; // keeps the sole level with the ground
    }

    /// <summary>Two-bone reach: the hip and knee angles that put the ankle at (x, y) below the hip.
    /// The knee only ever folds backwards.</summary>
    private static (double Hip, double Knee) Reach(double thigh, double shin, double x, double y)
    {
        var distance = Math.Clamp(Math.Sqrt(x * x + y * y), Math.Abs(thigh - shin) + 0.01, thigh + shin - 0.01);
        var knee = Math.Acos(Math.Clamp(
            (distance * distance - thigh * thigh - shin * shin) / (2 * thigh * shin), -1, 1));
        var hip = Math.Atan2(-x, y) - Math.Atan2(shin * Math.Sin(knee), thigh + shin * Math.Cos(knee));
        return (hip * 180 / Math.PI, knee * 180 / Math.PI);
    }

    private void Swing(RotateTransform? arm, RotateTransform? elbow, double armRest, double elbowRest,
        double turn, double w)
    {
        var idle = (1 - w) * 1.5 * Math.Sin(_time * 2.4 - 0.6);
        if (arm is not null)
            arm.Angle = Mix(armRest * (1 - 0.7 * _slump), _style.ArmSwing * Math.Cos(turn), w) + idle;
        if (elbow is not null) // folds more as the hand comes forward
            elbow.Angle = Mix(elbowRest, -6 - _style.ArmSwing * (1 - Math.Cos(turn - 0.4)) / 2, w);
    }

    private static Leg? MakeLeg(FrameworkElement? leg, FrameworkElement? knee, FrameworkElement? ankle)
    {
        if (leg is null || knee is null || Own(leg) is not { } hipTurn || Own(knee) is not { } kneeTurn)
            return null;
        var ankleTurn = Own(ankle);
        var thigh = kneeTurn.CenterY - hipTurn.CenterY;
        var shin = ankleTurn is null ? thigh : ankleTurn.CenterY - kneeTurn.CenterY;
        if (thigh <= 0 || shin <= 0) return null;
        var angle = hipTurn.Angle * Math.PI / 180;
        return new Leg
        {
            Hip = hipTurn, Knee = kneeTurn, Ankle = ankleTurn, Thigh = thigh, Shin = shin,
            Standing = new Point(-(thigh + shin) * Math.Sin(angle), (thigh + shin) * Math.Cos(angle)),
        };
    }

    /// <summary>The part's own rotation, made changeable.</summary>
    private static RotateTransform? Own(FrameworkElement? part)
    {
        if (part?.RenderTransform is not RotateTransform existing) return null;
        var own = existing.IsFrozen ? existing.Clone() : existing;
        part.RenderTransform = own;
        return own;
    }

    private static Point Pivot(FrameworkElement part) => part.RenderTransform switch
    {
        RotateTransform r => new Point(r.CenterX, r.CenterY),
        TransformGroup { Children: [RotateTransform r, ..] } => new Point(r.CenterX, r.CenterY),
        _ => default,
    };

    private static double Approach(double value, double target, double seconds, double settle) =>
        target + (value - target) * Math.Exp(-seconds / settle);

    private static double Mix(double a, double b, double t) => a + (b - a) * t;

    /// <summary>0 to 1, starting and ending gently.</summary>
    private static double Smooth(double u) => u - Math.Sin(2 * Math.PI * u) / (2 * Math.PI);
}
