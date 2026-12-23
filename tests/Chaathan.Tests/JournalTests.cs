using Chaathan.Core;
using Xunit;

namespace Chaathan.Tests;

public sealed class JournalTests : IDisposable
{
    private static readonly DateTime Noon = new(2026, 12, 18, 12, 0, 0, DateTimeKind.Local);
    private static readonly DateOnly Today = DateOnly.FromDateTime(Noon);
    private readonly string _folder = Directory.CreateTempSubdirectory("chaathan-journal").FullName;

    public void Dispose() => Directory.Delete(_folder, recursive: true);

    private static Change At(DateTime when, string device = "pc1") => new(device, when);

    [Fact]
    public void Water_adds_up_and_never_goes_below_zero()
    {
        var j = new Journal();
        Assert.Equal(1, j.AddWater(At(Noon), 1));
        Assert.Equal(2, j.AddWater(At(Noon), 1));
        Assert.Equal(0, j.AddWater(At(Noon), -5));
        Assert.Equal(0, j.AddWater(At(Noon), -1));
        Assert.Equal(0, j.Glasses(Today.AddDays(1))); // a new day starts at 0
    }

    [Fact]
    public void Water_from_two_devices_adds_up_after_a_merge()
    {
        var pc = new Journal();
        var laptop = new Journal();
        pc.AddWater(At(Noon, "pc"), 1);
        pc.AddWater(At(Noon, "pc"), 1);
        laptop.AddWater(At(Noon, "laptop"), 1);

        pc.Merge(laptop);

        Assert.Equal(3, pc.Glasses(Today));
    }

    [Fact]
    public void Merging_the_same_journal_twice_changes_nothing()
    {
        var a = new Journal();
        var b = new Journal();
        b.AddWater(At(Noon, "b"), 2);
        b.AddNote(At(Noon, "b"), "Call the electrician");

        a.Merge(b);
        a.Merge(b);

        Assert.Equal(2, a.Glasses(Today));
        Assert.Single(a.LiveNotes);
    }

    [Theory]
    [InlineData("23:30", "07:00", 7.5)]
    [InlineData("01:00", "08:15", 7.25)]
    [InlineData("13:00", "14:30", 1.5)] // a nap
    public void Sleep_hours_wrap_past_midnight(string bed, string wake, double hours)
    {
        var j = new Journal();
        j.SetSleep(At(Noon), Today, TimeOnly.Parse(bed), TimeOnly.Parse(wake));
        Assert.Equal(hours, j.SleepOn(Today)!.Hours);
    }

    [Fact]
    public void Sleep_hours_can_be_typed_in_and_times_replace_them()
    {
        var j = new Journal();
        j.SetSleep(At(Noon), Today, new(23, 0), new(6, 0));
        j.SetSleepHours(At(Noon), Today, 6.5);
        var night = j.SleepOn(Today)!;
        Assert.Equal((6.5, null, null), (night.Hours, night.Bed, night.Wake));

        j.SetSleep(At(Noon), Today, new(22, 0), new(6, 0));
        Assert.Equal(8, j.SleepOn(Today)!.Hours);

        j.SetSleepHours(At(Noon), Today, null);
        Assert.Null(j.SleepOn(Today)!.Hours);
    }

    [Fact]
    public void Sleep_needs_both_times() =>
        Assert.Null(new SleepRecord { Bed = new TimeOnly(23, 0) }.Hours);

    [Fact]
    public void The_newest_sleep_wins_a_merge()
    {
        var pc = new Journal();
        var laptop = new Journal();
        pc.SetSleep(At(Noon, "pc"), Today, new(23, 0), new(6, 0));
        laptop.SetSleep(At(Noon.AddMinutes(5), "laptop"), Today, new(23, 30), new(7, 0));

        pc.Merge(laptop);

        Assert.Single(pc.Sleep);
        Assert.Equal(7.5, pc.SleepOn(Today)!.Hours);
    }

    [Fact]
    public void A_deleted_note_stays_deleted_after_a_merge_with_an_older_copy()
    {
        var pc = new Journal();
        var note = pc.AddNote(At(Noon, "pc"), "Buy flowers")!;
        var laptop = new Journal();
        laptop.Merge(pc); // the laptop has the note too

        pc.DeleteNote(At(Noon.AddMinutes(1), "pc"), note.Id);
        pc.Merge(laptop);

        Assert.Empty(pc.LiveNotes);
    }

    [Fact]
    public void Notes_are_trimmed_and_empty_ones_refused()
    {
        var j = new Journal();
        Assert.Null(j.AddNote(At(Noon), "   "));
        Assert.Equal("Book dentist", j.AddNote(At(Noon), "  Book dentist \n")!.Text);
        Assert.Equal(Journal.MaxText, j.AddNote(At(Noon), new string('x', 5000))!.Text.Length);
    }

