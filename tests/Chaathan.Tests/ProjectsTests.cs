using System.Text.Json;
using Chaathan.Core;
using Xunit;

namespace Chaathan.Tests;

public sealed class ProjectsTests
{
    // Wednesday, December 23 2026, mid-morning.
    private static readonly DateTime Now = new(2026, 12, 23, 10, 30, 0, DateTimeKind.Local);
    private static readonly DateOnly Today = DateOnly.FromDateTime(Now);

    private static Change At(DateTime when, string device = "pc1") => new(device, when);

    private static CommandResult Send(Journal j, DashboardSettings s, object message, DateTime? when = null) =>
        DashboardCommands.Apply(JsonSerializer.Serialize(message), j, s, At(when ?? Now));

    // ---- projects ------------------------------------------------------------------------------

    [Fact]
    public void New_projects_take_the_next_free_colour_and_need_a_name()
    {
        var j = new Journal();
        var a = j.AddProject(At(Now), "Payments API")!;
        var b = j.AddProject(At(Now), "Garden shed", ProjectKind.Personal)!;
        Assert.Null(j.AddProject(At(Now), "   "));
        Assert.Equal(Project.Palette[0], a.Color);
        Assert.Equal(Project.Palette[1], b.Color);
        Assert.Equal(ProjectKind.Personal, b.Kind);
        Assert.Equal(Today, a.Added);
    }

    [Fact]
    public void Logged_time_adds_up_and_only_this_devices_time_can_be_taken_back()
    {
        var j = new Journal();
        var p = j.AddProject(At(Now), "Payments API")!;
        j.LogWork(At(Now, "laptop"), p.Id, 60);
        Assert.Equal(90, j.LogWork(At(Now), p.Id, 30));
        Assert.Equal(60, j.LogWork(At(Now), p.Id, -45)); // only the 30 logged here go
        Assert.Equal(60, j.WorkMinutes(Today, ProjectKind.Work));
        Assert.Equal(0, j.WorkMinutes(Today, ProjectKind.Personal));
    }

    [Fact]
    public void The_timer_logs_whole_minutes_on_the_day_it_started_and_one_project_at_a_time()
    {
        var j = new Journal();
        var a = j.AddProject(At(Now), "A")!;
        var b = j.AddProject(At(Now), "B")!;
        Assert.True(j.StartTimer(At(Now), a.Id));
        Assert.False(j.StartTimer(At(Now), a.Id)); // already running
        Assert.True(j.StartTimer(At(Now.AddMinutes(25.5)), b.Id)); // stops A first
        Assert.Equal(25, j.WorkMinutes(Today, a.Id));
        Assert.Equal(new TimeOnly(10, 30), j.Work.Single(w => w.ProjectId == a.Id).Start);

        // Past midnight it still counts on the day it started.
        var late = new DateTime(2026, 12, 23, 23, 40, 0, DateTimeKind.Local);
        j.StartTimer(At(late), a.Id);
        Assert.Equal(40, j.StopTimer(At(late.AddMinutes(40))));
        Assert.Equal(65, j.WorkMinutes(Today, a.Id));
        Assert.False(j.Timer.Running);
    }

    [Fact]
    public void Stopping_under_a_minute_logs_nothing()
    {
        var j = new Journal();
        var p = j.AddProject(At(Now), "A")!;
        j.StartTimer(At(Now), p.Id);
        Assert.Equal(0, j.StopTimer(At(Now.AddSeconds(40))));
        Assert.Empty(j.Work);
        Assert.False(j.Timer.Running);
    }

    [Fact]
    public void Deleting_a_project_stops_its_timer_and_frees_its_notes()
    {
        var j = new Journal();
        var p = j.AddProject(At(Now), "A")!;
        var note = j.AddNote(At(Now), "Ask about refunds", p.Id)!;
        j.StartTimer(At(Now), p.Id);
        Assert.True(j.DeleteProject(At(Now.AddMinutes(10)), p.Id));
        Assert.False(j.Timer.Running);
        Assert.Null(note.ProjectId);
        Assert.Empty(j.LiveProjects);
        Assert.Null(j.AddNote(At(Now), "x", p.Id)!.ProjectId); // a deleted project takes no notes
    }

