using System.Text.Json.Serialization;

namespace Chaathan.Core;

/// <summary>Work or personal: which side of the week a project's time counts on.</summary>
public enum ProjectKind { Work, Personal }

/// <summary>
/// A project time is spent on, with an optional block on the calendar. Deleted ones stay as a
/// marker for merging, like courses.
/// </summary>
public sealed class Project : Stamped
{
    /// <summary>The colours new projects take, in order.</summary>
    public static readonly string[] Palette = ["#5B8DEF", "#4FC3B5", "#F5C04A", "#FF6B9A", "#B48CFF", "#FF8A3D"];

    public string Name { get; set; } = "";
    public ProjectKind Kind { get; set; } = ProjectKind.Work;
    public string Color { get; set; } = Palette[0];
    public string Description { get; set; } = "";
    /// <summary>Active, Paused or Done.</summary>
    public string Status { get; set; } = "Active";
    /// <summary>Hours a week you mean to give it; 0 for no target.</summary>
    public double WeeklyHours { get; set; }
    public DateOnly? Deadline { get; set; }
    /// <summary>Its own daily working time, set together with <see cref="WorkEnd"/>; null follows the usual working hours.</summary>
    public TimeOnly? WorkStart { get; set; }
    public TimeOnly? WorkEnd { get; set; }
    /// <summary>The days its block is on the calendar.</summary>
    public List<DayOfWeek> Days { get; set; } = [];
    /// <summary>When its block starts; null keeps it off the calendar.</summary>
    public TimeOnly? Time { get; set; }
    /// <summary>How long the calendar block is.</summary>
    public int Minutes { get; set; } = 60;
    public DateOnly Added { get; set; }
    public bool Deleted { get; set; }

    /// <summary>Hours in its own working day; 0 when it has none.</summary>
    [JsonIgnore]
    public double HoursPerDay => WorkStart is { } from && WorkEnd is { } to && to > from ? Math.Round((to - from).TotalHours, 2) : 0;

    [JsonIgnore]
    public bool IsActive => !Deleted && Status == "Active";

    /// <summary>Whether its block is on the calendar that day.</summary>
    public bool IsScheduled(DateOnly day) => IsActive && Time is not null && Days.Contains(day.DayOfWeek);
}

/// <summary>Time spent on a project on one day. Minutes add up per project and day, so devices add up.</summary>
public sealed class WorkEntry : Stamped
{
    public Guid ProjectId { get; set; }
    public DateOnly Date { get; set; }
    public int Minutes { get; set; }
    /// <summary>What was done, when said.</summary>
    public string Note { get; set; } = "";
    /// <summary>When the timer started it; null for time added by hand.</summary>
    public TimeOnly? Start { get; set; }
}

/// <summary>The one timer: which project it runs for and since when (UTC). Newest wins in a merge.</summary>
public sealed class WorkTimer : Stamped
{
    public Guid? ProjectId { get; set; }
    public DateTime? StartedAt { get; set; }

    [JsonIgnore]
    public bool Running => ProjectId is not null && StartedAt is not null;
}

/// <summary>The working day: when it starts and ends, and on which days. Newest wins in a merge.</summary>
public sealed class WorkHours : Stamped
{
    public TimeOnly Start { get; set; } = new(9, 0);
    public TimeOnly End { get; set; } = new(17, 30);
    public List<DayOfWeek> Days { get; set; } = [.. Journal.Weekdays];

    /// <summary>Hours in one working day.</summary>
    [JsonIgnore]
    public double HoursPerDay => End > Start ? Math.Round((End - Start).TotalHours, 2) : 0;

    public bool IsWorkday(DateOnly day) => Days.Contains(day.DayOfWeek);
}

/// <summary>What a new or edited project says.</summary>
public sealed record ProjectDetails(string Name, ProjectKind Kind, string Color, string Description, string Status,
    double WeeklyHours, DateOnly? Deadline, TimeOnly? WorkStart = null, TimeOnly? WorkEnd = null);

public sealed partial class Journal
{
    public const int MaxWorkMinutes = 24 * 60;
    public const double MaxWeeklyHours = 100;

    internal static readonly Guid DefaultTimerId = new("6d1b6a4e-2f0c-4a35-9b37-0a6f5f0c8a03");
    internal static readonly Guid DefaultWorkHoursId = new("6d1b6a4e-2f0c-4a35-9b37-0a6f5f0c8a04");

    public List<Project> Projects { get; set; } = [];
    public List<WorkEntry> Work { get; set; } = [];
    public WorkTimer Timer { get; set; } = new() { Id = DefaultTimerId };
    public WorkHours WorkHours { get; set; } = new() { Id = DefaultWorkHoursId };