    [Fact]
    public void Ticking_a_note_records_when()
    {
        var j = new Journal();
        var note = j.AddNote(At(Noon), "Plan the trip")!;
        j.ToggleNote(At(Noon.AddHours(1)), note.Id);
        Assert.True(note.Done);
        Assert.Equal(Noon.AddHours(1), note.DoneAt);
        j.ToggleNote(At(Noon.AddHours(2)), note.Id);
        Assert.Null(note.DoneAt);
    }

    [Fact]
    public void A_streak_counts_back_from_today_or_yesterday()
    {
        var j = new Journal();
        var habit = j.LiveHabits.First(h => !h.TicksWithReading);
        for (var i = 1; i <= 3; i++)
            j.ToggleHabit(At(Noon.AddDays(-i)), habit.Id, Today.AddDays(-i));

        Assert.Equal(3, j.Streak(habit, Today)); // today still open
        j.ToggleHabit(At(Noon), habit.Id, Today);
        Assert.Equal(4, j.Streak(habit, Today));
        j.ToggleHabit(At(Noon.AddDays(-2)), habit.Id, Today.AddDays(-2)); // a gap
        Assert.Equal(2, j.Streak(habit, Today));
    }

    [Fact]
    public void A_habits_days_off_neither_break_nor_add_to_its_streak()
    {
        var j = new Journal();
        var habit = j.LiveHabits.First(h => !h.TicksWithReading);
        Assert.True(j.SetHabitDays(At(Noon), habit.Id, Journal.Weekdays));
        Assert.False(j.SetHabitDays(At(Noon), habit.Id, Journal.Weekdays)); // no change
        Assert.False(j.SetHabitDays(At(Noon), habit.Id, [])); // it needs a day

        // Today is Friday the 18th: tick Mon-Thu this week and last Friday; the weekend between is off.
        foreach (var back in new[] { 1, 2, 3, 4, 7 })
            j.ToggleHabit(At(Noon.AddDays(-back)), habit.Id, Today.AddDays(-back));

        Assert.Equal(5, j.Streak(habit, Today));
        Assert.DoesNotContain(habit, j.DueHabits(Today.AddDays(1))); // Saturday
        Assert.Contains(habit, j.DueHabits(Today));
    }

    [Fact]
    public void The_day_score_counts_only_the_habits_that_ran_that_day()
    {
        var j = new Journal();
        foreach (var h in j.LiveHabits.ToList())
            j.SetHabitDays(At(Noon), h.Id, [DayOfWeek.Monday]);
        var saturday = Today.AddDays(1);
        j.AddWater(At(Noon.AddDays(1)), 8);
        // No habit runs on Saturday, so they aren't a part of its score: water alone is 1 of 3 parts.
        Assert.Equal(Math.Round(1 / 3.0, 4), j.DayScore(saturday));
    }

    [Fact]
    public void Read_before_bed_ticks_itself_when_reading_is_logged_but_can_be_unticked()
    {
        var j = new Journal();
        var read = j.LiveHabits.Single(h => h.TicksWithReading);
        Assert.False(j.IsDone(read, Today));

        j.AddReading(At(Noon), 10, 0);
        Assert.True(j.IsDone(read, Today));

        j.ToggleHabit(At(Noon), read.Id, Today);
        Assert.False(j.IsDone(read, Today));
    }

    [Fact]
    public void Default_habits_have_fixed_ids_so_two_new_installs_merge_into_one_set()
    {
        var a = new Journal();
        a.Merge(new Journal());
        Assert.Equal(4, a.LiveHabits.Count());
    }

    [Fact]
    public void Reading_pages_move_the_book_on_and_stop_at_its_end()
    {
        var j = new Journal();
        var book = j.AddBook(At(Noon), "Atomic Habits", "James Clear", 320, 300, null)!;
        j.AddReading(At(Noon), 20, 30);
        Assert.Equal(320, book.CurrentPage);
        Assert.Equal(20, j.ReadingPages(Today)); // only the 20 pages the book had left
        Assert.Equal(20, j.PagesIn(book.Id, Today));
        Assert.Equal(1, book.Progress);
        Assert.True(book.AtEnd);
    }

    [Fact]
    public void A_new_book_needs_a_title_and_becomes_the_current_one()
    {
        var j = new Journal();
        Assert.Null(j.AddBook(At(Noon), "   ", "Someone", 100, 0, null));
        var first = j.AddBook(At(Noon), "Deep Work", "Cal Newport", 296, 5, null)!;
        var second = j.AddBook(At(Noon.AddMinutes(1)), "Sapiens", "", 443, 0, null)!;
        Assert.Equal(second, j.CurrentBook);
        Assert.Equal([second, first], j.Shelf);
        Assert.Equal("Cal Newport", first.Author);
    }

