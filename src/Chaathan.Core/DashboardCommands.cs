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
    /// <summary>Open a Notion page in the browser: see <see cref="CommandResult.Link"/>.</summary>
    OpenLink,
    /// <summary>Sync with Notion now.</summary>
    SyncNotion,
    /// <summary>Move, float, fill, minimise or change screen: see <see cref="CommandResult.Window"/>.</summary>
    Window,
    /// <summary>A setting from the Settings page, for the app to apply: see <see cref="CommandResult.Setting"/>.</summary>
    Setting,
    /// <summary>Call Chaathan now, as the tray's "Call Chaathan now" does.</summary>
    CallChaathan,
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
    DateOnly? Day = null, string? Link = null, SettingChange? Setting = null)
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
                "sleep.hours" => Changed(SleepHours(m, journal, c)),
                "goals.set" => Changed(GoalsSet(m, journal, c)),

                "note.add" => Changed(journal.AddNote(c, Str(m, "text") ?? "", Guid.TryParse(Str(m, "projectId"), out var np) ? np : null) is not null),
                "note.project" => Changed(Id(m) is { } id && journal.SetNoteProject(c, id, Guid.TryParse(Str(m, "projectId"), out var lp) ? lp : null)),
                "note.toggle" => Changed(Id(m) is { } id && journal.ToggleNote(c, id)),
                "note.delete" => Changed(Id(m) is { } id && journal.DeleteNote(c, id)),

                "habit.add" => Changed(journal.AddHabit(c, Str(m, "name") ?? "") is not null),
                "habit.toggle" => Changed(Id(m) is { } id && HabitDate(m, c) is { } day && journal.ToggleHabit(c, id, day)),
                "habit.days" => Changed(Id(m) is { } id && Days(m) is { } days && journal.SetHabitDays(c, id, days)),
                "habit.rename" => Changed(Id(m) is { } id && journal.RenameHabit(c, id, Str(m, "name") ?? "")),
                "habit.delete" => Changed(Id(m) is { } id && journal.DeleteHabit(c, id)),
                "habit.time" => Changed(HabitTime(m, journal, c)),

                "course.add" => Changed(journal.AddCourse(c, Str(m, "title") ?? "") is not null),
                "course.save" => Changed(CourseSave(m, journal, c)),
                "course.schedule" => Changed(CourseSchedule(m, journal, c)),
                "course.delete" => Changed(Id(m) is { } id && journal.DeleteCourse(c, id)),
                "course.lessons" => Changed(Id(m) is { } id && Int(m, "delta", -50, 50) is { } d and not 0 && journal.StepLessons(c, id, d)),
                "course.minutes" => Changed(Id(m) is { } id && Int(m, "delta", -120, 120) is { } d and not 0
                    && Before(journal.StudyMinutes(c.Today, id), () => journal.AddStudy(c, id, d))),
                "lesson.state" => Changed(Id(m) is { } id && Str(m, "state") switch
                {
                    "todo" => LessonState.Todo, "done" => LessonState.Done, "skipped" => LessonState.Skipped, _ => (LessonState?)null,
                } is { } state && journal.SetLessonState(c, id, state)),
                "lesson.add" => Changed(Guid.TryParse(Str(m, "courseId"), out var course)
                    && journal.AddLesson(c, course, Str(m, "section") ?? "", Str(m, "title") ?? "") is not null),
                "lesson.rename" => Changed(Id(m) is { } id && journal.RenameLesson(c, id, Str(m, "title") ?? "")),
                "lesson.delete" => Changed(Id(m) is { } id && journal.DeleteLesson(c, id)),
                "syllabus.import" => Changed(Guid.TryParse(Str(m, "courseId"), out var course2)
                    && journal.ImportSyllabus(c, course2, Str(m, "text") ?? "") > 0),
                "session.toggle" => Changed(Id(m) is { } id && journal.ToggleSession(c, id, c.Today)),
                "learning.calendar" => m.TryGetProperty("on", out var on) && on.ValueKind is JsonValueKind.True or JsonValueKind.False
                    ? Set(() => settings.LearningInCalendar = on.GetBoolean())
                    : CommandResult.Nothing,
                "project.add" => Changed(journal.AddProject(c, Str(m, "name") ?? "", Kind(m) ?? ProjectKind.Work) is not null),
                "project.save" => Changed(ProjectSave(m, journal, c)),
                "project.schedule" => Changed(ProjectSchedule(m, journal, c)),
                "project.delete" => Changed(Id(m) is { } id && journal.DeleteProject(c, id)),
                "project.log" => Changed(ProjectLog(m, journal, c)),
                "timer.start" => Changed(Id(m) is { } id && journal.StartTimer(c, id)),
                "timer.stop" => Changed(journal.Timer.Running && journal.StopTimer(c) >= 0), // stopping changes the timer, logged or not
                "workhours.set" => Changed(WorkHoursSet(m, journal, c)),
                "calendar.shows" => Str(m, "v") is { } shows && WidgetCatalog.CalendarChoices.Contains(shows) && shows != settings.CalendarShows
                    ? Set(() => settings.CalendarShows = shows)
                    : CommandResult.Nothing,
                "notion.sync" => new CommandResult(CommandEffect.SyncNotion),
                "notion.open" => NotionLink(Str(m, "id")) is { } link ? new CommandResult(CommandEffect.OpenLink, Link: link) : CommandResult.Nothing,

                "area.set" => Changed(Int(m, "index", 0, 50) is { } i && Int(m, "score", 0, 10) is { } s && journal.SetAreaScore(c, i, s)),
                "area.rename" => Changed(Int(m, "index", 0, 50) is { } i && journal.RenameArea(c, i, Str(m, "name") ?? "")),

                "layout.set" => LayoutSet(m, settings),
                "look.set" => LookSet(m, settings),
                "tabs.order" => TabsOrder(m, settings),
                "setting.set" => SettingResult(SettingsCommands.ReadSet(m)),
                "setting.do" => SettingResult(SettingsCommands.ReadDo(m)),
                "chaathan.call" => new CommandResult(CommandEffect.CallChaathan),
                "profile.set" => Str(m, "name") is { } name
                    ? Set(() => settings.ProfileName = WidgetCatalog.CleanName(name))
                    : CommandResult.Nothing,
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

    private static CommandResult SettingResult(SettingChange? change) =>
        change is null ? CommandResult.Nothing : new CommandResult(CommandEffect.Setting, Setting: change);

    private static CommandResult Set(Action change)
    {
        change();
        return new CommandResult(CommandEffect.Layout); // a setting: saved like the layout
    }

    /// <summary>The page's link, from a Notion page id only (32 hex digits, dashes allowed).</summary>
    public static string? NotionLink(string? pageId)
    {
        var hex = (pageId ?? "").Replace("-", "", StringComparison.Ordinal);
        return hex.Length == 32 && hex.All(char.IsAsciiHexDigit) ? "https://www.notion.so/" + hex.ToLowerInvariant() : null;
    }

    private static List<DayOfWeek>? Days(JsonElement m)
    {
        if (!m.TryGetProperty("days", out var list) || list.ValueKind != JsonValueKind.Array) return null;
        var days = new List<DayOfWeek>();
        foreach (var d in list.EnumerateArray().Take(7))
            if (d.ValueKind == JsonValueKind.Number && d.TryGetInt32(out var n) && n is >= 0 and <= 6 && !days.Contains((DayOfWeek)n))
                days.Add((DayOfWeek)n);
        return days;
    }

    private static bool? Bool(JsonElement m, string name) =>
        m.TryGetProperty(name, out var v) && v.ValueKind is JsonValueKind.True or JsonValueKind.False ? v.GetBoolean() : null;

    private static bool CourseSave(JsonElement m, Journal j, Change c)
    {
        var title = Str(m, "title");
        if (string.IsNullOrWhiteSpace(title)) return false;
        if (!TryTime(Str(m, "time"), out var time)) return false;
        DateOnly? target = null;
        if (Str(m, "targetDate") is { Length: > 0 } text)
        {
            if (!DateOnly.TryParseExact(text.Trim(), "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var date)) return false;
            target = date;
        }
        var existing = Id(m) is { } id ? j.LiveCourse(id) : null;
        if (Id(m) is not null && existing is null) return false;
        var details = new CourseDetails(title, Str(m, "shortName") ?? "", Str(m, "monogram") ?? "", Str(m, "color") ?? "",
            Int(m, "lessonsDone", 0, Journal.MaxLessons) ?? existing?.LessonsDone ?? 0,
            Int(m, "lessonsTotal", 0, Journal.MaxLessons) ?? existing?.LessonsTotal ?? 0,
            Str(m, "nextLesson") ?? existing?.NextLesson ?? "",
            Days(m) ?? existing?.Days ?? [.. Journal.Weekdays],
            time ?? existing?.Time ?? new TimeOnly(7, 0),
            Int(m, "minutes", 5, 600) ?? existing?.Minutes ?? 30,
            Bool(m, "showInCalendar") ?? existing?.ShowInCalendar ?? true,
            Bool(m, "remindBefore") ?? existing?.RemindBefore ?? true,
            target,
            Str(m, "modules") is { } modules ? CourseModule.Parse(modules) : existing?.Modules,
            Str(m, "status") ?? existing?.Status ?? "Active");
        return existing is null ? j.AddCourse(c, details) is not null : j.EditCourse(c, existing.Id, details);
    }

    private static bool CourseSchedule(JsonElement m, Journal j, Change c)
    {
        if (Id(m) is not { } id) return false;
        TimeOnly? time = null;
        if (Str(m, "time") is { Length: > 0 } text && (!TryTime(text, out time) || time is null)) return false;
        return j.ScheduleCourse(c, id, Days(m), time, Int(m, "minutes", 5, 600), Bool(m, "showInCalendar"), Bool(m, "remindBefore"));
    }

    private static ProjectKind? Kind(JsonElement m) => Str(m, "kind") switch
    {
        "work" or "Work" => ProjectKind.Work,
        "personal" or "Personal" => ProjectKind.Personal,
        _ => null,
    };

    private static bool ProjectSave(JsonElement m, Journal j, Change c)
    {
        if (Id(m) is not { } id || j.LiveProject(id) is not { } p) return false;
        DateOnly? deadline = p.Deadline;
        if (Str(m, "deadline") is { } text)
        {
            if (text.Trim().Length == 0) deadline = null;
            else if (DateOnly.TryParseExact(text.Trim(), "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var date)) deadline = date;
            else return false;
        }
        // Left out keeps its working time, empty clears it.
        var (workStart, workEnd) = (p.WorkStart, p.WorkEnd);
        if (Str(m, "workStart") is { } from && !TryTime(from, out workStart)) return false;
        if (Str(m, "workEnd") is { } to && !TryTime(to, out workEnd)) return false;
        return j.EditProject(c, id, new ProjectDetails(Str(m, "name") ?? p.Name, Kind(m) ?? p.Kind, Str(m, "color") ?? p.Color,
            Str(m, "description") ?? p.Description, Str(m, "status") ?? p.Status, Num(m, "weeklyHours") ?? p.WeeklyHours, deadline, workStart, workEnd));
    }

    /// <summary>
    /// Time by hand: <c>minutes</c> (negative takes back today's), or a <c>start</c> and <c>end</c>
    /// ("HH:mm", the end after the start), on <c>date</c> ("yyyy-MM-dd", today when left out).
    /// </summary>
    private static bool ProjectLog(JsonElement m, Journal j, Change c)
    {
        if (Id(m) is not { } id) return false;
        var day = c.Today;
        if (Str(m, "date") is { Length: > 0 } text
            && !DateOnly.TryParseExact(text.Trim(), "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out day)) return false;
        if (!TryTime(Str(m, "start"), out var start) || !TryTime(Str(m, "end"), out var end)) return false;
        int minutes;
        if (start is { } from && end is { } to)
        {
            if (to <= from) return false;
            minutes = (int)(to - from).TotalMinutes;
        }
        else if (Int(m, "minutes", -Journal.MaxWorkMinutes, Journal.MaxWorkMinutes) is { } given) minutes = given;
        else return false;
        if (minutes == 0) return false;
        return Before(j.WorkMinutes(day, id), () => j.LogWork(c, id, minutes, Str(m, "note") ?? "", day, start));
    }

    /// <summary>Days, a start time ("" takes the block off the calendar) and minutes; any may be left out.</summary>
    private static bool ProjectSchedule(JsonElement m, Journal j, Change c)
    {
        if (Id(m) is not { } id) return false;
        var text = Str(m, "time");
        if (!TryTime(text, out var time)) return false;
        return j.ScheduleProject(c, id, Days(m), time, text is not null && time is null, Int(m, "minutes", 15, 600));
    }

    private static bool WorkHoursSet(JsonElement m, Journal j, Change c)
    {
        if (!TryTime(Str(m, "start"), out var start) || !TryTime(Str(m, "end"), out var end)) return false;
        return j.SetWorkHours(c, start, end, Days(m));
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

    /// <summary>Hours slept, typed in directly; 0 or a missing number clears the night.</summary>
    private static bool SleepHours(JsonElement m, Journal j, Change c)
    {
        var hours = Num(m, "hours");
        if (hours is < 0 or > Journal.MaxSleepHours) return false;
        j.SetSleepHours(c, c.Today, hours is > 0 ? hours : null);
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

    /// <summary>The day a habit tick is for: today when not given, or one of the six days before
    /// (the week strip fixes a missed day); never a day still to come.</summary>
    private static DateOnly? HabitDate(JsonElement m, Change c)
    {
        if (Str(m, "date") is not { } text) return c.Today;
        if (!DateOnly.TryParseExact(text, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var day)) return null;
        return day <= c.Today && day >= c.Today.AddDays(-6) ? day : null;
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

    private static CommandResult TabsOrder(JsonElement m, DashboardSettings settings)
    {
        if (!m.TryGetProperty("tabs", out var list) || list.ValueKind != JsonValueKind.Array) return CommandResult.Nothing;
        var tabs = WidgetCatalog.OrderTabs(list.EnumerateArray().Take(16)
            .Select(t => t.ValueKind == JsonValueKind.String ? t.GetString() : null));
        if (tabs.SequenceEqual(WidgetCatalog.OrderTabs(settings.TabOrder))) return CommandResult.Nothing;
        settings.TabOrder = tabs;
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
