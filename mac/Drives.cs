using System.Runtime.InteropServices;

namespace PCLoadMonitor;

/// <summary>One physical disk as the sensor reader last saw it. Number is the one in disk0, disk1; Letters are the volumes on it that are mounted.</summary>
public sealed record DiskReport(int Number, string Model, string Letters, double SizeGb, double? UsedGb, string Health, int? Life, double? Temp, double? ReadMb, double? WriteMb, double? Busy, double? WrittenTb, long? Hours, bool System, bool Internal, long Reads)
{
    public string Title => $"Disk {Number}  {(Letters == "" ? "not mounted" : Letters.Split(", ")[0] is { Length: > 13 } l ? l[..12] + "…" : Letters.Split(", ")[0])}";

    /// <summary>Everything about the disk in one line, for the log.</summary>
    public string Line => $"Disk {Number}, {(Letters == "" ? "not mounted" : Letters)}, {Model}, {SizeGb:0} GB: SMART {(Health is "" or "UNKNOWN" ? "not available" : Health)}"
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

#if !LINUX // it has its own, in the linux folder
/// <summary>Finds the Mac's physical disks and reads them. Used by the sensor reader only.</summary>
sealed unsafe class DiskReader
{
    sealed class Disk
    {
        public required uint Media;
        public required int Number;
        public required string Model;
        public required double SizeGb;
        public bool System, Internal, Asked;
        public string[] Volumes = [];
        public double? UsedGb;
        public Smart.Health? Health;
        public long Reads, LastAsked;
        public (double Read, double Write, double Busy, long At)? Before;
        public double? ReadMb, WriteMb, Busy;
    }

    readonly List<Disk> _disks = [];
    long _listed;

    [DllImport("/usr/lib/libSystem.B.dylib", EntryPoint = "getfsstat")] static extern int getfsstat_arm(byte* to, int size, int flags);
    [DllImport("/usr/lib/libSystem.B.dylib", EntryPoint = "getfsstat$INODE64")] static extern int getfsstat_intel(byte* to, int size, int flags);

    /// <summary>Every mounted volume that comes from a disk: its device, where it is, and its blocks.</summary>
    static List<(string Device, string Place, double Size, double Free)> Volumes()
    {
        const int each = 2168, most = 200;
        var b = new byte[each * most];
        var list = new List<(string, string, double, double)>();
        fixed (byte* p = b)
        {
            int n = Mac.Arm ? getfsstat_arm(p, b.Length, 2) : getfsstat_intel(p, b.Length, 2); // 2: do not wait for network drives
            for (int i = 0; i < n; i++)
            {
                byte* s = p + i * each;
                string device = Marshal.PtrToStringUTF8((nint)(s + 1112)) ?? "", place = Marshal.PtrToStringUTF8((nint)(s + 88)) ?? "";
                double block = *(uint*)s;
                if (device.StartsWith("/dev/disk")) list.Add((device[5..], place, *(ulong*)(s + 8) * block, *(ulong*)(s + 16) * block));
            }
        }
        return list;
    }

    static bool Physical(uint media) => Io.Get(media, "Whole") is true && !Io.Is(media, "AppleAPFSMedia") && !Io.Is(media, "AppleAPFSContainerScheme");

