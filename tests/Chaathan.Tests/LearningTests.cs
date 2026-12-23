using System.Text.Json.Nodes;
using Chaathan.Core;
using Xunit;

namespace Chaathan.Tests;

public sealed class LearningTests
{
    // Monday, December 21 2026, as in the design.
    private static readonly DateTime Morning = new(2026, 12, 21, 9, 0, 0, DateTimeKind.Local);
    private static readonly DateOnly Today = DateOnly.FromDateTime(Morning);

    private static Change At(DateTime when, string device = "pc1") => new(device, when);

    private static Course Mongo(Journal j, DateTime? when = null) => j.AddCourse(At(when ?? Morning), new CourseDetails(
        "MongoDB for Developers", "MongoDB", "", "#FF8A3D", 14, 22, "Aggregation pipeline", Journal.Weekdays,
        new TimeOnly(7, 0), 30, true, true, null,
        CourseModule.Parse("CRUD basics:6/6; Indexes:4/4; Aggregation:4/6; Schema design:0/6")))!;

    [Theory]
    [InlineData(new[] { 1, 2, 3, 4, 5 }, "Weekdays")]
    [InlineData(new[] { 0, 1, 2, 3, 4, 5, 6 }, "Every day")]
    [InlineData(new[] { 6, 0 }, "Weekends")]
    [InlineData(new int[0], "Not scheduled")]
    [InlineData(new[] { 5, 1, 3 }, "Mon, Wed, Fri")]
    public void Schedule_labels(int[] days, string label) =>
        Assert.Equal(label, Course.LabelFor([.. days.Select(d => (DayOfWeek)d)]));

    [Fact]
    public void A_course_from_a_title_gets_a_short_name_monogram_and_the_next_free_colour()
    {
        var j = new Journal();
        var first = j.AddCourse(At(Morning), "System design basics")!;
        var second = j.AddCourse(At(Morning), "WPF")!;

        Assert.Equal("System", first.ShortName);
        Assert.Equal("Sy", first.Monogram);
        Assert.Equal(Course.Palette[0], first.Color);
        Assert.Equal(Course.Palette[1], second.Color);
        Assert.Equal("Weekdays", first.ScheduleLabel);
        Assert.Equal(new TimeOnly(7, 0), first.Time);
        Assert.Null(j.AddCourse(At(Morning), "   "));
    }

    [Fact]
    public void Modules_read_and_print_the_notion_column()
    {
        var modules = CourseModule.Parse("CRUD basics:6/6; Indexes: 4 / 4;Aggregation:9/6; broken; :1/2");
        Assert.Equal(["CRUD basics", "Indexes", "Aggregation", "broken"], modules.Select(m => m.Name));
        Assert.Equal(6, modules[2].Done); // never past the total
        Assert.Equal("CRUD basics:6/6; Indexes:4/4; Aggregation:6/6; broken:0/0", CourseModule.Format(modules));
    }

    [Fact]
    public void Minutes_add_up_and_taking_back_only_removes_this_devices_own_time()
    {
        var j = new Journal();
        var c = Mongo(j);
        Assert.Equal(10, j.AddStudy(At(Morning), c.Id, 10));
        Assert.Equal(20, j.AddStudy(At(Morning), c.Id, 10));
        j.Study.Add(new StudyEntry { CourseId = c.Id, Date = Today, Minutes = 40, FromNotion = true, Source = "Claude" });

        Assert.Equal(40, j.AddStudy(At(Morning), c.Id, -100)); // only the app's 20 can go
        Assert.Equal(40, j.StudyMinutes(Today, c.Id));
    }

    [Fact]
    public void A_session_is_done_when_ticked_or_when_the_goal_is_reached()
    {
        var j = new Journal();
        var c = Mongo(j);
        Assert.False(j.SessionDone(c, Today));
        j.ToggleSession(At(Morning), c.Id, Today);
        Assert.True(j.SessionDone(c, Today));
        j.ToggleSession(At(Morning), c.Id, Today);
        Assert.False(j.SessionDone(c, Today));
        j.AddStudy(At(Morning), c.Id, 30);
        Assert.True(j.SessionDone(c, Today));
    }

