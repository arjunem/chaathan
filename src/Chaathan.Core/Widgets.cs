namespace Chaathan.Core;

/// <summary>
/// A widget the dashboard can show, the tab it lives on and its suggested sizes ("2x1" = 2 columns, 1 row).
/// Dragging its corner gives it any size from its smallest suggestion up to
/// <see cref="MaxCols"/> × <see cref="MaxRows"/>; the size button steps through the suggestions.
/// </summary>
public sealed record WidgetKind(string Id, string Tab, string Label, string[] Sizes)
{
    public const int MaxCols = 4, MaxRows = 4;

    public int MinCols => Sizes.Min(s => WidgetSize.Parse(s)!.Value.Cols);
    public int MinRows => Sizes.Min(s => WidgetSize.Parse(s)!.Value.Rows);

    /// <summary>The size in its usual spelling if this widget can take it, else null.</summary>
    public string? Fit(string? size) => WidgetSize.Parse(size) is var (c, r)
        && c >= MinCols && c <= MaxCols && r >= MinRows && r <= MaxRows ? $"{c}x{r}" : null;
}

public static class WidgetSize
{
    /// <summary>"3x2" as (3 columns, 2 rows); null for anything else.</summary>
    public static (int Cols, int Rows)? Parse(string? size)
    {
        var parts = (size ?? "").Trim().Split('x');
        return parts.Length == 2 && int.TryParse(parts[0], out var c) && int.TryParse(parts[1], out var r) && c > 0 && r > 0 && c < 100 && r < 100
            ? (c, r) : null;
    }
}

/// <summary>Where one widget is on this PC's dashboard. Kept in settings.json, not synced.</summary>
public sealed class WidgetPlacement
{
    public string Id { get; set; } = "";
    public string Size { get; set; } = "";
    public bool Visible { get; set; } = true;
    public int Order { get; set; }
}

/// <summary>The dashboard's look and how to open it, on this PC.</summary>
public sealed class DashboardSettings
{
    public const string DefaultHotkey = "Ctrl+Alt+D";

    public string Theme { get; set; } = "glass";
    /// <summary>Glass only: 0 clear to 100 dark.</summary>
    public int Shade { get; set; } = 35;
    /// <summary>Glass only: how far the background's colours are turned, 0-359 degrees.</summary>
    public int Hue { get; set; }
    public string Hotkey { get; set; } = DefaultHotkey;
    /// <summary>The name in the Today card's "Good evening, …"; empty leaves the greeting without a name.
    /// Set in the dashboard's Settings, Character.</summary>
    public string ProfileName { get; set; } = "";
    /// <summary>The tabs in the order chosen by dragging them; see <see cref="WidgetCatalog.OrderTabs"/>.</summary>
    public List<string> TabOrder { get; set; } = [.. WidgetCatalog.Tabs];
    /// <summary>Dots for learning sessions on the Today tab's calendar.</summary>
    public bool LearningInCalendar { get; set; } = true;
    /// <summary>What the main (Week) calendar shows besides meetings and habits: one of
    /// <see cref="WidgetCatalog.CalendarChoices"/>.</summary>
    public string CalendarShows { get; set; } = WidgetCatalog.CalendarAll;
    /// <summary>Keep the microphone open for "Chaathan dashboard". Off unless turned on.</summary>
    public bool ListenForVoice { get; set; }
    public List<WidgetPlacement> Widgets { get; set; } = WidgetLayout.Defaults();
    /// <summary>Full screen or floating, and where the floating window was.</summary>
    public DashboardWindowPlace Window { get; set; } = new();
}

/// <summary>
/// The dashboard window on this PC. The floating window's bounds are in screen pixels; a width of
/// 0 means it hasn't floated yet.
/// </summary>
public sealed class DashboardWindowPlace
{
    public bool Floating { get; set; }
    public int Left { get; set; }
    public int Top { get; set; }
    public int Width { get; set; }
    public int Height { get; set; }

    public ScreenRect? Bounds => Width > 0 && Height > 0 ? new ScreenRect(Left, Top, Width, Height) : null;

    public void Remember(ScreenRect r) => (Left, Top, Width, Height) = (r.Left, r.Top, r.Width, r.Height);
}

public static class WidgetCatalog
{
    public const string Today = "today", Week = "week", Knowledge = "knowledge", Projects = "projects", Year = "year";

    /// <summary>The tabs, in the order they are shown.</summary>
    public static readonly string[] Tabs = [Today, Week, Knowledge, Projects, Year];

    public const string CalendarMeetings = "meetings", CalendarLearning = "learning", CalendarProjects = "projects", CalendarAll = "all";

    /// <summary>The main calendar's radio buttons: meetings only, with learning sessions, with project
    /// blocks and working hours, or everything.</summary>
    public static readonly string[] CalendarChoices = [CalendarMeetings, CalendarLearning, CalendarProjects, CalendarAll];

    public static bool CalendarHasLearning(string? choice) => choice is CalendarLearning or CalendarAll;

