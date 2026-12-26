using System.Globalization;
using System.Management;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Text;
using Microsoft.Win32;

namespace PCLoadMonitor;

/// <summary>Export Specs: a plain text file with the PC's hardware, the installed apps and the saved test results.</summary>
public static class Specs
{
    /// <param name="runLog">The log file of the test running right now, if there is one.</param>
    /// <param name="runSoFar">How that test is doing.</param>
    public static string Build(string logDir, string? runLog, string runSoFar)
    {
        var o = new StringBuilder();
        o.AppendLine($"PC Load Letter {Application.ProductVersion}");
        o.AppendLine($"Hostname: {Hostname()}    IP address: {LocalAddress()}");
        o.AppendLine("PC specs, installed apps and test results");
        o.AppendLine("Exported " + When(DateTime.Now));

        Head(o, "PC SPECS");
        foreach (var (title, part) in new (string, Action<Action<string, string?>>)[]
            { ("Windows", Windows), ("Computer", Computer), ("Processor", Processor), ("Memory", Memory), ("Graphics", Graphics), ("Drives", Drives), ("Network", Network), ("Sound", Sound), ("Battery", Battery) })
        {
            var lines = new List<string>();
            _missing = null;
            try { part((label, value) => { if (Real(value) is { } v) lines.Add($"  {label + ":",-18} {v}"); }); }
            catch (Exception e) { _missing = e.Message; }
            if (_missing != null) lines.Add($"  (Windows did not give everything: {_missing.ReplaceLineEndings(" ").Trim()})");
            if (lines.Count == 0 && title == "Battery") continue;
            o.AppendLine(title);
            foreach (var l in lines.DefaultIfEmpty("  (Windows gave no details)")) o.AppendLine(l);
            o.AppendLine();
        }

        var apps = Apps();
        Head(o, $"INSTALLED APPS ({apps.Count})");
        foreach (var a in apps) o.AppendLine(a);
        var store = StoreApps();
        if (store.Count > 0)
        {
            o.AppendLine().AppendLine($"From the Microsoft Store or built into Windows ({store.Count})");
            foreach (var a in store) o.AppendLine(a);
        }

        Head(o, "TEST RESULTS");
        Results(o, logDir, runLog, runSoFar);
        return o.ToString();
    }

    static void Head(StringBuilder o, string text) => o.AppendLine().AppendLine(new string('=', 78)).AppendLine(text).AppendLine(new string('=', 78));
    static string Hostname() { try { return System.Net.Dns.GetHostName(); } catch (SocketException) { return Environment.MachineName; } }

    /// <summary>This PC's address on the local network. With more than one, each is named after its connection.</summary>
    static string LocalAddress()
    {
        try
        {
            var all = NetworkInterface.GetAllNetworkInterfaces()
                .Where(n => n.OperationalStatus == OperationalStatus.Up && n.NetworkInterfaceType != NetworkInterfaceType.Loopback)
                .Select(n => (n.Name, Props: n.GetIPProperties()))
                .SelectMany(n => n.Props.UnicastAddresses.Where(a => a.Address.AddressFamily == AddressFamily.InterNetwork && !a.Address.ToString().StartsWith("169.254."))
                    .Select(a => (n.Name, Address: a.Address.ToString(), Routed: n.Props.GatewayAddresses.Any(g => g.Address.AddressFamily == AddressFamily.InterNetwork && !g.Address.Equals(System.Net.IPAddress.Any))))).ToList();
            if (all.Any(a => a.Routed)) all.RemoveAll(a => !a.Routed); // drops the virtual networks of programs such as VirtualBox
            return all.Count switch { 0 => RouteAddress() ?? "not connected", 1 => all[0].Address, _ => string.Join(", ", all.Select(a => $"{a.Address} ({a.Name})")) };
        }
        catch (Exception e) when (e is NetworkInformationException or PlatformNotSupportedException or NotImplementedException) { return RouteAddress() ?? "could not be read"; }
    }

    /// <summary>The address Windows would use to reach the internet. Connecting a UDP socket only looks up the route; nothing is sent.</summary>
    static string? RouteAddress()
    {
        try
        {
            using var s = new Socket(AddressFamily.InterNetwork, SocketType.Dgram, ProtocolType.Udp);
            s.Connect("192.0.2.1", 9); // reserved for documentation, belongs to nobody
            return (s.LocalEndPoint as System.Net.IPEndPoint)?.Address.ToString();
        }
        catch (SocketException) { return null; }
    }