    [Fact]
    public void Streak_counts_scheduled_days_done_and_skips_days_off()
    {
        var j = new Journal();
        var c = Mongo(j, Morning.AddDays(-30));
        // Wed, Thu, Fri last week done; the weekend is off; today (Monday) not yet.
        foreach (var back in new[] { 3, 4, 5 })
            j.ToggleSession(At(Morning.AddDays(-back)), c.Id, Today.AddDays(-back));
        Assert.Equal(3, j.CourseStreak(c, Today)); // today still open doesn't break it

        j.ToggleSession(At(Morning), c.Id, Today);
        Assert.Equal(4, j.CourseStreak(c, Today));

        j.ToggleSession(At(Morning), c.Id, Today.AddDays(-4)); // Thursday undone
        Assert.Equal(2, j.CourseStreak(c, Today));
    }

    [Fact]
    public void Study_streak_counts_days_with_any_minutes()
    {
        var j = new Journal();
        var c = Mongo(j);
        Assert.Equal(0, j.StudyStreak(Today));
        j.Study.Add(new StudyEntry { CourseId = c.Id, Date = Today.AddDays(-1), Minutes = 15 });
        j.Study.Add(new StudyEntry { CourseId = null, Date = Today.AddDays(-2), Minutes = 15 });
        Assert.Equal(2, j.StudyStreak(Today));
    }

    [Fact]
    public void Finish_by_is_the_target_or_the_recent_pace_over_scheduled_days()
    {
        var j = new Journal();
        var c = Mongo(j);
        Assert.Null(j.FinishBy(c, Today)); // no pace yet

        // 20 weekdays in the last 28 days and 10 lessons: half a lesson a weekday; 8 left = 16 weekdays.
        j.Study.Add(new StudyEntry { CourseId = c.Id, Date = Today.AddDays(-3), Minutes = 30, Lessons = 10 });
        Assert.Equal(Today.AddDays(16 + 6), j.FinishBy(c, Today)); // 16 weekdays from Monday = Monday + 3 weeks + 1 day

        c.TargetDate = new DateOnly(2027, 1, 18);
        Assert.Equal(new DateOnly(2027, 1, 18), j.FinishBy(c, Today));
    }

    [Fact]
    public void Merge_joins_courses_study_and_ticks_from_two_devices()
    {
        var pc = new Journal();
        var laptop = new Journal();
        var c = Mongo(pc);
        laptop.Merge(pc);
        pc.AddStudy(At(Morning), c.Id, 10);
        laptop.AddStudy(At(Morning, "laptop"), c.Id, 20);
        laptop.ToggleSession(At(Morning.AddMinutes(5), "laptop"), c.Id, Today);

        pc.Merge(laptop);

        Assert.Equal(30, pc.StudyMinutes(Today, c.Id));
        Assert.True(pc.SessionDone(pc.LiveCourse(c.Id)!, Today));
        Assert.Single(pc.LiveCourses);
    }

    [Fact]
    public void Snapshot_orders_todays_sessions_and_marks_them()
    {
        var j = new Journal();
        var mongo = Mongo(j);
        var japanese = j.AddCourse(At(Morning), new CourseDetails("Japanese for travel", "Japanese", "", "#FF6B9A", 26, 40, "Ordering food",
            [.. Enum.GetValues<DayOfWeek>()], new TimeOnly(18, 0), 15, true, true, null))!;
        var design = j.AddCourse(At(Morning), new CourseDetails("System design basics", "System design", "", "#4FC3B5", 18, 24, "",
            [.. Enum.GetValues<DayOfWeek>()], new TimeOnly(13, 30), 20, true, true, null))!;
        var wpf = j.AddCourse(At(Morning), new CourseDetails("WPF desktop apps", "WPF", "", "#B48CFF", 3, 16, "",
            [DayOfWeek.Saturday, DayOfWeek.Sunday], new TimeOnly(10, 0), 60, true, true, null))!;
        j.ToggleSession(At(Morning), design.Id, Today);

        var k = DashboardSnapshot.BuildKnowledge(j, Morning.Date.AddHours(14)); // 14:00

        Assert.Equal("TODAY · MON 21", k.TodayLabel);
        Assert.Equal([mongo.Id.ToString(), design.Id.ToString(), japanese.Id.ToString(), wpf.Id.ToString()], k.Courses.Select(x => x.Id));
        Assert.Equal(["missed", "done", "next"], k.Sessions.Select(s => s.Status));
        Assert.Equal((3, 1), (k.Scheduled, k.Done));
        Assert.Equal(japanese.Id.ToString(), k.FocusId);
        Assert.Equal(["WPF is on weekends only"], k.NotToday);
        Assert.Equal(64, k.Courses[0].Percent);
        Assert.Equal([1, 2, 3, 4, 5], k.Courses[0].Days);
        Assert.Equal(5, k.Weeks.Count);
        Assert.Equal("Dec 21", k.Weeks[^1].Label);
        Assert.True(k.Weeks[^1].Days[0].IsToday);
        Assert.Equal(-1, k.Weeks[^1].Days[1].Level); // tomorrow is still to come
    }