    [Fact]
    public void Notes_link_to_live_projects_only()
    {
        var j = new Journal();
        var p = j.AddProject(At(Now), "A")!;
        var note = j.AddNote(At(Now), "Plain")!;
        Assert.True(j.SetNoteProject(At(Now), note.Id, p.Id));
        Assert.False(j.SetNoteProject(At(Now), note.Id, p.Id)); // no change
        Assert.False(j.SetNoteProject(At(Now), note.Id, Guid.NewGuid()));
        Assert.True(j.SetNoteProject(At(Now), note.Id, null));
        Assert.Null(note.ProjectId);
    }

    [Fact]
    public void Working_hours_must_end_after_they_start()
    {
        var j = new Journal();
        Assert.False(j.SetWorkHours(At(Now), new TimeOnly(18, 0), new TimeOnly(9, 0), null));
        Assert.True(j.SetWorkHours(At(Now), new TimeOnly(8, 0), new TimeOnly(16, 0), [DayOfWeek.Monday, DayOfWeek.Tuesday]));
        Assert.Equal(8, j.WorkHours.HoursPerDay);
        Assert.False(j.WorkHours.IsWorkday(Today)); // a Wednesday
    }

    // ---- commands ------------------------------------------------------------------------------

    [Fact]
    public void Commands_add_edit_schedule_and_log()
    {
        var j = new Journal();
        var s = new DashboardSettings();
        Assert.Equal(CommandEffect.Journal, Send(j, s, new { type = "project.add", name = "Shed", kind = "personal" }).Effect);
        var p = j.LiveProjects.Single();
        Assert.Equal(ProjectKind.Personal, p.Kind);

        Assert.Equal(CommandEffect.Journal, Send(j, s, new { type = "project.save", id = p.Id.ToString(), name = "Garden shed",
            kind = "work", status = "Paused", weeklyHours = 7.3, deadline = "2027-01-15", color = "#4fc3b5", description = "Cedar" }).Effect);
        Assert.Equal(("Garden shed", ProjectKind.Work, "Paused", 7.5, "#4FC3B5"), (p.Name, p.Kind, p.Status, p.WeeklyHours, p.Color));
        Assert.Equal(new DateOnly(2027, 1, 15), p.Deadline);
        Assert.Equal(CommandEffect.None, Send(j, s, new { type = "project.save", id = p.Id.ToString(), deadline = "soon" }).Effect);
        Send(j, s, new { type = "project.save", id = p.Id.ToString(), deadline = "" });
        Assert.Null(p.Deadline);

        Send(j, s, new { type = "project.schedule", id = p.Id.ToString(), days = new[] { 6, 0 }, time = "10:00", minutes = 5 });
        Assert.Equal([DayOfWeek.Saturday, DayOfWeek.Sunday], p.Days);
        Assert.Equal((new TimeOnly(10, 0), 15), (p.Time, p.Minutes)); // 15 minutes at the least
        Send(j, s, new { type = "project.schedule", id = p.Id.ToString(), time = "" });
        Assert.Null(p.Time);

        Assert.Equal(CommandEffect.Journal, Send(j, s, new { type = "project.log", id = p.Id.ToString(), minutes = 45, note = "Frame" }).Effect);
        Assert.Equal(CommandEffect.None, Send(j, s, new { type = "project.log", id = p.Id.ToString(), minutes = 0 }).Effect);
        Assert.Equal("Frame", j.Work.Single().Note);

        Assert.Equal(CommandEffect.Journal, Send(j, s, new { type = "timer.start", id = p.Id.ToString() }).Effect);
        Assert.Equal(CommandEffect.Journal, Send(j, s, new { type = "timer.stop" }, Now.AddMinutes(20)).Effect);
        Assert.Equal(CommandEffect.None, Send(j, s, new { type = "timer.stop" }).Effect);
        Assert.Equal(65, j.WorkMinutes(Today, p.Id));

        Assert.Equal(CommandEffect.Journal, Send(j, s, new { type = "note.add", text = "Buy boards", projectId = p.Id.ToString() }).Effect);
        var note = j.LiveNotes.Single();
        Assert.Equal(p.Id, note.ProjectId);
        Assert.Equal(CommandEffect.Journal, Send(j, s, new { type = "note.project", id = note.Id.ToString(), projectId = "" }).Effect);
        Assert.Null(note.ProjectId);

        Assert.Equal(CommandEffect.Journal, Send(j, s, new { type = "workhours.set", start = "08:30", end = "16:30", days = new[] { 1, 2, 3, 4 } }).Effect);
        Assert.Equal(CommandEffect.None, Send(j, s, new { type = "workhours.set", start = "17:00", end = "09:00" }).Effect);
        Assert.Equal(new TimeOnly(8, 30), j.WorkHours.Start);
    }

