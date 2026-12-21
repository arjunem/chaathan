using System.Globalization;
using System.Text.Json.Serialization;

namespace Chaathan.Core;

/// <summary>A part of a course's syllabus, with its own lesson count.</summary>
public sealed class CourseModule
{
    public string Name { get; set; } = "";
    public int Done { get; set; }
    public int Total { get; set; }

    /// <summary>Reads "CRUD basics:6/6; Indexes:4/4" (the Notion column). Bad parts are skipped.</summary>
    public static List<CourseModule> Parse(string? text)
    {
        var result = new List<CourseModule>();
        foreach (var part in (text ?? "").Split([';', '\n'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            var colon = part.LastIndexOf(':');
            var name = (colon >= 0 ? part[..colon] : part).Trim();
            if (name.Length == 0 || result.Count >= Journal.MaxModules) continue;
            int done = 0, total = 0;
            if (colon >= 0)
            {
                var counts = part[(colon + 1)..].Split('/', StringSplitOptions.TrimEntries);
                _ = int.TryParse(counts[0], NumberStyles.Integer, CultureInfo.InvariantCulture, out done);
                if (counts.Length > 1) _ = int.TryParse(counts[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out total);
            }
            total = Math.Clamp(total, 0, Journal.MaxLessons);
            result.Add(new CourseModule
            {
                Name = name.Length <= Journal.MaxName ? name : name[..Journal.MaxName],
                Total = total,
                Done = Math.Clamp(done, 0, total > 0 ? total : Journal.MaxLessons),
            });
        }
        return result;
    }

    public static string Format(IEnumerable<CourseModule> modules) =>
        string.Join("; ", modules.Select(m => string.Create(CultureInfo.InvariantCulture, $"{m.Name}:{m.Done}/{m.Total}")));
}

/// <summary>A course being learned, with a daily schedule. Deleted ones stay as a marker for merging.</summary>
public sealed class Course : Stamped
{
    /// <summary>The colours new courses take, in order.</summary>
    public static readonly string[] Palette = ["#FF8A3D", "#F5C04A", "#4FC3B5", "#FF6B9A", "#B48CFF"];

    public string Title { get; set; } = "";
    /// <summary>Used where there is little room, e.g. "MongoDB".</summary>
    public string ShortName { get; set; } = "";
    public string Monogram { get; set; } = "";
    public string Color { get; set; } = Palette[0];
    public int LessonsDone { get; set; }
    public int LessonsTotal { get; set; }
    public string NextLesson { get; set; } = "";
    public List<DayOfWeek> Days { get; set; } = [.. Journal.Weekdays];
    public TimeOnly Time { get; set; } = new(7, 0);
    /// <summary>The daily goal, and how long the session is.</summary>
    public int Minutes { get; set; } = 30;
    public bool ShowInCalendar { get; set; } = true;
    public bool RemindBefore { get; set; } = true;
    public List<CourseModule> Modules { get; set; } = [];
    public DateOnly? TargetDate { get; set; }
    /// <summary>Active, Paused or Done (the Notion select).</summary>
    public string Status { get; set; } = "Active";
    public DateOnly Added { get; set; }
    public bool Deleted { get; set; }

    [JsonIgnore]
    public int Percent => LessonsTotal <= 0 ? 0 : (int)Math.Round(Math.Clamp((double)LessonsDone / LessonsTotal, 0, 1) * 100);

    [JsonIgnore]
    public bool IsActive => !Deleted && Status == "Active";

    public bool IsScheduled(DateOnly day) => IsActive && Days.Contains(day.DayOfWeek);

    /// <summary>"Every day", "Weekdays", "Weekends", "Not scheduled" or "Mon, Wed, Fri".</summary>
    [JsonIgnore]
    public string ScheduleLabel => LabelFor(Days);

    public static string LabelFor(IReadOnlyCollection<DayOfWeek> days)
    {
        var set = days.ToHashSet();
        if (set.Count == 7) return "Every day";
        if (set.Count == 0) return "Not scheduled";
        if (set.SetEquals(Journal.Weekdays)) return "Weekdays";
        if (set.SetEquals([DayOfWeek.Saturday, DayOfWeek.Sunday])) return "Weekends";
        return string.Join(", ", Journal.MondayFirst.Where(set.Contains).Select(d => CultureInfo.InvariantCulture.DateTimeFormat.GetAbbreviatedDayName(d)));
    }
}

/// <summary>
/// Study time on one day. Minutes add up per course and day, so devices add up. Made by the app's
/// ±10 buttons (Source "App"), or read from a row of the Notion Learning Log, which also carries the
/// AI chat's summary.
/// </summary>
public sealed class StudyEntry : Stamped
{
    /// <summary>Null for a session with no course (shown as "Other").</summary>
    public Guid? CourseId { get; set; }
    public DateOnly Date { get; set; }
    public int Minutes { get; set; }
    public string Module { get; set; } = "";
    /// <summary>Lessons the session finished. History only: the course row holds the count.</summary>
    public int Lessons { get; set; }
    /// <summary>App, Claude, ChatGPT or Manual.</summary>
    public string Source { get; set; } = "App";
    public string Title { get; set; } = "";
    public string Takeaways { get; set; } = "";
    public string NextStep { get; set; } = "";
    public int? Confidence { get; set; }
    /// <summary>When the session ran, when the log says so.</summary>
    public TimeOnly? Start { get; set; }
    public TimeOnly? End { get; set; }
    /// <summary>The Notion page it came from, to open it; null for the app's own entries.</summary>
    public string? PageId { get; set; }
    /// <summary>Read from Notion: kept as it is there, and never sent back.</summary>
    public bool FromNotion { get; set; }
}

public enum LessonState { Todo, Done, Skipped }

/// <summary>
/// One lesson of a course's syllabus, under a section heading. When a course has lessons, its
/// progress, next lesson and modules come from them (see <see cref="Journal.RefreshCourse"/>).
/// </summary>
public sealed class CourseLesson : Stamped
{
    public Guid CourseId { get; set; }
    public string Section { get; set; } = "";
    public string Title { get; set; } = "";
    /// <summary>Its place in the whole course: 1, 2, 3 …</summary>
    public double Order { get; set; }
    public LessonState State { get; set; }
    public DateOnly? DoneOn { get; set; }
    public bool Deleted { get; set; }
}

/// <summary>A course's session ticked off (or not) on one day. One per course and day; the newest wins.</summary>
public sealed class SessionCheck : Stamped
{
    public Guid CourseId { get; set; }
    public DateOnly Date { get; set; }
    public bool Done { get; set; }
}

/// <summary>What a new or edited course says.</summary>
public sealed record CourseDetails(string Title, string ShortName, string Monogram, string Color, int LessonsDone,
    int LessonsTotal, string NextLesson, IReadOnlyCollection<DayOfWeek> Days, TimeOnly Time, int Minutes,
    bool ShowInCalendar, bool RemindBefore, DateOnly? TargetDate, IReadOnlyList<CourseModule>? Modules = null,
    string Status = "Active");

public sealed partial class Journal
{
    public const int MaxLessons = 10_000;
    public const int MaxModules = 20;
    public const int MaxStudyMinutes = 24 * 60;
    public const int MaxLessonsPerCourse = 500;

    public static readonly DayOfWeek[] Weekdays =
        [DayOfWeek.Monday, DayOfWeek.Tuesday, DayOfWeek.Wednesday, DayOfWeek.Thursday, DayOfWeek.Friday];

    public static readonly DayOfWeek[] MondayFirst = [.. Weekdays, DayOfWeek.Saturday, DayOfWeek.Sunday];

    public static readonly string[] Statuses = ["Active", "Paused", "Done"];

    /// <summary>Courses not deleted, by title.</summary>
    [JsonIgnore]
    public IEnumerable<Course> LiveCourses => Courses.Where(x => !x.Deleted)
        .OrderBy(x => x.Title, StringComparer.CurrentCultureIgnoreCase).ThenBy(x => x.Id);

    public Course? LiveCourse(Guid id) => Courses.FirstOrDefault(x => x.Id == id && !x.Deleted);

    /// <summary>A course from its title alone: weekdays at 07:00 for 30 minutes, in the next colour.</summary>
    public Course? AddCourse(Change c, string title)
    {
        title = Clip(title, MaxName * 2);
        if (title.Length == 0) return null;
        var shortName = ShortNameOf(title);
        var used = LiveCourses.Select(x => x.Color).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var color = Course.Palette.FirstOrDefault(p => !used.Contains(p)) ?? Course.Palette[LiveCourses.Count() % Course.Palette.Length];
        var course = Stamp(new Course
        {
            Title = title, ShortName = shortName, Monogram = MonogramOf(shortName), Color = color, Added = c.Today,
        }, c);
        Courses.Add(course);
        return course;
    }

    /// <summary>A course with everything said, as the detail panel or a sync gives it.</summary>
    public Course? AddCourse(Change c, CourseDetails details)
    {
        var course = new Course { Added = c.Today };
        if (!Describe(course, details)) return null;
        Courses.Add(Stamp(course, c));
        return course;
    }

    public bool EditCourse(Change c, Guid id, CourseDetails details)
    {
        if (LiveCourse(id) is not { } course) return false;
        if (!Describe(course, details)) return false;
        course.Touch(c);
        RefreshCourse(c, course); // a syllabus keeps the counts it gives
        return true;
    }

    public bool DeleteCourse(Change c, Guid id)
    {
        if (LiveCourse(id) is not { } course) return false;
        (course.Deleted, course.Title, course.NextLesson, course.Modules) = (true, "", "", []);
        course.Touch(c);
        foreach (var lesson in Lessons.Where(l => l.CourseId == id && !l.Deleted))
        {
            lesson.Deleted = true;
            lesson.Touch(c);
        }
        return true;
    }

    /// <summary>Moves the lesson count by <paramref name="delta"/>, within 0 and the total.</summary>
    public bool StepLessons(Change c, Guid id, int delta)
    {
        if (LiveCourse(id) is not { } course || LessonsOf(id).Count > 0) return false; // a syllabus counts itself
        var to = Math.Clamp(course.LessonsDone + delta, 0, course.LessonsTotal > 0 ? course.LessonsTotal : MaxLessons);
        if (to == course.LessonsDone) return false;
        course.LessonsDone = to;
        course.Touch(c);
        return true;
    }

    /// <summary>Changes only the schedule (the day pills, time and minutes of the detail panel).</summary>
    public bool ScheduleCourse(Change c, Guid id, IReadOnlyCollection<DayOfWeek>? days, TimeOnly? time, int? minutes,
        bool? showInCalendar, bool? remindBefore)
    {
        if (LiveCourse(id) is not { } course) return false;
        if (days is not null) course.Days = [.. MondayFirst.Where(days.Contains)];
        if (time is { } t) course.Time = t;
        if (minutes is { } m) course.Minutes = Math.Clamp(m, 5, 600);
        if (showInCalendar is { } show) course.ShowInCalendar = show;
        if (remindBefore is { } remind) course.RemindBefore = remind;
        course.Touch(c);
        return true;
    }

    /// <summary>Minutes studied on a day, in one course (or all courses with null).</summary>
    public int StudyMinutes(DateOnly date, Guid? courseId = null) =>
        Math.Max(0, Study.Where(s => s.Date == date && (courseId is null || s.CourseId == courseId)).Sum(s => s.Minutes));

    /// <summary>
    /// Adds (or takes back) study time today. Taking back can only remove what this device logged
    /// today, never a session from Notion.
    /// </summary>
    public int AddStudy(Change c, Guid courseId, int delta)
    {
        if (LiveCourse(courseId) is null) return 0;
        var today = c.Today;
        var mine = Math.Max(0, Study.Where(s => s.Date == today && s.CourseId == courseId && !s.FromNotion && s.DeviceId == c.DeviceId).Sum(s => s.Minutes));
        delta = Math.Clamp(delta, -mine, MaxStudyMinutes - StudyMinutes(today, courseId));
        if (delta != 0)
            Study.Add(Stamp(new StudyEntry { CourseId = courseId, Date = today, Minutes = delta, Source = "App" }, c));
        return StudyMinutes(today, courseId);
    }

    /// <summary>Ticked by hand, or the day's minutes reached the goal.</summary>
    public bool SessionDone(Course course, DateOnly date) =>
        Sessions.FirstOrDefault(s => s.CourseId == course.Id && s.Date == date)?.Done == true
        || (course.Minutes > 0 && StudyMinutes(date, course.Id) >= course.Minutes);

    public bool ToggleSession(Change c, Guid courseId, DateOnly date)
    {
        if (LiveCourse(courseId) is not { } course) return false;
        var done = !SessionDone(course, date);
        var check = Sessions.FirstOrDefault(s => s.CourseId == courseId && s.Date == date);
        if (check is null)
        {
            check = new SessionCheck { CourseId = courseId, Date = date };
            Sessions.Add(check);
        }
        check.Done = done;
        check.Touch(c);
        return true;
    }

    /// <summary>
    /// Scheduled days in a row whose session was done, ending today or yesterday while today is
    /// still open. Days off the schedule don't break it.
    /// </summary>
    public int CourseStreak(Course course, DateOnly today)
    {
        if (course.Days.Count == 0) return 0;
        var day = course.IsScheduled(today) && !SessionDone(course, today) ? today.AddDays(-1) : today;
        var count = 0;
        for (var i = 0; i < KeepDays; i++, day = day.AddDays(-1))
        {
            if (!course.Days.Contains(day.DayOfWeek)) continue;
            if (!SessionDone(course, day)) break;
            count++;
        }
        return count;
    }

    /// <summary>Days in a row with any study, ending today or yesterday.</summary>
    public int StudyStreak(DateOnly today)
    {
        var day = StudyMinutes(today) > 0 ? today : today.AddDays(-1);
        var count = 0;
        while (count < KeepDays && StudyMinutes(day) > 0)
        {
            count++;
            day = day.AddDays(-1);
        }
        return count;
    }

    /// <summary>
    /// When the course should be finished: its target date, or the lessons left at the pace of the
    /// last 28 days (lessons per scheduled day). Null with no pace yet, or nothing scheduled.
    /// </summary>
    public DateOnly? FinishBy(Course course, DateOnly today)
    {
        if (course.TargetDate is { } target) return target;
        var left = course.LessonsTotal - course.LessonsDone;
        if (course.LessonsTotal <= 0 || left <= 0 || course.Days.Count == 0) return null;
        var from = today.AddDays(-27);
        var lessons = Study.Where(s => s.CourseId == course.Id && s.Date >= from && s.Date <= today).Sum(s => s.Lessons);
        var scheduled = Enumerable.Range(0, 28).Count(i => course.Days.Contains(from.AddDays(i).DayOfWeek));
        if (lessons <= 0 || scheduled == 0) return null;
        var perDay = (double)lessons / scheduled;
        var need = left / perDay;
        var day = today;
        for (var i = 0; i < 3 * 366 && need > 0; i++)
        {
            day = day.AddDays(1);
            if (course.Days.Contains(day.DayOfWeek)) need -= 1;
        }
        return need > 0 ? null : day;
    }

    // ---- the syllabus ----------------------------------------------------------------------

    /// <summary>A course's lessons in order.</summary>
    public IReadOnlyList<CourseLesson> LessonsOf(Guid courseId) =>
        [.. Lessons.Where(l => l.CourseId == courseId && !l.Deleted).OrderBy(l => l.Order).ThenBy(l => l.Title, StringComparer.CurrentCultureIgnoreCase)];

    private CourseLesson? LiveLesson(Guid id) => Lessons.FirstOrDefault(l => l.Id == id && !l.Deleted);

    public bool SetLessonState(Change c, Guid id, LessonState state)
    {
        if (LiveLesson(id) is not { } lesson || lesson.State == state || LiveCourse(lesson.CourseId) is not { } course) return false;
        lesson.State = state;
        lesson.DoneOn = state == LessonState.Done ? lesson.DoneOn ?? c.Today : null;
        lesson.Touch(c);
        RefreshCourse(c, course);
        return true;
    }

    /// <summary>Adds a lesson at the end of its section (or of the course, for a new section).</summary>
    public CourseLesson? AddLesson(Change c, Guid courseId, string section, string title)
    {
        title = Clip(title, MaxName * 2);
        section = Clip(section, MaxName);
        var course = LiveCourse(courseId);
        var lessons = LessonsOf(courseId);
        if (title.Length == 0 || course is null || lessons.Count >= MaxLessonsPerCourse) return null;
        var inSection = lessons.Where(l => l.Section == section).ToList();
        double order;
        if (inSection.Count == 0) order = lessons.Count == 0 ? 1 : lessons[^1].Order + 1;
        else
        {
            // Between the section's last lesson and whatever follows it.
            var last = inSection[^1].Order;
            var next = lessons.FirstOrDefault(l => l.Order > last)?.Order;
            order = next is { } n ? (last + n) / 2 : last + 1;
        }
        var lesson = Stamp(new CourseLesson { CourseId = courseId, Section = section, Title = title, Order = order }, c);
        Lessons.Add(lesson);
        RefreshCourse(c, course);
        return lesson;
    }

    public bool RenameLesson(Change c, Guid id, string title)
    {
        title = Clip(title, MaxName * 2);
        if (title.Length == 0 || LiveLesson(id) is not { } lesson || lesson.Title == title) return false;
        lesson.Title = title;
        lesson.Touch(c);
        if (LiveCourse(lesson.CourseId) is { } course) RefreshCourse(c, course);
        return true;
    }

    public bool DeleteLesson(Change c, Guid id)
    {
        if (LiveLesson(id) is not { } lesson) return false;
        lesson.Deleted = true;
        lesson.Touch(c);
        if (LiveCourse(lesson.CourseId) is { } course) RefreshCourse(c, course);
        return true;
    }

    /// <summary>
    /// Adds a pasted syllabus after the course's lessons. A line starting with # is a section; other
    /// lines are lessons ("- ", "1. " and "[ ]" in front are dropped; "[x]" marks it done).
    /// Returns how many lessons were added.
    /// </summary>
    public int ImportSyllabus(Change c, Guid courseId, string text)
    {
        if (LiveCourse(courseId) is not { } course) return 0;
        var lessons = LessonsOf(courseId);
        var order = lessons.Count == 0 ? 0 : lessons[^1].Order;
        var section = lessons.Count == 0 ? "" : lessons[^1].Section;
        var added = 0;
        foreach (var raw in (text ?? "").Split('\n'))
        {
            var line = raw.Trim();
            if (line.Length == 0) continue;
            if (line.StartsWith('#'))
            {
                section = Clip(line.TrimStart('#'), MaxName);
                continue;
            }
            var done = false;
            line = System.Text.RegularExpressions.Regex.Replace(line, @"^([-*•]\s+|\d+[.)]\s+)", "");
            if (line.StartsWith("[x]", StringComparison.OrdinalIgnoreCase) || line.StartsWith("[ ]", StringComparison.Ordinal))
            {
                done = char.ToLowerInvariant(line[1]) == 'x';
                line = line[3..].Trim();
            }
            line = Clip(line, MaxName * 2);
            if (line.Length == 0 || lessons.Count + added >= MaxLessonsPerCourse) continue;
            Lessons.Add(Stamp(new CourseLesson
            {
                CourseId = courseId, Section = section, Title = line, Order = ++order,
                State = done ? LessonState.Done : LessonState.Todo, DoneOn = done ? c.Today : null,
            }, c));
            added++;
        }
        if (added > 0) RefreshCourse(c, course);
        return added;
    }

    /// <summary>
    /// With a syllabus, the course's lesson counts, next lesson and modules (its sections) follow
    /// the lessons: skipped lessons leave the total. True when that changed the course.
    /// </summary>
    public bool RefreshCourse(Change c, Course course)
    {
        var lessons = LessonsOf(course.Id);
        if (lessons.Count == 0) return false;
        var counted = lessons.Where(l => l.State != LessonState.Skipped).ToList();
        var done = counted.Count(l => l.State == LessonState.Done);
        var next = lessons.FirstOrDefault(l => l.State == LessonState.Todo)?.Title ?? "";
        var modules = lessons.GroupBy(l => l.Section.Length == 0 ? "Lessons" : l.Section)
            .Select(g => new CourseModule
            {
                Name = g.Key,
                Total = g.Count(l => l.State != LessonState.Skipped),
                Done = g.Count(l => l.State == LessonState.Done),
            }).ToList();
        var changed = course.LessonsDone != done || course.LessonsTotal != counted.Count || course.NextLesson != next
            || CourseModule.Format(course.Modules) != CourseModule.Format(modules);
        if (!changed) return false;
        (course.LessonsDone, course.LessonsTotal, course.NextLesson, course.Modules) = (done, counted.Count, next, modules);
        course.Touch(c);
        return true;
    }

    /// <summary>Brings every course in line with its lessons, e.g. after lessons came from Notion.</summary>
    public int RefreshCourses(Change c) => LiveCourses.ToList().Count(course => RefreshCourse(c, course));

    private void RepairLearning()
    {
        Lessons ??= [];
        Lessons.RemoveAll(x => x is null);
        foreach (var l in Lessons) (l.Section, l.Title) = (l.Section ?? "", l.Title ?? "");
        Courses ??= [];
        Study ??= [];
        Sessions ??= [];
        Courses.RemoveAll(x => x is null);
        Study.RemoveAll(x => x is null);
        Sessions.RemoveAll(x => x is null);
        foreach (var x in Courses)
        {
            (x.Title, x.ShortName, x.Monogram, x.Color, x.NextLesson, x.Status) =
                (x.Title ?? "", x.ShortName ?? "", x.Monogram ?? "", x.Color ?? Course.Palette[0], x.NextLesson ?? "", x.Status ?? "Active");
            x.Days ??= [];
            x.Modules ??= [];
            x.Modules.RemoveAll(m => m is null);
            foreach (var m in x.Modules) m.Name ??= "";
        }
        foreach (var s in Study)
            (s.Module, s.Source, s.Title, s.Takeaways, s.NextStep) = (s.Module ?? "", s.Source ?? "App", s.Title ?? "", s.Takeaways ?? "", s.NextStep ?? "");
    }

    private static bool Describe(Course course, CourseDetails d)
    {
        var title = Clip(d.Title, MaxName * 2);
        if (title.Length == 0) return false;
        course.Title = title;
        course.ShortName = Clip(d.ShortName, 24) is { Length: > 0 } s ? s : ShortNameOf(title);
        course.Monogram = Clip(d.Monogram, 2) is { Length: > 0 } mono ? mono : MonogramOf(course.ShortName);
        course.Color = IsColor(d.Color) ? d.Color.ToUpperInvariant() : course.Color;
        course.LessonsTotal = Math.Clamp(d.LessonsTotal, 0, MaxLessons);
        course.LessonsDone = Math.Clamp(d.LessonsDone, 0, course.LessonsTotal > 0 ? course.LessonsTotal : MaxLessons);
        course.NextLesson = Clip(d.NextLesson, MaxName * 2);
        course.Days = [.. MondayFirst.Where(d.Days.Contains)];
        course.Time = d.Time;
        course.Minutes = Math.Clamp(d.Minutes, 5, 600);
        course.ShowInCalendar = d.ShowInCalendar;
        course.RemindBefore = d.RemindBefore;
        course.TargetDate = d.TargetDate;
        course.Status = Statuses.Contains(d.Status) ? d.Status : "Active";
        if (d.Modules is not null) course.Modules = [.. d.Modules.Take(MaxModules)];
        return true;
    }

    /// <summary>"#RRGGBB".</summary>
    public static bool IsColor(string? text) =>
        text is { Length: 7 } && text[0] == '#' && text.Skip(1).All(char.IsAsciiHexDigit);

    /// <summary>The title when short, otherwise its first word.</summary>
    public static string ShortNameOf(string title)
    {
        title = title.Trim();
        if (title.Length <= 14) return title;
        var first = title.Split(' ', StringSplitOptions.RemoveEmptyEntries)[0];
        return first.Length <= 24 ? first : first[..24];
    }

    public static string MonogramOf(string name)
    {
        var letters = new string([.. name.Where(char.IsLetterOrDigit).Take(2)]);
        return letters.Length == 0 ? "?" : char.ToUpperInvariant(letters[0]) + letters[1..].ToLowerInvariant();
    }
}

/// <summary>A course session Chaathan should walk in for: <see cref="Late"/> is the nudge after it started.</summary>
public sealed record SessionReminder(Course Course, DateTime At, bool Late)
{
    public const int MinutesBefore = 10;
    public const int MinutesAfter = 15;

    /// <summary>The reminder's id, the same for one course all day, so a waiting bubble isn't stacked.</summary>
    public string Id => "course:" + Course.Id;

    /// <summary>"Time for MongoDB: Aggregation pipeline (30 min)".</summary>
    public string Message => Late
        ? $"{Course.ShortName} started {MinutesAfter} minutes ago{(Course.NextLesson.Length > 0 ? $": {Course.NextLesson}" : "")}. Still on?"
        : $"Time for {Course.ShortName}{(Course.NextLesson.Length > 0 ? $": {Course.NextLesson}" : "")} ({Course.Minutes} min)";
}

/// <summary>
/// When to remind about course sessions: 10 minutes before each scheduled session of a course with
/// Remind before on, and once more 15 minutes after it started if it still isn't done.
/// </summary>
public static class SessionReminders
{
    /// <summary>The reminders whose time falls after <paramref name="since"/> and at or before
    /// <paramref name="now"/>. A gap longer than an hour (the PC slept) only looks at the last hour.</summary>
    public static IReadOnlyList<SessionReminder> Due(Journal journal, DateTime since, DateTime now)
    {
        if (now <= since) return [];
        if (now - since > TimeSpan.FromHours(1)) since = now.AddHours(-1);
        var due = new List<SessionReminder>();
        foreach (var course in journal.LiveCourses.Where(c => c.RemindBefore))
            foreach (var day in new[] { DateOnly.FromDateTime(since), DateOnly.FromDateTime(now) }.Distinct())
            {
                if (!course.IsScheduled(day) || journal.SessionDone(course, day)) continue;
                var start = day.ToDateTime(course.Time);
                var before = start.AddMinutes(-SessionReminder.MinutesBefore);
                var after = start.AddMinutes(SessionReminder.MinutesAfter);
                if (before > since && before <= now) due.Add(new SessionReminder(course, before, false));
                else if (after > since && after <= now) due.Add(new SessionReminder(course, after, true));
            }
        return [.. due.OrderBy(r => r.At)];
    }
}
