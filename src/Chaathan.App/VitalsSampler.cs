using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;
using Chaathan.Core;

namespace Chaathan.App;

/// <summary>
/// Reads the machine's vitals. CPU figures compare each reading with the one before, so the
/// first reading shows zero. Not thread safe: take one reading at a time.
/// </summary>
internal sealed class VitalsSampler
{
    private Dictionary<(int Id, long Created), long> _processTimes = [];
    private (long Idle, long Total)? _systemTimes;
    private long _lastStamp;

    public VitalsSnapshot Read()
    {
        var stamp = Stopwatch.GetTimestamp();
        var elapsed = _lastStamp == 0 ? TimeSpan.Zero : Stopwatch.GetElapsedTime(_lastStamp, stamp);
        _lastStamp = stamp;

        var memory = new MemoryStatus { Length = (uint)Marshal.SizeOf<MemoryStatus>() };
        if (!GlobalMemoryStatusEx(ref memory)) throw new Win32Exception();

        var processes = ReadProcesses(elapsed);
        return new VitalsSnapshot(ReadCpu(), (long)(memory.TotalPhysical - memory.AvailablePhysical),
            (long)memory.TotalPhysical, processes);
    }

    private double ReadCpu()
    {
        if (!GetSystemTimes(out var idle, out var kernel, out var user)) throw new Win32Exception();
        var now = (Idle: idle, Total: kernel + user); // kernel time includes idle time
        var before = _systemTimes;
        _systemTimes = now;
        if (before is not { } b || now.Total <= b.Total) return 0;
        return Math.Clamp(100.0 * (1 - (double)(now.Idle - b.Idle) / (now.Total - b.Total)), 0, 100);
    }

    /// <summary>
    /// One system call lists every process with its threads, memory and processor time,
    /// including the protected ones that <see cref="Process"/> is refused access to.
    /// The memory is the private working set, which is what Task Manager shows.
    /// </summary>
    private List<ProcessUsage> ReadProcesses(TimeSpan elapsed)
    {
        const int SystemProcessInformation = 5;
        const int LengthMismatch = unchecked((int)0xC0000004);

        var size = 1 << 20;
        while (true)
        {
            var buffer = Marshal.AllocHGlobal(size);
            try
            {
                var status = NtQuerySystemInformation(SystemProcessInformation, buffer, size, out var needed);
                if (status == LengthMismatch)
                {
                    size = Math.Max(needed, size) + (64 << 10); // room for processes started meanwhile
                    continue;
                }
                if (status < 0) throw new InvalidOperationException($"Could not list processes (0x{status:X8}).");
                return Parse(buffer, elapsed);
            }
            finally
            {
                Marshal.FreeHGlobal(buffer);
            }
        }
    }

    private List<ProcessUsage> Parse(nint entry, TimeSpan elapsed)
    {
        var list = new List<ProcessUsage>(400);
        var times = new Dictionary<(int, long), long>(400);
        while (true)
        {
            var info = Marshal.PtrToStructure<ProcessEntry>(entry);
            var id = (int)info.ProcessId;
            if (id != 0) // the idle "process" is just the unused processor
            {
                var key = (id, info.CreateTime); // Windows reuses ids
                var time = info.UserTime + info.KernelTime;
                times[key] = time;
                var cpu = _processTimes.TryGetValue(key, out var before)
                    ? Vitals.CpuShare(TimeSpan.FromTicks(time - before), elapsed, Environment.ProcessorCount)
                    : 0;
                var name = info.ImageName.Buffer == 0
                    ? "System"
                    : Marshal.PtrToStringUni(info.ImageName.Buffer, info.ImageName.Length / 2);
                if (name.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
                    name = name[..^4];
                list.Add(new ProcessUsage(id, name, info.PrivateWorkingSet, (int)info.Threads, cpu));
            }
            if (info.NextEntryOffset == 0) break;
            entry += (int)info.NextEntryOffset;
        }
        _processTimes = times;
        return list;
    }

    // ---- Win32 ---------------------------------------------------------------------------

    [StructLayout(LayoutKind.Sequential)]
    private struct UnicodeString
    {
        public ushort Length, MaximumLength;
        public nint Buffer;
    }

    /// <summary>The start of SYSTEM_PROCESS_INFORMATION; the rest isn't needed.</summary>
    [StructLayout(LayoutKind.Sequential)]
    private struct ProcessEntry
    {
        public uint NextEntryOffset, Threads;
        public long PrivateWorkingSet;
        public uint HardFaults, ThreadsHighWatermark;
        public ulong CycleTime;
        public long CreateTime, UserTime, KernelTime;
        public UnicodeString ImageName;
        public int BasePriority;
        public nint ProcessId;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct MemoryStatus
    {
        public uint Length, MemoryLoad;
        public ulong TotalPhysical, AvailablePhysical, TotalPageFile, AvailablePageFile,
            TotalVirtual, AvailableVirtual, AvailableExtendedVirtual;
    }

    [DllImport("ntdll.dll")]
    private static extern int NtQuerySystemInformation(int informationClass, nint buffer, int length, out int needed);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool GlobalMemoryStatusEx(ref MemoryStatus status);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool GetSystemTimes(out long idle, out long kernel, out long user);
}
