using System.Globalization;
using System.Text.Json;

namespace Chaathan.Core;

public enum CommandEffect
{
    /// <summary>Unknown, malformed or changed nothing.</summary>
    None,
    /// <summary>The page has loaded and wants its first snapshot.</summary>
    Ready,
    /// <summary>The journal changed: save it and send a new snapshot.</summary>
    Journal,
    /// <summary>The widget layout changed (settings).</summary>
    Layout,
    /// <summary>The theme or the glass sliders changed (settings).</summary>
    Look,
    /// <summary>Open the meeting's call.</summary>
    Join,
    /// <summary>Read and show another week.</summary>
    ShowWeek,
    /// <summary>Show one day's details, or close them: see <see cref="CommandResult.Day"/>.</summary>
    ShowDay,
    /// <summary>Move, float, fill, minimise or change screen: see <see cref="CommandResult.Window"/>.</summary>
    Window,
    Close,
}

/// <summary>What the page asked the window to do.</summary>
public enum WindowAction
{
    /// <summary>The top bar is being dragged: move the window with the pointer.</summary>
    Drag,
    /// <summary>Switch between full screen and a floating window.</summary>
    Toggle,
    /// <summary>Move to the next monitor.</summary>
    NextScreen,
    Minimize,
}

/// <param name="Day">For <see cref="CommandEffect.ShowDay"/>: the day to show, or null to close it.</param>
public sealed record CommandResult(CommandEffect Effect, string? MeetingId = null, int WeekOffset = 0, WindowAction Window = WindowAction.Drag,
    DateOnly? Day = null)
{
    /// <summary>How far from today a day can be opened: the journal keeps a year.</summary>
    public const int DayRange = 366;

    public static readonly CommandResult Nothing = new(CommandEffect.None);
}

/// <summary>
/// What the dashboard page may ask for. Everything from the page is checked and limited here:
/// it is treated like any other outside input.
/// </summary>
public static class DashboardCommands
{
    public const int MaxMessageLength = 64 * 1024;