    public void List()
    {
        _listed = Environment.TickCount64;
        var known = _disks.ToList();
        _disks.Clear();
        var volumes = Volumes();
        var on = new Dictionary<int, List<(string Place, double Size, double Free)>>();
        foreach (var media in Io.All("IOMedia"))
        {
            if (Io.Get(media, "BSD Name") is not string name) { _ = Io.IOObjectRelease(media); continue; }
            // A mounted volume: go up to the physical disk it lives on
            foreach (var v in volumes.Where(v => v.Device == name))
            {
                uint at = media;
                _ = Io.IOObjectRetain(at);
                while (at != 0)
                {
                    if (Io.Is(at, "IOMedia") && Physical(at) && Io.Get(at, "BSD Name") is string disk && int.TryParse(disk.AsSpan(4), out int n))
                    {
                        if (!on.TryGetValue(n, out var there)) on[n] = there = [];
                        there.Add((v.Place, v.Size, v.Free));
                        break;
                    }
                    uint up = Io.Parent(at);
                    _ = Io.IOObjectRelease(at);
                    at = up;
                }
                if (at != 0) _ = Io.IOObjectRelease(at);
            }
            var about = Io.Above(media, "Device Characteristics") as Dictionary<string, object?>;
            var link = Io.Above(media, "Protocol Characteristics") as Dictionary<string, object?>;
            string model = about.String("Product Name") ?? "Disk";
            bool image = model == "Disk Image" || link.String("Physical Interconnect") is "Virtual Interface" || link.String("Physical Interconnect Location") is "File";
            if (image || !Physical(media) || !int.TryParse(name.AsSpan(4), out int number)) { _ = Io.IOObjectRelease(media); continue; }
            if (about.String("Vendor Name") is { Length: > 0 } maker && !model.Contains(maker)) model = maker + " " + model;
            double size = Io.Get(media, "Size") is long bytes ? bytes / (double)(1L << 30) : 0;
            if (size <= 0) { _ = Io.IOObjectRelease(media); continue; } // an empty card reader
            var was = known.Find(k => k.Number == number && k.Model == model);
            _disks.Add(new Disk { Media = media, Number = number, Model = model, SizeGb = size, Internal = link.String("Physical Interconnect Location") != "External", Health = was?.Health, Asked = was?.Asked ?? false, LastAsked = was?.LastAsked ?? 0, Reads = was?.Reads ?? 0, Before = was?.Before });
        }
        foreach (var k in known) _ = Io.IOObjectRelease(k.Media);
        foreach (var d in _disks)
        {
            var there = on.GetValueOrDefault(d.Number) ?? [];
            d.System = there.Any(t => t.Place == "/");
            d.Volumes = [.. there.Select(t => t.Place).Where(p => p == "/" || p.StartsWith("/Volumes/")).Order().Select(p => p == "/" ? StartupName : Path.GetFileName(p)).Distinct()];
            // Volumes that share one space report the same size and the same room left; count them once
            var spaces = there.Select(t => (t.Size, t.Free)).Distinct().ToList();
            d.UsedGb = spaces.Count == 0 ? null : spaces.DistinctBy(s => s.Size).Sum(s => s.Size - s.Free) / (1L << 30);
        }
        _disks.Sort((a, b) => a.Number - b.Number);
    }

    /// <summary>The startup disk's own name, from the shortcut to it in /Volumes.</summary>
    static readonly string StartupName = FindName();
    static string FindName()
    {
        try { foreach (var d in Directory.GetDirectories("/Volumes")) if (new DirectoryInfo(d).LinkTarget == "/") return Path.GetFileName(d); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        return "Macintosh HD";
    }

    /// <param name="shown">The disk on screen, whose health is read often; the others' about once a minute. -1 for the startup disk.</param>
    public List<DiskReport> Read(int shown)
    {
        long now = Environment.TickCount64;
        if (now - _listed > 20_000 || _disks.Count == 0) List();
        foreach (var d in _disks)
        {
            if (Io.Above(d.Media, "Statistics") is Dictionary<string, object?> s && s.Number("Bytes (Read)") is { } read)
            {
                double write = s.Number("Bytes (Write)") ?? 0, busy = Math.Max(s.Number("Total Time (Read)") ?? 0, s.Number("Total Time (Write)") ?? 0);
                if (d.Before is { } b && now > b.At)
                {
                    double seconds = (now - b.At) / 1000.0;
                    (d.ReadMb, d.WriteMb, d.Busy) = (Math.Max(0, read - b.Read) / 1e6 / seconds, Math.Max(0, write - b.Write) / 1e6 / seconds, Math.Clamp((busy - b.Busy) / 1e7 / seconds, 0, 100));
                }
                d.Before = (read, write, busy, now);
            }
            bool watched = shown < 0 ? d.System : d.Number == shown;
            if (!d.Asked || now - d.LastAsked > (watched || d.System ? 5_000 : 60_000)) { d.Health = Smart.Read(d.Media); (d.Asked, d.LastAsked) = (true, now); }
            d.Reads++;
        }
        return [.. _disks.Select(d => new DiskReport(d.Number, d.Model, string.Join(", ", d.Volumes), d.SizeGb, d.UsedGb, d.Health?.Word ?? "UNKNOWN", d.Health?.Life, d.Health?.Temp, d.ReadMb, d.WriteMb, d.Busy, d.Health?.WrittenTb, d.Health?.Hours, d.System, d.Internal, d.Reads))];
    }
}
#endif