    [Fact]
    public void A_project_can_have_its_own_daily_working_time()
    {
        var j = new Journal();
        var s = new DashboardSettings();
        var p = j.AddProject(At(Now), "Illumina")!;
        var id = p.Id.ToString();
        ProjectView View() => Build(j, s).Projects!.Projects.Single();
        Assert.Equal((null, null, 0), (View().WorkStart, View().WorkEnd, View().HoursPerDay));

        Assert.Equal(CommandEffect.Journal, Send(j, s, new { type = "project.save", id, workStart = "11:00", workEnd = "23:00" }).Effect);
        Assert.Equal(("11:00", "23:00", 12), (View().WorkStart, View().WorkEnd, View().HoursPerDay));

        // backwards, half given or not a time: nothing changes
        Assert.Equal(CommandEffect.None, Send(j, s, new { type = "project.save", id, workStart = "18:00", workEnd = "09:00" }).Effect);
        Assert.Equal(CommandEffect.None, Send(j, s, new { type = "project.save", id, workStart = "", workEnd = "18:00" }).Effect);
        Assert.Equal(CommandEffect.None, Send(j, s, new { type = "project.save", id, workStart = "late", workEnd = "18:00" }).Effect);
        Send(j, s, new { type = "project.save", id, name = "Renamed" }); // left out keeps them
        Assert.Equal((new TimeOnly(11, 0), new TimeOnly(23, 0)), (p.WorkStart, p.WorkEnd));
        Assert.Equal(p.WorkEnd, JsonRoundTrip(j).Projects.Single().WorkEnd);

        Send(j, s, new { type = "project.save", id, workStart = "", workEnd = "" });
        Assert.Equal((null, null), (p.WorkStart, p.WorkEnd));
    }

    [Fact]
    public void Each_active_project_has_its_working_time_in_the_week()
    {
        var j = new Journal();
        Project Add(string name, ProjectKind kind, string status, TimeOnly? from = null, TimeOnly? to = null)
        {
            var p = j.AddProject(At(Now), name, kind)!;
            Assert.True(j.EditProject(At(Now), p.Id, new ProjectDetails(name, kind, p.Color, "", status, 0, null, from, to)));
            return p;
        }
        Add("Late", ProjectKind.Work, "Active", new TimeOnly(11, 0), new TimeOnly(23, 0));
        var usual = Add("Usual", ProjectKind.Work, "Active");
        Add("Hobby", ProjectKind.Personal, "Active"); // no hours of its own: not in the working day
        Add("Evening", ProjectKind.Personal, "Active", new TimeOnly(19, 30), new TimeOnly(21, 0));
        Add("Resting", ProjectKind.Work, "Paused", new TimeOnly(6, 0), new TimeOnly(7, 0));

        var lanes = Build(j, new DashboardSettings()).Projects!.Lanes;
        Assert.Equal(["Usual", "Late", "Evening"], lanes.Select(l => l.Name));
        Assert.Equal(new WorkLaneView(usual.Id.ToString(), "Usual", usual.Color, "09:00", "17:30", 9, 17.5), lanes[0]);
        Assert.Equal(("19:30", 21.0), (lanes[2].Start, lanes[2].To));
    }

