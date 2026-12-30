using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;

namespace PCLoadMonitor;

public readonly record struct MemoryInfo(double Percent, double UsedGb, double TotalGb);

/// <summary>What macOS itself says about the processor, the memory and the disks. Needs no password.</summary>
public static unsafe class Mac
{
    public const string Pc = "Mac", Os = "macOS";
    const string Lib = "/usr/lib/libSystem.B.dylib";
    [DllImport(Lib)] static extern int sysctlbyname(string name, void* old, nint* size, void* value, nint length);
    [DllImport(Lib)] static extern uint mach_host_self();
    [DllImport(Lib)] static extern int host_statistics(uint host, int flavor, uint* to, uint* count);
    [DllImport(Lib)] static extern int host_statistics64(uint host, int flavor, uint* to, uint* count);
    [DllImport(Lib)] static extern int getpagesize();
    [DllImport(Lib)] static extern int pthread_set_qos_class_self_np(uint level, int relative);
    [DllImport(Lib)] static extern int mlock(void* at, nuint size);
    [DllImport(Lib)] static extern int munlock(void* at, nuint size);
    // The last argument belongs on the stack on Apple silicon, so the registers before it are filled up first
    [DllImport(Lib, EntryPoint = "fcntl")] static extern int fcntl_arm(int file, int command, nint a, nint b, nint c, nint d, nint e, nint f, nint value);
    [DllImport(Lib, EntryPoint = "fcntl")] static extern int fcntl_intel(int file, int command, nint value);

    public static bool Is { get; } = OperatingSystem.IsMacOS();
    public static bool Arm { get; } = RuntimeInformation.ProcessArchitecture == Architecture.Arm64;
    static readonly uint Host = Is ? mach_host_self() : 0;
    /// <summary>This process, as the system's own calls name it.</summary>
    public static uint Task { get; } = Is ? *(uint*)NativeLibrary.GetExport(NativeLibrary.Load(Lib), "mach_task_self_") : 0;

    public static string? Text(string name)
    {
        if (!Is) return null;
        nint size = 0;
        if (sysctlbyname(name, null, &size, null, 0) != 0 || size <= 0) return null;
        var b = new byte[size];
        fixed (byte* p = b) if (sysctlbyname(name, p, &size, null, 0) != 0) return null;
        return Encoding.UTF8.GetString(b, 0, (int)size).TrimEnd('\0');
    }

    public static long? Number(string name)
    {
        if (!Is) return null;
        long v = 0;
        nint size = 8;
        return sysctlbyname(name, &v, &size, null, 0) == 0 ? size == 4 ? (int)v : v : null;
    }

    /// <summary>The Intel version running on an M-series Mac, where a translator would be tested instead of the chip.</summary>
    public static bool Translated { get; } = Number("sysctl.proc_translated") == 1;
    public static string Chip { get; } = Text("machdep.cpu.brand_string") ?? "Unknown processor";
    public static string Version { get; } = Text("kern.osproductversion") ?? "";
    public static int Major { get; } = int.TryParse(Version.Split('.')[0], out int n) ? n : 0;

    static ulong _idle, _total;
    /// <summary>Average across all cores since the previous call.</summary>
    public static double CpuPercent()
    {
        if (!Is) return Demo.Cpu();
        var t = stackalloc uint[4]; // user, system, idle, nice
        uint count = 4;
        if (host_statistics(Host, 3, t, &count) != 0) return 0;
        ulong idle = t[2], total = (ulong)t[0] + t[1] + t[2] + t[3], dIdle = (uint)(idle - _idle), dTotal = total - _total;
        bool first = _total == 0 || total < _total;
        (_idle, _total) = (idle, total);
        return first || dTotal == 0 ? 0 : Math.Clamp(100.0 * (dTotal - Math.Min(dIdle, dTotal)) / dTotal, 0, 100);
    }

    static readonly double Installed = Number("hw.memsize") ?? 0;
    /// <summary>Memory in use as Activity Monitor counts it: programs, the system's own, and what is compressed, but not files kept for later.</summary>
    public static MemoryInfo Memory()
    {
        if (!Is) return Demo.Memory();
        var v = stackalloc uint[64];
        uint count = 38;
        if (Installed == 0 || host_statistics64(Host, 4, v, &count) != 0) return default;
        // 4-byte places in vm_statistics64: 3 wired, 22 purgeable, 32 compressor, 35 internal
        double used = Math.Min(((double)v[35] - v[22] + v[3] + v[32]) * getpagesize(), Installed);
        const double gb = 1024.0 * 1024 * 1024;
        return new(100 * used / Installed, used / gb, Installed / gb);
    }

    public static (double UsedGb, double TotalGb) DriveSpace()
    {
        try
        {
            var d = new DriveInfo(Directory.Exists("/System/Volumes/Data") ? "/System/Volumes/Data" : "/");
            const double gb = 1024.0 * 1024 * 1024;
            return ((d.TotalSize - d.TotalFreeSpace) / gb, d.TotalSize / gb);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return default; }
    }

