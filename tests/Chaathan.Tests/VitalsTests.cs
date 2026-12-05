using Chaathan.Core;
using Xunit;

namespace Chaathan.Tests;

public class VitalsTests
{
    private static ProcessUsage P(int id, string name, long memory, int threads, double cpu = 0) =>
        new(id, name, memory, threads, cpu);

    [Fact]
    public void Processes_with_the_same_name_are_added_together()
    {
        var top = Vitals.Top([P(1, "chrome", 300, 10, 2), P(2, "Chrome", 300, 12, 3), P(3, "code", 500, 40, 1)],
            VitalsMetric.Memory, 3);

        Assert.Equal(new AppUsage("chrome", 2, 600, 22, 5), top[0]);
        Assert.Equal("code", top[1].Name);
    }

    [Theory]
    [InlineData(VitalsMetric.Memory, "big")]
    [InlineData(VitalsMetric.Cpu, "hot")]
    [InlineData(VitalsMetric.Threads, "wide")]
    public void The_top_list_ranks_by_the_chosen_metric(VitalsMetric metric, string expected)
    {
        var top = Vitals.Top([P(1, "big", 900, 1, 1), P(2, "hot", 1, 1, 50), P(3, "wide", 1, 99, 1)], metric, 1);

        Assert.Equal(expected, Assert.Single(top).Name);
    }

    [Fact]
    public void Peaks_keep_the_highest_value_until_reset()
    {
        var peaks = new VitalsPeaks();
        peaks.Observe(new VitalsSnapshot(80, 50, 100, [P(1, "a", 1, 7), P(2, "b", 1, 3)]));
        peaks.Observe(new VitalsSnapshot(20, 70, 100, [P(1, "a", 1, 4)]));

        Assert.Equal((80.0, 70.0, 2, 10), (peaks.CpuPercent, peaks.MemoryPercent, peaks.Processes, peaks.Threads));

        peaks.Reset();
        Assert.Equal(0, peaks.Threads);
    }

    [Theory]
    [InlineData(10, 50, LoadLevel.Calm)]
    [InlineData(60, 50, LoadLevel.Busy)]
    [InlineData(10, 75, LoadLevel.Busy)]
    [InlineData(85, 50, LoadLevel.Strained)]
    [InlineData(10, 90, LoadLevel.Strained)]
    public void Load_follows_whichever_of_cpu_and_memory_is_worse(double cpu, double memory, LoadLevel expected) =>
        Assert.Equal(expected, Vitals.Assess(cpu, memory));

    [Fact]
    public void Cpu_share_is_spread_over_all_cores()
    {
        var second = TimeSpan.FromSeconds(1);

        Assert.Equal(25, Vitals.CpuShare(second, second, 4));
        Assert.Equal(100, Vitals.CpuShare(second * 9, second, 4));
        Assert.Equal(0, Vitals.CpuShare(second, TimeSpan.Zero, 4));
    }

    [Fact]
    public void Widget_settings_survive_a_save_and_load()
    {
        var folder = Directory.CreateTempSubdirectory().FullName;
        try
        {
            var store = new SettingsStore(folder);
            store.Save(new AppSettings { Theme = AppTheme.Dark, ShowVitals = true, VitalsMetric = VitalsMetric.Threads, VitalsRight = 900 });

            var loaded = store.Load();

            Assert.Equal(AppTheme.Dark, loaded.Theme);
            Assert.True(loaded.ShowVitals);
            Assert.Equal(VitalsMetric.Threads, loaded.VitalsMetric);
            Assert.Equal(900, loaded.VitalsRight);
            Assert.Null(loaded.VitalsBottom);
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    }
}