    [Fact]
    public void Picking_a_book_makes_it_current_and_finishing_moves_to_the_next()
    {
        var j = new Journal();
        var a = j.AddBook(At(Noon), "A", "", 100, 0, null)!;
        var b = j.AddBook(At(Noon.AddMinutes(1)), "B", "", 100, 0, null)!;
        Assert.True(j.PickBook(At(Noon.AddMinutes(2)), a.Id));
        Assert.False(j.PickBook(At(Noon.AddMinutes(3)), a.Id)); // already current
        Assert.Equal(a, j.CurrentBook);

        Assert.True(j.FinishBook(At(Noon.AddMinutes(4)), a.Id));
        Assert.Equal(100, a.CurrentPage);
        Assert.Equal(Today, a.Finished);
        Assert.Equal(b, j.CurrentBook);
        Assert.Equal([a], j.FinishedIn(2026));
        Assert.False(j.PickBook(At(Noon.AddMinutes(5)), a.Id)); // finished books aren't picked
    }

    [Fact]
    public void Being_on_a_page_logs_the_pages_read_since()
    {
        var j = new Journal();
        var book = j.AddBook(At(Noon), "Deep Work", "Cal Newport", 296, 5, null)!;
        Assert.True(j.SetPage(At(Noon), book.Id, 25));
        Assert.Equal(25, book.CurrentPage);
        Assert.Equal(20, j.PagesIn(book.Id, Today));

        // A typo and its fix cancel out.
        j.SetPage(At(Noon), book.Id, 250);
        j.SetPage(At(Noon), book.Id, 30);
        Assert.Equal(25, j.PagesIn(book.Id, Today));

        // Going back before today's start is a correction: today's count stops at 0.
        j.SetPage(At(Noon), book.Id, 1);
        Assert.Equal(0, j.PagesIn(book.Id, Today));
        Assert.Equal(1, book.CurrentPage);

        Assert.False(j.SetPage(At(Noon), book.Id, 1)); // no change
        j.SetPage(At(Noon), book.Id, 9999);
        Assert.Equal(296, book.CurrentPage); // never past the end
    }

    [Fact]
    public void Pages_go_to_the_book_they_were_read_in()
    {
        var j = new Journal();
        var a = j.AddBook(At(Noon), "A", "", 100, 0, null)!;
        var b = j.AddBook(At(Noon.AddMinutes(1)), "B", "", 100, 0, null)!;
        j.AddReading(At(Noon), 0, 10, a.Id);
        j.AddReading(At(Noon), 0, 4); // the current book: B
        Assert.Equal((10, 4), (a.CurrentPage, b.CurrentPage));
        Assert.Equal(14, j.ReadingPages(Today));
        j.AddReading(At(Noon), 0, -50, a.Id); // only today's 10 can be taken back
        Assert.Equal(0, a.CurrentPage);
        Assert.Equal(4, j.ReadingPages(Today));
    }

    [Fact]
    public void Editing_a_book_fixes_it_without_logging_reading()
    {
        var j = new Journal();
        var book = j.AddBook(At(Noon), "Deep Wrok", "", 0, 0, null)!;
        Assert.True(j.EditBook(At(Noon), book.Id, "Deep Work", "Cal Newport", 296, 120, new DateOnly(2027, 1, 31)));
        Assert.Equal(("Deep Work", "Cal Newport", 296, 120), (book.Title, book.Author, book.TotalPages, book.CurrentPage));
        Assert.Equal(new DateOnly(2027, 1, 31), book.FinishBy);
        Assert.Equal(0, j.ReadingPages(Today));
        Assert.False(j.EditBook(At(Noon), book.Id, "", "x", 1, 1, null));
    }

    [Fact]
    public void A_deleted_book_stays_deleted_after_a_merge()
    {
        var pc = new Journal();
        var book = pc.AddBook(At(Noon), "Secret diary", "Me", 100, 0, null)!;
        var laptop = new Journal();
        laptop.Merge(pc);
        pc.DeleteBook(At(Noon.AddMinutes(1)), book.Id);
        Assert.Equal("", pc.Books.Single().Title); // nothing of it is kept

        laptop.Merge(pc);
        pc.Merge(laptop);
        Assert.Empty(pc.Shelf);
        Assert.Empty(laptop.Shelf);
    }

    [Theory]
    [InlineData("Deep Work By Cal Newport", "Deep Work", "Cal Newport")]
    [InlineData("Stand by Me", "Stand", "Me")]
    [InlineData("Atomic Habits", "Atomic Habits", "")]
    [InlineData("By the Book", "By the Book", "")]
    [InlineData("Killing time by the river near the old mill house", "Killing time by the river near the old mill house", "")]
    public void An_old_title_is_split_into_title_and_author(string text, string title, string author)
    {
        Assert.Equal((title, author), Journal.SplitByline(text));
    }