    [Theory]
    [InlineData(0, 0)]
    [InlineData(39, 1)]
    [InlineData(40, 2)]
    [InlineData(119, 3)]
    [InlineData(120, 4)]
    public void Heatmap_levels(int minutes, int level) => Assert.Equal(level, DashboardSnapshot.StudyLevel(minutes));

    [Fact]
    public void Snapshot_shows_time_by_module_and_the_sessions_from_notion()
    {
        var j = new Journal();
        var c = Mongo(j);
        j.Study.Add(new StudyEntry { CourseId = c.Id, Date = Today, Minutes = 30, Module = "aggregation", FromNotion = true, Source = "Claude",
            Title = "2026-12-21 · MongoDB · Aggregation pipeline", PageId = "43de0b4e-ce6b-81f6-9706-cba91d788926" });
        j.AddStudy(At(Morning), c.Id, 10);

        var view = DashboardSnapshot.BuildKnowledge(j, Morning).Courses.Single();

        Assert.Equal(30, view.Modules.Single(m => m.Name == "Aggregation").Minutes);
        Assert.Equal(10, view.Modules.Single(m => m.Name == "Other").Minutes);
        Assert.Equal("Claude", view.Recent.Single().Source); // the app's own minutes aren't listed
        Assert.Equal(40, view.MinutesToday);
        Assert.True(view.DoneToday);
    }

    [Fact]
    public void Course_commands_change_the_journal_within_limits()
    {
        var j = new Journal();
        var settings = new DashboardSettings();
        var c = At(Morning);

        Assert.Equal(CommandEffect.Journal, DashboardCommands.Apply("""{"type":"course.add","title":"Rust"}""", j, settings, c).Effect);
        var id = j.LiveCourses.Single().Id;
        Assert.Equal(CommandEffect.Journal, DashboardCommands.Apply($$"""{"type":"course.schedule","id":"{{id}}","days":[6,0,9],"time":"10:00","minutes":999}""", j, settings, c).Effect);
        var course = j.LiveCourse(id)!;
        Assert.Equal("Weekends", course.ScheduleLabel);
        Assert.Equal(600, course.Minutes);

        Assert.Equal(CommandEffect.Journal, DashboardCommands.Apply($$"""{"type":"course.save","id":"{{id}}","title":"Rust in action","lessonsTotal":12,"lessonsDone":40,"modules":"Basics:2/4","color":"javascript:"}""", j, settings, c).Effect);
        Assert.Equal((12, 12), (course.LessonsDone, course.LessonsTotal));
        Assert.Equal("#FF8A3D", course.Color); // a bad colour keeps the old one
        Assert.Equal("Basics", course.Modules.Single().Name);
        Assert.Equal("Weekends", course.ScheduleLabel); // not sent: kept

        Assert.Equal(CommandEffect.Journal, DashboardCommands.Apply($$"""{"type":"course.minutes","id":"{{id}}","delta":10}""", j, settings, c).Effect);
        Assert.Equal(CommandEffect.Journal, DashboardCommands.Apply($$"""{"type":"course.minutes","id":"{{id}}","delta":-20}""", j, settings, c).Effect);
        Assert.Equal(0, j.StudyMinutes(Today, id));
        Assert.Equal(CommandEffect.None, DashboardCommands.Apply($$"""{"type":"course.minutes","id":"{{id}}","delta":-10}""", j, settings, c).Effect);
        Assert.Equal(CommandEffect.Journal, DashboardCommands.Apply($$"""{"type":"session.toggle","id":"{{id}}"}""", j, settings, c).Effect);
        Assert.Equal(CommandEffect.Journal, DashboardCommands.Apply($$"""{"type":"course.delete","id":"{{id}}"}""", j, settings, c).Effect);
        Assert.Empty(j.LiveCourses);

        Assert.Equal(CommandEffect.Layout, DashboardCommands.Apply("""{"type":"learning.calendar","on":false}""", j, settings, c).Effect);
        Assert.False(settings.LearningInCalendar);
    }

