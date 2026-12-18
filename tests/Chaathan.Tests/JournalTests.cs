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
        j.SetBook(At(Noon), "Atomic Habits", 320, 300);
        j.AddReading(At(Noon), 20, 30);
        Assert.Equal(320, j.Book!.CurrentPage);
        Assert.Equal(30, j.ReadingPages(Today));
        Assert.Equal(1, j.Book.Progress);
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