    [Fact]
    public void The_one_book_of_an_old_journal_moves_to_the_shelf()
    {
        File.WriteAllText(Path.Combine(_folder, "journal.json"), """
            { "Version": 2, "Book": { "Id": "11111111-2222-3333-4444-555555555555", "Title": "Deep Work By Cal Newport",
              "TotalPages": 0, "CurrentPage": 5, "UpdatedAt": "2026-12-18T10:00:00Z", "DeviceId": "pc1" } }
            """);
        var store = new JournalStore(_folder);
        var j = store.Load();
        var book = Assert.Single(j.Books);
        Assert.Equal(("Deep Work", "Cal Newport", 5), (book.Title, book.Author, book.CurrentPage));
        Assert.Equal(book, j.CurrentBook);
        Assert.Null(j.OldBook);
        Assert.Equal(Journal.CurrentVersion, j.Version);

        store.Save(j);
        Assert.DoesNotContain("\"Book\":", File.ReadAllText(store.FilePath));
        Assert.Single(store.Load().Books); // loading again doesn't add it twice
    }

    [Fact]
    public void A_pages_goal_scores_the_day_by_pages()
    {
        var j = new Journal();
        j.Goals.ReadingBy = ReadingGoal.Pages;
        j.Goals.ReadingPages = 10;
        j.AddReading(At(Noon), 0, 10);
        var byPages = j.DayScore(Today);
        j.Goals.ReadingBy = ReadingGoal.Minutes;
        Assert.True(byPages > j.DayScore(Today));
    }

    [Fact]
    public void Area_scores_are_kept_per_iso_week()
    {
        var j = new Journal();
        j.SetAreaScore(At(Noon), 0, 7);
        j.SetAreaScore(At(Noon), 1, 42); // clamped
        Assert.Equal("2026-W51", Journal.WeekKey(Today));
        Assert.Equal([7, 10, 0, 0, 0, 0, 0, 0], j.AreaScoresFor(Today));
        Assert.All(j.AreaScoresFor(Today.AddDays(-7)), s => Assert.Equal(0, s));
    }

    [Theory]
    [InlineData(0, 0)]
    [InlineData(0.01, 1)]
    [InlineData(0.25, 1)]
    [InlineData(0.26, 2)]
    [InlineData(0.75, 3)]
    [InlineData(1, 4)]
    public void Day_scores_become_five_shades(double score, int shade) => Assert.Equal(shade, Journal.Shade(score));

    [Fact]
    public void A_day_meeting_every_goal_scores_one()
    {
        var j = new Journal();
        j.AddWater(At(Noon), 8);
        j.SetSleep(At(Noon), Today, new(22, 0), new(6, 0));
        j.AddReading(At(Noon), 30, 0);
        foreach (var h in j.LiveHabits.Where(h => !h.TicksWithReading).ToList())
            j.ToggleHabit(At(Noon), h.Id, Today);

        Assert.Equal(1, j.DayScore(Today));
        Assert.Equal(0, j.DayScore(Today.AddDays(-1)));
    }

    [Fact]
    public void Prune_drops_old_logs_but_keeps_recent_ones()
    {
        var j = new Journal();
        j.AddWater(At(Noon.AddDays(-500)), 1);
        j.AddWater(At(Noon), 1);
        j.Prune(Today);
        Assert.Single(j.Water);
    }

    [Fact]
    public void Week_starts_on_monday() =>
        Assert.Equal(new DateOnly(2026, 12, 14), Journal.WeekStart(Today));

    [Fact]
    public void The_store_round_trips_and_keeps_a_broken_file_aside()
    {
        var store = new JournalStore(_folder);
        var j = new Journal();
        j.AddWater(At(Noon), 3);
        j.SetSleep(At(Noon), Today, new(23, 30), new(7, 0));
        store.Save(j);

        var loaded = store.Load();
        Assert.Equal(3, loaded.Glasses(Today));
        Assert.Equal(7.5, loaded.SleepOn(Today)!.Hours);

        File.WriteAllText(store.FilePath, "{ not json");
        Assert.Equal(0, store.Load().Glasses(Today));
        Assert.True(File.Exists(Path.Combine(_folder, "journal.broken.json")));
    }

    [Fact]
    public void A_hand_edited_file_with_nulls_still_loads()
    {
        var store = new JournalStore(_folder);
        File.WriteAllText(store.FilePath, """{ "Water": null, "Habits": null, "Goals": null, "LifeAreas": null }""");
        var j = store.Load();
        Assert.Equal(4, j.LiveHabits.Count());
        Assert.Equal(8, j.Goals.WaterGlasses);
        Assert.Equal(0, j.AddWater(At(Noon), 0));
    }
}
