global using Mac = PCLoadMonitor.Linux; // the shared code calls the computer it runs on "Mac"

using System.Diagnostics;
using System.Globalization;
using System.Runtime.InteropServices;

namespace PCLoadMonitor;

public readonly record struct MemoryInfo(double Percent, double UsedGb, double TotalGb);

/// <summary>What Linux itself says about the processor, the memory and the drives. Needs no password.</summary>
public static unsafe class Linux
{
    public const string Pc = "PC", Os = "Linux";
    [DllImport("libc")] static extern int mlock(void* at, nuint size);
    [DllImport("libc")] static extern int munlock(void* at, nuint size);
    [DllImport("libc", SetLastError = true)] static extern int fcntl(int file, int command, nint value);
    [DllImport("libc")] static extern uint geteuid();
    [DllImport("libc")] static extern int madvise(void* at, nuint size, int advice);

    public static bool Is => true;
    public static bool Arm { get; } = RuntimeInformation.ProcessArchitecture == Architecture.Arm64;
    public static bool Translated => false;
    public static int Major => 0;
    public static bool Root { get; } = geteuid() == 0;

    /// <summary>A small file from /sys or /proc, or null if it is not there or may not be read.</summary>
    public static string? Text(string path)
    {
        try { return File.ReadAllText(path).Trim(); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or System.Security.SecurityException) { return null; }
    }
    public static double? Number(string path) => double.TryParse(Text(path), NumberStyles.Float, CultureInfo.InvariantCulture, out var v) ? v : null;
    /// <summary>Everything in a folder, with links to other places followed by name only; empty when there is no such folder.</summary>
    public static string[] In(string folder, string like = "*")
    {
        try { return Directory.Exists(folder) ? [.. Directory.GetFileSystemEntries(folder, like).OrderBy(p => p.Length).ThenBy(p => p, StringComparer.Ordinal)] : []; }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return []; }
    }

    public static string Chip { get; } = (Text("/proc/cpuinfo") ?? "").Split('\n').FirstOrDefault(l => l.StartsWith("model name"))?.Split(':', 2)[1].Trim() ?? "Unknown processor";
    public static string Kernel { get; } = Text("/proc/sys/kernel/osrelease") ?? "";
    /// <summary>"Ubuntu 24.04.3 LTS, kernel 6.14.0-37-generic".</summary>
    public static string Version { get; } = ((Text("/etc/os-release") ?? "").Split('\n').FirstOrDefault(l => l.StartsWith("PRETTY_NAME="))?[12..].Trim('"') ?? "unknown version") + ", kernel " + Kernel;

    static double _idle, _total;
    /// <summary>Average across all cores since the previous call.</summary>
    public static double CpuPercent()
    {
        var t = (Text("/proc/stat") ?? "").Split('\n')[0].Split(' ', StringSplitOptions.RemoveEmptyEntries).Skip(1).Take(8).Select(s => double.TryParse(s, out var v) ? v : 0).ToArray();
        if (t.Length < 5) return 0;
        double idle = t[3] + t[4], total = t.Sum(), dIdle = idle - _idle, dTotal = total - _total;
        bool first = _total == 0;
        (_idle, _total) = (idle, total);
        return first || dTotal <= 0 ? 0 : Math.Clamp(100 * (dTotal - dIdle) / dTotal, 0, 100);
    }

    /// <summary>Memory in use as Ubuntu's System Monitor counts it: files kept for later are not in it.</summary>
    public static MemoryInfo Memory()
    {
        double total = 0, free = 0;
        foreach (var line in (Text("/proc/meminfo") ?? "").Split('\n'))
        {
            bool all = line.StartsWith("MemTotal:");
            if (!all && !line.StartsWith("MemAvailable:")) continue;
            double gb = double.Parse(line.Split(' ', StringSplitOptions.RemoveEmptyEntries)[1], CultureInfo.InvariantCulture) / 1048576;
            if (all) total = gb; else { free = gb; break; }
        }
        return total <= 0 ? default : new(100 * (total - free) / total, total - free, total);
    }

    /// <summary>Where the SSD test puts its file; the drive that holds this is the one it tests.</summary>
    public static string Home { get; } = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile) is { Length: > 0 } h && Directory.Exists(h) ? h : "/";

    public static (double UsedGb, double TotalGb) DriveSpace()
    {
        try
        {
            var d = new DriveInfo(Home);
            const double gb = 1024.0 * 1024 * 1024;
            return ((d.TotalSize - d.TotalFreeSpace) / gb, d.TotalSize / gb);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return default; }
    }

    /// <summary>How much memory the 3D test may share out among its textures, in bytes. Graphics built into the processor use the PC's own.</summary>
    public static double GraphicsMemory(bool ownMemory)
    {
        if (ownMemory)
        {
            double bytes = Math.Max(Nvidia.MemoryBytes() ?? 0, In("/sys/class/drm", "card*").Max(c => Number(c + "/device/mem_info_vram_total")) ?? 0);
            if (bytes > 256e6) return bytes * 0.8;
        }
        var m = Memory();
        const double gb = 1024.0 * 1024 * 1024;
        return Math.Max(1, Math.Min((m.TotalGb - m.UsedGb) * 0.5, m.TotalGb * 0.6)) * gb;
    }

    /// <summary>How much of the graphics card's own memory is free, in bytes. Where nothing says, a safe small part.</summary>
    public static double FreeVideoMemory(uint vendor)
    {
        if (vendor == 0x10DE && Nvidia.Cards().MaxBy(c => c.MemoryBytes) is { MemoryBytes: > 0 } card) return Math.Max(0, card.MemoryBytes - card.MemoryUsed);
        var amd = In("/sys/class/drm", "card*").Select(c => (All: Number(c + "/device/mem_info_vram_total") ?? 0, Used: Number(c + "/device/mem_info_vram_used") ?? 0)).DefaultIfEmpty().MaxBy(c => c.All);
        return amd.All > 0 ? Math.Max(0, amd.All - amd.Used) : 1.25e9;
    }

    /// <summary>A name for the time since the PC was started, new at every start.</summary>
    public static string? BootId => Text("/proc/sys/kernel/random/boot_id");

    public static void FastCores() { } // Linux spreads busy threads over all cores by itself

    /// <summary>Holds memory in the chips, so that Linux cannot move it to the drive while it is being tested. Ubuntu lets a program hold an eighth or so.</summary>
    public static bool Hold(nint at, long size)
    {
        _ = madvise((void*)at, (nuint)size, 12); // one block with the same bytes as another must not be merged with it
        return mlock((void*)at, (nuint)size) == 0;
    }
    public static void LetGo(nint at, long size) => _ = munlock((void*)at, (nuint)size);

    /// <summary>Reads and writes of this file go to the drive itself, past Linux's cache.</summary>
    public static bool NoCache(nint file)
    {
        int now = fcntl((int)file, 3, 0);
        return now >= 0 && fcntl((int)file, 4, now | (Arm ? 0x10000 : 0x4000)) == 0;
    }

    /// <summary>The output of another program, or "" if it is not there, fails or takes too long.</summary>
    public static string Run(string tool, params string[] args)
    {
        try
        {
            using var p = Process.Start(new ProcessStartInfo(tool, args) { RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false, Environment = { ["LC_ALL"] = "C" } })!;
            var text = p.StandardOutput.ReadToEndAsync();
            _ = p.StandardError.ReadToEndAsync();
            if (!p.WaitForExit(30_000)) { p.Kill(); return ""; }
            return text.Wait(2000) ? text.Result : "";
        }
        catch (Exception e) when (e is System.ComponentModel.Win32Exception or InvalidOperationException or IOException or AggregateException) { return ""; }
    }

    /// <summary>Opens a file, folder or web page the way a double-click does.</summary>
    public static void Open(string what) { using var p = Process.Start(new ProcessStartInfo("xdg-open", [what]) { UseShellExecute = false, RedirectStandardOutput = true, RedirectStandardError = true }); }

    /// <summary>Keeps the PC and its screen awake until this app ends or the result is disposed of.</summary>
    public static IDisposable? Awake()
    {
        string[] wait = ["tail", $"--pid={Environment.ProcessId}", "-f", "/dev/null"];
        (string, string[])[] ways =
        [
            ("gnome-session-inhibit", ["--inhibit", "suspend:idle", "--app-id", "PC Load Letter", "--reason", "A stress test is running", .. wait]), // also keeps the screen on
            ("systemd-inhibit", ["--what=idle:sleep", "--who=PC Load Letter", "--why=A stress test is running", .. wait]),
        ];
        foreach (var (tool, args) in ways)
            try
            {
                var p = Process.Start(new ProcessStartInfo(tool, args) { UseShellExecute = false, RedirectStandardOutput = true, RedirectStandardError = true })!;
                if (!p.WaitForExit(300)) return new Coffee(p);
                p.Dispose(); // not on this desktop
            }
            catch (Exception e) when (e is System.ComponentModel.Win32Exception or InvalidOperationException) { }
        return null;
    }
    sealed class Coffee(Process p) : IDisposable { public void Dispose() { try { p.Kill(entireProcessTree: true); } catch (Exception e) when (e is InvalidOperationException or AggregateException or System.ComponentModel.Win32Exception) { } p.Dispose(); } }
}