    /// <summary>Projects not deleted: active ones first, then by name.</summary>
    [JsonIgnore]
    public IEnumerable<Project> LiveProjects => Projects.Where(p => !p.Deleted)
        .OrderBy(p => p.Status == "Active" ? 0 : p.Status == "Paused" ? 1 : 2)
        .ThenBy(p => p.Name, StringComparer.CurrentCultureIgnoreCase).ThenBy(p => p.Id);

    public Project? LiveProject(Guid id) => Projects.FirstOrDefault(p => p.Id == id && !p.Deleted);

    /// <summary>A project from its name alone, in the next colour free.</summary>
    public Project? AddProject(Change c, string name, ProjectKind kind = ProjectKind.Work)
    {
        name = Clip(name, MaxName);
        if (name.Length == 0) return null;
        var used = LiveProjects.Select(p => p.Color).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var color = Project.Palette.FirstOrDefault(p => !used.Contains(p)) ?? Project.Palette[LiveProjects.Count() % Project.Palette.Length];
        var project = Stamp(new Project { Name = name, Kind = kind, Color = color, Added = c.Today }, c);
        Projects.Add(project);
        return project;
    }

    public bool EditProject(Change c, Guid id, ProjectDetails d)
    {
        var name = Clip(d.Name, MaxName);
        if (name.Length == 0 || LiveProject(id) is not { } p) return false;
        // Both ends or neither, the end after the start.
        if (d.WorkStart is null != d.WorkEnd is null || d.WorkEnd <= d.WorkStart) return false;
        p.Name = name;
        p.Kind = d.Kind;
        if (IsColor(d.Color)) p.Color = d.Color.ToUpperInvariant();
        p.Description = Clip(d.Description, MaxText);
        p.Status = Statuses.Contains(d.Status) ? d.Status : p.Status;
        p.WeeklyHours = Math.Round(Math.Clamp(d.WeeklyHours, 0, MaxWeeklyHours) * 2) / 2;
        p.Deadline = d.Deadline;
        (p.WorkStart, p.WorkEnd) = (d.WorkStart, d.WorkEnd);
        p.Touch(c);
        return true;
    }

    /// <summary>Changes only the calendar block: its days, start (null takes it off) and length.</summary>
    public bool ScheduleProject(Change c, Guid id, IReadOnlyCollection<DayOfWeek>? days, TimeOnly? time, bool clearTime, int? minutes)
    {
        if (LiveProject(id) is not { } p) return false;
        if (days is not null) p.Days = [.. MondayFirst.Where(days.Contains)];
        if (clearTime) p.Time = null;
        else if (time is { } t) p.Time = t;
        if (minutes is { } m) p.Minutes = Math.Clamp(m, 15, 600);
        p.Touch(c);
        return true;
    }

    /// <summary>Deletes the project, stops its timer and lets its notes go back to being plain notes.</summary>
    public bool DeleteProject(Change c, Guid id)
    {
        if (LiveProject(id) is not { } p) return false;
        (p.Deleted, p.Name, p.Description) = (true, "", "");
        p.Touch(c);
        ReleaseDeletedProjects(c);
        return true;
    }

    /// <summary>Stops the timer and unlinks the notes of deleted projects, also those deleted elsewhere.</summary>
    public void ReleaseDeletedProjects(Change c)
    {
        var deleted = Projects.Where(p => p.Deleted).Select(p => p.Id).ToHashSet();
        if (Timer.ProjectId is { } running && deleted.Contains(running)) StopTimer(c);
        foreach (var note in Notes.Where(n => n.ProjectId is { } id && deleted.Contains(id)))
        {
            note.ProjectId = null;
            note.Touch(c);
        }
    }

    /// <summary>Minutes spent on a day, on one project (or all projects with null).</summary>
    public int WorkMinutes(DateOnly date, Guid? projectId = null) =>
        Math.Max(0, Work.Where(w => w.Date == date && (projectId is null || w.ProjectId == projectId)).Sum(w => w.Minutes));

    /// <summary>Minutes spent on a day on live projects of one kind.</summary>
    public int WorkMinutes(DateOnly date, ProjectKind kind)
    {
        var ids = Projects.Where(p => !p.Deleted && p.Kind == kind).Select(p => p.Id).ToHashSet();
        return Math.Max(0, Work.Where(w => w.Date == date && ids.Contains(w.ProjectId)).Sum(w => w.Minutes));
    }

    /// <summary>How far back time can be logged by hand.</summary>
    public const int MaxLogDaysBack = 30;

