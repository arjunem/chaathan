using Chaathan.Core;
using Xunit;

namespace Chaathan.Tests;

public class ReminderEngineTests
{
    // 2026-12-07 is a Monday.
    private static readonly DateTime Monday = new(2026, 12, 7);

    private sealed class FakeClock(DateTime start)
    {
        public DateTime Now { get; set; } = start;
    }

    private static (ReminderEngine Engine, FakeClock Clock) Create(DateTime start, ReminderDefinition? water = null)
    {
        var clock = new FakeClock(start);
        var engine = new ReminderEngine([water ?? ReminderDefinition.Water()], () => clock.Now);
        return (engine, clock);
    }

    [Fact]
    public void Next_is_one_interval_later_inside_hours()
    {
        var next = ReminderEngine.ComputeNext(ReminderDefinition.Water(), Monday.AddHours(10));
        Assert.Equal(Monday.AddHours(10).AddMinutes(45), next);
    }

    [Fact]
    public void Before_hours_waits_for_window_start_plus_interval()
    {
        var next = ReminderEngine.ComputeNext(ReminderDefinition.Water(), Monday.AddHours(7));
        Assert.Equal(Monday.AddHours(9).AddMinutes(45), next);
    }

    [Fact]
    public void After_hours_on_friday_skips_to_monday()
    {
        var friday = Monday.AddDays(4).AddHours(17).AddMinutes(30);
        var next = ReminderEngine.ComputeNext(ReminderDefinition.Water(), friday);
        Assert.Equal(Monday.AddDays(7).AddHours(9).AddMinutes(45), next);
    }

    [Fact]
    public void No_days_means_never()
    {
        var r = ReminderDefinition.Water();
        r.Days.Clear();
        Assert.Equal(DateTime.MaxValue, ReminderEngine.ComputeNext(r, Monday.AddHours(10)));
    }

    [Fact]
    public void Fires_when_due_and_then_moves_on()
    {
        var (engine, clock) = Create(Monday.AddHours(10));
        Assert.Empty(engine.CollectDue());

        clock.Now = Monday.AddHours(10).AddMinutes(45);
        Assert.Single(engine.CollectDue());
        Assert.Empty(engine.CollectDue());
        Assert.Equal(Monday.AddHours(11).AddMinutes(30), engine.NextDue(ReminderDefinition.WaterId));
    }

    [Fact]
    public void Missed_slots_while_asleep_fire_once()
    {
        var (engine, clock) = Create(Monday.AddHours(10));
        clock.Now = Monday.AddHours(13); // PC slept for 3 hours
        Assert.Single(engine.CollectDue());
        Assert.Empty(engine.CollectDue());
    }

    [Fact]
    public void Slot_missed_until_evening_does_not_fire_after_hours()
    {
        var (engine, clock) = Create(Monday.AddHours(17));
        clock.Now = Monday.AddHours(20);
        Assert.Empty(engine.CollectDue());
        Assert.Equal(Monday.AddDays(1).AddHours(9).AddMinutes(45), engine.NextDue(ReminderDefinition.WaterId));
    }

    [Fact]
    public void Snooze_brings_it_back_even_just_after_hours()
    {
        var (engine, clock) = Create(Monday.AddHours(17).AddMinutes(55));
        engine.Snooze(ReminderDefinition.WaterId, 10);
        clock.Now = Monday.AddHours(18).AddMinutes(5);
        Assert.Single(engine.CollectDue());
    }

    [Fact]
    public void Pause_blocks_then_overdue_fires_once_after()
    {
        var (engine, clock) = Create(Monday.AddHours(10));
        engine.Pause(TimeSpan.FromHours(1));
        clock.Now = Monday.AddHours(10).AddMinutes(50);
        Assert.True(engine.IsPaused);
        Assert.Empty(engine.CollectDue());

        clock.Now = Monday.AddHours(11).AddMinutes(1);
        Assert.False(engine.IsPaused);
        Assert.Single(engine.CollectDue());
    }