    [Fact]
    public void Custom_time_takes_a_range_or_a_duration_on_today_or_an_earlier_day()
    {
        var j = new Journal();
        var s = new DashboardSettings();
        var p = j.AddProject(At(Now), "Illumina")!;
        var id = p.Id.ToString();

        Assert.Equal(CommandEffect.Journal, Send(j, s, new { type = "project.log", id, date = "2026-12-21", start = "13:15", end = "15:45", note = "Design review" }).Effect);
        var entry = j.Work.Single();
        Assert.Equal((new DateOnly(2026, 12, 21), 150, new TimeOnly(13, 15), "Design review"), (entry.Date, entry.Minutes, entry.Start, entry.Note));

        Assert.Equal(CommandEffect.Journal, Send(j, s, new { type = "project.log", id, minutes = 95 }).Effect); // today, 1 h 35
        Assert.Equal(95, j.WorkMinutes(Today, p.Id));

        Assert.Equal(CommandEffect.None, Send(j, s, new { type = "project.log", id, start = "15:00", end = "14:00" }).Effect);
        Assert.Equal(CommandEffect.None, Send(j, s, new { type = "project.log", id, date = "2026-12-24", minutes = 30 }).Effect); // still to come
        Assert.Equal(CommandEffect.None, Send(j, s, new { type = "project.log", id, date = "2026-10-01", minutes = 30 }).Effect); // too long ago
        Assert.Equal(CommandEffect.None, Send(j, s, new { type = "project.log", id, date = "2026-12-21", minutes = -60 }).Effect); // only today's can be taken back
        Assert.Equal(CommandEffect.None, Send(j, s, new { type = "project.log", id, date = "21/12" , minutes = 30 }).Effect);
        Assert.Equal(245, j.Work.Sum(w => w.Minutes));
    }

    [Fact]
    public void The_calendar_setting_takes_only_its_four_choices()
    {
        var j = new Journal();
        var s = new DashboardSettings();
        Assert.Equal(WidgetCatalog.CalendarAll, s.CalendarShows);
        Assert.Equal(CommandEffect.Layout, Send(j, s, new { type = "calendar.shows", v = "learning" }).Effect);
        Assert.Equal("learning", s.CalendarShows);
        Assert.Equal(CommandEffect.None, Send(j, s, new { type = "calendar.shows", v = "learning" }).Effect);
        Assert.Equal(CommandEffect.None, Send(j, s, new { type = "calendar.shows", v = "everything!" }).Effect);
    }

    // ---- the snapshot --------------------------------------------------------------------------

    private static DashboardSnapshot Build(Journal j, DashboardSettings s, DateTime? now = null) =>
        DashboardSnapshot.Build(new DashboardInput(j, s, now ?? Now, new MeetingsInfo("ready", null, null, null), [], WeekMeetings: []));

    private static (Journal, Project, Course) Planned()
    {
        var j = new Journal();
        var p = j.AddProject(At(Now), "Payments API")!;
        j.ScheduleProject(At(Now), p.Id, Journal.Weekdays, new TimeOnly(9, 30), false, 120);
        var course = j.AddCourse(At(Now), "MongoDB")!; // weekdays at 07:00 for 30 minutes
        return (j, p, course);
    }

    [Theory]
    [InlineData("meetings", false, false)]
    [InlineData("learning", true, false)]
    [InlineData("projects", false, true)]
    [InlineData("all", true, true)]
    public void The_week_calendar_shows_what_the_setting_says(string shows, bool learning, bool projects)
    {
        var (j, p, course) = Planned();
        var snap = Build(j, new DashboardSettings { CalendarShows = shows });
        var wednesday = snap.Week.Days.Single(d => d.IsToday);
        Assert.Equal(learning, wednesday.Blocks.Any(b => b.Kind == "learning" && b.RefId == course.Id.ToString() && b.Start == 7));
        Assert.Equal(projects, wednesday.Blocks.Any(b => b.Kind == "project" && b.RefId == p.Id.ToString() && b.End == 11.5));
        Assert.Equal(projects ? 9 : null, wednesday.WorkFrom);
        Assert.Null(snap.Week.Days.Single(d => d.Name == "SAT").WorkFrom); // not a working day
    }

    [Fact]
    public void A_course_kept_off_the_calendar_stays_off_the_week()
    {
        var (j, _, course) = Planned();
        course.ShowInCalendar = false;
        Assert.DoesNotContain(Build(j, new DashboardSettings()).Week.Days.SelectMany(d => d.Blocks), b => b.Kind == "learning");
    }

