using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Chaathan.Core;

/// <summary>Who changed something, and when (local time). Every change to the journal carries one.</summary>
public readonly record struct Change(string DeviceId, DateTime Now)
{
    public DateOnly Today => DateOnly.FromDateTime(Now);
    public DateTime Utc => Now.Kind == DateTimeKind.Utc ? Now : DateTime.SpecifyKind(Now, DateTimeKind.Local).ToUniversalTime();
}

/// <summary>
/// The fields that let two devices' journals be merged later: a fixed id, when it last changed
/// (UTC) and the device that changed it.
/// </summary>
public abstract class Stamped
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public DateTime UpdatedAt { get; set; }
    public string DeviceId { get; set; } = "";

    internal void Touch(Change c)
    {
        UpdatedAt = c.Utc;
        DeviceId = c.DeviceId;
    }

    /// <summary>True when this one should win over <paramref name="other"/> in a merge.</summary>
    internal bool IsNewerThan(Stamped other) =>
        UpdatedAt != other.UpdatedAt
            ? UpdatedAt > other.UpdatedAt
            : string.CompareOrdinal(DeviceId, other.DeviceId) > 0; // a fixed tie-break, the same on every device
}

/// <summary>Glasses drunk or taken back (−1); a day's count is the sum, so devices add up.</summary>
public sealed class WaterEntry : Stamped
{
    public DateOnly Date { get; set; }
    public int Glasses { get; set; }
}

/// <summary>Reading done (or taken back), added up per day like water.</summary>
public sealed class ReadingEntry : Stamped
{
    public DateOnly Date { get; set; }
    public int Minutes { get; set; }
    public int Pages { get; set; }
    /// <summary>The book the pages were in; null for minutes only, or before books had ids.</summary>
    public Guid? BookId { get; set; }
}

/// <summary>One night, counted on the day you woke up. One per date; the newest wins.</summary>
public sealed class SleepRecord : Stamped
{
    public DateOnly Date { get; set; }
    public TimeOnly? Bed { get; set; }
    public TimeOnly? Wake { get; set; }

    /// <summary>Hours typed in directly, without bed and wake times; null when the times are used.</summary>
    public double? Total { get; set; }

    /// <summary>The hours typed in, or else the hours from bed to wake, across midnight when
    /// needed; null until one or the other is set.</summary>
    [JsonIgnore]
    public double? Hours => Total ?? (Bed is { } bed && Wake is { } wake
        ? Math.Round((wake - bed).TotalHours, 2) // TimeOnly subtraction wraps past midnight
        : null);
}

public sealed class NoteItem : Stamped
{
    public string Text { get; set; } = "";
    public bool Done { get; set; }
    public DateTime Created { get; set; }
    public DateTime? DoneAt { get; set; }
    /// <summary>The project it belongs to, if any.</summary>
    public Guid? ProjectId { get; set; }
    /// <summary>Deleted notes stay as a marker, so a merge can't bring them back.</summary>
    public bool Deleted { get; set; }
}

public sealed class Habit : Stamped
{
    public string Name { get; set; } = "";
    /// <summary>Counts as done on a day with reading logged, unless ticked off by hand.</summary>
    public bool TicksWithReading { get; set; }
    /// <summary>When it shows on the week calendar; null keeps it off.</summary>
    public TimeOnly? At { get; set; }
    public int Minutes { get; set; } = 30;
    public List<DayOfWeek> Days { get; set; } = [.. Enum.GetValues<DayOfWeek>()];
    public int Order { get; set; }
    public bool Deleted { get; set; }
}

/// <summary>A habit done or not on one day. One per habit and day; the newest wins.</summary>
public sealed class HabitTick : Stamped
{
    public Guid HabitId { get; set; }
    public DateOnly Date { get; set; }
    public bool Done { get; set; }
}

/// <summary>One life area's 0-10 score for one ISO week ("2026-W51").</summary>
public sealed class AreaScore : Stamped
{
    public string Week { get; set; } = "";
    public int Index { get; set; }
    public int Score { get; set; }
}

