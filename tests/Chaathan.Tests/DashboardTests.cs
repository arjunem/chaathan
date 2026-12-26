using System.Text.Json;
using Chaathan.Core;
using Xunit;

namespace Chaathan.Tests;

public sealed class DashboardTests
{
    private static readonly DateTime Now = new(2026, 12, 18, 14, 30, 0, DateTimeKind.Local);
    private static readonly DateOnly Today = DateOnly.FromDateTime(Now);
    private static readonly Change C = new("pc1", Now);

    private static CommandResult Send(Journal j, DashboardSettings s, object message) =>
        DashboardCommands.Apply(JsonSerializer.Serialize(message), j, s, C);

    // ---- widgets -----------------------------------------------------------------------------

    [Fact]
    public void Default_layout_has_every_widget_once_in_catalog_order()
    {
        var layout = WidgetLayout.Defaults();
        Assert.Equal(WidgetCatalog.All.Select(k => k.Id), layout.Select(p => p.Id));
        Assert.All(layout, p => Assert.True(p.Visible));
    }

    [Fact]
    public void Normalize_drops_unknown_and_duplicate_widgets_fixes_sizes_and_adds_new_ones()
    {
        var saved = new List<WidgetPlacement>
        {
            new() { Id = "water", Size = "9x9", Order = 0, Visible = false },
            new() { Id = "gone", Size = "1x1", Order = 1 },
            new() { Id = "water", Size = "2x1", Order = 2 },
            new() { Id = "notes", Size = "2x2", Order = 3 },
        };

        var layout = WidgetLayout.Normalize(saved);

        Assert.Equal(WidgetCatalog.All.Count, layout.Count);
        Assert.Equal(["water", "notes"], layout.Take(2).Select(p => p.Id));
        Assert.Equal("1x1", layout[0].Size); // 9x9 isn't a water size
        Assert.False(layout[0].Visible);
        Assert.Equal("2x2", layout[1].Size);
        Assert.Equal(Enumerable.Range(0, layout.Count), layout.Select(p => p.Order));
    }

    [Fact]
    public void Dragged_sizes_are_kept_between_the_smallest_suggestion_and_four_by_four()
    {
        var layout = WidgetLayout.Normalize(
        [
            new() { Id = "water", Size = "3x3", Order = 0 },   // not a suggestion, but in range
            new() { Id = "hero", Size = "1x1", Order = 1 },    // the date card needs two columns
            new() { Id = "notes", Size = "5x1", Order = 2 },   // wider than the grid
            new() { Id = "sleep", Size = "2xx", Order = 3 },
        ]);

        Assert.Equal(["3x3", "2x1", "1x2", "1x1"], layout.Take(4).Select(p => p.Size));
        Assert.Equal((2, 1), (WidgetCatalog.Find("hero")!.MinCols, WidgetCatalog.Find("hero")!.MinRows));
        Assert.Equal((3, 2), (WidgetCatalog.Find("weekcal")!.MinCols, WidgetCatalog.Find("weekcal")!.MinRows));
    }

