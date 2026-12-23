namespace Chaathan.Core;

/// <summary>The face Chaathan makes after he finishes talking.</summary>
public enum Mood { Happy, Surprised, Smirk, Laugh, Thinking, Sleepy }

/// <summary>How Chaathan arrives. Agreed mapping: walk = everyday, run = urgent,
/// peek = gentle, meditate = break, rest = end of day / do not disturb.</summary>
public enum Pose { Walk, Run, Peek, Meditate, Rest }

/// <summary>What the user did with a reminder.</summary>
public enum ReminderOutcome
{
    Done,
    NextTime,
    Missed,
    Join,
    /// <summary>Not an answer: "dashboard" was said while the bubble waited. It opens the
    /// dashboard and the bubble keeps waiting.</summary>
    Dashboard,
}

/// <summary>The screen edge Chaathan comes from.</summary>
public enum ScreenSide { Left, Right }

/// <summary>How big the character is drawn.</summary>
public enum CharacterSize { Small, Medium, Large }

/// <summary>The colours of the speech bubbles.</summary>
public enum AppTheme { Light, Dark }

/// <summary>A repeating reminder, e.g. "drink water every 45 minutes, 9 to 6, weekdays".</summary>
public sealed class ReminderDefinition
{
    public string Id { get; set; } = "";
    public string Title { get; set; } = "";
    public bool Enabled { get; set; } = true;
    public int IntervalMinutes { get; set; } = 45;
    public TimeOnly ActiveFrom { get; set; } = new(9, 0);
    public TimeOnly ActiveUntil { get; set; } = new(18, 0);
    public List<DayOfWeek> Days { get; set; } = [.. Weekdays];
    public List<string> Messages { get; set; } = [];
    public Mood Mood { get; set; } = Mood.Happy;
    public Pose Pose { get; set; } = Pose.Walk;
    public int SnoozeMinutes { get; set; } = 10;

    public static readonly DayOfWeek[] Weekdays =
    [
        DayOfWeek.Monday, DayOfWeek.Tuesday, DayOfWeek.Wednesday,
        DayOfWeek.Thursday, DayOfWeek.Friday,
    ];

    public const string WaterId = "water";

    public static ReminderDefinition Water() => new()
    {
        Id = WaterId,
        Title = "Water",
        IntervalMinutes = 45,
        ActiveFrom = new(9, 0),
        ActiveUntil = new(18, 0),
        Days = [.. Weekdays],
        Mood = Mood.Happy,
        Pose = Pose.Walk,
        SnoozeMinutes = 10,
        Messages =
        [
            "Vellam kudicho? Time for a glass of water.",
            "Oru glass vellam kudikkoo! Small sip, big difference.",
            "Water break! Stretch a little and drink up.",
            "Chaathan says: drink some water now.",
        ],
    };

    /// <summary>Picks one of the messages, or a fallback when none are set.</summary>
    public string PickMessage(Random random) =>
        Messages.Count == 0 ? $"{Title} time!" : Messages[random.Next(Messages.Count)];
}

/// <summary>How Chaathan reminds you about meetings. The sign-in itself is not kept here.</summary>
public sealed class MeetingSettings
{
    /// <summary>Minutes before a meeting to walk in; 0 turns that off.</summary>
    public int LeadMinutes { get; set; } = 5;
    /// <summary>Come back, running, as the meeting starts if you haven't joined.</summary>
    public bool StartingNudge { get; set; } = true;
    /// <summary>Also send a Windows notification (it comes even while Chaathan is paused).</summary>
    public bool Toast { get; set; } = true;
    /// <summary>Say what's on today, once a day, after <see cref="AgendaAfter"/>.</summary>
    public bool MorningAgenda { get; set; } = true;
    public TimeOnly AgendaAfter { get; set; } = new(8, 30);
    public DateOnly? LastAgendaDate { get; set; }
    /// <summary>The account's address, to show in the menu. Display only.</summary>
    public string? SignedInAs { get; set; }
    /// <summary>The Google calendars to read; "primary" is your own.</summary>
    public List<string> CalendarIds { get; set; } = ["primary"];
}

