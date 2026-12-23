using System.Globalization;

namespace Chaathan.Core;

/// <summary>The calendar connection, as the dashboard shows it.</summary>
/// <param name="State">setup, signedOut, signingIn, loading, ready or problem.</param>
public sealed record MeetingsInfo(string State, string? Message, string? Account, DateTime? UpdatedAt);

/// <summary>The Notion sync, as the dashboard's sync button shows it.</summary>
/// <param name="Connected">A token is kept: the button can sync.</param>
/// <param name="Syncing">A sync is running now.</param>
/// <param name="Status">The last result, as the tray menu says it.</param>
/// <param name="Auto">Syncs on its own, after changes and every few minutes.</param>
public sealed record NotionView(bool Connected, bool Syncing, string Status, bool Auto = false);

/// <summary>Everything a snapshot is built from.</summary>
/// <param name="Upcoming">The meetings the app keeps (today and tomorrow).</param>
/// <param name="WeekMeetings">The shown week's meetings; null when they couldn't be read.</param>
/// <param name="LastWeekMeetings">The week before, for the change in meeting hours; may be null.</param>
public sealed record DashboardInput(
    Journal Journal,
    DashboardSettings Settings,
    DateTime Now,
    MeetingsInfo Meetings,
    IReadOnlyList<Meeting> Upcoming,
    int WeekOffset = 0,
    IReadOnlyList<Meeting>? WeekMeetings = null,
    IReadOnlyList<Meeting>? LastWeekMeetings = null,
    DateOnly? Day = null,
    IReadOnlyList<Meeting>? DayMeetings = null,
    NotionView? Notion = null,
    SettingsView? SettingsPage = null);

/// <summary>One day opened from the calendar or the heatmap.</summary>
/// <param name="When">"Today", "Yesterday", "3 days ago", "Tomorrow", "in 5 days".</param>
/// <param name="Percent">How much of the day's goals were met; null for a day still to come.</param>
/// <param name="MeetingsState">ready, loading (being read) or off (no calendar connected).</param>
/// <param name="Prev">The day before, "yyyy-MM-dd", or null at the edge of the year kept.</param>
public sealed record DayView(string Date, string Title, string When, bool IsToday, bool IsFuture, int? Percent,
    int Water, int WaterGoal, string? Bed, string? Wake, double? SleepHours, double SleepGoal,
    int ReadingMinutes, int ReadingPages, string ReadingGoalBy, int ReadingGoal, IReadOnlyList<DayBookView> Books,
    IReadOnlyList<DayHabitView> Habits, IReadOnlyList<string> NotesDone, IReadOnlyList<string> NotesAdded,
    string MeetingsState, IReadOnlyList<MeetingView> Meetings, string? Prev, string? Next,
    IReadOnlyList<DayProjectView>? Projects = null, int StudyMinutes = 0);
public sealed record DayBookView(string Title, int Hue, int Pages, int Minutes);
public sealed record DayHabitView(string Name, bool Done);

public sealed record DayValue(string Date, string Day, double Value, bool IsToday);
public sealed record WaterView(int Today, int Goal, IReadOnlyList<DayValue> Week);
public sealed record SleepView(string? Bed, string? Wake, double? Hours, double Goal, IReadOnlyList<DayValue> Week);
/// <summary>The book being read, with what it takes to finish it.</summary>
/// <param name="Hue">The cover's colour, 0-359, the same for a book every time.</param>
/// <param name="FinishBy">"yyyy-MM-dd" for the date field; <paramref name="FinishByText"/> is "Jan 31".</param>
/// <param name="PagesADay">Pages a day still needed to finish by <paramref name="FinishBy"/>.</param>
/// <param name="DaysLeft">Days to the end at the recent pace (or the pages goal); null when unknown.</param>
public sealed record BookView(string Id, string Title, string Author, int TotalPages, int CurrentPage, int Percent,
    int PagesLeft, int PagesToday, int Hue, bool AtEnd, string? FinishBy, string? FinishByText, int? PagesADay,
    bool Overdue, int? DaysLeft);
