using System.Globalization;

namespace Chaathan.Core;

/// <param name="Days">Days of the week it is on, as the page counts them: 0 = Sunday … 6 = Saturday.</param>
/// <param name="FinishBy">"Jan 18", or "—" when it can't be told yet.</param>
public sealed record CourseView(string Id, string Title, string ShortName, string Monogram, string Color,
    int LessonsDone, int LessonsTotal, int Percent, string NextLesson, string Schedule, string Time, int Minutes,
    IReadOnlyList<int> Days, bool ShowInCalendar, bool RemindBefore, string Status, string? TargetDate,
    bool ScheduledToday, bool DoneToday, int MinutesToday, int Streak, IReadOnlyList<DayValue> Week, int WeekMinutes,
    int TotalMinutes, string FinishBy, IReadOnlyList<ModuleView> Modules, string ModulesText,
    IReadOnlyList<DayValue> Last14, IReadOnlyList<StudyView> Recent,
    IReadOnlyList<SectionView>? Syllabus = null, int Skipped = 0);

/// <summary>A heading of the syllabus and its lessons, in order.</summary>
public sealed record SectionView(string Name, int Done, int Total, int Skipped, IReadOnlyList<LessonView> Lessons);

/// <param name="State">todo, done or skipped.</param>
/// <param name="IsNext">The first lesson still to do in the course.</param>
public sealed record LessonView(string Id, string Title, string State, string? DoneOn, bool IsNext);

public sealed record ModuleView(string Name, int Done, int Total, int Minutes);

/// <summary>A session from the Notion Learning Log (or typed in), for the detail panel.</summary>
/// <param name="Time">"07:05–07:45" when the log says when it ran.</param>
public sealed record StudyView(string Date, string Source, string Title, string Takeaways, int Minutes, int Lessons,
    int? Confidence, string? PageId, string? Time = null);

/// <param name="Status">done, next, later or missed.</param>
public sealed record SessionView(string CourseId, string Time, string Status);

/// <param name="Level">0 nothing, 1-4 a little to a lot; -1 a day still to come.</param>
public sealed record StudyDay(string Date, int Minutes, int Level, bool IsToday);

public sealed record StudyWeek(string Label, IReadOnlyList<StudyDay> Days);

/// <summary>The Knowledge tab: courses, today's sessions and the study streak.</summary>
/// <param name="Courses">Today's sessions first, by time, then the rest by time and title.</param>
/// <param name="NotToday">Courses with no session today, e.g. "WPF is on weekends only".</param>
/// <param name="FocusId">The course the focus card opens on: the next one due today.</param>
public sealed record KnowledgeView(string TodayLabel, int Scheduled, int Done, int MinutesToday, int GoalToday,
    IReadOnlyList<CourseView> Courses, IReadOnlyList<SessionView> Sessions, IReadOnlyList<string> NotToday,
    string? FocusId, int Streak, double WeekHours, double TotalHours, IReadOnlyList<StudyWeek> Weeks,
    bool InCalendar, IReadOnlyList<string> Palette);

public sealed partial record DashboardSnapshot
{
    public static KnowledgeView BuildKnowledge(Journal j, DateTime now, bool inCalendar = true)
    {
        var inv = CultureInfo.InvariantCulture;
        var today = DateOnly.FromDateTime(now);
        var live = j.LiveCourses.ToList();
        var todays = live.Where(c => c.IsScheduled(today)).OrderBy(c => c.Time).ThenBy(c => c.Title, StringComparer.CurrentCultureIgnoreCase).ToList();

        // Up next: the first session not done that started at most an hour ago; earlier ones were missed.
        var sessions = new List<SessionView>();
        var nextGiven = false;
        var late = TimeOnly.FromDateTime(now).AddHours(-1);
        var lateIsYesterday = now.TimeOfDay < TimeSpan.FromHours(1);
        foreach (var c in todays)
        {
            string status;
            if (j.SessionDone(c, today)) status = "done";
            else if (c.Time >= late || lateIsYesterday) { status = nextGiven ? "later" : "next"; nextGiven = true; }
            else status = "missed";
            sessions.Add(new SessionView(c.Id.ToString(), c.Time.ToString("HH:mm", inv), status));
        }

        var ordered = todays.Concat(live.Where(c => !todays.Contains(c)).OrderBy(c => c.Time).ThenBy(c => c.Title, StringComparer.CurrentCultureIgnoreCase)).ToList();
        var notToday = live.Where(c => c.IsActive && !todays.Contains(c))
            .Select(c => c.Days.Count == 0 ? $"{c.ShortName} has no days set" : $"{c.ShortName} is on {c.ScheduleLabel.ToLowerInvariant() switch { "weekdays" => "weekdays", "weekends" => "weekends", _ => c.ScheduleLabel }} only")
            .ToList();
        var focus = sessions.FirstOrDefault(s => s.Status == "next")?.CourseId ?? sessions.FirstOrDefault()?.CourseId ?? ordered.FirstOrDefault()?.Id.ToString();

        // Five weeks, Monday first, the last one holding today.
        var weeks = new List<StudyWeek>();
        var firstMonday = Journal.WeekStart(today).AddDays(-28);
        for (var w = 0; w < 5; w++)
        {
            var monday = firstMonday.AddDays(7 * w);
            weeks.Add(new StudyWeek(monday.ToString("MMM d", inv), [.. Enumerable.Range(0, 7).Select(i =>
            {
                var d = monday.AddDays(i);
                var minutes = j.StudyMinutes(d);
                return new StudyDay(d.ToString("yyyy-MM-dd", inv), minutes, d > today ? -1 : StudyLevel(minutes), d == today);
            })]));
        }

        var weekMinutes = Enumerable.Range(0, 7).Sum(i => j.StudyMinutes(today.AddDays(-i)));
        var total = Math.Max(0, j.Study.Sum(s => s.Minutes));

        return new KnowledgeView(
            "TODAY · " + today.ToString("ddd d", inv).ToUpperInvariant(),
            todays.Count, sessions.Count(s => s.Status == "done"),
            todays.Sum(c => j.StudyMinutes(today, c.Id)), todays.Sum(c => c.Minutes),
            [.. ordered.Select(c => CourseOf(j, c, today))], sessions, notToday, focus,
            j.StudyStreak(today), Math.Round(weekMinutes / 60.0, 1), Math.Round(total / 60.0, 1), weeks, inCalendar, Course.Palette);
    }