public sealed class AreaNames : Stamped
{
    public List<string> Names { get; set; } = [.. DefaultNames];

    public static readonly string[] DefaultNames = ["Mind", "Money", "Family", "Growth", "Health", "Career", "Fun", "Love"];
}

/// <summary>What a day's reading is measured in.</summary>
public enum ReadingGoal { Minutes, Pages }

/// <summary>What the dashboard counts as a good day.</summary>
public sealed class Goals : Stamped
{
    public int WaterGlasses { get; set; } = 8;
    public double SleepHours { get; set; } = 8;
    public int ReadingMinutes { get; set; } = 30;
    public int ReadingPages { get; set; } = 20;
    public ReadingGoal ReadingBy { get; set; } = ReadingGoal.Minutes;
}

/// <summary>A book on the shelf: being read, finished, or deleted (kept as a marker for merging).</summary>
public sealed class Book : Stamped
{
    public string Title { get; set; } = "";
    public string Author { get; set; } = "";
    public int TotalPages { get; set; }
    public int CurrentPage { get; set; }
    public DateOnly Added { get; set; }
    /// <summary>When you'd like to have read it by; sets the pages a day it needs.</summary>
    public DateOnly? FinishBy { get; set; }
    public DateOnly? Finished { get; set; }
    /// <summary>When it was last chosen; the newest book still being read is the one shown.</summary>
    public DateTime PickedAt { get; set; }
    public bool Deleted { get; set; }

    [JsonIgnore]
    public bool IsReading => !Deleted && Finished is null;

    [JsonIgnore]
    public double Progress => TotalPages <= 0 ? 0 : Math.Clamp((double)CurrentPage / TotalPages, 0, 1);

    [JsonIgnore]
    public int PagesLeft => TotalPages <= 0 ? 0 : Math.Max(0, TotalPages - CurrentPage);

    [JsonIgnore]
    public bool AtEnd => TotalPages > 0 && CurrentPage >= TotalPages;
}

/// <summary>
/// Everything the dashboard keeps, saved in journal.json apart from the settings. Built to be
/// merged between devices one day: see <see cref="Merge"/> and docs/Dashboard.md.
/// </summary>
public sealed partial class Journal
{
    public const int KeepDays = 400; // a year for the heatmap, and some
    public const int MaxText = 500;
    public const int MaxName = 60;

    public const int CurrentVersion = 3;
    public const int MaxPages = 100_000;

    public int Version { get; set; } = CurrentVersion;
    public List<WaterEntry> Water { get; set; } = [];
    public List<ReadingEntry> Reading { get; set; } = [];
    public List<SleepRecord> Sleep { get; set; } = [];
    public List<NoteItem> Notes { get; set; } = [];
    public List<Habit> Habits { get; set; } = DefaultHabits();
    public List<HabitTick> HabitTicks { get; set; } = [];
    public AreaNames LifeAreas { get; set; } = new() { Id = DefaultAreasId };
    public List<AreaScore> AreaScores { get; set; } = [];
    public Goals Goals { get; set; } = new() { Id = DefaultGoalsId };
    public List<Book> Books { get; set; } = [];
    public List<Course> Courses { get; set; } = [];
    /// <summary>Study time and sessions logged, per course and day (see Journal.Learning.cs).</summary>
    public List<StudyEntry> Study { get; set; } = [];
    public List<SessionCheck> Sessions { get; set; } = [];
    public List<CourseLesson> Lessons { get; set; } = [];