    [Fact]
    public void Notion_sync_command_asks_for_a_sync_and_changes_nothing()
    {
        var j = new Journal();
        var settings = new DashboardSettings();
        var r = DashboardCommands.Apply("""{"type":"notion.sync"}""", j, settings, At(Morning));
        Assert.Equal(CommandEffect.SyncNotion, r.Effect);
        Assert.Empty(j.LiveNotes);
    }

    [Theory]
    [InlineData("43de0b4e-ce6b-81f6-9706-cba91d788926", "https://www.notion.so/43de0b4ece6b81f69706cba91d788926")]
    [InlineData("https://evil.example/x", null)]
    [InlineData("43de0b4ece6b81f69706cba91d78892", null)]
    public void Only_notion_page_ids_become_links(string id, string? link) =>
        Assert.Equal(link, DashboardCommands.NotionLink(id));

    [Fact]
    public void Knowledge_widgets_are_on_their_own_tab()
    {
        Assert.Equal(["today", "week", "knowledge", "projects", "year"], WidgetCatalog.Tabs);
        Assert.Equal(6, WidgetCatalog.All.Count(w => w.Tab == WidgetCatalog.Knowledge));
    }
}

public sealed class LearningSyncTests
{
    private static readonly DateTime Noon = new(2026, 12, 21, 12, 0, 0, DateTimeKind.Local);
    private static readonly DateOnly Today = DateOnly.FromDateTime(Noon);
    private const string Courses = "ds-courses", Log = "ds-log";
    private static readonly NotionSync.Marshal Direct = work => { work(); return Task.CompletedTask; };

    private static FakeNotion WithLearning()
    {
        var notion = new FakeNotion();
        notion.Titles[NotionSync.CoursesTitle] = Courses;
        notion.Titles[NotionSync.LogTitle] = Log;
        return notion;
    }

    private sealed class Device(FakeNotion notion, string id)
    {
        public Journal Journal { get; } = new();
        public NotionSyncState State { get; } = new();

        public Task<SyncReport> SyncAsync() =>
            new NotionSync(notion, State, id, "PC-" + id).SyncAsync(Journal, Direct, () => { }, Today);

        public Change Now(int minutes = 0) => new(id, Noon.AddMinutes(minutes));
    }

    [Fact]
    public async Task Without_the_learning_databases_the_rest_still_syncs()
    {
        var pc = new Device(new FakeNotion(), "pc1");
        pc.Journal.AddCourse(pc.Now(), "Rust");
        await pc.SyncAsync(); // no exception
        Assert.Null(pc.State.CoursesId);
    }

    [Fact]
    public async Task A_course_goes_to_notion_and_an_edit_there_comes_back()
    {
        var notion = WithLearning();
        var pc = new Device(notion, "pc1");
        var course = pc.Journal.AddCourse(pc.Now(), "MongoDB for Developers")!;
        await pc.SyncAsync();

        var row = (await notion.QueryAsync(Courses, null, default)).Single();
        Assert.Equal("MongoDB for Developers", NotionProps.GetText(row.Properties, "Title"));
        Assert.Equal(["Mon", "Tue", "Wed", "Thu", "Fri"], NotionProps.GetMultiSelect(row.Properties, "Days"));
        Assert.Equal("07:00", NotionProps.GetText(row.Properties, "Time"));

        notion.Edit(Courses, _ => true, p =>
        {
            p["Lessons total"] = NotionProps.Number(22);
            p["Lessons done"] = NotionProps.Number(15);
            p["Days"] = NotionProps.MultiSelect(["Sat", "Sun"]);
        });
        await pc.SyncAsync();

        var back = pc.Journal.LiveCourse(course.Id)!;
        Assert.Equal((15, 22), (back.LessonsDone, back.LessonsTotal));
        Assert.Equal("Weekends", back.ScheduleLabel);
        Assert.Equal(1, notion.Count(Courses));
    }