    public static CommandResult Apply(string? json, Journal journal, DashboardSettings settings, Change c)
    {
        if (string.IsNullOrEmpty(json) || json.Length > MaxMessageLength) return CommandResult.Nothing;
        try
        {
            using var doc = JsonDocument.Parse(json);
            var m = doc.RootElement;
            if (m.ValueKind != JsonValueKind.Object) return CommandResult.Nothing;
            return Str(m, "type") switch
            {
                "ready" => new CommandResult(CommandEffect.Ready),
                "close" => new CommandResult(CommandEffect.Close),

                "water.add" => Changed(Int(m, "delta", -5, 5) is { } d and not 0 && Before(journal.Glasses(c.Today), () => journal.AddWater(c, d))),
                "reading.add" => Changed(ReadingAdd(m, journal, c)),
                "book.add" => Changed(BookDetails(m, out var d) && journal.AddBook(c, d.Title, d.Author, d.Total, d.Page, d.By) is not null),
                "book.edit" => Changed(Id(m) is { } id && BookDetails(m, out var d) && journal.EditBook(c, id, d.Title, d.Author, d.Total, d.Page, d.By)),
                "book.page" => Changed(Id(m) is { } id && Int(m, "page", 0, Journal.MaxPages) is { } page && journal.SetPage(c, id, page)),
                "book.pick" => Changed(Id(m) is { } id && journal.PickBook(c, id)),
                "book.finish" => Changed(Id(m) is { } id && journal.FinishBook(c, id)),
                "book.delete" => Changed(Id(m) is { } id && journal.DeleteBook(c, id)),
                "sleep.set" => Changed(SleepSet(m, journal, c)),
                "goals.set" => Changed(GoalsSet(m, journal, c)),

                "note.add" => Changed(journal.AddNote(c, Str(m, "text") ?? "") is not null),
                "note.toggle" => Changed(Id(m) is { } id && journal.ToggleNote(c, id)),
                "note.delete" => Changed(Id(m) is { } id && journal.DeleteNote(c, id)),

                "habit.add" => Changed(journal.AddHabit(c, Str(m, "name") ?? "") is not null),
                "habit.toggle" => Changed(Id(m) is { } id && journal.ToggleHabit(c, id, c.Today)),
                "habit.rename" => Changed(Id(m) is { } id && journal.RenameHabit(c, id, Str(m, "name") ?? "")),
                "habit.delete" => Changed(Id(m) is { } id && journal.DeleteHabit(c, id)),
                "habit.time" => Changed(HabitTime(m, journal, c)),

                "area.set" => Changed(Int(m, "index", 0, 50) is { } i && Int(m, "score", 0, 10) is { } s && journal.SetAreaScore(c, i, s)),
                "area.rename" => Changed(Int(m, "index", 0, 50) is { } i && journal.RenameArea(c, i, Str(m, "name") ?? "")),

                "layout.set" => LayoutSet(m, settings),
                "look.set" => LookSet(m, settings),
                "meeting.join" => Str(m, "id") is { Length: > 0 and < 1024 } meeting ? new CommandResult(CommandEffect.Join, meeting) : CommandResult.Nothing,
                "week.show" => new CommandResult(CommandEffect.ShowWeek, WeekOffset: Int(m, "offset", -52, 52) ?? 0),
                "day.show" => DayShow(m, c),
                "window" => Str(m, "action") switch
                {
                    "drag" => new CommandResult(CommandEffect.Window, Window: WindowAction.Drag),
                    "toggle" => new CommandResult(CommandEffect.Window, Window: WindowAction.Toggle),
                    "screen" => new CommandResult(CommandEffect.Window, Window: WindowAction.NextScreen),
                    "min" => new CommandResult(CommandEffect.Window, Window: WindowAction.Minimize),
                    _ => CommandResult.Nothing,
                },
                _ => CommandResult.Nothing,
            };
        }
        catch (Exception ex) when (ex is JsonException or InvalidOperationException or FormatException)
        {
            return CommandResult.Nothing;
        }
    }

    private static CommandResult Changed(bool changed) => changed ? new CommandResult(CommandEffect.Journal) : CommandResult.Nothing;

    private static bool Before(int before, Func<int> change) => change() != before;

    private static bool ReadingAdd(JsonElement m, Journal j, Change c)
    {
        var minutes = Int(m, "minutes", -600, 600) ?? 0;
        var pages = Int(m, "pages", -2000, 2000) ?? 0;
        var before = j.Reading.Count;
        j.AddReading(c, minutes, pages, Id(m));
        return j.Reading.Count != before;
    }

    private readonly record struct Details(string Title, string Author, int Total, int Page, DateOnly? By);