/// <summary>Everything saved in %AppData%\Chaathan\settings.json.</summary>
public sealed class AppSettings
{
    public int Version { get; set; } = 1;
    public const string DefaultCharacter = "Chaathan Fluid";
    public string Character { get; set; } = DefaultCharacter;
    /// <summary>How long Chaathan waits for an answer before walking off.</summary>
    public int StaySeconds { get; set; } = 60;
    /// <summary>Which edge of the screen he comes from and goes back to.</summary>
    public ScreenSide ComeFrom { get; set; } = ScreenSide.Left;
    /// <summary>How far from that edge he stops, in percent of the screen width (10-20).</summary>
    public int StopPercent { get; set; } = 15;
    public const int MinStopPercent = 10;
    public const int MaxStopPercent = 20;
    public CharacterSize Size { get; set; } = CharacterSize.Medium;
    /// <summary>How much bigger or smaller than Medium a size is.</summary>
    public static double ScaleFor(CharacterSize size) => size switch
    {
        CharacterSize.Small => 0.7,
        CharacterSize.Large => 1.4,
        _ => 1.0,
    };
    /// <summary>Sound effects and the character's recordings.</summary>
    public bool Sound { get; set; } = true;
    /// <summary>Answer by saying "yes", "next time" or "join" while the bubble waits.
    /// Offline: the microphone is open only while he is waiting for an answer.</summary>
    public bool VoiceAnswers { get; set; } = true;
    /// <summary>Wait while a call app (Teams, Meet in a browser, Zoom...) has the microphone.</summary>
    public bool QuietDuringCalls { get; set; } = true;
    /// <summary>Leave him out of screen sharing, screenshots and recordings. Turn off to record him.</summary>
    public bool HideFromScreenShare { get; set; } = true;
    public bool StartWithWindows { get; set; }
    public bool HasGreeted { get; set; }
    public AppTheme Theme { get; set; } = AppTheme.Light;
    /// <summary>Draw Chaathan's own windows with the graphics card. Off: they are drawn by the
    /// CPU, which for a few small windows is cheap, and the graphics drivers (often 100 MB or
    /// more, two sets on a laptop with two GPUs) are never loaded into the tray app. The
    /// dashboard page is drawn by Edge in its own processes either way.</summary>
    public bool GpuRendering { get; set; }
    /// <summary>The vitals widget: showing, shrunk, what its top list ranks by, and where it
    /// was dragged to (its bottom-right corner; null until it has been moved).</summary>
    public bool ShowVitals { get; set; }
    public bool VitalsCompact { get; set; }
    public VitalsMetric VitalsMetric { get; set; } = VitalsMetric.Memory;
    public double? VitalsRight { get; set; }
    public double? VitalsBottom { get; set; }
    /// <summary>The tab on the right edge of the screen: click for the dashboard, right-click for
    /// quick actions. Hides itself while something is full screen and during calls.</summary>
    public bool ShowSideTab { get; set; } = true;
    /// <summary>How far down the edge it was dragged, 0 top to 1 bottom; null until it has been moved.</summary>
    public double? SideTabPosition { get; set; }
    /// <summary>Notify when a connected Bluetooth device's battery is less than this
    /// percent; 0 turns the alert off.</summary>
    public int BatteryAlertPercent { get; set; }
    /// <summary>Meeting reminders from your calendar.</summary>
    public MeetingSettings Meetings { get; set; } = new();
    /// <summary>The full-screen dashboard on this PC: layout, look, hotkey, voice.</summary>
    public DashboardSettings Dashboard { get; set; } = new();
    /// <summary>Syncing notes, books and the daily log with the Chaathan page in Notion.</summary>
    public NotionSettings Notion { get; set; } = new();
    /// <summary>Names this PC in the journal, so another device's changes can be told apart one day.</summary>
    public string DeviceId { get; set; } = "";
    public List<ReminderDefinition> Reminders { get; set; } = [ReminderDefinition.Water()];

    /// <summary>Gives this PC its id the first time; true when it was new and needs saving.</summary>
    public bool EnsureDeviceId()
    {
        if (!string.IsNullOrWhiteSpace(DeviceId)) return false;
        DeviceId = Guid.NewGuid().ToString("N");
        return true;
    }

    /// <summary>Makes sure the built-in water reminder exists (old or hand-edited files).</summary>
    public ReminderDefinition EnsureWater()
    {
        var water = Reminders.FirstOrDefault(r => r.Id == ReminderDefinition.WaterId);
        if (water is null)
        {
            water = ReminderDefinition.Water();
            Reminders.Insert(0, water);
        }
        return water;
    }
}
