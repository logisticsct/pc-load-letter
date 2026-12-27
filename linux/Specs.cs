using System.Text;

namespace PCLoadMonitor;

/// <summary>Export Specs, the part that only Linux knows: a plain text file with the PC's hardware, the installed apps and the saved test results.</summary>
public static partial class Specs
{
    /// <summary>What the memory runs at. Linux tells only an administrator, but Ubuntu notes some of it at every start.</summary>
    public static string MemoryKind()
    {
        string type = "", speed = "";
        foreach (var line in Linux.Run("udevadm", "info", "--path=/devices/virtual/dmi/id").Split('\n'))
            if (line.Split('=', 2) is [var name, var value])
                if (name.EndsWith("_CONFIGURED_SPEED_MTS") && value != "0") speed = value;
                else if (name.StartsWith("E: MEMORY_DEVICE_") && name.EndsWith("_TYPE") && value.Contains("DDR")) type = value;
        return speed != "" ? speed + " MT/s" : type != "" ? type : "--";
    }

    static string Dmi(string what) => Linux.Text("/sys/class/dmi/id/" + what) is { Length: > 0 } s && !s.Contains("O.E.M.") && !s.StartsWith("Default string") && !s.StartsWith("System ") ? s : "";

    /// <param name="runLog">The log file of the test running right now, if there is one.</param>
    /// <param name="runSoFar">How that test is doing.</param>
    public static string Build(string logDir, string? runLog, string runSoFar, List<DiskReport> disks)
    {
        var o = new StringBuilder();
        o.AppendLine($"PC Load Letter {Application.ProductVersion} for Linux");
        o.AppendLine($"Hostname: {Hostname()}    IP address: {LocalAddress()}");
        o.AppendLine("PC specs, installed apps and test results");
        o.AppendLine("Exported " + When(DateTime.Now));

        Head(o, "PC SPECS");
        o.AppendLine("Summary");
        void Line(string label, string? value) { if (!string.IsNullOrWhiteSpace(value)) o.AppendLine($"  {label + ":",-18} {value.Trim()}"); }
        Line("PC", Dmi("sys_vendor") + " " + Dmi("product_name") + " " + Dmi("product_version"));
        Line("Main board", Dmi("board_vendor") + " " + Dmi("board_name"));
        Line("BIOS", Dmi("bios_vendor") + " " + Dmi("bios_version") + " " + Dmi("bios_date"));
        Line("Processor", Linux.Chip);
        var cores = (Linux.Text("/proc/cpuinfo") ?? "").Split("\n\n").Select(c => string.Join("/", c.Split('\n').Where(l => l.StartsWith("physical id") || l.StartsWith("core id")))).Where(c => c != "").Distinct().Count();
        Line("Cores", (cores > 0 ? $"{cores} cores, " : "") + $"{Environment.ProcessorCount} threads");
        Line("Memory", $"{Linux.Memory().TotalGb:0.0} GB, {MemoryKind()}".Replace(", --", ""));
        foreach (var c in Nvidia.Cards()) Line("Graphics", $"{c.Name}, {c.MemoryBytes / (1L << 30):0} GB");
        Line("Linux", Linux.Version);
        Line("Desktop", $"{Environment.GetEnvironmentVariable("XDG_CURRENT_DESKTOP")} {Environment.GetEnvironmentVariable("XDG_SESSION_TYPE")}");
        foreach (var d in disks) Line("Drive", d.Line);

        void Part(string title, string text)
        {
            if (text.Trim() == "") return;
            o.AppendLine().AppendLine(title);
            foreach (var l in text.Split('\n')) if (l.Trim() != "") o.AppendLine("  " + l.TrimEnd());
        }
        Part("Processor details", Linux.Run("lscpu"));
        Part("Memory slots", string.Join("\n", Linux.Run("udevadm", "info", "--path=/devices/virtual/dmi/id").Split('\n').Where(l => l.StartsWith("E: MEMORY_") && !l.Contains("SERIAL") && !l.Contains("ASSET")).Select(l => l[3..])));
        Part("Cards and controllers", Linux.Run("lspci"));
        Part("USB devices", Linux.Run("lsusb"));
        Part("Drives and partitions", Linux.Run("lsblk", "-o", "NAME,SIZE,TYPE,FSTYPE,MOUNTPOINTS,MODEL", "-e", "7"));
        Part("Screens", Linux.Run("xrandr", "--current"));

        var apps = Apps();
        Head(o, $"INSTALLED APPS ({apps.Count})");
        foreach (var a in apps) o.AppendLine(a);

        Head(o, "TEST RESULTS");
        Results(o, logDir, runLog, runSoFar);
        return o.ToString();
    }

    /// <summary>What is in the menu of apps, and what came as a snap or a flatpak, with versions where they are given.</summary>
    static List<string> Apps()
    {
        var found = new SortedDictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var line in Linux.Run("snap", "list").Split('\n').Skip(1))
            if (line.Split(' ', StringSplitOptions.RemoveEmptyEntries) is [var name, var version, ..]) found.TryAdd(name, version + " (snap)");
        foreach (var line in Linux.Run("flatpak", "list", "--app", "--columns=name,version").Split('\n'))
            if (line.Split('\t') is [{ Length: > 0 } name, var version, ..]) found.TryAdd(name, version + " (flatpak)");
        foreach (var folder in new[] { "/usr/share/applications", "/usr/local/share/applications", Path.Combine(Linux.Home, ".local/share/applications") })
            foreach (var f in Linux.In(folder, "*.desktop"))
            {
                var lines = (Linux.Text(f) ?? "").Split('\n').TakeWhile((l, i) => i == 0 || !l.StartsWith('[')).ToList();
                if (lines.Any(l => l.Trim() is "NoDisplay=true" or "Hidden=true" or "Type=Link") || lines.Find(l => l.StartsWith("Name=")) is not { } name) continue;
                found.TryAdd(name[5..].Trim(), "");
            }
        return [.. found.Select(a => $"  {a.Key,-56} {a.Value}".TrimEnd())];
    }
}