    [Fact]
    public void Old_settings_without_a_dashboard_load_the_defaults()
    {
        var folder = Directory.CreateTempSubdirectory("chaathan-settings").FullName;
        try
        {
            File.WriteAllText(Path.Combine(folder, "settings.json"), """{ "Character": "Chaathan Fluid", "Dashboard": null }""");
            var settings = new SettingsStore(folder).Load();
            Assert.Equal("glass", settings.Dashboard.Theme);
            Assert.Equal(DashboardSettings.DefaultHotkey, settings.Dashboard.Hotkey);
            Assert.False(settings.Dashboard.ListenForVoice);
            Assert.Equal(WidgetCatalog.All.Count, settings.Dashboard.Widgets.Count);
            Assert.True(settings.EnsureDeviceId());
            Assert.False(settings.EnsureDeviceId());
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    }

    // ---- hotkey and voice --------------------------------------------------------------------

    [Theory]
    [InlineData("Ctrl+Alt+D", HotkeyModifiers.Ctrl | HotkeyModifiers.Alt, "D")]
    [InlineData("win + shift + f9", HotkeyModifiers.Win | HotkeyModifiers.Shift, "F9")]
    [InlineData("Control+1", HotkeyModifiers.Ctrl, "1")]
    public void Hotkeys_are_read(string text, HotkeyModifiers modifiers, string key) =>
        Assert.Equal(new Hotkey(modifiers, key), Hotkey.Parse(text));

    [Theory]
    [InlineData("")]
    [InlineData("D")]
    [InlineData("Shift+D")] // would take a capital D from every app
    [InlineData("Ctrl+Alt")]
    [InlineData("Ctrl+D+E")]
    [InlineData("Ctrl+Space")]
    [InlineData("Ctrl+F25")]
    public void Unusable_hotkeys_are_refused(string text) => Assert.Null(Hotkey.Parse(text));

    [Fact]
    public void Hotkeys_print_back_the_same_way() => Assert.Equal("Ctrl+Alt+D", Hotkey.Parse("alt+ctrl+d")!.ToString());

    [Fact]
    public void Dashboard_can_be_said_only_when_the_bubble_offers_it()
    {
        Assert.DoesNotContain("dashboard", VoiceCommands.For(canSkip: true, canJoin: false).Keys);
        var phrases = VoiceCommands.For(canSkip: true, canJoin: false, canOpenDashboard: true);
        Assert.Equal(ReminderOutcome.Dashboard, phrases["dashboard"]);
        Assert.Equal(ReminderOutcome.Done, phrases["yes"]);
    }

    // ---- week --------------------------------------------------------------------------------

    private static DateTime T(int day, int hour, int minute = 0) => new(2026, 12, day, hour, minute, 0);

    [Fact]
    public void Overlapping_blocks_sit_side_by_side_and_others_take_the_full_width()
    {
        var blocks = new[]
        {
            ("review", T(18, 15), T(18, 16)),
            ("vendor", T(18, 15, 30), T(18, 16, 30)),
            ("walk", T(18, 19), T(18, 19, 30)),
        };

        var placed = WeekLayout.Arrange(blocks, b => b.Item2, b => b.Item3).ToDictionary(p => p.Item.Item1);

        Assert.Equal((0, 2), (placed["review"].Column, placed["review"].Columns));
        Assert.Equal((1, 2), (placed["vendor"].Column, placed["vendor"].Columns));
        Assert.Equal((0, 1), (placed["walk"].Column, placed["walk"].Columns));
    }

    [Fact]
    public void A_free_column_is_reused_inside_a_busy_stretch()
    {
        var blocks = new[]
        {
            ("long", T(18, 9), T(18, 12)),
            ("a", T(18, 9), T(18, 10)),
            ("b", T(18, 10), T(18, 11)),
        };
        var placed = WeekLayout.Arrange(blocks, b => b.Item2, b => b.Item3).ToDictionary(p => p.Item.Item1);
        Assert.Equal(1, placed["a"].Column);
        Assert.Equal(1, placed["b"].Column);
        Assert.All(placed.Values, p => Assert.Equal(2, p.Columns));
    }

    [Fact]
    public void Week_numbers_count_only_the_days_so_far()
    {
        var j = new Journal();
        j.AddWater(new Change("pc", T(14, 10)), 4); // Monday
        j.AddWater(new Change("pc", T(18, 10)), 8); // Friday, today
        var meetings = new[]
        {
            new Meeting("m1", "Standup", T(15, 10), T(15, 10, 30)),
            new Meeting("m2", "Holiday", T(16, 0), T(17, 0), IsAllDay: true),
        };

        var n = WeekStats.For(j, new DateOnly(2026, 12, 14), Today, meetings);

        Assert.Equal(2.4, n.WaterPerDay); // 12 glasses over 5 days
        Assert.Null(n.SleepPerNight);
        Assert.Equal(0.5, n.MeetingHours); // the all-day holiday doesn't count
        Assert.Null(WeekStats.For(j, new DateOnly(2026, 12, 21), Today, null).WaterPerDay); // next week hasn't started
    }

    // ---- snapshot ----------------------------------------------------------------------------

    private static DashboardSnapshot Snap(Journal j, DashboardSettings? s = null, IReadOnlyList<Meeting>? upcoming = null) =>
        DashboardSnapshot.Build(new DashboardInput(j, s ?? new DashboardSettings(), Now,
            new MeetingsInfo("ready", null, "me@example.com", Now), upcoming ?? [], 0, upcoming ?? [], []));

    [Fact]
    public void Snapshot_shows_today_and_the_week_behind_it()
    {
        var j = new Journal();
        j.AddWater(C, 4);
        var snap = Snap(j);

        Assert.Equal("2026-12-18", snap.Today);
        Assert.Equal("DEC 18", snap.MonthDay);
        Assert.Equal("Good afternoon.", snap.Greeting);
        Assert.Equal(4, snap.Water.Today);
        Assert.Equal(7, snap.Water.Week.Count);
        Assert.True(snap.Water.Week[^1].IsToday);
        Assert.Equal("December 14 – 20", snap.Week.Title);
        Assert.Equal(365, snap.Year.Heat.Count);
        Assert.Equal(-1, snap.Year.Heat[^1].Shade); // Dec 31 is still ahead
    }

    [Fact]
    public void Snapshot_lists_open_notes_first_and_finds_the_next_meeting()
    {
        var j = new Journal();
        var first = j.AddNote(C, "First")!;
        j.AddNote(C, "Second");
        j.ToggleNote(C, first.Id);
        var meetings = new[]
        {
            new Meeting("past", "Standup", T(18, 10), T(18, 10, 15)),
            new Meeting("next", "Design review", T(18, 15), T(18, 16), JoinUrl: "https://meet.google.com/abc-defg-hij"),
        };

        var snap = Snap(j, upcoming: meetings);

        Assert.Equal(["Second", "First"], snap.Notes.Select(n => n.Text));
        Assert.Equal("next", snap.Meetings.Next!.Id);
        Assert.True(snap.Meetings.Today.Single(m => m.Id == "past").Past);
        Assert.True(snap.Meetings.Today.Single(m => m.Id == "next").CanJoin);
        Assert.Contains(snap.Week.Days.Single(d => d.IsToday).Blocks, b => b.MeetingId == "next");
    }

    [Fact]
    public void Habits_with_a_time_show_on_the_week_calendar()
    {
        var j = new Journal();
        var habit = j.LiveHabits.First();
        habit.At = new TimeOnly(7, 0);
        var snap = Snap(j);
        Assert.All(snap.Week.Days, d => Assert.Contains(d.Blocks, b => b.Kind == "habit" && b.Start == 7));
    }

    // ---- commands ----------------------------------------------------------------------------

    [Fact]
    public void Commands_change_the_journal()
    {
        var j = new Journal();
        var s = new DashboardSettings();

        Assert.Equal(CommandEffect.Journal, Send(j, s, new { type = "water.add", delta = 1 }).Effect);
        Assert.Equal(CommandEffect.Journal, Send(j, s, new { type = "sleep.set", bed = "23:30", wake = "7:00" }).Effect);
        Assert.Equal(CommandEffect.Journal, Send(j, s, new { type = "note.add", text = "Buy flowers" }).Effect);
        Assert.Equal(CommandEffect.Journal, Send(j, s, new { type = "reading.add", minutes = 10, pages = 5 }).Effect);

        Assert.Equal(1, j.Glasses(Today));
        Assert.Equal(7.5, j.SleepOn(Today)!.Hours);
        Assert.Single(j.LiveNotes);
        Assert.Equal(10, j.ReadingMinutes(Today));
    }

    [Fact]
    public void A_command_that_changes_nothing_says_so()
    {
        var j = new Journal();
        var s = new DashboardSettings();
        Assert.Equal(CommandEffect.None, Send(j, s, new { type = "water.add", delta = -1 }).Effect); // already 0
        Assert.Equal(CommandEffect.None, Send(j, s, new { type = "note.toggle", id = Guid.NewGuid().ToString() }).Effect);
        Assert.Equal(CommandEffect.None, Send(j, s, new { type = "sleep.set", bed = "25:99" }).Effect);
        Assert.Equal(CommandEffect.None, Send(j, s, new { type = "sleep.hours", hours = 30 }).Effect);
    }

    [Fact]
    public void A_habit_can_be_ticked_for_the_last_seven_days_only()
    {
        var (j, s) = (new Journal(), new DashboardSettings());
        var habit = j.LiveHabits.First(h => !h.TicksWithReading);
        string Day(int back) => Today.AddDays(-back).ToString("yyyy-MM-dd");

        Assert.Equal(CommandEffect.Journal, Send(j, s, new { type = "habit.toggle", id = habit.Id.ToString(), date = Day(1) }).Effect);
        Assert.True(j.IsDone(habit, Today.AddDays(-1)));
        Assert.Equal(CommandEffect.Journal, Send(j, s, new { type = "habit.toggle", id = habit.Id.ToString() }).Effect);
        Assert.True(j.IsDone(habit, Today));
        Assert.Equal(CommandEffect.None, Send(j, s, new { type = "habit.toggle", id = habit.Id.ToString(), date = Day(7) }).Effect);
        Assert.Equal(CommandEffect.None, Send(j, s, new { type = "habit.toggle", id = habit.Id.ToString(), date = Day(-1) }).Effect);

        Assert.Equal(CommandEffect.Journal, Send(j, s, new { type = "habit.days", id = habit.Id.ToString(), days = new[] { 1, 2, 3, 4, 5 } }).Effect);
        Assert.Equal(CommandEffect.None, Send(j, s, new { type = "habit.days", id = habit.Id.ToString(), days = Array.Empty<int>() }).Effect);
        Assert.Equal(Journal.Weekdays, habit.Days);
    }

    [Fact]
    public void Sleep_hours_command_logs_the_night()
    {
        var (j, s) = (new Journal(), new DashboardSettings());
        Assert.Equal(CommandEffect.Journal, Send(j, s, new { type = "sleep.hours", hours = 7.25 }).Effect);
        Assert.Equal(7.25, j.SleepOn(Today)!.Hours);
    }

    [Theory]
    [InlineData("")]
    [InlineData("not json")]
    [InlineData("[]")]
    [InlineData("""{"type":"rm -rf"}""")]
    [InlineData("""{"type":"water.add","delta":"lots"}""")]
    [InlineData("""{"type":"note.add","text":12}""")]
    public void Bad_messages_are_ignored(string json) =>
        Assert.Equal(CommandEffect.None, DashboardCommands.Apply(json, new Journal(), new DashboardSettings(), C).Effect);

    [Fact]
    public void Numbers_from_the_page_are_limited()
    {
        var j = new Journal();
        Send(j, new DashboardSettings(), new { type = "water.add", delta = 1000 });
        Assert.Equal(5, j.Glasses(Today));
    }

    [Fact]
    public void Look_and_layout_change_the_settings_within_limits()
    {
        var j = new Journal();
        var s = new DashboardSettings();

        Assert.Equal(CommandEffect.Look, Send(j, s, new { type = "look.set", theme = "ocean", shade = 140, hue = -20 }).Effect);
        Assert.Equal(("ocean", 100, 0), (s.Theme, s.Shade, s.Hue));
        Send(j, s, new { type = "look.set", theme = "<script>" });
        Assert.Equal("ocean", s.Theme);

        var result = Send(j, s, new { type = "layout.set", widgets = new[] { new { id = "water", size = "2x2", visible = false, order = 0 } } });
        Assert.Equal(CommandEffect.Layout, result.Effect);
        Assert.Equal("water", s.Widgets[0].Id);
        Assert.False(s.Widgets[0].Visible);
        Assert.Equal(WidgetCatalog.All.Count, s.Widgets.Count);
    }

    [Fact]
    public void Join_and_week_commands_are_passed_on()
    {
        var j = new Journal();
        var s = new DashboardSettings();
        Assert.Equal(new CommandResult(CommandEffect.Join, "abc"), Send(j, s, new { type = "meeting.join", id = "abc" }));
        Assert.Equal(new CommandResult(CommandEffect.ShowWeek, WeekOffset: 52), Send(j, s, new { type = "week.show", offset = 999 }));
    }

    [Fact]
    public void Book_commands_add_log_pick_and_finish()
    {
        var j = new Journal();
        var s = new DashboardSettings();
        Assert.Equal(CommandEffect.Journal, Send(j, s, new { type = "book.add", title = "Deep Work", author = "Cal Newport", totalPages = 296, currentPage = 5, finishBy = "2026-12-31" }).Effect);
        var deep = j.CurrentBook!;
        Assert.Equal(new DateOnly(2026, 12, 31), deep.FinishBy);
        Assert.Equal(CommandResult.Nothing, Send(j, s, new { type = "book.add", title = "X", finishBy = "31/12/2026" })); // not a date
        Assert.Equal(CommandResult.Nothing, Send(j, s, new { type = "book.add", author = "No title" }));

        Assert.Equal(CommandEffect.Journal, Send(j, s, new { type = "book.page", id = deep.Id.ToString(), page = 25 }).Effect);
        Assert.Equal(20, j.ReadingPages(Today));

        j.AddBook(new Change("pc1", Now.AddMinutes(-1)), "Sapiens", "", 443, 0, null);
        j.PickBook(new Change("pc1", Now.AddMinutes(1)), j.Shelf.Single(b => b.Title == "Sapiens").Id);
        Assert.Equal("Sapiens", j.CurrentBook!.Title);
        Assert.Equal(CommandEffect.Journal, Send(j, s, new { type = "book.pick", id = deep.Id.ToString() }).Effect);
        Assert.Equal(deep, j.CurrentBook);
        Assert.Equal(CommandEffect.Journal, Send(j, s, new { type = "book.finish", id = deep.Id.ToString() }).Effect);
        Assert.Equal("Sapiens", j.CurrentBook!.Title);
        Assert.Equal(CommandResult.Nothing, Send(j, s, new { type = "book.pick", id = "not-a-guid" }));
    }

    [Fact]
    public void Reading_goal_can_be_in_pages()
    {
        var j = new Journal();
        Send(j, new DashboardSettings(), new { type = "goals.set", readingBy = "pages", readingPages = 25 });
        Assert.Equal((ReadingGoal.Pages, 25), (j.Goals.ReadingBy, j.Goals.ReadingPages));
        Send(j, new DashboardSettings(), new { type = "goals.set", readingBy = "chapters" });
        Assert.Equal(ReadingGoal.Pages, j.Goals.ReadingBy);

        j.AddReading(C, 15, 12);
        var r = DashboardSnapshot.Build(new DashboardInput(j, new DashboardSettings(), Now, new MeetingsInfo("setup", null, null, null), [], 0)).Reading;
        Assert.Equal(("pages", 25, 12), (r.GoalBy, r.Goal, r.Done));
        Assert.Equal(15, r.Minutes);
    }

    [Fact]
    public void Snapshot_works_out_the_pages_a_day_to_finish_on_time()
    {
        var j = new Journal();
        // Dec 18 to Dec 27 is 10 days, today included; 100 pages left plus the 0 read today.
        var book = j.AddBook(C, "Deep Work", "Cal Newport", 300, 200, new DateOnly(2026, 12, 27))!;
        var sapiens = j.AddBook(new Change("pc1", Now.AddMinutes(-5)), "Sapiens", "", 443, 0, null)!;
        var finished = j.AddBook(C, "Done", "", 10, 0, null)!;
        j.FinishBook(C, finished.Id);
        j.PickBook(new Change("pc1", Now.AddMinutes(1)), book.Id);

        var r = DashboardSnapshot.Build(new DashboardInput(j, new DashboardSettings(), Now, new MeetingsInfo("setup", null, null, null), [], 0)).Reading;
        var b = r.Book!;
        Assert.Equal(("Deep Work", "Cal Newport", 100, 67), (b.Title, b.Author, b.PagesLeft, b.Percent));
        Assert.Equal(10, b.PagesADay);
        Assert.Equal("Dec 27", b.FinishByText);
        Assert.False(b.Overdue);
        Assert.Null(b.DaysLeft); // no reading logged yet, and the goal is in minutes
        Assert.Equal(sapiens.Id.ToString(), Assert.Single(r.Shelf).Id);
        Assert.Equal("Dec 18", Assert.Single(r.Finished).FinishedText);
        Assert.InRange(b.Hue, 0, 359);
    }

    [Fact]
    public void Day_show_opens_a_day_within_a_year_and_closes_with_no_date()
    {
        var (j, s) = (new Journal(), new DashboardSettings());
        Assert.Equal(new CommandResult(CommandEffect.ShowDay, Day: new DateOnly(2026, 12, 15)), Send(j, s, new { type = "day.show", date = "2026-12-15" }));
        Assert.Equal(new CommandResult(CommandEffect.ShowDay), Send(j, s, new { type = "day.show", date = "" }));
        Assert.Equal(new CommandResult(CommandEffect.ShowDay), Send(j, s, new { type = "day.show" }));
        Assert.Equal(CommandEffect.None, Send(j, s, new { type = "day.show", date = "2020-01-01" }).Effect); // older than the journal keeps
        Assert.Equal(CommandEffect.None, Send(j, s, new { type = "day.show", date = "15/12/2026" }).Effect);
    }

    [Fact]
    public void A_past_day_shows_what_was_logged_that_day()
    {
        var j = new Journal();
        var day = Today.AddDays(-3);
        var then = new Change("pc1", day.ToDateTime(new TimeOnly(9, 0)));
        j.AddWater(then, 5);
        j.SetSleep(then, day, new TimeOnly(23, 0), new TimeOnly(6, 30));
        var book = j.AddBook(then, "Deep Work", "Cal Newport", 300, 0, null)!;
        j.AddReading(then, 20, 12, book.Id);
        j.ToggleHabit(then, j.LiveHabits.First().Id, day);
        var note = j.AddNote(then, "Call the bank")!;
        j.ToggleNote(new Change("pc1", day.ToDateTime(new TimeOnly(17, 0))), note.Id);
        j.AddNote(C, "Added today, not then");
        j.AddWater(C, 2); // today's glasses stay out of it

        var meetings = new List<Meeting>
        {
            new("w1", "Planning", T(15, 11), T(15, 12)),
            new("w2", "Other day", T(16, 11), T(16, 12)),
        };
        var d = DashboardSnapshot.Build(new DashboardInput(j, new DashboardSettings(), Now, new MeetingsInfo("ready", null, null, Now), [],
            Day: day, DayMeetings: meetings)).Day!;

        Assert.Equal(("2026-12-15", "Tuesday, December 15", "3 days ago"), (d.Date, d.Title, d.When));
        Assert.False(d.IsFuture);
        Assert.Equal((5, "23:00", "06:30", 7.5), (d.Water, d.Bed, d.Wake, d.SleepHours));
        Assert.Equal((20, 12), (d.ReadingMinutes, d.ReadingPages));
        Assert.Equal(("Deep Work", 12, 20), (Assert.Single(d.Books).Title, d.Books[0].Pages, d.Books[0].Minutes));
        Assert.Equal(2, d.Habits.Count(h => h.Done)); // the one ticked, and "Read before bed" from the reading
        Assert.Equal(["Call the bank"], d.NotesDone);
        Assert.Equal(["Call the bank"], d.NotesAdded);
        Assert.Equal(("ready", "Planning", "11:00"), (d.MeetingsState, Assert.Single(d.Meetings).Subject, d.Meetings[0].Time));
        Assert.Equal(("2026-12-14", "2026-12-16"), (d.Prev, d.Next));
        Assert.InRange(d.Percent!.Value, 1, 100);
    }

    [Fact]
    public void A_day_to_come_has_no_score_and_waits_for_its_meetings()
    {
        var day = Today.AddDays(9);
        var d = DashboardSnapshot.Build(new DashboardInput(new Journal(), new DashboardSettings(), Now, new MeetingsInfo("ready", null, null, Now), [],
            Day: day)).Day!;
        Assert.True(d.IsFuture);
        Assert.Null(d.Percent);
        Assert.Empty(d.Habits);
        Assert.Equal(("in 9 days", "loading"), (d.When, d.MeetingsState));

        var off = DashboardSnapshot.Build(new DashboardInput(new Journal(), new DashboardSettings(), Now, new MeetingsInfo("setup", null, null, null), [],
            Day: Today.AddDays(-CommandResult.DayRange))).Day!;
        Assert.Equal("off", off.MeetingsState);
        Assert.Null(off.Prev); // the edge of the year kept
    }

    [Fact]
    public void The_book_arrows_keep_the_order_the_books_were_added_in()
    {
        var j = new Journal();
        var c = j.AddBook(new Change("pc1", Now.AddMinutes(-10)), "C", "", 100, 0, null)!;
        var b = j.AddBook(new Change("pc1", Now.AddMinutes(-20)), "B", "", 100, 0, null)!;
        var a = j.AddBook(new Change("pc1", Now.AddDays(-3)), "A", "", 100, 0, null)!; // added first, by date
        ReadingView Read() => DashboardSnapshot.Build(new DashboardInput(j, new DashboardSettings(), Now, new MeetingsInfo("setup", null, null, null), [], 0)).Reading;

        j.PickBook(new Change("pc1", Now), a.Id);
        var r = Read();
        Assert.Equal((1, 3, "C", "B"), (r.Position, r.Count, r.Prev!.Title, r.Next!.Title)); // wraps round

        j.PickBook(new Change("pc1", Now.AddMinutes(1)), b.Id); // › from A
        r = Read();
        Assert.Equal((2, "A", "C"), (r.Position, r.Prev!.Title, r.Next!.Title)); // › goes on to C, not back to A

        j.FinishBook(new Change("pc1", Now.AddMinutes(2)), b.Id);
        j.FinishBook(new Change("pc1", Now.AddMinutes(3)), c.Id);
        r = Read();
        Assert.Equal((1, 1), (r.Position, r.Count));
        Assert.Null(r.Prev);
        Assert.Null(r.Next);
    }

    [Fact]
    public void A_missed_finish_date_is_overdue()
    {
        var j = new Journal();
        j.AddBook(C, "Late", "", 100, 40, new DateOnly(2026, 12, 1));
        var b = DashboardSnapshot.Build(new DashboardInput(j, new DashboardSettings(), Now, new MeetingsInfo("setup", null, null, null), [], 0)).Reading.Book!;
        Assert.True(b.Overdue);
        Assert.Equal(60, b.PagesADay);
    }

    [Theory]
    [InlineData("drag", WindowAction.Drag)]
    [InlineData("toggle", WindowAction.Toggle)]
    [InlineData("screen", WindowAction.NextScreen)]
    [InlineData("min", WindowAction.Minimize)]
    public void Window_commands_are_passed_on(string action, WindowAction expected)
    {
        var r = Send(new Journal(), new DashboardSettings(), new { type = "window", action });
        Assert.Equal(CommandEffect.Window, r.Effect);
        Assert.Equal(expected, r.Window);
    }

    [Fact]
    public void Unknown_window_command_does_nothing()
    {
        Assert.Equal(CommandResult.Nothing, Send(new Journal(), new DashboardSettings(), new { type = "window", action = "maximize" }));
        Assert.Equal(CommandResult.Nothing, Send(new Journal(), new DashboardSettings(), new { type = "window" }));
    }

    [Fact]
    public void Old_settings_without_a_window_place_open_full_screen()
    {
        var dir = Path.Combine(Path.GetTempPath(), "chaathan-test-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        try
        {
            File.WriteAllText(Path.Combine(dir, "settings.json"), """{ "Dashboard": { "Theme": "ember", "Window": null } }""");
            var s = new SettingsStore(dir).Load();
            Assert.False(s.Dashboard.Window.Floating);
            Assert.Null(s.Dashboard.Window.Bounds);
        }
        finally
        {
            Directory.Delete(dir, true);
        }
    }

    // ---- tabs and the welcome name ----------------------------------------------------------

    [Fact]
    public void Tab_order_keeps_known_tabs_once_and_adds_the_missing_ones()
    {
        Assert.Equal(["year", "today", "week", "knowledge", "projects"], WidgetCatalog.OrderTabs(["year", "bogus", "today", "year", null]));
        Assert.Equal(WidgetCatalog.Tabs, WidgetCatalog.OrderTabs(null));
    }

    [Fact]
    public void Dragging_a_tab_saves_the_new_order_and_the_snapshot_shows_it()
    {
        var j = new Journal();
        var s = new DashboardSettings();
        Assert.Equal(CommandEffect.Layout, Send(j, s, new { type = "tabs.order", tabs = new[] { "knowledge", "today", "week", "year" } }).Effect);
        Assert.Equal(["knowledge", "today", "week", "year", "projects"], s.TabOrder); // a tab it left out keeps a place
        Assert.Equal(CommandEffect.None, Send(j, s, new { type = "tabs.order", tabs = new[] { "knowledge", "today", "week", "year" } }).Effect);
        Assert.Equal(CommandEffect.None, Send(j, s, new { type = "tabs.order", tabs = "today" }).Effect);
    }

    [Fact]
    public void The_profile_name_is_tidied_and_saved()
    {
        var s = new DashboardSettings();
        Assert.Equal(CommandEffect.Layout, Send(new Journal(), s, new { type = "profile.set", name = "  Arjun \n Mukundan " }).Effect);
        Assert.Equal("Arjun Mukundan", s.ProfileName);
        Assert.Equal(WidgetCatalog.MaxProfileName, WidgetCatalog.CleanName(new string('a', 90)).Length);
        Send(new Journal(), s, new { type = "profile.set", name = "" });
        Assert.Equal("", s.ProfileName);
    }

    [Fact]
    public void The_greeting_uses_the_name_when_there_is_one()
    {
        Assert.Equal("Good evening, Arjun Mukundan.", DashboardSnapshot.Greet(new DateTime(2026, 12, 21, 19, 0, 0), "Arjun Mukundan"));
        Assert.Equal("Good morning.", DashboardSnapshot.Greet(new DateTime(2026, 12, 21, 8, 0, 0), ""));
    }
}

public sealed class WindowGeometryTests
{
    // Two 1920x1080 monitors side by side, each with a 48 px taskbar at the bottom.
    private static readonly ScreenArea Left = new(new(0, 0, 1920, 1080), new(0, 0, 1920, 1032));
    private static readonly ScreenArea Right = new(new(1920, 0, 1920, 1080), new(1920, 0, 1920, 1032));
    private static readonly IReadOnlyList<ScreenArea> Both = WindowGeometry.Ordered([Right, Left]);

    [Fact]
    public void Screens_are_ordered_left_to_right()
    {
        Assert.Equal(Left, Both[0]);
        Assert.Equal(Right, Both[1]);
    }

    [Fact]
    public void A_window_belongs_to_the_screen_holding_most_of_it()
    {
        Assert.Equal(1, WindowGeometry.ScreenOf(Both, new ScreenRect(1800, 100, 800, 600)));
        Assert.Equal(0, WindowGeometry.ScreenOf(Both, new ScreenRect(1500, 100, 800, 600)));
        Assert.Equal(1, WindowGeometry.ScreenAt(Both, 2000, 10));
        Assert.Equal(0, WindowGeometry.ScreenAt(Both, -50, 10)); // off every screen: the first
    }

    [Fact]
    public void First_float_is_three_quarters_centred_in_the_free_area()
    {
        Assert.Equal(new ScreenRect(240, 129, 1440, 774), WindowGeometry.Centered(Left.Work));
    }

    [Fact]
    public void Saved_bounds_come_back_when_still_on_a_screen()
    {
        var saved = new ScreenRect(2100, 80, 1000, 700);
        Assert.Equal(saved, WindowGeometry.Restore(saved, Both, Left));
    }

    [Fact]
    public void Saved_bounds_on_an_unplugged_monitor_start_fresh()
    {
        var saved = new ScreenRect(2100, 80, 1000, 700);
        Assert.Equal(WindowGeometry.Centered(Left.Work), WindowGeometry.Restore(saved, [Left], Left));
        Assert.Equal(WindowGeometry.Centered(Left.Work), WindowGeometry.Restore(null, Both, Left));
    }

    [Fact]
    public void Saved_bounds_hanging_off_the_edge_are_pulled_in()
    {
        var r = WindowGeometry.Restore(new ScreenRect(1500, 600, 800, 600), [Left], Left);
        Assert.Equal(new ScreenRect(1120, 432, 800, 600), r);
    }

    [Fact]
    public void Moving_to_the_next_screen_keeps_the_relative_place()
    {
        var r = WindowGeometry.MoveTo(new ScreenRect(0, 0, 960, 516), Left.Work, Right.Work);
        Assert.Equal(new ScreenRect(1920, 0, 960, 516), r);
        var centred = WindowGeometry.Centered(Left.Work);
        Assert.Equal(WindowGeometry.Centered(Right.Work), WindowGeometry.MoveTo(centred, Left.Work, Right.Work));
    }

    [Fact]
    public void Moving_to_a_smaller_screen_shrinks_the_window()
    {
        var small = new ScreenRect(1920, 0, 1280, 720);
        var r = WindowGeometry.MoveTo(new ScreenRect(100, 100, 1600, 900), Left.Work, small);
        Assert.Equal(1280, r.Width);
        Assert.Equal(720, r.Height);
        Assert.Equal(small.Left, r.Left);
    }

    [Fact]
    public void Pulling_out_keeps_the_pointer_on_the_bar()
    {
        // Grabbed three quarters along the bar: the floating window is three quarters along too.
        var r = WindowGeometry.PullOut(Left.Bounds, new ScreenRect(0, 0, 1000, 700), 1440, 30);
        Assert.Equal(new ScreenRect(690, 6, 1000, 700), r);
    }

    [Fact]
    public void Fit_never_goes_below_the_minimum_unless_the_screen_is_smaller()
    {
        var work = new ScreenRect(0, 0, 1920, 1032);
        Assert.Equal(WindowGeometry.MinWidth, WindowGeometry.Fit(new ScreenRect(10, 10, 100, 100), work).Width);
        var tiny = new ScreenRect(0, 0, 500, 300);
        Assert.Equal(tiny, WindowGeometry.Fit(new ScreenRect(0, 0, 900, 900), tiny));
    }
}