    [Fact]
    public async Task A_logged_session_is_read_once_linked_to_its_course_and_removed_when_deleted()
    {
        var notion = WithLearning();
        var pc = new Device(notion, "pc1");
        var course = pc.Journal.AddCourse(pc.Now(), "MongoDB for Developers")!;
        await pc.SyncAsync();
        var coursePage = (await notion.QueryAsync(Courses, null, default)).Single().Id;

        // What "Chaathan, log it" writes.
        notion.AddByHand(Log, new JsonObject
        {
            ["Session"] = NotionProps.Title("2026-12-21 · MongoDB · Aggregation pipeline"),
            ["Date"] = NotionProps.Date((DateOnly?)Today),
            ["Course"] = NotionProps.Relation([coursePage.Replace("-", "")]),
            ["Minutes"] = NotionProps.Number(40),
            ["Module"] = NotionProps.Rich("Aggregation"),
            ["Lessons completed"] = NotionProps.Number(1),
            ["Source"] = NotionProps.Select("Claude"),
            ["Confidence"] = NotionProps.Number(4),
            ["Key takeaways"] = NotionProps.Rich("$match first"),
        });
        await pc.SyncAsync();
        await pc.SyncAsync(); // read once, not twice

        var entry = pc.Journal.Study.Single();
        Assert.Equal(course.Id, entry.CourseId);
        Assert.Equal((40, 1, 4, "Claude"), (entry.Minutes, entry.Lessons, entry.Confidence!.Value, entry.Source));
        Assert.True(entry.FromNotion);
        Assert.Equal(0, pc.Journal.LiveCourse(course.Id)!.LessonsDone); // the course row holds the count, not the log
        Assert.Equal(1, notion.Count(Log)); // nothing was written back for it

        notion.Remove(Log, _ => true);
        await pc.SyncAsync();
        Assert.Empty(pc.Journal.Study);
    }

    [Fact]
    public async Task The_apps_minutes_become_one_row_per_course_and_day_that_other_devices_read()
    {
        var notion = WithLearning();
        var pc = new Device(notion, "pc1");
        var course = pc.Journal.AddCourse(pc.Now(), "MongoDB for Developers")!;
        await pc.SyncAsync();
        pc.Journal.AddStudy(pc.Now(1), course.Id, 10);
        pc.Journal.AddStudy(pc.Now(2), course.Id, 10);
        await pc.SyncAsync();
        pc.Journal.AddStudy(pc.Now(3), course.Id, 10);
        await pc.SyncAsync();

        var row = (await notion.QueryAsync(Log, null, default)).Single();
        Assert.Equal(30, NotionProps.GetNumber(row.Properties, "Minutes"));
        Assert.Equal("App", NotionProps.GetSelect(row.Properties, "Source"));
        Assert.Single(NotionProps.GetRelation(row.Properties, "Course"));
        Assert.Equal(3, pc.Journal.Study.Count); // its own row isn't read back as a fourth entry

        var laptop = new Device(notion, "laptop");
        await laptop.SyncAsync();
        Assert.Equal(30, laptop.Journal.StudyMinutes(Today, course.Id));
    }
}

public sealed class SessionReminderTests
{
    private static readonly DateTime Monday = new(2026, 12, 21, 0, 0, 0, DateTimeKind.Local);

    private static (Journal, Course) Setup()
    {
        var j = new Journal();
        var c = j.AddCourse(new Change("pc1", Monday), new CourseDetails("MongoDB for Developers", "MongoDB", "", "#FF8A3D", 14, 22,
            "Aggregation pipeline", Journal.Weekdays, new TimeOnly(7, 0), 30, true, true, null))!;
        return (j, c);
    }

