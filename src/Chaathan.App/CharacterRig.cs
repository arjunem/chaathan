using System.Windows;
using Chaathan.Core;

namespace Chaathan.App;

/// <summary>
/// Finds the named parts of a loaded character (x:Name="EyesBlink", "MouthLaugh", "PoseRun", ...)
/// and switches them on and off. Name matching ignores case, dashes and underscores, so
/// "MouthOpenSmall", "mouth_open_small" and "mouth-open-small" all work.
/// Any part a character doesn't have is simply skipped, so simple characters still work.
/// </summary>
public sealed class CharacterRig
{
    private static readonly string[] EyeParts = ["Eyes", "EyesBlink", "EyesHappy", "EyesSleepy", "EyesAngry"];

    private static readonly string[] MouthParts =
    [
        "MouthHappy", "MouthSurprised", "MouthSmirk", "MouthClosed",
        "MouthOpenSmall", "MouthLaugh", "MouthThinking", "MouthSad", "MouthAngry",
    ];

    private static readonly string[] PoseParts = ["PoseRun", "PoseMeditate", "PosePeek", "PoseRest"];

    /// <summary>Names tried, in order, for the group holding the normal standing body
    /// ("PoseStanding" is mapped to "PoseStand" by the aliases below).</summary>
    private static readonly string[] StandParts = ["PoseStand", "Stand", "Standing", "Body", "Rig"];

    /// <summary>Other names for the same part. The prototype's Chaathan.Character.xaml
    /// (made by prototype/tools/svg2xaml.py) uses the names on the left.</summary>
    private static readonly Dictionary<string, string> Aliases = new()
    {
        ["posestanding"] = "posestand",
        ["legl"] = "legleft",
        ["legr"] = "legright",
        ["arml"] = "armleft",
        ["armr"] = "armright",
        ["eyesclosed"] = "eyesblink",
        ["mouth"] = "mouthhappy",
    };

    private readonly Dictionary<string, FrameworkElement> _parts = new();
    private readonly FrameworkElement? _stand;

    public CharacterRig(FrameworkElement root)
    {
        Root = root;
        Collect(root);
        _stand = StandParts.Select(Get).FirstOrDefault(p => p is not null);
        LegLeft = Get("LegLeft");
        LegRight = Get("LegRight");
        Tail = Get("Tail");
        Head = Get("Head");
        ArmLeft = Get("ArmLeft");
        ArmRight = Get("ArmRight");
        ElbowLeft = Get("ElbowLeft");
        ElbowRight = Get("ElbowRight");
        KneeLeft = Get("KneeLeft");
        KneeRight = Get("KneeRight");
        AnkleLeft = Get("AnkleLeft");
        AnkleRight = Get("AnkleRight");
        UpperBody = Get("UpperBody");
        UpperBack = Get("UpperBack");
    }

    /// <summary>
    /// Lays the character out and gives the part to show as a face, in the root's own coordinates:
    /// the head for characters with a separate one, all of him for the others.
    /// </summary>
    public Rect FaceArea()
    {
        Root.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        Root.Arrange(new Rect(Root.DesiredSize));
        Root.UpdateLayout();
        if (Head is { } head)
        {
            var bounds = System.Windows.Media.VisualTreeHelper.GetDescendantBounds(head);
            if (!bounds.IsEmpty)
                return head.TransformToAncestor(Root).TransformBounds(bounds);
        }
        return new Rect(Root.DesiredSize);
    }

    public FrameworkElement Root { get; }
    public FrameworkElement? LegLeft { get; }
    public FrameworkElement? LegRight { get; }
    public FrameworkElement? Tail { get; }
    public FrameworkElement? Head { get; }
    public FrameworkElement? ArmLeft { get; }
    public FrameworkElement? ArmRight { get; }
    public FrameworkElement? ElbowLeft { get; }
    public FrameworkElement? ElbowRight { get; }
    public FrameworkElement? KneeLeft { get; }
    public FrameworkElement? KneeRight { get; }
    public FrameworkElement? AnkleLeft { get; }
    public FrameworkElement? AnkleRight { get; }
    public FrameworkElement? UpperBody { get; }
    public FrameworkElement? UpperBack { get; }