    [Fact]
    public void The_projects_view_counts_the_running_timer_and_splits_work_personal_and_learning()
    {
        var (j, p, course) = Planned();
        var shed = j.AddProject(At(Now), "Shed", ProjectKind.Personal)!;
        j.LogWork(At(Now.AddDays(-1)), p.Id, 120);     // Tuesday
        j.LogWork(At(Now), shed.Id, 30);
        j.AddStudy(At(Now), course.Id, 20);
        j.StartTimer(At(Now.AddMinutes(-45)), p.Id);
        j.AddNote(At(Now), "Ask Priya", p.Id);

        var pr = Build(j, new DashboardSettings()).Projects!;
        var api = pr.Projects.Single(x => x.Name == "Payments API");
        Assert.True(api.Running);
        Assert.Equal(45, pr.Timer!.Minutes);
        Assert.Equal(45, api.MinutesToday);
        Assert.Equal(165, api.WeekMinutes);
        Assert.Equal(1, api.OpenNotes);
        Assert.Equal("Weekdays at 09:30", api.Schedule);
        Assert.Equal((45, 30, 20), (pr.WorkToday, pr.PersonalToday, pr.LearningToday));
        Assert.Equal((165, 30, 20), (pr.WorkWeek, pr.PersonalWeek, pr.LearningWeek));
        Assert.Equal(42.5, pr.Hours.WeekHours);
        Assert.True(pr.Hours.InHours);
        Assert.Equal(18, pr.Hours.DayPercent); // 1.5 of 8.5 hours
        Assert.Contains(Build(j, new DashboardSettings()).Notes, n => n.ProjectName == "Payments API");
    }

    [Fact]
    public void Before_the_working_day_none_of_it_has_gone()
    {
        var j = new Journal();
        var h = DashboardSnapshot.BuildProjects(j, new DateTime(2026, 12, 23, 7, 0, 0, DateTimeKind.Local), "all").Hours;
        Assert.Equal(0, h.DayPercent);
        Assert.False(h.InHours);
    }

    [Fact]
    public void The_day_panel_shows_time_per_project_and_learning()
    {
        var (j, p, course) = Planned();
        j.LogWork(At(Now), p.Id, 50);
        j.AddStudy(At(Now), course.Id, 25);
        var day = DashboardSnapshot.Build(new DashboardInput(j, new DashboardSettings(), Now, new MeetingsInfo("ready", null, null, null), [], Day: Today)).Day!;
        Assert.Equal(new DayProjectView("Payments API", p.Color, 50), day.Projects!.Single());
        Assert.Equal(25, day.StudyMinutes);
    }

    // ---- sync ----------------------------------------------------------------------------------

    [Fact]
    public void Two_devices_merge_projects_time_and_settings_newest_winning()
    {
        var pc = new Journal();
        var laptop = new Journal();
        var p = pc.AddProject(At(Now), "Payments API")!;
        pc.LogWork(At(Now), p.Id, 60);
        laptop.Merge(JsonRoundTrip(pc));
        laptop.LogWork(At(Now, "laptop"), p.Id, 30);
        laptop.SetWorkHours(At(Now.AddMinutes(5), "laptop"), new TimeOnly(8, 0), null, null);
        laptop.StartTimer(At(Now.AddMinutes(5), "laptop"), p.Id);

        pc.Merge(JsonRoundTrip(laptop));
        pc.Merge(JsonRoundTrip(laptop)); // twice changes nothing
        Assert.Equal(90, pc.WorkMinutes(Today, p.Id));
        Assert.Equal(new TimeOnly(8, 0), pc.WorkHours.Start);
        Assert.True(pc.Timer.Running);
        Assert.Single(pc.Projects);
    }

    [Fact]
    public void An_older_journal_without_projects_loads()
    {
        var j = JsonSerializer.Deserialize<Journal>("""{ "Version": 3, "Projects": null, "Work": null, "Timer": null, "WorkHours": null }""", SettingsStore.JsonOptions)!;
        j.Repair();
        Assert.Empty(j.Projects);
        Assert.False(j.Timer.Running);
        Assert.Equal(Journal.Weekdays, j.WorkHours.Days);
    }

    [Fact]
    public void Old_logs_and_deleted_projects_are_pruned()
    {
        var j = new Journal();
        var p = j.AddProject(At(Now.AddDays(-500)), "Old")!;
        j.LogWork(At(Now.AddDays(-500)), p.Id, 30);
        j.DeleteProject(At(Now.AddDays(-450)), p.Id);
        j.Prune(Today);
        Assert.Empty(j.Work);
        Assert.Empty(j.Projects);
    }

    private static Journal JsonRoundTrip(Journal j)
    {
        var copy = JsonSerializer.Deserialize<Journal>(JsonSerializer.Serialize(j, SettingsStore.JsonOptions), SettingsStore.JsonOptions)!;
        copy.Repair();
        return copy;
    }
}