    [Fact]
    public void Fires_ten_minutes_before_and_nudges_fifteen_after_when_not_done()
    {
        var (j, c) = Setup();
        Assert.Empty(SessionReminders.Due(j, Monday.AddHours(6.5), Monday.AddHours(6.8)));

        var before = Assert.Single(SessionReminders.Due(j, Monday.AddHours(6.8), Monday.AddHours(6.84)));
        Assert.False(before.Late);
        Assert.Equal("Time for MongoDB: Aggregation pipeline (30 min)", before.Message);

        var late = Assert.Single(SessionReminders.Due(j, Monday.AddHours(7.2), Monday.AddHours(7.26)));
        Assert.True(late.Late);

        j.ToggleSession(new Change("pc1", Monday.AddHours(7.1)), c.Id, DateOnly.FromDateTime(Monday));
        Assert.Empty(SessionReminders.Due(j, Monday.AddHours(7.2), Monday.AddHours(7.26))); // done: no nudge
    }

    [Fact]
    public void Nothing_on_days_off_or_with_reminders_off()
    {
        var (j, c) = Setup();
        var saturday = Monday.AddDays(5);
        Assert.Empty(SessionReminders.Due(j, saturday.AddHours(6.8), saturday.AddHours(6.84)));
        j.ScheduleCourse(new Change("pc1", Monday), c.Id, null, null, null, null, remindBefore: false);
        Assert.Empty(SessionReminders.Due(j, Monday.AddHours(6.8), Monday.AddHours(6.84)));
    }
}

public sealed class SyllabusTests
{
    private static readonly DateTime Noon = new(2026, 12, 21, 12, 0, 0, DateTimeKind.Local);
    private static readonly DateOnly Today = DateOnly.FromDateTime(Noon);
    private static Change Now(string device = "pc1") => new(device, Noon);

    private const string Plan = """
        # CRUD basics
        - [x] Documents and collections
        - Insert documents
        # Aggregation
        1. $match and $project
        2. $group and accumulators
        3. $lookup and joins
        """;

    [Fact]
    public void A_pasted_syllabus_makes_sections_and_lessons_and_progress_follows_them()
    {
        var j = new Journal();
        var c = j.AddCourse(Now(), "MongoDB for Developers")!;
        Assert.Equal(5, j.ImportSyllabus(Now(), c.Id, Plan));

        var lessons = j.LessonsOf(c.Id);
        Assert.Equal(["CRUD basics", "CRUD basics", "Aggregation", "Aggregation", "Aggregation"], lessons.Select(l => l.Section));
        Assert.Equal("$match and $project", lessons[2].Title);
        Assert.Equal((1, 5, "Insert documents"), (c.LessonsDone, c.LessonsTotal, c.NextLesson));
        Assert.Equal("CRUD basics:1/2; Aggregation:0/3", CourseModule.Format(c.Modules));

        j.SetLessonState(Now(), lessons[1].Id, LessonState.Done);
        j.SetLessonState(Now(), lessons[2].Id, LessonState.Skipped); // skipped leaves the total
        Assert.Equal((2, 4, "$group and accumulators"), (c.LessonsDone, c.LessonsTotal, c.NextLesson));
        Assert.Equal(50, c.Percent);
        Assert.Equal(Today, lessons[1].DoneOn);
        Assert.False(j.StepLessons(Now(), c.Id, 1)); // the syllabus counts itself
    }

    [Fact]
    public void A_lesson_added_to_a_section_goes_at_its_end()
    {
        var j = new Journal();
        var c = j.AddCourse(Now(), "MongoDB")!;
        j.ImportSyllabus(Now(), c.Id, Plan);
        j.AddLesson(Now(), c.Id, "CRUD basics", "Update operators");
        j.AddLesson(Now(), c.Id, "Schema design", "Embedding");

        Assert.Equal(["Documents and collections", "Insert documents", "Update operators", "$match and $project",
            "$group and accumulators", "$lookup and joins", "Embedding"], j.LessonsOf(c.Id).Select(l => l.Title));
        Assert.Equal(7, c.LessonsTotal);
    }