    /// <summary>A book's fields from the form; false without a title or with a date that isn't one.</summary>
    private static bool BookDetails(JsonElement m, out Details details)
    {
        details = default;
        var title = Str(m, "title");
        if (string.IsNullOrWhiteSpace(title)) return false;
        DateOnly? by = null;
        if (Str(m, "finishBy") is { Length: > 0 } text)
        {
            if (!DateOnly.TryParseExact(text.Trim(), "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var date)) return false;
            by = date;
        }
        details = new Details(title, Str(m, "author") ?? "", Int(m, "totalPages", 0, Journal.MaxPages) ?? 0,
            Int(m, "currentPage", 0, Journal.MaxPages) ?? 0, by);
        return true;
    }

    /// <summary>"yyyy-MM-dd" within a year of today opens that day; empty or missing closes it.</summary>
    private static CommandResult DayShow(JsonElement m, Change c)
    {
        var text = Str(m, "date");
        if (string.IsNullOrEmpty(text)) return new CommandResult(CommandEffect.ShowDay);
        if (!DateOnly.TryParseExact(text, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var day)
            || Math.Abs(day.DayNumber - c.Today.DayNumber) > CommandResult.DayRange)
            return CommandResult.Nothing;
        return new CommandResult(CommandEffect.ShowDay, Day: day);
    }

    private static bool SleepSet(JsonElement m, Journal j, Change c)
    {
        if (!TryTime(Str(m, "bed"), out var bed) || !TryTime(Str(m, "wake"), out var wake)) return false;
        j.SetSleep(c, c.Today, bed, wake);
        return true;
    }

    private static bool GoalsSet(JsonElement m, Journal j, Change c)
    {
        var g = j.Goals;
        if (Int(m, "water", 1, 30) is { } water) g.WaterGlasses = water;
        if (Num(m, "sleep") is { } sleep) g.SleepHours = Math.Clamp(Math.Round(sleep * 2) / 2, 3, 14);
        if (Int(m, "reading", 5, 600) is { } reading) g.ReadingMinutes = reading;
        if (Int(m, "readingPages", 1, 1000) is { } readingPages) g.ReadingPages = readingPages;
        if (Str(m, "readingBy") is { } by)
            g.ReadingBy = by switch { "pages" => ReadingGoal.Pages, "minutes" => ReadingGoal.Minutes, _ => g.ReadingBy };
        g.UpdatedAt = c.Utc;
        g.DeviceId = c.DeviceId;
        return true;
    }

    private static bool HabitTime(JsonElement m, Journal j, Change c)
    {
        if (Id(m) is not { } id || j.LiveHabits.FirstOrDefault(h => h.Id == id) is not { } habit) return false;
        if (!TryTime(Str(m, "at"), out var at)) return false;
        habit.At = at;
        if (Int(m, "minutes", 10, 240) is { } minutes) habit.Minutes = minutes;
        habit.UpdatedAt = c.Utc;
        habit.DeviceId = c.DeviceId;
        return true;
    }

    private static CommandResult LayoutSet(JsonElement m, DashboardSettings settings)
    {
        if (!m.TryGetProperty("widgets", out var list) || list.ValueKind != JsonValueKind.Array) return CommandResult.Nothing;
        var placements = new List<WidgetPlacement>();
        foreach (var w in list.EnumerateArray().Take(64))
        {
            if (w.ValueKind != JsonValueKind.Object) continue;
            placements.Add(new WidgetPlacement
            {
                Id = Str(w, "id") ?? "",
                Size = Str(w, "size") ?? "",
                Visible = !w.TryGetProperty("visible", out var v) || v.ValueKind != JsonValueKind.False,
                Order = Int(w, "order", 0, 1000) ?? 1000,
            });
        }
        settings.Widgets = WidgetLayout.Normalize(placements);
        return new CommandResult(CommandEffect.Layout);
    }

    private static CommandResult LookSet(JsonElement m, DashboardSettings settings)
    {
        if (Str(m, "theme") is { } theme && WidgetCatalog.Themes.Contains(theme)) settings.Theme = theme;
        if (Int(m, "shade", 0, 100) is { } shade) settings.Shade = shade;
        if (Int(m, "hue", 0, 359) is { } hue) settings.Hue = hue;
        return new CommandResult(CommandEffect.Look);
    }

    // ---- reading the message ----------------------------------------------------------------

    private static string? Str(JsonElement m, string name) =>
        m.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;

    private static double? Num(JsonElement m, string name) =>
        m.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.Number && v.TryGetDouble(out var d) && double.IsFinite(d) ? d : null;

    private static int? Int(JsonElement m, string name, int min, int max) =>
        Num(m, name) is { } d ? (int)Math.Clamp(Math.Round(d), min, max) : null;

    private static Guid? Id(JsonElement m) => Guid.TryParse(Str(m, "id"), out var id) ? id : null;

    /// <summary>"HH:mm", or empty or missing for "not set".</summary>
    private static bool TryTime(string? text, out TimeOnly? time)
    {
        time = null;
        if (string.IsNullOrWhiteSpace(text)) return true;
        if (!TimeOnly.TryParseExact(text.Trim(), ["H:mm", "HH:mm"], CultureInfo.InvariantCulture, DateTimeStyles.None, out var t))
            return false;
        time = t;
        return true;
    }
}