    [Fact]
    public void Disabled_reminder_never_fires()
    {
        var water = ReminderDefinition.Water();
        water.Enabled = false;
        var (engine, clock) = Create(Monday.AddHours(10), water);
        clock.Now = Monday.AddHours(12);
        Assert.Empty(engine.CollectDue());
        Assert.Null(engine.NextDue(ReminderDefinition.WaterId));
    }
}

public class StagePlanTests
{
    // A second monitor to the right of a primary one.
    private const double Left = 1920, Width = 1920;

    [Theory]
    [InlineData(ScreenSide.Left, 10)]
    [InlineData(ScreenSide.Left, 20)]
    [InlineData(ScreenSide.Right, 10)]
    [InlineData(ScreenSide.Right, 20)]
    public void Stops_that_far_from_the_edge_and_stays_on_the_screen(ScreenSide side, int percent)
    {
        var plan = StagePlan.For(Left, Width, side, percent);
        var centre = plan.WindowLeft + plan.StandX + StagePlan.ColumnWidth / 2;
        var fromEdge = side == ScreenSide.Left ? centre - Left : Left + Width - centre;

        Assert.Equal(Width * percent / 100, fromEdge, 6);
        Assert.True(plan.WindowLeft >= Left);
        Assert.True(plan.WindowLeft + plan.WindowWidth <= Left + Width + 1e-6);
    }

    [Theory]
    [InlineData(0, 10)]
    [InlineData(90, 20)]
    public void Percent_is_kept_between_10_and_20(int asked, int used)
    {
        Assert.Equal(StagePlan.For(Left, Width, ScreenSide.Left, used),
            StagePlan.For(Left, Width, ScreenSide.Left, asked));
    }

    [Theory]
    [InlineData(ScreenSide.Left)]
    [InlineData(ScreenSide.Right)]
    public void Narrow_screen_still_fits_the_bubble(ScreenSide side)
    {
        var plan = StagePlan.For(0, 1000, side, 10);
        Assert.Equal(StagePlan.ColumnWidth, plan.WindowWidth);
        Assert.Equal(0, plan.StandX);
    }
}

public class SettingsStoreTests
{
    [Fact]
    public void Save_then_load_round_trips()
    {
        var folder = Path.Combine(Path.GetTempPath(), "chaathan-test-" + Guid.NewGuid());
        try
        {
            var store = new SettingsStore(folder);
            var settings = new AppSettings { Character = "Thulli", StaySeconds = 30, ComeFrom = ScreenSide.Right, StopPercent = 20 };
            settings.Reminders[0].IntervalMinutes = 60;
            store.Save(settings);

            var loaded = store.Load();
            Assert.Equal("Thulli", loaded.Character);
            Assert.Equal(30, loaded.StaySeconds);
            Assert.Equal(ScreenSide.Right, loaded.ComeFrom);
            Assert.Equal(20, loaded.StopPercent);
            Assert.Equal(60, loaded.Reminders[0].IntervalMinutes);
            Assert.Equal(new TimeOnly(9, 0), loaded.Reminders[0].ActiveFrom);
            Assert.Contains("\"Walk\"", File.ReadAllText(store.FilePath));
        }
        finally
        {
            if (Directory.Exists(folder)) Directory.Delete(folder, recursive: true);
        }
    }

    [Fact]
    public void Broken_file_gives_defaults_and_keeps_a_copy()
    {
        var folder = Path.Combine(Path.GetTempPath(), "chaathan-test-" + Guid.NewGuid());
        try
        {
            Directory.CreateDirectory(folder);
            var store = new SettingsStore(folder);
            File.WriteAllText(store.FilePath, "{ not json");

            var loaded = store.Load();
            Assert.Equal(AppSettings.DefaultCharacter, loaded.Character);
            Assert.True(File.Exists(Path.Combine(folder, "settings.broken.json")));
        }
        finally
        {
            if (Directory.Exists(folder)) Directory.Delete(folder, recursive: true);
        }
    }
}