    /// <summary>How much memory the 3D test may share out among its textures, in bytes. On most Macs the graphics use the same memory as everything else.</summary>
    public static double GraphicsMemory(bool ownMemory)
    {
        if (ownMemory && Is)
            foreach (var card in Io.All("IOAccelerator"))
                try { if (Io.Above(card, "VRAM,totalMB") is long mb and > 256) return mb * 1048576.0 * 0.8; }
                finally { _ = Io.IOObjectRelease(card); }
        var m = Memory();
        const double gb = 1024.0 * 1024 * 1024;
        return Math.Max(1, Math.Min((m.TotalGb - m.UsedGb) * 0.5, m.TotalGb * 0.6)) * gb;
    }

    /// <summary>How much of the graphics card's own memory is free, in bytes. Half of it if macOS does not say.</summary>
    public static double FreeVideoMemory(uint vendor)
    {
        if (Is)
            foreach (var card in Io.All("IOAccelerator"))
                try
                {
                    if (Io.Above(card, "VRAM,totalMB") is not long mb || mb <= 256) continue;
                    var s = Io.Get(card, "PerformanceStatistics") as Dictionary<string, object?>;
                    double all = mb * 1048576.0, used = (s?.GetValueOrDefault("inUseVidMemoryBytes") ?? s?.GetValueOrDefault("vramUsedBytes")) is long u ? u : all / 2;
                    return Math.Max(0, all - used);
                }
                finally { _ = Io.IOObjectRelease(card); }
        return 0;
    }

    /// <summary>A name for the time since the Mac was started, new at every start.</summary>
    public static string? BootId => Is ? Text("kern.bootsessionuuid") : null;

    /// <summary>Asks for the fast cores. Without it an M-series chip may leave a background thread on the slow ones.</summary>
    public static void FastCores() { if (Is) _ = pthread_set_qos_class_self_np(0x19, 0); } // user-initiated

    /// <summary>Holds memory in the chips, so that macOS can neither compress it nor move it to the drive while it is being tested.</summary>
    public static bool Hold(nint at, long size) => Is && mlock((void*)at, (nuint)size) == 0;
    public static void LetGo(nint at, long size) { if (Is) _ = munlock((void*)at, (nuint)size); }

    /// <summary>Reads and writes of this file go to the drive itself, past macOS's cache.</summary>
    public static bool NoCache(nint file) => !Is || (Arm ? fcntl_arm((int)file, 48, 0, 0, 0, 0, 0, 0, 1) : fcntl_intel((int)file, 48, 1)) != -1;

    /// <summary>The output of one of macOS's own tools, or "" if it fails or takes too long.</summary>
    public static string Run(string tool, params string[] args)
    {
        try
        {
            using var p = Process.Start(new ProcessStartInfo(tool, args) { RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false })!;
            var text = p.StandardOutput.ReadToEndAsync();
            _ = p.StandardError.ReadToEndAsync();
            if (!p.WaitForExit(30_000)) { p.Kill(); return ""; }
            return text.Wait(2000) ? text.Result : "";
        }
        catch (Exception e) when (e is System.ComponentModel.Win32Exception or InvalidOperationException or IOException or AggregateException) { return ""; }
    }

    /// <summary>Opens a file, folder or web page the way a double-click does.</summary>
    public static void Open(string what) { using var p = Process.Start(new ProcessStartInfo(Is ? "/usr/bin/open" : "xdg-open", [what]) { UseShellExecute = false }); }

    /// <summary>Keeps the Mac and its screen awake until this app ends or the result is disposed of.</summary>
    public static IDisposable? Awake()
    {
        if (!Is) return null;
        try { return new Coffee(Process.Start(new ProcessStartInfo("/usr/bin/caffeinate", ["-dims", "-w", Environment.ProcessId.ToString()]) { UseShellExecute = false })!); }
        catch (Exception e) when (e is System.ComponentModel.Win32Exception or InvalidOperationException) { return null; }
    }
    sealed class Coffee(Process p) : IDisposable { public void Dispose() { try { p.Kill(); } catch (InvalidOperationException) { } p.Dispose(); } }

    /// <summary>
    /// The clock speed right now, in GHz, timed: a chain of multiplications takes three clock ticks for each link on every chip this app
    /// runs on. Intel Macs give no figure without a password, and this needs none. The best of a few short tries counts.
    /// </summary>
    public static double? TimeClock()
    {
        const int links = 60_000;
        double best = 0;
        for (int go = 0; go < 6; go++)
        {
            long from = Stopwatch.GetTimestamp();
            Chain(links / 10);
            double ns = Stopwatch.GetElapsedTime(from).TotalNanoseconds;
            if (ns > 0) best = Math.Max(best, links * 3 / ns);
        }
        return best is > 0.3 and < 8 ? best : null;
    }
    static ulong _sink;
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveOptimization | System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
    static void Chain(int rounds)
    {
        ulong x = _sink | 1, k = 0x9E3779B97F4A7C15 ^ (_sink & 2);
        for (int i = 0; i < rounds; i++) { x *= k; x *= k; x *= k; x *= k; x *= k; x *= k; x *= k; x *= k; x *= k; x *= k; }
        _sink = x;
    }
}
