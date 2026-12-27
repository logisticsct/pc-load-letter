namespace PCLoadMonitor;

/// <summary>Finds the PC's physical drives and reads them. Used by the sensor reader only.</summary>
/// <param name="home">The folder on the drive that the SSD test uses.</param>
sealed class DiskReader(string home)
{
    sealed class Disk
    {
        public required string Name, Model;
        public required int Number;
        public required double SizeGb;
        public bool System, Internal, Asked, None;
        public string[] Volumes = [];
        public double? UsedGb;
        public Smart.Health? Health;
        public long Reads, LastAsked;
        public (double Read, double Write, double Busy, long At)? Before;
        public double? ReadMb, WriteMb, Busy;
        public string? TempFile;
    }

    readonly List<Disk> _disks = [];
    long _listed;

    /// <summary>Every mounted file system that is on a drive: its device and its place.</summary>
    static List<(string Device, string Place)> Mounts()
    {
        var all = new List<(string, string)>();
        foreach (var line in (Linux.Text("/proc/self/mountinfo") ?? "").Split('\n'))
        {
            // 36 35 98:0 /in /place options ... - ext4 /dev/sda2 options
            var half = line.Split(" - ", 2);
            if (half.Length < 2 || half[1].Split(' ') is not [_, var from, ..] || !from.StartsWith("/dev/") || half[0].Split(' ') is not [_, _, _, _, var place, ..]) continue;
            string device = Unescape(from);
            try { if (new FileInfo(device).ResolveLinkTarget(true) is { } real) device = real.FullName; } catch (IOException) { }
            all.Add((Path.GetFileName(device), Unescape(place)));
        }
        return all;
    }
    static string Unescape(string s) => s.Replace("\\040", " ").Replace("\\011", "\t").Replace("\\134", "\\");

    /// <summary>The physical drives under a partition, an encrypted volume, LVM or RAID.</summary>
    static IEnumerable<string> Under(string device, int deep = 0)
    {
        if (deep > 6) yield break;
        var slaves = Linux.In($"/sys/class/block/{device}/slaves");
        if (slaves.Length > 0) { foreach (var s in slaves) foreach (var d in Under(Path.GetFileName(s), deep + 1)) yield return d; yield break; }
        if (File.Exists($"/sys/class/block/{device}/partition"))
        {
            string? whole = null;
            try { whole = Path.GetFileName(Path.GetDirectoryName(new DirectoryInfo("/sys/class/block/" + device).ResolveLinkTarget(true)?.FullName)); } catch (IOException) { }
            if (whole != null) yield return whole;
        }
        else yield return device;
    }

    /// <summary>nvme0n1 before sda before sdb, and sdz before sdaa.</summary>
    static (int, int, string) Order(string name) => (name.StartsWith("nvme") ? 0 : name.StartsWith("sd") ? 1 : 2, name.Length, name);

