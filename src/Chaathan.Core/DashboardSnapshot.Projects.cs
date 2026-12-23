using System.Globalization;

namespace Chaathan.Core;

/// <param name="Kind">work or personal.</param>
/// <param name="Days">Days its calendar block is on, as the page counts them: 0 = Sunday … 6 = Saturday.</param>
/// <param name="Time">"HH:mm" when it has a block on the calendar.</param>
/// <param name="WeekMinutes">This calendar week (Monday on), the running timer included.</param>
/// <param name="DaysLeft">Days to the deadline, negative once it has passed.</param>
public sealed record ProjectView(string Id, string Name, string Kind, string Color, string Description, string Status,
    double WeeklyHours, string? Deadline, string? DeadlineText, int? DaysLeft,
    IReadOnlyList<int> Days, string? Time, int Minutes, string Schedule,
    int MinutesToday, int WeekMinutes, int TotalMinutes, IReadOnlyList<DayValue> Week,
    IReadOnlyList<NoteView> Notes, int OpenNotes, IReadOnlyList<WorkLogView> Recent, bool Running);

public sealed record WorkLogView(string Date, int Minutes, string Note, string? Start);

/// <param name="Started">"HH:mm", local.</param>
public sealed record TimerView(string ProjectId, string Started, int Minutes);

/// <param name="DayPercent">How much of today's working day has gone, 0-100.</param>
/// <param name="InHours">Now is inside today's working hours.</param>
public sealed record WorkHoursView(string Start, string End, IReadOnlyList<int> Days, double HoursPerDay, double WeekHours,
    bool WorkdayToday, int DayPercent, bool InHours);

/// <summary>One day's time, in minutes, by where it went.</summary>
public sealed record TimeDayView(string Date, string Day, int Work, int Personal, int Learning, bool IsToday, bool IsFuture);

/// <summary>The Projects tab: projects, the timer, the working day and where the week's time went.</summary>
/// <param name="CalendarShows">One of <paramref name="CalendarChoices"/>: what the Week calendar adds to meetings.</param>
public sealed record ProjectsView(IReadOnlyList<ProjectView> Projects, TimerView? Timer, WorkHoursView Hours,
    int WorkToday, int PersonalToday, int LearningToday, IReadOnlyList<TimeDayView> Week,
    int WorkWeek, int PersonalWeek, int LearningWeek, string CalendarShows, IReadOnlyList<string> CalendarChoices,
    IReadOnlyList<string> Palette);

public sealed record DayProjectView(string Name, string Color, int Minutes);