    /// <summary>A day's study as one of 5 shades: none, under 40, under 80, under 120 minutes, or more.</summary>
    public static int StudyLevel(int minutes) => minutes switch { <= 0 => 0, < 40 => 1, < 80 => 2, < 120 => 3, _ => 4 };

    private static CourseView CourseOf(Journal j, Course c, DateOnly today)
    {
        var inv = CultureInfo.InvariantCulture;
        var mine = j.Study.Where(s => s.CourseId == c.Id).ToList();
        var week = Enumerable.Range(0, 7).Select(i => today.AddDays(i - 6))
            .Select(d => new DayValue(d.ToString("yyyy-MM-dd", inv), d.ToString("ddd", inv)[..1], j.StudyMinutes(d, c.Id), d == today)).ToList();
        var last14 = Enumerable.Range(0, 14).Select(i => today.AddDays(i - 13))
            .Select(d => new DayValue(d.ToString("yyyy-MM-dd", inv), d.ToString("MMM d", inv), j.StudyMinutes(d, c.Id), d == today)).ToList();

        // Time by module: the course's own modules, then whatever the log named otherwise, as "Other".
        var byModule = mine.GroupBy(s => c.Modules.FirstOrDefault(m => string.Equals(m.Name, s.Module.Trim(), StringComparison.OrdinalIgnoreCase))?.Name ?? "Other")
            .ToDictionary(g => g.Key, g => Math.Max(0, g.Sum(s => s.Minutes)));
        var modules = c.Modules.Select(m => new ModuleView(m.Name, m.Done, m.Total, byModule.GetValueOrDefault(m.Name))).ToList();
        if (byModule.GetValueOrDefault("Other") > 0 && c.Modules.All(m => m.Name != "Other"))
            modules.Add(new ModuleView("Other", 0, 0, byModule["Other"]));

        var recent = mine.Where(s => s.FromNotion || s.Title.Length > 0)
            .OrderByDescending(s => s.Date).ThenByDescending(s => s.UpdatedAt).Take(8)
            .Select(s => new StudyView(s.Date.ToString(s.Date.Year == today.Year ? "MMM d" : "MMM d, yyyy", inv), s.Source,
                s.Title, s.Takeaways, Math.Max(0, s.Minutes), s.Lessons, s.Confidence, s.PageId,
                s.Start is { } from ? from.ToString("HH:mm", inv) + (s.End is { } to ? "–" + to.ToString("HH:mm", inv) : "") : null))
            .ToList();

        var finish = j.FinishBy(c, today);
        var lessons = j.LessonsOf(c.Id);
        var nextId = lessons.FirstOrDefault(l => l.State == LessonState.Todo)?.Id;
        var syllabus = lessons.GroupBy(l => l.Section.Length == 0 ? "Lessons" : l.Section)
            .Select(g => new SectionView(g.Key, g.Count(l => l.State == LessonState.Done), g.Count(l => l.State != LessonState.Skipped),
                g.Count(l => l.State == LessonState.Skipped),
                [.. g.Select(l => new LessonView(l.Id.ToString(), l.Title, l.State.ToString().ToLowerInvariant(),
                    l.DoneOn?.ToString(l.DoneOn.Value.Year == today.Year ? "MMM d" : "MMM d, yyyy", inv), l.Id == nextId))]))
            .ToList();
        return new CourseView(c.Id.ToString(), c.Title, c.ShortName, c.Monogram, c.Color, c.LessonsDone, c.LessonsTotal, c.Percent,
            c.NextLesson, c.ScheduleLabel, c.Time.ToString("HH:mm", inv), c.Minutes, [.. c.Days.Select(d => (int)d)],
            c.ShowInCalendar, c.RemindBefore, c.Status, c.TargetDate?.ToString("yyyy-MM-dd", inv),
            c.IsScheduled(today), j.SessionDone(c, today), j.StudyMinutes(today, c.Id), j.CourseStreak(c, today),
            week, week.Sum(d => (int)d.Value), Math.Max(0, mine.Sum(s => s.Minutes)),
            finish?.ToString(finish.Value.Year == today.Year ? "MMM d" : "MMM d, yyyy", inv) ?? "—",
            modules, CourseModule.Format(c.Modules), last14, recent, syllabus, lessons.Count(l => l.State == LessonState.Skipped));
    }
}