/// <summary>A book on the shelf (still reading) or among this year's finished ones.</summary>
public sealed record ShelfBook(string Id, string Title, string Author, int Percent, int Hue, string? FinishedText);
/// <param name="GoalBy">"minutes" or "pages": what <paramref name="Goal"/> and <paramref name="Done"/> count.</param>
/// <param name="Position">Where <paramref name="Book"/> is among the books being read, from 1, in the order they were added (by title within a day).</param>
/// <param name="Prev">The book before it in that order, wrapping round; null when only one book is being read.</param>
public sealed record ReadingView(int Minutes, int Pages, string GoalBy, int GoalMinutes, int GoalPages, int Goal, int Done,
    BookView? Book, IReadOnlyList<ShelfBook> Shelf, IReadOnlyList<ShelfBook> Finished,
    int Position = 0, int Count = 0, ShelfBook? Prev = null, ShelfBook? Next = null);
/// <param name="ProjectId">The project it belongs to, with that project's name and colour; null for a plain note.</param>
public sealed record NoteView(string Id, string Text, bool Done, string? ProjectId = null, string? ProjectName = null, string? ProjectColor = null);
/// <summary>A habit with its last seven days, oldest first.</summary>
/// <param name="Days">The days of the week it runs on, 0 = Sunday, as the page counts them.</param>
/// <param name="Due">Whether it runs today.</param>
/// <param name="WeekDone">Of the last seven days it ran on, how many it was done.</param>
public sealed record HabitView(string Id, string Name, bool Done, int Streak, string? At,
    IReadOnlyList<int> Days, bool Due, IReadOnlyList<HabitDayView> Week, int WeekDone, int WeekDue);
/// <param name="Due">False on the habit's days off: nothing to tick.</param>
public sealed record HabitDayView(string Date, string Day, bool Due, bool Done, bool IsToday);
public sealed record MeetingView(string Id, string Subject, string Time, string EndTime, bool AllDay, string? Where,
    bool CanJoin, bool Past, bool Live);
public sealed record MeetingsView(string State, string? Message, string? Account, string? Updated,
    IReadOnlyList<MeetingView> Today, MeetingView? Next);
/// <param name="Kind">meeting, habit, learning or project.</param>
/// <param name="RefId">The course or project a learning or project block opens.</param>
public sealed record BlockView(string Title, string Time, double Start, double End, int Column, int Columns,
    string Kind, string? MeetingId, string? Color = null, string? RefId = null);
/// <param name="WorkFrom">The working day's start and end in hours from midnight, when the calendar shows projects and it is a working day.</param>
public sealed record WeekDayView(string Date, string Name, int Number, bool IsToday, IReadOnlyList<BlockView> Blocks,
    IReadOnlyList<string> AllDay, double? WorkFrom = null, double? WorkTo = null);
public sealed record StatView(string Value, string Unit, string Label, string? Trend, string Tone);
public sealed record WeekView(int Offset, string Title, bool MeetingsKnown, IReadOnlyList<WeekDayView> Days,
    IReadOnlyList<StatView> Numbers, double NowHour);
public sealed record AreaView(string Name, int Score, int Last);
public sealed record HeatDay(string Date, int Shade);
public sealed record YearView(int Year, IReadOnlyList<AreaView> Areas, IReadOnlyList<HeatDay> Heat, int AllGoalDays, int BestStreak);
public sealed record LookView(string Theme, int Shade, int Hue, IReadOnlyList<string> Themes,
    IReadOnlyList<string>? Tabs = null, string ProfileName = "");
public sealed record WidgetView(string Id, string Tab, string Label, string Size, IReadOnlyList<string> Sizes, bool Visible, int Order,
    int MinCols, int MinRows, int MaxCols, int MaxRows);

