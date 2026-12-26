using System.Globalization;
using System.Management;
using System.Text.RegularExpressions;

namespace PCLoadMonitor;

/// <summary>One physical disk as the sensor reader last saw it. Number is Windows' own, the one Disk Management shows; Letters is empty when nothing on it is mounted.</summary>
public sealed record DiskReport(int Number, string Model, string Letters, double SizeGb, double? UsedGb, string Health, int? Life, double? Temp, double? ReadMb, double? WriteMb, double? Busy, double? WrittenTb, long? Hours, bool Windows, long Reads)
{
    // One disk per part of a line, fields split by ~, so it can travel over the pipe with the other readings
    static string N(double? v) => v?.ToString("0.###", CultureInfo.InvariantCulture) ?? "";
    static string Plain(string s) => new(s.Where(c => c is not ('~' or '|') && !char.IsControl(c)).ToArray());
    public string Pack() => string.Join('~', Number, Plain(Model), Letters, N(SizeGb), N(UsedGb), Health, Life, N(Temp), N(ReadMb), N(WriteMb), N(Busy), N(WrittenTb), Hours, Windows ? 1 : 0, Reads);

    public static DiskReport? Unpack(string s)
    {
        var p = s.Split('~');
        return p.Length == 15 && int.TryParse(p[0], out int n) ? new(n, p[1], p[2], Sensors.Parse(p[3]) ?? 0, Sensors.Parse(p[4]), p[5], (int?)Sensors.Parse(p[6]), Sensors.Parse(p[7]), Sensors.Parse(p[8]), Sensors.Parse(p[9]),
            Sensors.Parse(p[10]), Sensors.Parse(p[11]), (long?)Sensors.Parse(p[12]), p[13] == "1", (long?)Sensors.Parse(p[14]) ?? 0) : null;
    }

    public string Title => $"Disk {Number}  {(Letters == "" ? "no letter" : Letters)}";

    /// <summary>Everything about the disk in one line, for the log.</summary>
    public string Line => $"Disk {Number}, {(Letters == "" ? "no letter" : Letters)}, {Model}, {SizeGb:0} GB: SMART {(Health is "" or "UNKNOWN" ? "not available" : Health)}"
        + (Life is { } l ? $", {l}% life left" : "") + (Temp is { } t ? $", {t:0}°C" : "") + (WrittenTb is > 0 and { } w ? $", {w:0.0} TB written" : "") + (Hours is > 0 and { } h ? $", {h:0} hours on" : "")
        + (Health is "CAUTION" or "BAD" ? ". Back up this drive" : "");
}

/// <summary>A disk with its readings since it was first seen.</summary>
public sealed class DiskView(DiskReport first)
{
    long _reads = -1;
    public DiskReport Now { get; private set; } = first;
    public Stat Temp { get; } = new("Temp", "°C", _ => null);
    public Stat Read { get; } = new("Read", "MB/s", _ => null);
    public Stat Write { get; } = new("Write", "MB/s", _ => null);
    public Stat Busy { get; } = new("Busy", "%", _ => null);
    public bool Same(DiskReport r) => r.Number == Now.Number && r.Model == Now.Model;

    public void Take(DiskReport r)
    {
        Now = r;
        if (r.Reads == _reads) return; // not read again since, so it must not count twice
        _reads = r.Reads;
        Temp.Add(r.Temp);
        Read.Add(r.ReadMb);
        Write.Add(r.WriteMb);
        Busy.Add(r.Busy);
    }
}

/// <summary>What Windows knows about the disks in this PC, whether or not they can report their health.</summary>
static class DiskList
{
    public sealed record Entry(int Number, string Model, double SizeGb, string[] Letters);

    public static List<Entry> Read()
    {
        var letters = new List<(int Disk, string Letter)>();
        using (var links = new ManagementObjectSearcher("SELECT Antecedent, Dependent FROM Win32_LogicalDiskToPartition"))
            foreach (var l in links.Get())
                if (Link(l["Antecedent"]?.ToString() ?? "", l["Dependent"]?.ToString() ?? "") is { } found) letters.Add(found);
        var list = new List<Entry>();
        using (var disks = new ManagementObjectSearcher("SELECT Index, Model, Size FROM Win32_DiskDrive"))
            foreach (var d in disks.Get())
            {
                int n = Convert.ToInt32(d["Index"]);
                if (d["Size"] is null) continue; // an empty card reader
                list.Add(new(n, d["Model"]?.ToString()?.Trim() ?? "Unknown disk", Convert.ToDouble(d["Size"]) / (1L << 30), [.. letters.Where(l => l.Disk == n).Select(l => l.Letter).Distinct().Order()]));
            }
        return [.. list.OrderBy(d => d.Number)];
    }

    /// <summary>Windows' own list, plus any disk only the drive library found.</summary>
    public static List<Entry> Join(List<Entry> windows, IEnumerable<Entry> library) =>
        [.. windows.Concat(library.Where(l => l.Number >= 0 && windows.All(w => w.Number != l.Number)).DistinctBy(l => l.Number)).OrderBy(d => d.Number)];

    /// <summary>Win32_DiskPartition.DeviceID="Disk #1, Partition #0" and Win32_LogicalDisk.DeviceID="D:" make (1, "D:").</summary>
    internal static (int, string)? Link(string partition, string volume)
    {
        var disk = Regex.Match(partition, @"Disk #(\d+)");
        var letter = Regex.Match(volume, "([A-Z]:)\"?$");
        return disk.Success && letter.Success ? (int.Parse(disk.Groups[1].Value), letter.Groups[1].Value) : null;
    }

    /// <summary>Space in use on the mounted volumes; nothing when none can be read, such as a locked one.</summary>
    public static double? UsedGb(string[] letters)
    {
        double used = 0;
        bool any = false;
        foreach (var l in letters)
            try { var d = new DriveInfo(l); if (d.IsReady) { used += (d.TotalSize - d.TotalFreeSpace) / (double)(1L << 30); any = true; } }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException) { }
        return any ? used : null;
    }
}