    /// <summary>A part's Tag can scale how far it swings (1 = normal), as in the prototype.</summary>
    public static double SwingAmount(FrameworkElement part) =>
        part.Tag is not null && double.TryParse(part.Tag.ToString(),
            System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var v)
            ? v
            : 1.0;
    public string CurrentEyes { get; private set; } = "Eyes";
    public bool CanBlink => Get("EyesBlink") is not null && CurrentEyes == "Eyes";

    /// <summary>Shows one pose ("stand", "run", "meditate", "peek", "rest").
    /// Falls back to standing when the character has no such pose or no standing group to swap out.</summary>
    public void ShowPose(string pose)
    {
        var target = pose.Equals("stand", StringComparison.OrdinalIgnoreCase) ? null : Get("Pose" + pose);
        if (target is not null && _stand is null)
            target = null; // can't hide the body, so drawing a pose on top would look wrong

        foreach (var name in PoseParts)
            Hide(Get(name));

        if (target is not null)
        {
            Show(target);
            Hide(_stand);
        }
        else
        {
            Show(_stand);
        }
    }

    public bool HasPose(string pose) => _stand is not null && Get("Pose" + pose) is not null;

    /// <summary>"Eyes", "EyesBlink", "EyesHappy" or "EyesSleepy"; falls back to "Eyes".</summary>
    public void SetEyes(string part)
    {
        var chosen = Get(part) is not null ? part : "Eyes";
        foreach (var name in EyeParts)
            Hide(Get(name));
        Show(Get(chosen));
        if (part != "EyesBlink")
            CurrentEyes = chosen;
    }

    /// <summary>Shows one mouth, e.g. "MouthLaugh"; falls back to happy, then closed.</summary>
    public void SetMouth(string part)
    {
        var chosen = new[] { part, "MouthHappy", "MouthClosed" }.FirstOrDefault(p => Get(p) is not null);
        if (chosen is null)
            return;
        foreach (var name in MouthParts)
            Hide(Get(name));
        Show(Get(chosen));
    }

    /// <summary>The finished face for a mood.</summary>
    public void ApplyMood(Mood mood)
    {
        SetMouth(mood switch
        {
            Mood.Surprised => "MouthSurprised",
            Mood.Smirk => "MouthSmirk",
            Mood.Laugh => "MouthLaugh",
            Mood.Thinking => "MouthThinking",
            Mood.Sleepy => "MouthClosed",
            _ => "MouthHappy",
        });
        SetEyes(mood switch
        {
            Mood.Laugh => "EyesHappy",
            Mood.Sleepy => "EyesSleepy",
            _ => "Eyes",
        });
    }

    /// <summary>A cross face. Characters without one drawn look sad instead.</summary>
    public void ShowAngry()
    {
        SetMouth(Get("MouthAngry") is not null ? "MouthAngry" : "MouthSad");
        SetEyes("EyesAngry");
    }

    public void ResetFace()
    {
        SetEyes("Eyes");
        SetMouth("MouthHappy");
    }

    private FrameworkElement? Get(string name) =>
        _parts.TryGetValue(Normalize(name), out var part) ? part : null;

    private void Collect(DependencyObject node)
    {
        if (node is FrameworkElement fe && !string.IsNullOrEmpty(fe.Name))
        {
            var key = Normalize(fe.Name);
            _parts.TryAdd(key, fe);
            if (Aliases.TryGetValue(key, out var alias))
                _parts.TryAdd(alias, fe);
        }
        foreach (var child in LogicalTreeHelper.GetChildren(node))
        {
            if (child is DependencyObject d)
                Collect(d);
        }
    }

    private static string Normalize(string name) =>
        new string(name.Where(char.IsLetterOrDigit).ToArray()).ToLowerInvariant();

    // Hidden (not Collapsed) so a part never changes the layout of the parts around it.
    private static void Show(FrameworkElement? part)
    {
        if (part is not null) part.Visibility = Visibility.Visible;
    }

    private static void Hide(FrameworkElement? part)
    {
        if (part is not null) part.Visibility = Visibility.Hidden;
    }
}
