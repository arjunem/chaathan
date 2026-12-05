using System.Globalization;

namespace Chaathan.Core;

/// <summary>One running process at one moment.</summary>
/// <param name="CpuPercent">Share of the whole machine since the previous reading.</param>
public sealed record ProcessUsage(int Id, string Name, long MemoryBytes, int Threads, double CpuPercent);

/// <summary>All processes with the same name added together, as browsers run dozens.</summary>
public sealed record AppUsage(string Name, int Processes, long MemoryBytes, int Threads, double CpuPercent);

/// <summary>What the "top usage" list is ranked by.</summary>
public enum VitalsMetric { Memory, Cpu, Threads }

/// <summary>How hard the PC is working.</summary>
public enum LoadLevel { Calm, Busy, Strained }

/// <summary>One reading of the whole machine.</summary>
public sealed record VitalsSnapshot(
    double CpuPercent,
    long MemoryUsedBytes,
    long MemoryTotalBytes,
    IReadOnlyList<ProcessUsage> Processes)
{
    public double MemoryPercent => MemoryTotalBytes <= 0 ? 0 : 100.0 * MemoryUsedBytes / MemoryTotalBytes;
    public int ProcessCount => Processes.Count;
    public int ThreadCount => Processes.Sum(p => p.Threads);
}

/// <summary>The highest values seen since watching started, or since the last reset.</summary>
public sealed class VitalsPeaks
{
    public double CpuPercent { get; private set; }
    public double MemoryPercent { get; private set; }
    public int Processes { get; private set; }
    public int Threads { get; private set; }

    public void Observe(VitalsSnapshot s)
    {
        CpuPercent = Math.Max(CpuPercent, s.CpuPercent);
        MemoryPercent = Math.Max(MemoryPercent, s.MemoryPercent);
        Processes = Math.Max(Processes, s.ProcessCount);
        Threads = Math.Max(Threads, s.ThreadCount);
    }

    public void Reset() => (CpuPercent, MemoryPercent, Processes, Threads) = (0, 0, 0, 0);
}

/// <summary>The sums behind the vitals widget.</summary>
public static class Vitals
{
    private const double BusyCpu = 60, StrainedCpu = 85;
    private const double BusyMemory = 75, StrainedMemory = 90;

    public static LoadLevel Assess(double cpuPercent, double memoryPercent) =>
        cpuPercent >= StrainedCpu || memoryPercent >= StrainedMemory ? LoadLevel.Strained
        : cpuPercent >= BusyCpu || memoryPercent >= BusyMemory ? LoadLevel.Busy
        : LoadLevel.Calm;

    /// <summary>The heaviest apps for a metric, heaviest first.</summary>
    public static IReadOnlyList<AppUsage> Top(IEnumerable<ProcessUsage> processes, VitalsMetric metric, int count) =>
        processes
            .GroupBy(p => p.Name, StringComparer.OrdinalIgnoreCase)
            .Select(g => new AppUsage(g.Key, g.Count(), g.Sum(p => p.MemoryBytes),
                g.Sum(p => p.Threads), g.Sum(p => p.CpuPercent)))
            .OrderByDescending(a => metric switch
            {
                VitalsMetric.Cpu => a.CpuPercent,
                VitalsMetric.Threads => a.Threads,
                _ => (double)a.MemoryBytes,
            })
            .ThenByDescending(a => a.MemoryBytes)
            .Take(count)
            .ToList();

    /// <summary>Processor time used over a stretch of wall time, as a share of all cores (0-100).</summary>
    public static double CpuShare(TimeSpan used, TimeSpan elapsed, int cores) =>
        elapsed <= TimeSpan.Zero || cores <= 0 || used <= TimeSpan.Zero
            ? 0
            : Math.Min(100, 100 * (used / elapsed) / cores);

    public static string FormatBytes(long bytes)
    {
        const double Mb = 1024 * 1024, Gb = Mb * 1024;
        return bytes >= Gb
            ? (bytes / Gb).ToString("0.0", CultureInfo.CurrentCulture) + " GB"
            : (bytes / Mb).ToString("0", CultureInfo.CurrentCulture) + " MB";
    }
}