    void List()
    {
        _listed = Environment.TickCount64;
        var known = _disks.ToList();
        _disks.Clear();
        var on = new Dictionary<string, List<(string Device, string Place)>>();
        foreach (var m in Mounts()) foreach (var d in Under(m.Device).Distinct()) (on.TryGetValue(d, out var there) ? there : on[d] = []).Add(m);
        // The drive under the test file: the mounted place that its folder is deepest in
        string? tested = on.SelectMany(o => o.Value.Select(v => (o.Key, v.Place))).Where(x => x.Place == "/" || home == x.Place || home.StartsWith(x.Place + "/")).OrderByDescending(x => x.Place.Length).Select(x => x.Key).FirstOrDefault();
        int number = 0;
        foreach (var name in Linux.In("/sys/block").Select(p => Path.GetFileName(p)).OrderBy(Order))
        {
            if (new[] { "loop", "ram", "zram", "dm-", "md", "sr", "fd", "nbd", "zd" }.Any(name.StartsWith) || name.Contains("boot") || name.Contains("rpmb") || (name.StartsWith("nvme") && name[4..].Contains('c'))) continue; // the last is a second path to the same drive
            var folder = "/sys/block/" + name;
            double size = (Linux.Number(folder + "/size") ?? 0) * 512 / (1L << 30);
            if (size <= 0) continue; // an empty card reader
            string model = Linux.Text(folder + "/device/model") ?? Linux.Text(folder + "/device/name") ?? "", maker = Linux.Text(folder + "/device/vendor") ?? "";
            if (maker is not ("" or "ATA") && !maker.StartsWith("0x") && !model.Contains(maker)) model = maker + " " + model;
            if (model == "") model = name.StartsWith("vd") ? "Virtual drive" : "Drive";
            string where = "";
            try { where = new DirectoryInfo(folder).ResolveLinkTarget(true)?.FullName ?? ""; } catch (IOException) { }
            var was = known.Find(k => k.Name == name && k.Model == model);
            var d = new Disk { Name = name, Number = number++, Model = model, SizeGb = size, Internal = !where.Contains("/usb"), System = name == tested, Health = was?.Health, Asked = was?.Asked ?? false, None = was?.None ?? false, LastAsked = was?.LastAsked ?? 0, Reads = was?.Reads ?? 0, Before = was?.Before };
            // Without a password the drive's own temperature is still here, for NVMe always and for SATA if Linux's drivetemp is loaded
            d.TempFile = Linux.In(folder + "/device", "hwmon*").Concat(name.StartsWith("nvme") ? Linux.In("/sys/class/nvme/" + name[..name.LastIndexOf('n')], "hwmon*") : []).SelectMany(h => new[] { h + "/temp1_input" }.Concat(Linux.In(h, "hwmon*").Select(i => i + "/temp1_input"))).FirstOrDefault(File.Exists);
            var there = on.GetValueOrDefault(name) ?? [];
            d.Volumes = [.. there.Select(t => t.Place).Where(p => !p.StartsWith("/snap/") && !p.StartsWith("/var/snap/") && !p.StartsWith("/boot")).OrderBy(p => p.Length).Select(p => p == "/" ? "System" : p.StartsWith("/media/") || p.StartsWith("/mnt/") || p.StartsWith("/run/media/") ? Path.GetFileName(p) : p).Distinct()];
            double used = 0;
            bool read = false;
            foreach (var one in there.GroupBy(t => t.Device).Select(x => x.First()))
                try { var i = new DriveInfo(one.Place); used += i.TotalSize - i.TotalFreeSpace; read = true; } catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException) { }
            d.UsedGb = read ? used / (1L << 30) : null;
            _disks.Add(d);
        }
    }

    /// <param name="shown">The drive on screen, whose health is read often; the others' about once a minute. -1 for the one that is tested.</param>
    public List<DiskReport> Read(int shown)
    {
        long now = Environment.TickCount64;
        if (now - _listed > 20_000 || _disks.Count == 0) List();
        foreach (var d in _disks)
        {
            if ((Linux.Text($"/sys/block/{d.Name}/stat") ?? "").Split(' ', StringSplitOptions.RemoveEmptyEntries) is { Length: >= 10 } s)
            {
                double read = double.Parse(s[2]) * 512, write = double.Parse(s[6]) * 512, busy = double.Parse(s[9]); // ms
                if (d.Before is { } b && now > b.At)
                {
                    double seconds = (now - b.At) / 1000.0;
                    (d.ReadMb, d.WriteMb, d.Busy) = (Math.Max(0, read - b.Read) / 1e6 / seconds, Math.Max(0, write - b.Write) / 1e6 / seconds, Math.Clamp((busy - b.Busy) / 10 / seconds, 0, 100));
                }
                d.Before = (read, write, busy, now);
            }
            bool watched = shown < 0 ? d.System : d.Number == shown;
            if (!d.Asked || (!d.None && now - d.LastAsked > (watched || d.System ? 5_000 : 60_000)))
            {
                var h = Smart.Read(d.Name, d.Model, out bool asleep);
                if (h != null || !asleep) d.Health = h;
                d.None = h is null && !asleep; // it will not have it later either; Refresh asks again
                (d.Asked, d.LastAsked) = (true, now);
            }
            d.Reads++;
        }
        return [.. _disks.Select(d => new DiskReport(d.Number, $"{d.Model} ({d.Name})", string.Join(", ", d.Volumes), d.SizeGb, d.UsedGb, d.Health?.Word ?? "UNKNOWN", d.Health?.Life,
            d.Health?.Temp ?? (d.TempFile is { } t && Linux.Number(t) / 1000 is > 0 and < 120 and var c ? c : null), d.ReadMb, d.WriteMb, d.Busy, d.Health?.WrittenTb, d.Health?.Hours, d.System, d.Internal, d.Reads))];
    }
}