    static string When(DateTime t) => t.ToString("yyyy-MM-dd h:mm tt", CultureInfo.InvariantCulture);
    static string Gb(double bytes) => bytes >= 1e12 ? $"{bytes / 1e12:0.##} TB" : $"{bytes / 1e9:0} GB";

    /// <summary>Null for blanks and for what makers leave in when they fill nothing in.</summary>
    static string? Real(string? s)
    {
        s = s?.Trim() ?? "";
        string[] filler = ["to be filled by o.e.m.", "default string", "system product name", "system manufacturer", "system serial number", "not applicable", "none", "unknown", "0"];
        return s == "" || filler.Contains(s.ToLowerInvariant()) ? null : s;
    }
    static string Join(params string?[] parts) => string.Join(", ", parts.Select(Real).Where(p => p != null));

    // ---- hardware ----

    /// <summary>What went wrong in this section. One failed question does not cost the others.</summary>
    [ThreadStatic] static string? _missing;

    static List<Dictionary<string, object?>> Ask(string table, string fields, string where = "", string scope = @"root\cimv2", bool optional = false)
    {
        try { return Query(table, fields, where, scope); }
        catch (Exception e) { if (!optional) _missing ??= $"{table}, {e.Message}"; return []; }
    }

    static List<Dictionary<string, object?>> Query(string table, string fields, string where, string scope)
    {
        using var q = new ManagementObjectSearcher(new ManagementScope(scope), new ObjectQuery($"SELECT {fields} FROM {table}{(where == "" ? "" : " WHERE " + where)}"),
            new System.Management.EnumerationOptions { Timeout = TimeSpan.FromSeconds(20), ReturnImmediately = true });
        var rows = new List<Dictionary<string, object?>>();
        using var found = q.Get();
        foreach (var m in found)
            using (m) rows.Add(m.Properties.Cast<PropertyData>().ToDictionary(p => p.Name, p => (object?)p.Value, StringComparer.OrdinalIgnoreCase));
        return rows;
    }
    static string? Text(this Dictionary<string, object?> row, string field) => row.GetValueOrDefault(field)?.ToString()?.Trim();
    static double Number(this Dictionary<string, object?> row, string field) => double.TryParse(row.Text(field), CultureInfo.InvariantCulture, out var v) ? v : 0;
    static string? Date(this Dictionary<string, object?> row, string field, bool time = false)
    {
        // 20240322000000.000000+000: taken as written, because converting to local time can move a plain date to the day before
        return row.Text(field) is { Length: >= 14 } s && DateTime.TryParseExact(s[..14], "yyyyMMddHHmmss", CultureInfo.InvariantCulture, DateTimeStyles.None, out var d) ? time ? When(d) : d.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) : null;
    }
    static string? Machine(string key, string value) { using var k = Registry.LocalMachine.OpenSubKey(key); return k?.GetValue(value)?.ToString(); }

    static void Windows(Action<string, string?> add)
    {
        const string nt = @"SOFTWARE\Microsoft\Windows NT\CurrentVersion";
        add("Secure Boot", Machine(@"SYSTEM\CurrentControlSet\Control\SecureBoot\State", "UEFISecureBootEnabled") switch { "1" => "On", "0" => "Off", _ => null });
        foreach (var w in Ask("Win32_OperatingSystem", "Caption,Version,OSArchitecture,InstallDate,LastBootUpTime"))
        {
            add("Edition", Join(w.Text("Caption"), Machine(nt, "DisplayVersion"), w.Text("OSArchitecture")));
            add("Build", w.Text("Version") + (Machine(nt, "UBR") is { } u ? "." + u : ""));
            add("Installed", w.Date("InstallDate"));
            add("Last started", w.Date("LastBootUpTime", true));
        }
    }

    static void Computer(Action<string, string?> add)
    {
        foreach (var c in Ask("Win32_ComputerSystem", "Manufacturer,Model")) add("Made by", Join(c.Text("Manufacturer"), c.Text("Model")));
        foreach (var b in Ask("Win32_BaseBoard", "Manufacturer,Product,Version")) add("Motherboard", Join(b.Text("Manufacturer"), b.Text("Product"), b.Text("Version")));
        foreach (var b in Ask("Win32_BIOS", "Manufacturer,SMBIOSBIOSVersion,ReleaseDate,SerialNumber"))
        {
            add("BIOS", Join(b.Text("Manufacturer"), b.Text("SMBIOSBIOSVersion"), b.Date("ReleaseDate")));
            add("Serial number", b.Text("SerialNumber"));
        }
    }

    static void Processor(Action<string, string?> add)
    {
        foreach (var c in Ask("Win32_Processor", "Name,NumberOfCores,NumberOfLogicalProcessors,MaxClockSpeed,SocketDesignation,L3CacheSize"))
        {
            add("Model", c.Text("Name"));
            add("Cores", $"{c.Text("NumberOfCores")} cores, {c.Text("NumberOfLogicalProcessors")} threads");
            add("Rated speed", c.Number("MaxClockSpeed") is > 0 and var m ? $"{m / 1000:0.00} GHz" : null);
            add("L3 cache", c.Number("L3CacheSize") is > 0 and var k ? $"{k / 1024:0.#} MB" : null);
            add("Socket", c.Text("SocketDesignation"));
        }
    }

    static void Memory(Action<string, string?> add)
    {
        add("Usable", $"{SystemStats.Memory().TotalGb:0.0} GB");
        foreach (var m in Ask("Win32_PhysicalMemory", "Capacity,Manufacturer,PartNumber,ConfiguredClockSpeed,Speed,SMBIOSMemoryType,DeviceLocator"))
        {
            var kind = (int)m.Number("SMBIOSMemoryType") switch { 20 => "DDR", 21 => "DDR2", 24 => "DDR3", 26 => "DDR4", 27 => "LPDDR", 28 => "LPDDR2", 29 => "LPDDR3", 30 => "LPDDR4", 34 => "DDR5", 35 => "LPDDR5", _ => "" };
            double now = m.Number("ConfiguredClockSpeed"), rated = m.Number("Speed");
            add(Real(m.Text("DeviceLocator")) ?? "Stick", Join($"{m.Number("Capacity") / (1L << 30):0.#} GB {kind}", now > 0 ? $"running at {now:0} MT/s" : null, rated > 0 && rated != now ? $"rated {rated:0} MT/s" : null, m.Text("Manufacturer"), m.Text("PartNumber")));
        }
        foreach (var a in Ask("Win32_PhysicalMemoryArray", "MemoryDevices")) add("Slots", a.Text("MemoryDevices"));
    }

    static void Graphics(Action<string, string?> add)
    {
        foreach (var g in Ask("Win32_VideoController", "Name,AdapterRAM,DriverVersion,DriverDate,CurrentHorizontalResolution,CurrentVerticalResolution,CurrentRefreshRate"))
        {
            add("Card", g.Text("Name"));
            // Windows' own figure stops at 4 GB, so ask the driver first
            double windows = g.Number("AdapterRAM");
            add("  Memory", DriverMemory(g.Text("Name")) is { } ram ? $"{ram / (1L << 30):0.#} GB" : windows > 4e9 ? "4 GB or more" : windows > 0 ? $"{windows / (1L << 30):0.#} GB" : null);
            add("  Driver", Join(g.Text("DriverVersion"), g.Date("DriverDate")));
            add("  Showing", g.Number("CurrentHorizontalResolution") is > 0 and var w ? $"{w:0} x {g.Number("CurrentVerticalResolution"):0} at {g.Number("CurrentRefreshRate"):0} Hz" : null);
        }
        foreach (var m in Ask("WmiMonitorID", "UserFriendlyName", "Active=TRUE", @"root\wmi", optional: true))
            if (m.GetValueOrDefault("UserFriendlyName") is ushort[] name) add("Monitor", new string(name.TakeWhile(c => c != 0).Select(c => (char)c).ToArray()));
    }

    static double? DriverMemory(string? card)
    {
        try
        {
            using var all = Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Control\Class\{4d36e968-e325-11ce-bfc1-08002be10318}");
            foreach (var n in all?.GetSubKeyNames().Where(n => n.All(char.IsDigit)) ?? [])
            {
                using var k = all!.OpenSubKey(n);
                if (k?.GetValue("DriverDesc") as string != card) continue;
                var v = k!.GetValue("HardwareInformation.qwMemorySize") switch { long n8 => n8, byte[] { Length: 8 } raw => BitConverter.ToInt64(raw), _ => 0 };
                if (v > 0) return v;
            }
        }
        catch (Exception e) when (e is System.Security.SecurityException or UnauthorizedAccessException or IOException) { }
        return null;
    }

    static void Drives(Action<string, string?> add)
    {
        var disks = Ask("MSFT_PhysicalDisk", "FriendlyName,MediaType,BusType,Size,HealthStatus", "", @"root\Microsoft\Windows\Storage", optional: true);
        foreach (var d in disks)
            add("Disk", Join(d.Text("FriendlyName"), Gb(d.Number("Size")),
                d.Text("BusType") switch { "17" => "NVMe", "11" => "SATA", "7" => "USB", "8" => "RAID", _ => null }, d.Text("MediaType") switch { "3" => "hard disk", "4" => "SSD", _ => null },
                d.Text("HealthStatus") switch { "0" => "Windows says: healthy", "1" => "Windows says: WARNING", "2" => "Windows says: UNHEALTHY", _ => null }));
        if (disks.Count == 0)
            foreach (var d in Ask("Win32_DiskDrive", "Model,Size")) add("Disk", Join(d.Text("Model"), Gb(d.Number("Size"))));
        foreach (var v in DriveInfo.GetDrives())
            try { if (v.DriveType == DriveType.Fixed && v.IsReady) add("Drive " + v.Name.TrimEnd('\\', ':'), $"{Gb(v.TotalFreeSpace)} free of {Gb(v.TotalSize)}, {v.DriveFormat}{(v.VolumeLabel == "" ? "" : $", \"{v.VolumeLabel}\"")}"); }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
    }

    static void Network(Action<string, string?> add) { foreach (var n in Ask("Win32_NetworkAdapter", "Name", "PhysicalAdapter=TRUE")) add("Adapter", n.Text("Name")); }
    static void Sound(Action<string, string?> add) { foreach (var n in Ask("Win32_SoundDevice", "Name")) add("Device", n.Text("Name")); }
    static void Battery(Action<string, string?> add) { foreach (var b in Ask("Win32_Battery", "Name,EstimatedChargeRemaining", optional: true)) add("Battery", Join(b.Text("Name"), b.Number("EstimatedChargeRemaining") is > 0 and var c ? $"{c:0}% charged" : null)); }

    // ---- apps ----

    /// <summary>The same list as "Installed apps" in Windows: for everyone (64 and 32-bit) and for this user, without updates and hidden parts.</summary>
    static List<string> Apps()
    {
        var found = new Dictionary<string, (string Name, string Version, string Maker)>(StringComparer.OrdinalIgnoreCase);
        foreach (var (hive, view) in new[] { (RegistryHive.LocalMachine, RegistryView.Registry64), (RegistryHive.LocalMachine, RegistryView.Registry32), (RegistryHive.CurrentUser, RegistryView.Default) })
            try
            {
                using var root = RegistryKey.OpenBaseKey(hive, view);
                using var all = root.OpenSubKey(@"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall");
                foreach (var id in all?.GetSubKeyNames() ?? [])
                {
                    using var k = all!.OpenSubKey(id);
                    string Of(string v) => k?.GetValue(v)?.ToString()?.Trim() ?? "";
                    if (Of("DisplayName") is not { Length: > 0 } name || Of("SystemComponent") == "1" || Of("ParentKeyName") != "") continue;
                    found.TryAdd(name + "|" + Of("DisplayVersion"), (name, Of("DisplayVersion"), Of("Publisher")));
                }
            }
            catch (Exception e) when (e is System.Security.SecurityException or UnauthorizedAccessException or IOException) { }
        return found.Values.OrderBy(a => a.Name, StringComparer.CurrentCultureIgnoreCase)
            .Select(a => $"  {a.Name,-56} {a.Version,-20} {a.Maker}".TrimEnd()).ToList();
    }

    static List<string> StoreApps()
    {
        var found = new SortedSet<string>(StringComparer.CurrentCultureIgnoreCase);
        try
        {
            using var all = Registry.CurrentUser.OpenSubKey(@"Software\Classes\Local Settings\Software\Microsoft\Windows\CurrentVersion\AppModel\Repository\Packages");
            foreach (var id in all?.GetSubKeyNames() ?? [])
            {
                var p = id.Split('_'); // name_version_architecture_resource_publisher
                // Shared parts that other apps bring along are not apps
                if (p.Length < 3 || id.Contains("_split.") || new[] { "Microsoft.VCLibs", "Microsoft.NET.", "Microsoft.UI.Xaml", "Microsoft.WindowsAppRuntime", "MicrosoftCorporationII.WinAppRuntime", "Microsoft.WinAppRuntime", "Microsoft.Services.Store.Engagement", "Microsoft.LanguageExperiencePack" }.Any(id.StartsWith)) continue;
                using var k = all!.OpenSubKey(id);
                var name = k?.GetValue("DisplayName") as string ?? "";
                found.Add($"  {(name == "" || name.StartsWith('@') || name.StartsWith("ms-resource") ? p[0] : name),-56} {p[1]}");
            }
        }
        catch (Exception e) when (e is System.Security.SecurityException or UnauthorizedAccessException or IOException) { }
        return [.. found];
    }

    // ---- tests ----

    sealed record Run(DateTime Start, string Result, string Length, List<string> Lines, string Work);

    /// <summary>Read back from the saved logs, so runs from before the app was last opened count too.</summary>
    static void Results(StringBuilder o, string logDir, string? runLog, string runSoFar)
    {
        var runs = new List<Run>();
        foreach (var f in Directory.Exists(logDir) ? Directory.GetFiles(logDir, "run_*.log") : [])
            try { if (Read(f, string.Equals(f, runLog, StringComparison.OrdinalIgnoreCase) ? runSoFar : null) is { } r) runs.Add(r); }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        if (runs.Count == 0) { o.AppendLine("No test has been run on this PC, or its logs were removed."); return; }
        runs = [.. runs.OrderByDescending(r => r.Start)];
        var last = runs[0];
        o.AppendLine("Latest test");
        void Add(string label, string value) { if (value != "") o.AppendLine($"  {label + ":",-18} {value}"); }
        Add("Result", last.Result);
        Add("Ran for", last.Length);
        Add("Started", When(last.Start));
        Add("Work done", last.Work);
        foreach (var l in last.Lines) o.AppendLine("  " + l);
        if (runs.Count == 1) return;
        o.AppendLine().AppendLine(runs.Count > 21 ? $"Earlier tests (20 of {runs.Count - 1})" : "Earlier tests");
        foreach (var r in runs.Skip(1).Take(20)) o.AppendLine($"  {When(r.Start),-20} ran {(r.Length == "" ? "?" : r.Length),-9} {r.Result}");
    }

    static Run? Read(string file, string? soFar)
    {
        if (!DateTime.TryParseExact(Path.GetFileNameWithoutExtension(file)[4..], "yyyy-MM-dd_HH-mm-ss", CultureInfo.InvariantCulture, DateTimeStyles.None, out var start)) return null;
        using var r = new StreamReader(new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite));
        string result = "", length = "", work = "", verdict = "";
        List<string> about = [], errors = [], readings = [];
        while (r.ReadLine() is { } line)
        {
            var s = line.Length > 10 ? line[10..] : ""; // after the time
            // Documents may be synced between PCs: leave out the runs of another one
            if (s.StartsWith("PC Load Letter ") && s.IndexOf(" on ") is > 0 and var at && !s[(at + 4)..].Equals(Environment.MachineName, StringComparison.OrdinalIgnoreCase)) return null;
            if (s.StartsWith("Levels: ")) about.Add($"{"Tested:",-18} {s[8..]}");
            else if (s.IndexOf(". Ran ") is > 0 and var ran)
            {
                verdict = s[..ran];
                var rest = s[(ran + 6)..].Split(". ", 2);
                (length, work) = (rest[0], rest.Length > 1 ? rest[1] : "");
            }
            else if (s.StartsWith("Result: ") && s[8..].Split(". ", 2) is [var word, var parts]) { result = word; about.Add($"{"Parts:",-18} {parts}"); }
            else if (s.StartsWith("  ") && s.Contains(": average ")) readings.Add($"{s.Trim().Split(": ")[0] + ":",-18} {s.Trim().Split(": ", 2)[1]}");
            else if (s.Contains(" ERROR: ") || s.StartsWith("3D test failed")) errors.Add(s);
        }
        if (verdict == "") result = soFar ?? "DID NOT FINISH: the app or the PC closed during the test";
        else if (result == "") result = verdict;
        else if (verdict.StartsWith("Stopped early")) result += " (stopped early, no errors)";
        about.AddRange(errors.Take(20).Select(e => $"{"Error:",-18} {e}"));
        if (errors.Count > 20) about.Add($"{"",-18} and {errors.Count - 20} more, see {Path.GetFileName(file)}");
        return new(start, result, length, [.. about, .. readings], work);
    }
}