    [Fact]
    public void Snapshot_groups_the_syllabus_and_marks_the_next_lesson()
    {
        var j = new Journal();
        var c = j.AddCourse(Now(), "MongoDB")!;
        j.ImportSyllabus(Now(), c.Id, Plan);
        var view = DashboardSnapshot.BuildKnowledge(j, Noon).Courses.Single();

        Assert.Equal(["CRUD basics", "Aggregation"], view.Syllabus!.Select(s => s.Name));
        Assert.Equal((1, 2), (view.Syllabus![0].Done, view.Syllabus[0].Total));
        Assert.Equal("Insert documents", view.Syllabus.SelectMany(s => s.Lessons).Single(l => l.IsNext).Title);
        Assert.Equal("done", view.Syllabus[0].Lessons[0].State);
    }

    [Fact]
    public void Lesson_commands_work_and_bad_states_are_ignored()
    {
        var j = new Journal();
        var settings = new DashboardSettings();
        var c = j.AddCourse(Now(), "MongoDB")!;
        Assert.Equal(CommandEffect.Journal, DashboardCommands.Apply(
            $$"""{"type":"syllabus.import","courseId":"{{c.Id}}","text":"# Basics\nOne\nTwo"}""", j, settings, Now()).Effect);
        var one = j.LessonsOf(c.Id)[0];
        Assert.Equal(CommandEffect.Journal, DashboardCommands.Apply($$"""{"type":"lesson.state","id":"{{one.Id}}","state":"skipped"}""", j, settings, Now()).Effect);
        Assert.Equal(CommandEffect.None, DashboardCommands.Apply($$"""{"type":"lesson.state","id":"{{one.Id}}","state":"gone"}""", j, settings, Now()).Effect);
        Assert.Equal(CommandEffect.Journal, DashboardCommands.Apply($$"""{"type":"lesson.add","courseId":"{{c.Id}}","section":"Basics","title":"Three"}""", j, settings, Now()).Effect);
        Assert.Equal(CommandEffect.Journal, DashboardCommands.Apply($$"""{"type":"lesson.delete","id":"{{one.Id}}"}""", j, settings, Now()).Effect);
        Assert.Equal(["Two", "Three"], j.LessonsOf(c.Id).Select(l => l.Title));
    }

    [Fact]
    public async Task Lessons_sync_both_ways_and_move_the_course()
    {
        var notion = new FakeNotion();
        notion.Titles[NotionSync.CoursesTitle] = "ds-courses";
        notion.Titles[NotionSync.LessonsTitle] = "ds-lessons";
        var state = new NotionSyncState();
        var j = new Journal();
        var c = j.AddCourse(Now(), "MongoDB")!;
        j.ImportSyllabus(Now(), c.Id, Plan);
        Task<SyncReport> Sync() => new NotionSync(notion, state, "pc1", "PC-1")
            .SyncAsync(j, w => { w(); return Task.CompletedTask; }, () => { }, Today);

        await Sync(); // the course row is made first, then its lessons point at it
        Assert.Equal(5, notion.Count("ds-lessons"));
        var row = (await notion.QueryAsync("ds-lessons", null, default)).Single(r => NotionProps.GetText(r.Properties, "Lesson") == "Insert documents");
        Assert.Single(NotionProps.GetRelation(row.Properties, "Course"));
        Assert.Equal("To do", NotionProps.GetSelect(row.Properties, "Status"));

        // "Chaathan, log it" ticks it in Notion.
        notion.Edit("ds-lessons", p => NotionProps.GetText(p, "Lesson") == "Insert documents", p =>
        {
            p["Status"] = NotionProps.Select("Done");
            p["Done on"] = NotionProps.Date((DateOnly?)Today);
        });
        await Sync();

        Assert.Equal(LessonState.Done, j.LessonsOf(c.Id)[1].State);
        Assert.Equal((2, 5), (c.LessonsDone, c.LessonsTotal));
        var course = (await notion.QueryAsync("ds-courses", null, default)).Single();
        Assert.Equal(2, NotionProps.GetNumber(course.Properties, "Lessons done")); // the course row follows
        Assert.Equal(5, notion.Count("ds-lessons"));
    }
}