/// <summary>What the dashboard page shows, built in one place so the page holds no data of its own.</summary>
public sealed partial record DashboardSnapshot(
    string Today,
    string Clock,
    string Greeting,
    string LongDate,
    string MonthDay,
    int DayPercent,
    WaterView Water,
    SleepView Sleep,
    ReadingView Reading,
    IReadOnlyList<NoteView> Notes,
    IReadOnlyList<HabitView> Habits,
    MeetingsView Meetings,
    WeekView Week,
    YearView Year,
    LookView Look,
    IReadOnlyList<WidgetView> Widgets,
    string Hotkey,
    DayView? Day = null,
    KnowledgeView? Knowledge = null,
    NotionView? Notion = null,
    ProjectsView? Projects = null,
    SettingsView? SettingsPage = null)
{
    private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

    public static DashboardSnapshot Build(DashboardInput input)
    {
        var j = input.Journal;
        var now = input.Now;
        var today = DateOnly.FromDateTime(now);
        var goals = j.Goals;

        var week = Enumerable.Range(0, 7).Select(i => today.AddDays(i - 6)).ToList();
        var night = j.SleepOn(today);

        var notes = j.LiveNotes
            .OrderBy(n => n.Done)
            .ThenBy(n => n.Done ? DateTime.MaxValue - (n.DoneAt ?? n.Created) : n.Created - DateTime.MinValue)
            .Select(n => n.ProjectId is { } pid && j.LiveProject(pid) is { } p
                ? new NoteView(n.Id.ToString(), n.Text, n.Done, p.Id.ToString(), p.Name, p.Color)
                : new NoteView(n.Id.ToString(), n.Text, n.Done))
            .ToList();

        var habits = j.LiveHabits
            .Select(h =>
            {
                var days = week.Select(d => new HabitDayView(Iso(d), Letter(d), Journal.IsDue(h, d), j.IsDone(h, d), d == today)).ToList();
                return new HabitView(h.Id.ToString(), h.Name, j.IsDone(h, today), j.Streak(h, today), h.At?.ToString("HH:mm", Inv),
                    [.. Journal.MondayFirst.Where(h.Days.Contains).Select(d => (int)d)], Journal.IsDue(h, today),
                    days, days.Count(d => d.Due && d.Done), days.Count(d => d.Due));
            })
            .ToList();

        // Waking hours, 06:00 to 23:00, for the ring on the date card.
        var dayPercent = (int)Math.Clamp(Math.Round((now.TimeOfDay.TotalHours - 6) / 17 * 100), 0, 100);

        return new DashboardSnapshot(
            Today: today.ToString("yyyy-MM-dd", Inv),
            Clock: now.ToString("HH:mm", Inv),
            Greeting: Greet(now, WidgetCatalog.CleanName(input.Settings.ProfileName)),
            LongDate: now.ToString("dddd, MMMM d, yyyy", Inv),
            MonthDay: now.ToString("MMM d", Inv).ToUpperInvariant(),
            DayPercent: dayPercent,
            Water: new WaterView(j.Glasses(today), goals.WaterGlasses,
                [.. week.Select(d => new DayValue(Iso(d), Letter(d), j.Glasses(d), d == today))]),
            Sleep: new SleepView(night?.Bed?.ToString("HH:mm", Inv), night?.Wake?.ToString("HH:mm", Inv), night?.Hours, goals.SleepHours,
                [.. week.Select(d => new DayValue(Iso(d), Letter(d), j.SleepOn(d)?.Hours ?? 0, d == today))]),
            Reading: BuildReading(j, today),
            Notes: notes,
            Habits: habits,
            Meetings: BuildMeetings(input, today),
            Week: BuildWeek(input, today),
            Year: BuildYear(j, today),
            Look: new LookView(input.Settings.Theme, input.Settings.Shade, input.Settings.Hue, WidgetCatalog.Themes,
                WidgetCatalog.OrderTabs(input.Settings.TabOrder), WidgetCatalog.CleanName(input.Settings.ProfileName)),
            Widgets: [.. WidgetLayout.Normalize(input.Settings.Widgets).Select(p =>
            {
                var kind = WidgetCatalog.Find(p.Id)!;
                return new WidgetView(p.Id, kind.Tab, kind.Label, p.Size, kind.Sizes, p.Visible, p.Order,
                    kind.MinCols, kind.MinRows, WidgetKind.MaxCols, WidgetKind.MaxRows);
            })],
            Hotkey: input.Settings.Hotkey,
            Day: input.Day is { } day ? BuildDay(input, day, today) : null,
            Knowledge: BuildKnowledge(j, now, input.Settings.LearningInCalendar),
            Notion: input.Notion,
            SettingsPage: input.SettingsPage,
            Projects: BuildProjects(j, now, input.Settings.CalendarShows));
    }

    /// <summary>"Good evening, Arjun." or, with no name, "Good evening."</summary>
    public static string Greet(DateTime now, string name)
    {
        var part = now.Hour switch { < 5 => "Good night", < 12 => "Good morning", < 17 => "Good afternoon", _ => "Good evening" };
        return name.Length == 0 ? part + "." : $"{part}, {name}.";
    }

    private static DayView BuildDay(DashboardInput input, DateOnly day, DateOnly today)
    {
        var j = input.Journal;
        var goals = j.Goals;
        var future = day > today;
        var gap = day.DayNumber - today.DayNumber;
        var when = gap switch
        {
            0 => "Today",
            -1 => "Yesterday",
            1 => "Tomorrow",
            < 0 => $"{-gap} days ago",
            _ => $"in {gap} days",
        };
        var night = j.SleepOn(day);
        var byPages = goals.ReadingBy == ReadingGoal.Pages;

        // What was read that day, book by book; reading logged without a book is left in the totals only.
        var books = j.Reading.Where(r => r.Date == day && r.BookId is not null)
            .GroupBy(r => r.BookId!.Value)
            .Select(g => (Book: j.Books.FirstOrDefault(b => b.Id == g.Key), Pages: g.Sum(r => r.Pages), Minutes: g.Sum(r => r.Minutes)))
            .Where(x => x.Book is { Deleted: false } && (x.Pages > 0 || x.Minutes > 0))
            .Select(x => new DayBookView(x.Book!.Title, Hue(x.Book.Id), Math.Max(0, x.Pages), Math.Max(0, x.Minutes)))
            .ToList();

        var from = day.ToDateTime(TimeOnly.MinValue);
        var to = from.AddDays(1);
        bool On(DateTime t) => t >= from && t < to;
        var notesDone = j.LiveNotes.Where(n => n.Done && n.DoneAt is { } at && On(at)).OrderBy(n => n.DoneAt).Select(n => n.Text).ToList();
        var notesAdded = j.LiveNotes.Where(n => On(n.Created)).OrderBy(n => n.Created).Select(n => n.Text).ToList();

        // The Week tab's read of that week, or the meetings the app keeps for today and tomorrow.
        var source = input.DayMeetings ?? (gap is 0 or 1 && input.Meetings.State == "ready" ? input.Upcoming : null);
        var state = source is not null ? "ready" : input.Meetings.State is "ready" or "loading" ? "loading" : "off";
        var meetings = (source ?? [])
            .Where(m => !m.IsCancelled && !m.Declined && m.Start < to && m.End > from)
            .OrderBy(m => !m.IsAllDay).ThenBy(m => m.Start)
            .Select(m => View(m, input.Now) with { Time = m.IsAllDay ? "All day" : m.Start.ToString("HH:mm", Inv) })
            .ToList();

        return new DayView(Iso(day), day.ToString(day.Year == today.Year ? "dddd, MMMM d" : "dddd, MMMM d, yyyy", Inv), when,
            day == today, future, future ? null : (int)Math.Round(j.DayScore(day) * 100),
            j.Glasses(day), goals.WaterGlasses, night?.Bed?.ToString("HH:mm", Inv), night?.Wake?.ToString("HH:mm", Inv), night?.Hours, goals.SleepHours,
            j.ReadingMinutes(day), j.ReadingPages(day), byPages ? "pages" : "minutes", byPages ? goals.ReadingPages : goals.ReadingMinutes, books,
            future ? [] : [.. j.DueHabits(day).Select(h => new DayHabitView(h.Name, j.IsDone(h, day)))],
            notesDone, notesAdded, state, meetings,
            -gap < CommandResult.DayRange ? Iso(day.AddDays(-1)) : null,
            gap < CommandResult.DayRange ? Iso(day.AddDays(1)) : null,
            future ? [] : DayProjects(j, day), future ? 0 : j.StudyMinutes(day));
    }

    private static ReadingView BuildReading(Journal j, DateOnly today)
    {
        var goals = j.Goals;
        var byPages = goals.ReadingBy == ReadingGoal.Pages;
        int minutes = j.ReadingMinutes(today), pages = j.ReadingPages(today);
        var current = j.CurrentBook;

        BookView? book = null;
        if (current is { } b)
        {
            int? pagesADay = null;
            var overdue = false;
            if (b.FinishBy is { } by && b.TotalPages > 0 && !b.AtEnd)
            {
                // Today counts as one of the days left, and today's pages are already off the total.
                var daysLeft = by.DayNumber - today.DayNumber + 1;
                overdue = daysLeft <= 0;
                pagesADay = overdue ? b.PagesLeft : (int)Math.Ceiling((double)(b.PagesLeft + j.PagesIn(b.Id, today)) / daysLeft);
            }
            var pace = j.PagesPerDay(today);
            if (pace <= 0 && byPages) pace = goals.ReadingPages;
            int? days = b.TotalPages > 0 && !b.AtEnd && pace > 0 ? (int)Math.Ceiling(b.PagesLeft / pace) : null;
            book = new BookView(b.Id.ToString(), b.Title, b.Author, b.TotalPages, b.CurrentPage, Percent(b),
                b.PagesLeft, j.PagesIn(b.Id, today), Hue(b.Id), b.AtEnd,
                b.FinishBy?.ToString("yyyy-MM-dd", Inv), b.FinishBy?.ToString(b.FinishBy?.Year == today.Year ? "MMM d" : "MMM d, yyyy", Inv),
                pagesADay, overdue, days);
        }

        var shelf = j.Shelf.Skip(1).Select(View).ToList();
        var finished = j.FinishedIn(today.Year)
            .Select(f => new ShelfBook(f.Id.ToString(), f.Title, f.Author, 100, Hue(f.Id), f.Finished?.ToString("MMM d", Inv)))
            .ToList();

        // ‹ › step through the books in the order they were added, so the order doesn't change as you switch.
        // Added is a day, so books added the same day go by title.
        var ordered = j.Shelf.OrderBy(s => s.Added).ThenBy(s => s.Title, StringComparer.CurrentCultureIgnoreCase).ThenBy(s => s.Id).ToList();
        var at = current is null ? -1 : ordered.FindIndex(s => s.Id == current.Id);
        ShelfBook? prev = null, next = null;
        if (at >= 0 && ordered.Count > 1)
        {
            prev = View(ordered[(at - 1 + ordered.Count) % ordered.Count]);
            next = View(ordered[(at + 1) % ordered.Count]);
        }
        return new ReadingView(minutes, pages, byPages ? "pages" : "minutes", goals.ReadingMinutes, goals.ReadingPages,
            byPages ? goals.ReadingPages : goals.ReadingMinutes, byPages ? pages : minutes, book, shelf, finished,
            at + 1, ordered.Count, prev, next);

        static int Percent(Book b) => (int)Math.Round(b.Progress * 100);
        static ShelfBook View(Book s) => new(s.Id.ToString(), s.Title, s.Author, Percent(s), Hue(s.Id), null);
    }

    /// <summary>A cover colour from the book's id: fixed for the book, different between books.</summary>
    internal static int Hue(Guid id)
    {
        var bytes = id.ToByteArray();
        return (bytes[0] << 8 | bytes[1]) % 360;
    }

    private static MeetingsView BuildMeetings(DashboardInput input, DateOnly today)
    {
        var now = input.Now;
        var todays = input.Upcoming
            .Where(m => !m.IsCancelled && !m.Declined && DateOnly.FromDateTime(m.Start) <= today && DateOnly.FromDateTime(m.End.AddTicks(-1)) >= today)
            .OrderBy(m => !m.IsAllDay).ThenBy(m => m.Start)
            .Select(m => View(m, now))
            .ToList();
        var next = input.Upcoming.Where(m => m.NeedsReminder && m.End > now).OrderBy(m => m.Start).FirstOrDefault();
        var info = input.Meetings;
        return new MeetingsView(info.State, info.Message, info.Account, info.UpdatedAt?.ToString("HH:mm", Inv),
            todays, next is null ? null : View(next, now));
    }

    private static MeetingView View(Meeting m, DateTime now)
    {
        var where = m.Platform ?? m.Location;
        if (where is { Length: > 40 }) where = where[..39] + "…";
        return new MeetingView(m.Id, m.Subject,
            m.IsAllDay ? "All day" : m.Start.Date == now.Date ? m.Start.ToString("HH:mm", Inv) : m.Start.ToString("ddd HH:mm", Inv),
            m.End.ToString("HH:mm", Inv), m.IsAllDay, where, MeetingLinks.IsSafe(m.JoinUrl),
            Past: m.End <= now, Live: m.Start <= now && m.End > now);
    }

    private static WeekView BuildWeek(DashboardInput input, DateOnly today)
    {
        var j = input.Journal;
        var monday = Journal.WeekStart(today).AddDays(7 * input.WeekOffset);
        var meetings = input.WeekMeetings ?? [];
        var shows = input.Settings.CalendarShows;
        var withLearning = WidgetCatalog.CalendarHasLearning(shows);
        var withProjects = WidgetCatalog.CalendarHasProjects(shows);
        var hours = j.WorkHours;
        var days = new List<WeekDayView>();
        for (var i = 0; i < 7; i++)
        {
            var date = monday.AddDays(i);
            var from = date.ToDateTime(TimeOnly.MinValue);
            var to = from.AddDays(1);
            var blocks = new List<(string Title, DateTime Start, DateTime End, string Kind, string? Id, string? Color, string? Ref)>();
            foreach (var m in meetings.Where(m => !m.IsAllDay && !m.IsCancelled && !m.Declined && m.Start < to && m.End > from))
                blocks.Add((m.Subject, m.Start < from ? from : m.Start, m.End > to ? to : m.End, "meeting", m.Id, null, null));
            foreach (var h in j.LiveHabits.Where(h => h.At is not null && h.Days.Contains(date.DayOfWeek)))
            {
                var start = from + h.At!.Value.ToTimeSpan();
                blocks.Add((h.Name, start, start.AddMinutes(Math.Clamp(h.Minutes, 10, 240)), "habit", null, null, null));
            }
            if (withLearning)
                foreach (var course in j.LiveCourses.Where(x => x.ShowInCalendar && x.IsScheduled(date)))
                {
                    var start = from + course.Time.ToTimeSpan();
                    var end = start.AddMinutes(course.Minutes);
                    blocks.Add((course.ShortName, start, end > to ? to : end, "learning", null, course.Color, course.Id.ToString()));
                }
            if (withProjects)
                foreach (var project in j.LiveProjects.Where(x => x.IsScheduled(date)))
                {
                    var start = from + project.Time!.Value.ToTimeSpan();
                    var end = start.AddMinutes(project.Minutes);
                    blocks.Add((project.Name, start, end > to ? to : end, "project", null, project.Color, project.Id.ToString()));
                }
            var placed = WeekLayout.Arrange(blocks, b => b.Start, b => b.End)
                .Select(p => new BlockView(p.Item.Title,
                    p.Item.Start.ToString("HH:mm", Inv) + " – " + p.Item.End.ToString("HH:mm", Inv),
                    (p.Item.Start - from).TotalHours, (p.Item.End - from).TotalHours,
                    p.Column, p.Columns, p.Item.Kind, p.Item.Id, p.Item.Color, p.Item.Ref))
                .ToList();
            var band = withProjects && hours.IsWorkday(date) && hours.End > hours.Start;
            var allDay = meetings.Where(m => m.IsAllDay && !m.IsCancelled && m.Start < to && m.End > from).Select(m => m.Subject).ToList();
            days.Add(new WeekDayView(Iso(date), date.ToString("ddd", Inv).ToUpperInvariant(), date.Day, date == today, placed, allDay,
                band ? hours.Start.ToTimeSpan().TotalHours : null, band ? hours.End.ToTimeSpan().TotalHours : null));
        }

        var sunday = monday.AddDays(6);
        var title = monday.Month == sunday.Month
            ? $"{monday.ToString("MMMM d", Inv)} – {sunday.Day}"
            : $"{monday.ToString("MMM d", Inv)} – {sunday.ToString("MMM d", Inv)}";

        var thisWeek = WeekStats.For(j, monday, today, input.WeekMeetings);
        var lastWeek = WeekStats.For(j, monday.AddDays(-7), monday.AddDays(-1), input.LastWeekMeetings);
        var numbers = new List<StatView>
        {
            Stat(thisWeek.WaterPerDay, lastWeek.WaterPerDay, "glasses", "Water a day", "0.#", higherIsBetter: true),
            Stat(thisWeek.SleepPerNight, lastWeek.SleepPerNight, "h", "Sleep a night", "0.#", higherIsBetter: true),
            Stat(thisWeek.ReadingMinutes, lastWeek.ReadingMinutes, "min", $"Reading · {thisWeek.ReadingPages} pages", "0", higherIsBetter: true),
            Stat(thisWeek.HabitsPercent, lastWeek.HabitsPercent, "%", "Habits done", "0", higherIsBetter: true),
            Stat(thisWeek.MeetingHours, lastWeek.MeetingHours, "h", "In meetings", "0.#", higherIsBetter: null),
            Stat(thisWeek.NotesDone, lastWeek.NotesDone, "notes", "Ticked off", "0", higherIsBetter: true),
        };
        return new WeekView(input.WeekOffset, title, input.WeekMeetings is not null, days, numbers,
            input.WeekOffset == 0 ? Math.Round(input.Now.TimeOfDay.TotalHours, 2) : -1);
    }

    private static StatView Stat(double? now, double? before, string unit, string label, string format, bool? higherIsBetter)
    {
        if (now is null) return new StatView("–", unit, label, null, "flat");
        var value = now.Value.ToString(format, Inv);
        if (before is null) return new StatView(value, unit, label, null, "flat");
        var change = Math.Round(now.Value - before.Value, 1);
        if (change == 0) return new StatView(value, unit, label, "same as last week", "flat");
        var tone = higherIsBetter is null ? "flat" : (change > 0) == higherIsBetter ? "good" : "bad";
        return new StatView(value, unit, label, $"{(change > 0 ? "▲" : "▼")} {Math.Abs(change).ToString(format, Inv)} vs last week", tone);
    }

    private static YearView BuildYear(Journal j, DateOnly today)
    {
        var lastWeek = today.AddDays(-7);
        var names = j.LifeAreas.Names;
        var scores = j.AreaScoresFor(today);
        var before = j.AreaScoresFor(lastWeek);
        var areas = names.Select((n, i) => new AreaView(n, scores[i], before[i])).ToList();

        var heat = new List<HeatDay>();
        int allGoals = 0, run = 0, best = 0;
        for (var d = new DateOnly(today.Year, 1, 1); d.Year == today.Year; d = d.AddDays(1))
        {
            if (d > today)
            {
                heat.Add(new HeatDay(Iso(d), -1));
                continue;
            }
            var score = j.DayScore(d);
            heat.Add(new HeatDay(Iso(d), Journal.Shade(score)));
            if (score >= 0.999)
            {
                allGoals++;
                best = Math.Max(best, ++run);
            }
            else run = 0;
        }
        return new YearView(today.Year, areas, heat, allGoals, best);
    }

    private static string Iso(DateOnly d) => d.ToString("yyyy-MM-dd", Inv);

    private static string Letter(DateOnly d) => d.ToString("ddd", Inv)[..1];
}
