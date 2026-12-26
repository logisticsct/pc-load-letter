using System.Runtime.InteropServices;

namespace PCLoadMonitor;

public readonly record struct MemoryInfo(double Percent, double UsedGb, double TotalGb);

/// <summary>CPU and memory use straight from Windows. Needs no admin rights.</summary>
public sealed class SystemStats
{
    [StructLayout(LayoutKind.Sequential)]
    struct MemoryStatusEx
    {
        public uint Length, Load;
        public ulong TotalPhys, AvailPhys, TotalPage, AvailPage, TotalVirtual, AvailVirtual, AvailExtended;
    }

    [DllImport("kernel32.dll", SetLastError = true)] static extern bool GetSystemTimes(out long idle, out long kernel, out long user);
    [DllImport("kernel32.dll", SetLastError = true)] static extern bool GlobalMemoryStatusEx(ref MemoryStatusEx m);

    [DllImport("pdh.dll", CharSet = CharSet.Unicode)] static extern int PdhOpenQuery(string? source, nint user, out nint query);
    [DllImport("pdh.dll", CharSet = CharSet.Unicode)] static extern int PdhAddEnglishCounter(nint query, string path, nint user, out nint counter);
    [DllImport("pdh.dll")] static extern int PdhCollectQueryData(nint query);
    [DllImport("pdh.dll")] static extern int PdhGetFormattedCounterValue(nint counter, int format, out int type, out CounterValue value);

    [StructLayout(LayoutKind.Explicit, Size = 16)]
    struct CounterValue { [FieldOffset(0)] public int Status; [FieldOffset(8)] public double Value; }

    long _idle, _total;
    readonly nint _query, _mhz, _perf, _diskIdle, _diskRead, _diskWrite;

    public SystemStats()
    {
        CpuPercent();
        try
        {
            if (PdhOpenQuery(null, 0, out _query) != 0) return;
            // The same counters Task Manager uses: rated speed, scaled by how far above or below it the CPU is running.
            _mhz = Counter(@"\Processor Information(_Total)\Processor Frequency");
            _perf = Counter(@"\Processor Information(_Total)\% Processor Performance");
            _diskIdle = Counter($@"\LogicalDisk({Drive.TrimEnd('\\')})\% Idle Time");
            _diskRead = Counter($@"\LogicalDisk({Drive.TrimEnd('\\')})\Disk Read Bytes/sec");
            _diskWrite = Counter($@"\LogicalDisk({Drive.TrimEnd('\\')})\Disk Write Bytes/sec");
            PdhCollectQueryData(_query);
        }
        catch (Exception e) when (e is DllNotFoundException or EntryPointNotFoundException) { }
    }

    nint Counter(string path) => PdhAddEnglishCounter(_query, path, 0, out var c) == 0 ? c : 0;

    static double? Value(nint c) =>
        c != 0 && PdhGetFormattedCounterValue(c, 0x200 | 0x8000, out _, out var v) == 0 && v.Status is (0 or 1) ? v.Value : null;

    /// <summary>The Windows drive, for example C:\</summary>
    public static readonly string Drive = Path.GetPathRoot(Environment.SystemDirectory) ?? @"C:\";

    /// <summary>Current CPU speed, and how busy the Windows drive is. Null where Windows has no figure.</summary>
    public (double? CpuGhz, double? DiskPercent, double? ReadMb, double? WriteMb) Counters()
    {
        if (_query == 0 || PdhCollectQueryData(_query) != 0) return default;
        double? idle = Value(_diskIdle);
        double? ghz = Value(_mhz) is > 0 and var m && Value(_perf) is > 0 and var p ? m * p / 100000 : null;
        return (ghz, idle is { } i ? Math.Clamp(100 - i, 0, 100) : null, Value(_diskRead) / 1e6, Value(_diskWrite) / 1e6);
    }

    public static (double UsedGb, double TotalGb) DriveSpace()
    {
        try
        {
            var d = new DriveInfo(Drive);
            const double gb = 1024.0 * 1024 * 1024;
            return ((d.TotalSize - d.TotalFreeSpace) / gb, d.TotalSize / gb);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return default; }
    }

    /// <summary>Average across all cores since the previous call.</summary>
    public double CpuPercent()
    {
        if (!GetSystemTimes(out var idle, out var kernel, out var user)) return 0;
        long total = kernel + user; // kernel time already includes idle time
        long dIdle = idle - _idle, dTotal = total - _total;
        (_idle, _total) = (idle, total);
        return dTotal <= 0 ? 0 : Math.Clamp(100.0 * (dTotal - dIdle) / dTotal, 0, 100);
    }

    /// <summary>What the memory runs at, in MT/s, the figure memory is sold by. The slowest stick sets the pace.</summary>
    public static int? MemorySpeed()
    {
        try
        {
            using var found = new System.Management.ManagementObjectSearcher("SELECT ConfiguredClockSpeed, Speed FROM Win32_PhysicalMemory");
            int slowest = 0;
            foreach (var m in found.Get())
            {
                int v = Convert.ToInt32(m["ConfiguredClockSpeed"] ?? 0);
                if (v <= 0) v = Convert.ToInt32(m["Speed"] ?? 0);
                if (v > 0 && (slowest == 0 || v < slowest)) slowest = v;
            }
            return slowest > 0 ? slowest : null;
        }
        catch (Exception) { return null; } // only costs this one figure
    }

    public static MemoryInfo Memory()
    {
        var m = new MemoryStatusEx { Length = (uint)Marshal.SizeOf<MemoryStatusEx>() };
        if (!GlobalMemoryStatusEx(ref m) || m.TotalPhys == 0) return default;
        const double gb = 1024.0 * 1024 * 1024;
        double used = m.TotalPhys - m.AvailPhys;
        return new(100 * used / m.TotalPhys, used / gb, m.TotalPhys / gb);
    }
}