public sealed partial record DashboardSnapshot
{
    public static ProjectsView BuildProjects(Journal j, DateTime now, string calendarShows)
    {
        var inv = CultureInfo.InvariantCulture;
        var today = DateOnly.FromDateTime(now);
        var monday = Journal.WeekStart(today);
        var utc = now.Kind == DateTimeKind.Utc ? now : DateTime.SpecifyKind(now, DateTimeKind.Local).ToUniversalTime();

        // The running timer counts on the day it started, as it will once it stops.
        var timer = j.Timer;
        var running = timer.Running && j.LiveProject(timer.ProjectId!.Value) is not null ? timer : null;
        var runningDay = running is null ? (DateOnly?)null : DateOnly.FromDateTime(running.StartedAt!.Value.ToLocalTime());
        var runningMinutes = running is null ? 0 : j.TimerMinutes(utc);
        int Spent(Guid id, DateOnly d) => j.WorkMinutes(d, id) + (running?.ProjectId == id && runningDay == d ? runningMinutes : 0);

        var live = j.LiveProjects.ToList();
        int KindOn(DateOnly d, ProjectKind kind) => live.Where(p => p.Kind == kind).Sum(p => Spent(p.Id, d));

        var weekDays = Enumerable.Range(0, 7).Select(i => monday.AddDays(i)).ToList();
        var projects = live.Select(p =>
        {
            var week = weekDays.Select(d => new DayValue(d.ToString("yyyy-MM-dd", inv), d.ToString("ddd", inv)[..1], Spent(p.Id, d), d == today)).ToList();
            var notes = j.LiveNotes.Where(n => n.ProjectId == p.Id)
                .OrderBy(n => n.Done).ThenByDescending(n => n.Done ? n.DoneAt ?? n.Created : DateTime.MinValue).ThenBy(n => n.Created)
                .Select(n => new NoteView(n.Id.ToString(), n.Text, n.Done, p.Id.ToString(), p.Name, p.Color)).ToList();
            var recent = j.Work.Where(w => w.ProjectId == p.Id && w.Minutes > 0)
                .OrderByDescending(w => w.Date).ThenByDescending(w => w.UpdatedAt).Take(8)
                .Select(w => new WorkLogView(w.Date == today ? "Today" : w.Date.ToString(w.Date.Year == today.Year ? "ddd MMM d" : "MMM d, yyyy", inv),
                    w.Minutes, w.Note, w.Start?.ToString("HH:mm", inv)))
                .ToList();
            var total = Math.Max(0, j.Work.Where(w => w.ProjectId == p.Id).Sum(w => w.Minutes)) + (running?.ProjectId == p.Id ? runningMinutes : 0);
            return new ProjectView(p.Id.ToString(), p.Name, p.Kind == ProjectKind.Personal ? "personal" : "work", p.Color, p.Description, p.Status,
                p.WeeklyHours, p.Deadline?.ToString("yyyy-MM-dd", inv),
                p.Deadline?.ToString(p.Deadline.Value.Year == today.Year ? "MMM d" : "MMM d, yyyy", inv),
                p.Deadline is { } dl ? dl.DayNumber - today.DayNumber : null,
                [.. p.Days.Select(d => (int)d)], p.Time?.ToString("HH:mm", inv), p.Minutes,
                p.Time is null ? "Not on the calendar" : $"{Course.LabelFor(p.Days)} at {p.Time.Value.ToString("HH:mm", inv)}",
                Spent(p.Id, today), week.Sum(d => (int)d.Value), total, week, notes, notes.Count(n => !n.Done), recent,
                running?.ProjectId == p.Id);
        }).ToList();

        var hours = j.WorkHours;
        var workday = hours.IsWorkday(today);
        var nowTime = TimeOnly.FromDateTime(now);
        var span = (hours.End - hours.Start).TotalMinutes;
        var gone = !workday || span <= 0 ? 0 : (int)Math.Clamp(Math.Round((nowTime - hours.Start).TotalMinutes / span * 100), 0, 100);
        if (workday && nowTime < hours.Start) gone = 0; // TimeOnly subtraction wraps: before the start is 0, not most of it
        var hoursView = new WorkHoursView(hours.Start.ToString("HH:mm", inv), hours.End.ToString("HH:mm", inv),
            [.. hours.Days.Select(d => (int)d)], hours.HoursPerDay, Math.Round(hours.HoursPerDay * hours.Days.Count, 1),
            workday, gone, workday && nowTime >= hours.Start && nowTime < hours.End);

        var days = weekDays.Select(d => new TimeDayView(d.ToString("yyyy-MM-dd", inv), d.ToString("ddd", inv),
            KindOn(d, ProjectKind.Work), KindOn(d, ProjectKind.Personal), j.StudyMinutes(d), d == today, d > today)).ToList();

        return new ProjectsView(projects,
            running is null ? null : new TimerView(running.ProjectId!.Value.ToString(), running.StartedAt!.Value.ToLocalTime().ToString("HH:mm", inv), runningMinutes),
            hoursView, KindOn(today, ProjectKind.Work), KindOn(today, ProjectKind.Personal), j.StudyMinutes(today), days,
            days.Sum(d => d.Work), days.Sum(d => d.Personal), days.Sum(d => d.Learning),
            WidgetCatalog.CalendarChoices.Contains(calendarShows) ? calendarShows : WidgetCatalog.CalendarAll,
            WidgetCatalog.CalendarChoices, Project.Palette);
    }

    /// <summary>A day's time per project, for the day panel.</summary>
    private static IReadOnlyList<DayProjectView> DayProjects(Journal j, DateOnly day) =>
        [.. j.LiveProjects.Select(p => new DayProjectView(p.Name, p.Color, j.WorkMinutes(day, p.Id))).Where(p => p.Minutes > 0)];
}