    /// <summary>
    /// Adds (or takes back) time, today or on one of the <see cref="MaxLogDaysBack"/> days before.
    /// Taking back can only remove what this device logged today, so another device's time is never
    /// undone from here. Returns the day's minutes on the project.
    /// </summary>
    public int LogWork(Change c, Guid projectId, int delta, string note = "", DateOnly? date = null, TimeOnly? start = null)
    {
        var day = date ?? c.Today;
        if (LiveProject(projectId) is null || day > c.Today || day < c.Today.AddDays(-MaxLogDaysBack)) return 0;
        var mine = day != c.Today ? 0
            : Math.Max(0, Work.Where(w => w.Date == day && w.ProjectId == projectId && w.DeviceId == c.DeviceId).Sum(w => w.Minutes));
        delta = Math.Clamp(delta, -mine, MaxWorkMinutes - WorkMinutes(day, projectId));
        if (delta != 0)
            Work.Add(Stamp(new WorkEntry { ProjectId = projectId, Date = day, Minutes = delta, Note = Clip(note, MaxText), Start = delta > 0 ? start : null }, c));
        return WorkMinutes(day, projectId);
    }

    /// <summary>Starts the timer on a project; one already running is stopped and its time logged.</summary>
    public bool StartTimer(Change c, Guid projectId)
    {
        if (LiveProject(projectId) is null || Timer.ProjectId == projectId && Timer.Running) return false;
        StopTimer(c);
        (Timer.ProjectId, Timer.StartedAt) = (projectId, c.Utc);
        Timer.Touch(c);
        return true;
    }

    /// <summary>Stops the timer and logs its time on the day it started. Under a minute logs nothing.
    /// Returns the minutes logged.</summary>
    public int StopTimer(Change c)
    {
        if (!Timer.Running) return 0;
        var (id, started) = (Timer.ProjectId!.Value, Timer.StartedAt!.Value);
        (Timer.ProjectId, Timer.StartedAt) = (null, null);
        Timer.Touch(c);
        var minutes = (int)Math.Clamp(Math.Floor((c.Utc - started).TotalMinutes), 0, MaxWorkMinutes);
        if (minutes < 1 || LiveProject(id) is null) return 0;
        var local = started.ToLocalTime();
        var day = DateOnly.FromDateTime(local);
        minutes = Math.Min(minutes, MaxWorkMinutes - WorkMinutes(day, id));
        if (minutes <= 0) return 0;
        Work.Add(Stamp(new WorkEntry { ProjectId = id, Date = day, Minutes = minutes, Start = TimeOnly.FromDateTime(local) }, c));
        return minutes;
    }

    /// <summary>Minutes on the running timer, or 0.</summary>
    public int TimerMinutes(DateTime utcNow) =>
        Timer.Running ? (int)Math.Clamp(Math.Floor((utcNow - Timer.StartedAt!.Value).TotalMinutes), 0, MaxWorkMinutes) : 0;

    public bool SetWorkHours(Change c, TimeOnly? start, TimeOnly? end, IReadOnlyCollection<DayOfWeek>? days)
    {
        var (from, to) = (start ?? WorkHours.Start, end ?? WorkHours.End);
        if (to <= from) return false;
        WorkHours.Start = from;
        WorkHours.End = to;
        if (days is not null) WorkHours.Days = [.. MondayFirst.Where(days.Contains)];
        WorkHours.Touch(c);
        return true;
    }

    /// <summary>Links a note to a project, or unlinks it with null.</summary>
    public bool SetNoteProject(Change c, Guid noteId, Guid? projectId)
    {
        if (LiveNotes.FirstOrDefault(n => n.Id == noteId) is not { } note || note.ProjectId == projectId) return false;
        if (projectId is { } p && LiveProject(p) is null) return false;
        note.ProjectId = projectId;
        note.Touch(c);
        return true;
    }

    private void RepairProjects()
    {
        Projects ??= [];
        Work ??= [];
        Projects.RemoveAll(p => p is null);
        Work.RemoveAll(w => w is null);
        foreach (var p in Projects)
        {
            (p.Name, p.Color, p.Description, p.Status) = (p.Name ?? "", IsColor(p.Color) ? p.Color : Project.Palette[0], p.Description ?? "", p.Status ?? "Active");
            p.Days ??= [];
            if (p.HoursPerDay <= 0) (p.WorkStart, p.WorkEnd) = (null, null);
        }
        foreach (var w in Work) w.Note ??= "";
        Timer ??= new WorkTimer { Id = DefaultTimerId };
        WorkHours ??= new WorkHours { Id = DefaultWorkHoursId };
        WorkHours.Days ??= [.. Weekdays];
    }
}