    public static bool CalendarHasProjects(string? choice) => choice is CalendarProjects or CalendarAll;

    public const int MaxProfileName = 40;

    /// <summary>
    /// Every tab once: the known ones from <paramref name="order"/> in its order, then any it left out
    /// in their usual place. Unknown names and repeats are dropped.
    /// </summary>
    public static List<string> OrderTabs(IEnumerable<string?>? order)
    {
        var tabs = (order ?? []).Where(t => t is not null && Tabs.Contains(t)).Select(t => t!).Distinct().ToList();
        tabs.AddRange(Tabs.Where(t => !tabs.Contains(t)));
        return tabs;
    }

    /// <summary>A name to greet with: trimmed, one line, at most <see cref="MaxProfileName"/> characters.</summary>
    public static string CleanName(string? name)
    {
        var clean = string.Join(' ', (name ?? "").Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries)
            .Select(w => new string(w.Where(ch => !char.IsControl(ch)).ToArray())).Where(w => w.Length > 0));
        return clean.Length > MaxProfileName ? clean[..MaxProfileName].TrimEnd() : clean;
    }

    public static readonly string[] Themes = ["glass", "ember", "ocean", "forest", "paper", "violet", "mono", "sakura", "matcha", "aurora", "ruby", "neon"];

    /// <summary>In their default order.</summary>
    public static readonly IReadOnlyList<WidgetKind> All =
    [
        new("hero", Today, "Today", ["2x1", "2x2"]),
        new("calendar", Today, "Calendar", ["1x1", "2x1", "1x2", "2x2"]),
        new("meetings", Today, "Meetings", ["1x1", "2x1", "1x2", "2x2"]),
        new("notes", Today, "Notes", ["1x2", "2x1", "2x2"]),
        new("water", Today, "Water", ["1x1", "2x1", "2x2"]),
        new("sleep", Today, "Sleep", ["1x1", "2x1", "2x2"]),
        new("habits", Today, "Habits", ["1x2", "2x1", "2x2"]),
        new("reading", Today, "Reading", ["2x1", "2x2"]),
        new("weekcal", Week, "Week calendar", ["4x2", "3x2"]),
        new("weeknums", Week, "Week in numbers", ["4x1", "2x2"]),
        new("learn-today", Knowledge, "Today's sessions", ["1x2", "2x2", "1x1"]),
        new("learn-focus", Knowledge, "Focus course", ["1x2", "2x2"]),
        new("learn-list", Knowledge, "Courses", ["1x2", "2x2", "2x1"]),
        new("learn-calendar", Knowledge, "Calendar with lessons", ["1x2", "2x2"]),
        new("learn-tiles", Knowledge, "Progress tiles", ["2x1", "2x2", "4x1"]),
        new("learn-streak", Knowledge, "Study streak", ["2x1", "2x2"]),
        new("proj-list", Projects, "Projects", ["1x2", "2x2", "2x1"]),
        new("proj-today", Projects, "Timer and today", ["2x1", "1x2", "2x2"]),
        new("proj-week", Projects, "Time this week", ["2x1", "2x2", "4x1"]),
        new("proj-hours", Projects, "Working hours and calendar", ["2x1", "1x2", "2x2"]),
        new("areas", Year, "Life areas", ["2x2", "4x2"]),
        new("radar", Year, "Balance", ["2x2", "1x2"]),
        new("heatmap", Year, "Year heatmap", ["4x1"]),
    ];

    public static WidgetKind? Find(string? id) => All.FirstOrDefault(k => k.Id == id);
}

public static class WidgetLayout
{
    public static List<WidgetPlacement> Defaults() =>
        [.. WidgetCatalog.All.Select((k, i) => new WidgetPlacement { Id = k.Id, Size = k.Sizes[0], Order = i })];

    /// <summary>
    /// A layout that can be trusted: each known widget once, in saved order, with a size it
    /// can take (see <see cref="WidgetKind.Fit"/>). Unknown widgets go; ones added in a later version join at the end, showing.
    /// </summary>
    public static List<WidgetPlacement> Normalize(IEnumerable<WidgetPlacement>? saved)
    {
        var result = new List<WidgetPlacement>();
        foreach (var p in (saved ?? []).Where(p => p is not null).OrderBy(p => p.Order))
        {
            if (WidgetCatalog.Find(p.Id) is not { } kind || result.Any(r => r.Id == kind.Id)) continue;
            result.Add(new WidgetPlacement
            {
                Id = kind.Id,
                Size = kind.Fit(p.Size) ?? kind.Sizes[0],
                Visible = p.Visible,
            });
        }
        foreach (var kind in WidgetCatalog.All.Where(k => result.All(r => r.Id != k.Id)))
            result.Add(new WidgetPlacement { Id = kind.Id, Size = kind.Sizes[0] });
        for (var i = 0; i < result.Count; i++) result[i].Order = i;
        return result;
    }
}