    /// <summary>Version 2 kept one book here; <see cref="Repair"/> moves it to <see cref="Books"/>.</summary>
    [JsonPropertyName("Book")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public Book? OldBook { get; set; }

    // Built-in items have fixed ids, so two new installs don't each get their own copy after a merge.
    internal static readonly Guid DefaultAreasId = new("6d1b6a4e-2f0c-4a35-9b37-0a6f5f0c8a01");
    internal static readonly Guid DefaultGoalsId = new("6d1b6a4e-2f0c-4a35-9b37-0a6f5f0c8a02");

    public static List<Habit> DefaultHabits() =>
    [
        new() { Id = new("6d1b6a4e-2f0c-4a35-9b37-0a6f5f0c8b01"), Name = "Move for 30 minutes", Order = 0 },
        new() { Id = new("6d1b6a4e-2f0c-4a35-9b37-0a6f5f0c8b02"), Name = "Read before bed", TicksWithReading = true, Order = 1 },
        new() { Id = new("6d1b6a4e-2f0c-4a35-9b37-0a6f5f0c8b03"), Name = "Phone down by 10", Order = 2 },
        new() { Id = new("6d1b6a4e-2f0c-4a35-9b37-0a6f5f0c8b04"), Name = "Plan tomorrow", Order = 3 },
    ];

    // ---- water and reading ----------------------------------------------------------------

    public int Glasses(DateOnly date) => Math.Max(0, Water.Where(w => w.Date == date).Sum(w => w.Glasses));

    /// <summary>Adds (or, with a negative delta, takes back) glasses today; never below 0.</summary>
    public int AddWater(Change c, int delta)
    {
        var today = c.Today;
        delta = Math.Max(delta, -Glasses(today));
        if (delta != 0)
            Water.Add(Stamp(new WaterEntry { Date = today, Glasses = delta }, c));
        return Glasses(today);
    }

    public int ReadingMinutes(DateOnly date) => Math.Max(0, Reading.Where(r => r.Date == date).Sum(r => r.Minutes));

    public int ReadingPages(DateOnly date) => Math.Max(0, Reading.Where(r => r.Date == date).Sum(r => r.Pages));

    /// <summary>Pages read in one book on a day.</summary>
    public int PagesIn(Guid bookId, DateOnly date) =>
        Math.Max(0, Reading.Where(r => r.Date == date && r.BookId == bookId).Sum(r => r.Pages));

    /// <summary>
    /// Logs reading today. Pages go to <paramref name="bookId"/> (the current book when null) and
    /// move it on; taking pages back never goes below what was logged today.
    /// </summary>
    public void AddReading(Change c, int minutes, int pages, Guid? bookId = null)
    {
        var today = c.Today;
        var book = pages != 0 ? (bookId is { } id ? LiveBook(id) : CurrentBook) : null;
        minutes = Math.Max(minutes, -ReadingMinutes(today));
        pages = Math.Max(pages, book is null ? -ReadingPages(today) : -PagesIn(book.Id, today));
        if (book is { TotalPages: > 0 } && pages > 0) pages = Math.Min(pages, book.PagesLeft); // can't read past the end
        if (minutes == 0 && pages == 0) return;
        Reading.Add(Stamp(new ReadingEntry { Date = today, Minutes = minutes, Pages = pages, BookId = book?.Id }, c));
        if (book is not null && pages != 0)
        {
            book.CurrentPage = Math.Max(0, book.CurrentPage + pages);
            book.Touch(c);
        }
    }

    // ---- books -------------------------------------------------------------------------------

    /// <summary>Books being read, the one shown first.</summary>
    [JsonIgnore]
    public IEnumerable<Book> Shelf => Books.Where(b => b.IsReading).OrderByDescending(b => b.PickedAt).ThenBy(b => b.Title, StringComparer.CurrentCultureIgnoreCase);

    /// <summary>The book being read now: the one picked last.</summary>
    [JsonIgnore]
    public Book? CurrentBook => Shelf.FirstOrDefault();

    /// <summary>Books finished in a year, newest first.</summary>
    public IEnumerable<Book> FinishedIn(int year) =>
        Books.Where(b => !b.Deleted && b.Finished is { } f && f.Year == year).OrderByDescending(b => b.Finished);

    private Book? LiveBook(Guid id) => Books.FirstOrDefault(b => b.Id == id && !b.Deleted);

    /// <summary>Puts a book on the shelf and makes it the one being read. Null without a title.</summary>
    public Book? AddBook(Change c, string title, string author, int totalPages, int currentPage, DateOnly? finishBy)
    {
        var book = new Book { Added = c.Today };
        if (!Describe(book, title, author, totalPages, currentPage, finishBy)) return null;
        book.PickedAt = PickTime(c);
        Books.Add(Stamp(book, c));
        return book;
    }

    /// <summary>Corrects a book's details. Changing the page here fixes a mistake: it logs no reading.</summary>
    public bool EditBook(Change c, Guid id, string title, string author, int totalPages, int currentPage, DateOnly? finishBy)
    {
        if (LiveBook(id) is not { } book) return false;
        var copy = new Book();
        if (!Describe(copy, title, author, totalPages, currentPage, finishBy)) return false;
        (book.Title, book.Author, book.TotalPages, book.CurrentPage, book.FinishBy) =
            (copy.Title, copy.Author, copy.TotalPages, copy.CurrentPage, copy.FinishBy);
        book.Touch(c);
        return true;
    }

    /// <summary>"I'm on page N": moves the book there and logs the difference as today's reading.</summary>
    public bool SetPage(Change c, Guid id, int page)
    {
        if (LiveBook(id) is not { IsReading: true } book) return false;
        page = Math.Clamp(page, 0, book.TotalPages > 0 ? book.TotalPages : MaxPages);
        if (page == book.CurrentPage) return false;
        var delta = page - book.CurrentPage;
        // Going back past what was logged today is a correction, not reading taken back.
        var logged = Math.Max(delta, -PagesIn(book.Id, c.Today));
        if (logged != 0) Reading.Add(Stamp(new ReadingEntry { Date = c.Today, Pages = logged, BookId = book.Id }, c));
        book.CurrentPage = page;
        book.Touch(c);
        return true;
    }

    /// <summary>Makes a book on the shelf the one being read.</summary>
    public bool PickBook(Change c, Guid id)
    {
        if (LiveBook(id) is not { IsReading: true } book || CurrentBook == book) return false;
        book.PickedAt = PickTime(c);
        book.Touch(c);
        return true;
    }

    /// <summary>Now, or just after the current book's pick if a clock (maybe another device's) was ahead.</summary>
    private DateTime PickTime(Change c) =>
        CurrentBook is { } current && current.PickedAt >= c.Utc ? current.PickedAt.AddTicks(1) : c.Utc;

    /// <summary>Marks a book read today; the next book on the shelf is shown.</summary>
    public bool FinishBook(Change c, Guid id)
    {
        if (LiveBook(id) is not { IsReading: true } book) return false;
        book.Finished = c.Today;
        if (book.TotalPages > 0) book.CurrentPage = book.TotalPages;
        book.Touch(c);
        return true;
    }

    /// <summary>Takes a book off the shelf. It stays as an empty marker, so a merge can't bring it back.</summary>
    public bool DeleteBook(Change c, Guid id)
    {
        if (LiveBook(id) is not { } book) return false;
        (book.Deleted, book.Title, book.Author) = (true, "", "");
        book.Touch(c);
        return true;
    }

    /// <summary>Pages a day over the last <paramref name="days"/> days, today included.</summary>
    public double PagesPerDay(DateOnly today, int days = 14)
    {
        var from = today.AddDays(-days + 1);
        return Math.Max(0, Reading.Where(r => r.Date >= from && r.Date <= today).Sum(r => r.Pages)) / (double)days;
    }

    private static bool Describe(Book book, string title, string author, int totalPages, int currentPage, DateOnly? finishBy)
    {
        title = Clip(title, MaxName * 2);
        if (title.Length == 0) return false;
        book.Title = title;
        book.Author = Clip(author, MaxName * 2);
        book.TotalPages = Math.Clamp(totalPages, 0, MaxPages);
        book.CurrentPage = Math.Clamp(currentPage, 0, book.TotalPages > 0 ? book.TotalPages : MaxPages);
        book.FinishBy = finishBy;
        return true;
    }

    /// <summary>
    /// Splits "Deep Work by Cal Newport" into the title and the author. Used only for the one book
    /// older journals kept, which had no author field.
    /// </summary>
    public static (string Title, string Author) SplitByline(string text)
    {
        text = (text ?? "").Trim();
        var at = text.LastIndexOf(" by ", StringComparison.OrdinalIgnoreCase);
        if (at <= 0) return (text, "");
        var (title, author) = (text[..at].Trim(), text[(at + 4)..].Trim());
        var words = author.Split(' ', StringSplitOptions.RemoveEmptyEntries).Length;
        return title.Length > 0 && words is >= 1 and <= 5 ? (title, author) : (text, "");
    }

    // ---- sleep ------------------------------------------------------------------------------

    public SleepRecord? SleepOn(DateOnly date) => Sleep.FirstOrDefault(s => s.Date == date);

    public void SetSleep(Change c, DateOnly date, TimeOnly? bed, TimeOnly? wake)
    {
        var night = SleepOn(date);
        if (night is null)
        {
            night = new SleepRecord { Date = date };
            Sleep.Add(night);
        }
        night.Bed = bed;
        night.Wake = wake;
        night.Total = null;
        night.Touch(c);
    }

    public const double MaxSleepHours = 24;

    /// <summary>Logs the night as a number of hours, in place of bed and wake times; null clears it.</summary>
    public void SetSleepHours(Change c, DateOnly date, double? hours)
    {
        var night = SleepOn(date);
        if (night is null)
        {
            night = new SleepRecord { Date = date };
            Sleep.Add(night);
        }
        night.Bed = null;
        night.Wake = null;
        night.Total = hours is { } h ? Math.Round(Math.Clamp(h, 0, MaxSleepHours), 2) : null;
        night.Touch(c);
    }

    // ---- notes ------------------------------------------------------------------------------

    public IEnumerable<NoteItem> LiveNotes => Notes.Where(n => !n.Deleted);

    public NoteItem? AddNote(Change c, string text, Guid? projectId = null)
    {
        text = Clip(text, MaxText);
        if (text.Length == 0) return null;
        if (projectId is { } p && LiveProject(p) is null) projectId = null;
        var note = Stamp(new NoteItem { Text = text, Created = c.Now, ProjectId = projectId }, c);
        Notes.Add(note);
        return note;
    }

    public bool ToggleNote(Change c, Guid id)
    {
        if (LiveNotes.FirstOrDefault(n => n.Id == id) is not { } note) return false;
        note.Done = !note.Done;
        note.DoneAt = note.Done ? c.Now : null;
        note.Touch(c);
        return true;
    }

    public bool DeleteNote(Change c, Guid id)
    {
        if (LiveNotes.FirstOrDefault(n => n.Id == id) is not { } note) return false;
        note.Deleted = true;
        note.Text = ""; // the marker needn't keep what it said
        note.Touch(c);
        return true;
    }

    // ---- habits -----------------------------------------------------------------------------

    public IEnumerable<Habit> LiveHabits => Habits.Where(h => !h.Deleted).OrderBy(h => h.Order).ThenBy(h => h.Name);

    public Habit? AddHabit(Change c, string name)
    {
        name = Clip(name, MaxName);
        if (name.Length == 0) return null;
        var habit = Stamp(new Habit { Name = name, Order = Habits.Count == 0 ? 0 : Habits.Max(h => h.Order) + 1 }, c);
        Habits.Add(habit);
        return habit;
    }

    public bool RenameHabit(Change c, Guid id, string name)
    {
        name = Clip(name, MaxName);
        if (name.Length == 0 || LiveHabits.FirstOrDefault(h => h.Id == id) is not { } habit) return false;
        habit.Name = name;
        habit.Touch(c);
        return true;
    }

    public bool DeleteHabit(Change c, Guid id)
    {
        if (LiveHabits.FirstOrDefault(h => h.Id == id) is not { } habit) return false;
        habit.Deleted = true;
        habit.Touch(c);
        return true;
    }

    /// <summary>Whether the habit runs on that day of the week; on its days off it can't be missed.</summary>
    public static bool IsDue(Habit habit, DateOnly date) => habit.Days.Contains(date.DayOfWeek);

    /// <summary>The habits that run on that day.</summary>
    public IEnumerable<Habit> DueHabits(DateOnly date) => LiveHabits.Where(h => IsDue(h, date));

    /// <summary>Sets the days the habit runs on; it needs at least one.</summary>
    public bool SetHabitDays(Change c, Guid id, IReadOnlyCollection<DayOfWeek> days)
    {
        if (days.Count == 0 || LiveHabits.FirstOrDefault(h => h.Id == id) is not { } habit) return false;
        var ordered = MondayFirst.Where(days.Contains).ToList();
        if (ordered.Count == habit.Days.Distinct().Count() && ordered.All(habit.Days.Contains)) return false;
        habit.Days = ordered;
        habit.Touch(c);
        return true;
    }

    public bool IsDone(Habit habit, DateOnly date)
    {
        var tick = HabitTicks.FirstOrDefault(t => t.HabitId == habit.Id && t.Date == date);
        return tick?.Done ?? (habit.TicksWithReading && (ReadingMinutes(date) > 0 || ReadingPages(date) > 0));
    }

    public bool ToggleHabit(Change c, Guid id, DateOnly date)
    {
        if (LiveHabits.FirstOrDefault(h => h.Id == id) is not { } habit) return false;
        var done = !IsDone(habit, date);
        var tick = HabitTicks.FirstOrDefault(t => t.HabitId == id && t.Date == date);
        if (tick is null)
        {
            tick = new HabitTick { HabitId = id, Date = date };
            HabitTicks.Add(tick);
        }
        tick.Done = done;
        tick.Touch(c);
        return true;
    }

    /// <summary>The habit's days in a row done, ending today, or yesterday while today is still open.
    /// Its days off are stepped over: they neither add to the streak nor break it.</summary>
    public int Streak(Habit habit, DateOnly today)
    {
        if (habit.Days.Count == 0) return 0;
        var day = IsDue(habit, today) && !IsDone(habit, today) ? today.AddDays(-1) : today;
        var count = 0;
        for (var i = 0; i < KeepDays; i++, day = day.AddDays(-1))
        {
            if (!IsDue(habit, day)) continue;
            if (!IsDone(habit, day)) break;
            count++;
        }
        return count;
    }

    // ---- life areas -------------------------------------------------------------------------

    public static string WeekKey(DateOnly day)
    {
        var date = day.ToDateTime(TimeOnly.MinValue);
        return string.Create(CultureInfo.InvariantCulture, $"{ISOWeek.GetYear(date)}-W{ISOWeek.GetWeekOfYear(date):00}");
    }

    /// <summary>The week's score per area (0 where not set).</summary>
    public int[] AreaScoresFor(DateOnly day)
    {
        var week = WeekKey(day);
        var scores = new int[LifeAreas.Names.Count];
        foreach (var s in AreaScores.Where(s => s.Week == week && s.Index >= 0 && s.Index < scores.Length))
            scores[s.Index] = s.Score;
        return scores;
    }

    public bool SetAreaScore(Change c, int index, int score)
    {
        if (index < 0 || index >= LifeAreas.Names.Count) return false;
        var week = WeekKey(c.Today);
        var entry = AreaScores.FirstOrDefault(s => s.Week == week && s.Index == index);
        if (entry is null)
        {
            entry = new AreaScore { Week = week, Index = index };
            AreaScores.Add(entry);
        }
        entry.Score = Math.Clamp(score, 0, 10);
        entry.Touch(c);
        return true;
    }

    public bool RenameArea(Change c, int index, string name)
    {
        name = Clip(name, 24);
        if (name.Length == 0 || index < 0 || index >= LifeAreas.Names.Count) return false;
        LifeAreas.Names[index] = name;
        LifeAreas.Touch(c);
        return true;
    }

    // ---- scores -----------------------------------------------------------------------------

    /// <summary>How much of the day's goals were met, 0 to 1: water, sleep and reading against
    /// the goals and the share of that day's habits done, each weighing the same.</summary>
    public double DayScore(DateOnly date)
    {
        var habits = DueHabits(date).ToList();
        var parts = new List<double>
        {
            Part(Glasses(date), Goals.WaterGlasses),
            Part(SleepOn(date)?.Hours ?? 0, Goals.SleepHours),
            Goals.ReadingBy == ReadingGoal.Pages
                ? Part(ReadingPages(date), Goals.ReadingPages)
                : Part(ReadingMinutes(date), Goals.ReadingMinutes),
        };
        if (habits.Count > 0)
            parts.Add((double)habits.Count(h => IsDone(h, date)) / habits.Count);
        return Math.Round(parts.Average(), 4);

        static double Part(double value, double goal) => goal <= 0 ? 0 : Math.Clamp(value / goal, 0, 1);
    }

    /// <summary>A score as one of 5 shades: 0 for nothing, 1-4 for a little to all of it.</summary>
    public static int Shade(double score) => score <= 0 ? 0 : Math.Clamp((int)Math.Ceiling(score * 4), 1, 4);

    /// <summary>The Monday of the week holding <paramref name="day"/>.</summary>
    public static DateOnly WeekStart(DateOnly day) => day.AddDays(-(((int)day.DayOfWeek + 6) % 7));

    // ---- housekeeping -----------------------------------------------------------------------

    /// <summary>Drops logs older than <paramref name="keepDays"/>, and deleted notes and habits with them.</summary>
    public void Prune(DateOnly today, int keepDays = KeepDays)
    {
        var oldest = today.AddDays(-keepDays + 1);
        var oldestTime = oldest.ToDateTime(TimeOnly.MinValue, DateTimeKind.Local).ToUniversalTime();
        Water.RemoveAll(w => w.Date < oldest);
        Reading.RemoveAll(r => r.Date < oldest);
        Sleep.RemoveAll(s => s.Date < oldest);
        HabitTicks.RemoveAll(t => t.Date < oldest);
        Notes.RemoveAll(n => n.Deleted && n.UpdatedAt < oldestTime);
        Habits.RemoveAll(h => h.Deleted && h.UpdatedAt < oldestTime);
        Books.RemoveAll(b => b.Deleted && b.UpdatedAt < oldestTime);
        Courses.RemoveAll(x => x.Deleted && x.UpdatedAt < oldestTime);
        Lessons.RemoveAll(x => x.Deleted && x.UpdatedAt < oldestTime);
        Study.RemoveAll(x => x.Date < oldest);
        Sessions.RemoveAll(x => x.Date < oldest);
        Work.RemoveAll(x => x.Date < oldest);
        Projects.RemoveAll(x => x.Deleted && x.UpdatedAt < oldestTime);
        var oldestWeek = WeekKey(oldest);
        AreaScores.RemoveAll(s => string.CompareOrdinal(s.Week, oldestWeek) < 0);
    }

    /// <summary>Repairs hand-edited nulls after loading.</summary>
    public void Repair()
    {
        Water ??= [];
        Reading ??= [];
        Sleep ??= [];
        Notes ??= [];
        Habits ??= DefaultHabits();
        HabitTicks ??= [];
        LifeAreas ??= new AreaNames { Id = DefaultAreasId };
        LifeAreas.Names ??= [.. AreaNames.DefaultNames];
        AreaScores ??= [];
        Goals ??= new Goals { Id = DefaultGoalsId };
        foreach (var h in Habits) h.Days ??= [.. Enum.GetValues<DayOfWeek>()];
        foreach (var n in Notes) n.Text ??= "";
        Books ??= [];
        Books.RemoveAll(b => b is null);
        foreach (var b in Books) (b.Title, b.Author) = (b.Title ?? "", b.Author ?? "");
        RepairLearning();
        RepairProjects();

        // Version 2 had one book, with the author (if any) typed into the title.
        if (OldBook is { } old)
        {
            old.Title ??= "";
            if (old.Title.Trim().Length > 0 && Books.All(b => b.Id != old.Id))
            {
                (old.Title, old.Author) = string.IsNullOrWhiteSpace(old.Author) ? SplitByline(old.Title) : (old.Title, old.Author);
                old.Author ??= "";
                var when = old.UpdatedAt == default ? DateTime.UtcNow : old.UpdatedAt;
                old.PickedAt = when;
                if (old.Added == default) old.Added = DateOnly.FromDateTime(when.ToLocalTime());
                Books.Add(old);
            }
            OldBook = null;
        }
        Version = CurrentVersion;
    }

    /// <summary>
    /// Takes in another device's journal. Logs (water, reading) are joined by id; notes and
    /// habits by id with the newest version winning; sleep, habit ticks and area scores by what
    /// they are about (date, habit and date, week and area), newest winning; books by id, newest
    /// winning; the single items (goals, area names) newest winning. Merging the same journal
    /// twice changes nothing.
    /// </summary>
    public void Merge(Journal other)
    {
        Water = ById(Water, other.Water);
        Reading = ById(Reading, other.Reading);
        Notes = ById(Notes, other.Notes);
        Habits = ById(Habits, other.Habits);
        Books = ById(Books, other.Books);
        Courses = ById(Courses, other.Courses);
        Lessons = ById(Lessons, other.Lessons);
        Study = ById(Study, other.Study);
        Sessions = ByKey(Sessions, other.Sessions, x => (x.CourseId, x.Date));
        Projects = ById(Projects, other.Projects);
        Work = ById(Work, other.Work);
        if (other.Timer.IsNewerThan(Timer)) Timer = other.Timer;
        if (other.WorkHours.IsNewerThan(WorkHours)) WorkHours = other.WorkHours;
        Sleep = ByKey(Sleep, other.Sleep, s => s.Date);
        HabitTicks = ByKey(HabitTicks, other.HabitTicks, t => (t.HabitId, t.Date));
        AreaScores = ByKey(AreaScores, other.AreaScores, s => (s.Week, s.Index));
        if (other.Goals.IsNewerThan(Goals)) Goals = other.Goals;
        if (other.LifeAreas.IsNewerThan(LifeAreas)) LifeAreas = other.LifeAreas;

        static List<T> ById<T>(List<T> mine, List<T> theirs) where T : Stamped => ByKey(mine, theirs, x => x.Id);

        static List<T> ByKey<T, TKey>(List<T> mine, List<T> theirs, Func<T, TKey> key) where T : Stamped where TKey : notnull
        {
            var result = new Dictionary<TKey, T>();
            foreach (var item in mine.Concat(theirs))
                if (!result.TryGetValue(key(item), out var kept) || item.IsNewerThan(kept))
                    result[key(item)] = item;
            return [.. result.Values];
        }
    }

    private static T Stamp<T>(T item, Change c) where T : Stamped
    {
        item.Touch(c);
        return item;
    }

    private static string Clip(string? text, int max)
    {
        text = (text ?? "").Trim().ReplaceLineEndings(" ");
        return text.Length <= max ? text : text[..max];
    }
}

/// <summary>Where the journal is kept. One day this may be a synced store.</summary>
public interface IJournalStore
{
    Journal Load();
    void Save(Journal journal);
}

/// <summary>Keeps the journal in journal.json, the same way <see cref="SettingsStore"/> keeps settings.</summary>
public sealed class JournalStore(string folder) : IJournalStore
{
    public string Folder { get; } = folder;
    public string FilePath => Path.Combine(Folder, "journal.json");

    /// <summary>The saved journal, or a new one when missing or broken (kept as journal.broken.json).</summary>
    public Journal Load()
    {
        if (!File.Exists(FilePath)) return new Journal();
        try
        {
            var journal = JsonSerializer.Deserialize<Journal>(File.ReadAllText(FilePath), SettingsStore.JsonOptions)
                          ?? new Journal();
            journal.Repair();
            return journal;
        }
        catch (JsonException)
        {
            File.Copy(FilePath, Path.Combine(Folder, "journal.broken.json"), overwrite: true);
            return new Journal();
        }
    }

    public void Save(Journal journal)
    {
        Directory.CreateDirectory(Folder);
        var temp = FilePath + ".tmp";
        File.WriteAllText(temp, JsonSerializer.Serialize(journal, SettingsStore.JsonOptions));
        File.Move(temp, FilePath, overwrite: true);
    }
}
