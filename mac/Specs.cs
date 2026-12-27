using System.Globalization;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Text;
using System.Text.Json;

namespace PCLoadMonitor;

/// <summary>Export Specs: a plain text file with the Mac's hardware, the installed apps and the saved test results.</summary>
public static partial class Specs
{
#if !LINUX // it has its own, in the linux folder
    /// <summary>What the memory runs at, or what kind it is. macOS gives a speed on Intel Macs only.</summary>
    public static string MemoryKind()
    {
        string? speed = null, type = null;
        try
        {
            using var d = JsonDocument.Parse(Mac.Run("/usr/sbin/system_profiler", "SPMemoryDataType", "-json"));
            void Look(JsonElement e)
            {
                if (e.ValueKind == JsonValueKind.Array) foreach (var x in e.EnumerateArray()) Look(x);
                if (e.ValueKind != JsonValueKind.Object) return;
                foreach (var p in e.EnumerateObject())
                    if (p.Value.ValueKind != JsonValueKind.String) Look(p.Value);
                    else if (p.Name == "dimm_speed" && p.Value.GetString() is { } s && char.IsAsciiDigit(s.FirstOrDefault())) speed ??= new string(s.TakeWhile(char.IsAsciiDigit).ToArray());
                    else if (p.Name == "dimm_type" && p.Value.GetString() is { Length: > 2 } t && t != "Empty") type ??= t;
            }
            Look(d.RootElement);
        }
        catch (JsonException) { }
        return speed != null ? speed + " MT/s" : type ?? "--";
    }

    /// <param name="runLog">The log file of the test running right now, if there is one.</param>
    /// <param name="runSoFar">How that test is doing.</param>
    public static string Build(string logDir, string? runLog, string runSoFar, List<DiskReport> disks)
    {
        var o = new StringBuilder();
        o.AppendLine($"PC Load Letter {Application.ProductVersion} for Mac");
        o.AppendLine($"Hostname: {Hostname()}    IP address: {LocalAddress()}");
        o.AppendLine("Mac specs, installed apps and test results");
        o.AppendLine("Exported " + When(DateTime.Now));

        Head(o, "MAC SPECS");
        o.AppendLine("Summary");
        void Line(string label, string? value) { if (!string.IsNullOrWhiteSpace(value)) o.AppendLine($"  {label + ":",-18} {value}"); }
        Line("Model", Mac.Text("hw.model"));
        Line("Processor", Mac.Chip);
        Line("Cores", $"{Mac.Number("hw.physicalcpu")} cores, {Environment.ProcessorCount} threads");
        Line("Memory", $"{Mac.Memory().TotalGb:0} GB, {MemoryKind()}");
        Line("macOS", Mac.Version);
        foreach (var d in disks) Line("Drive", d.Line);
        o.AppendLine();
        // Apple's own report, as System Information shows it
        foreach (var part in new[] { "SPHardwareDataType", "SPSoftwareDataType", "SPMemoryDataType", "SPDisplaysDataType", "SPPowerDataType", "SPNVMeDataType", "SPSerialATADataType", "SPAirPortDataType", "SPAudioDataType" })
        {
            bool skip = false;
            foreach (var line in Mac.Run("/usr/sbin/system_profiler", part, "-detailLevel", part == "SPAirPortDataType" ? "mini" : "basic").Split('\n'))
            {
                var s = line.TrimEnd();
                if (s.Trim() is "" || new[] { "Hardware UUID", "Provisioning UDID", "MAC Address" }.Any(s.TrimStart().StartsWith)) continue;
                if (s.Trim() is "Other Local Wi-Fi Networks:" or "Current Network Information:") skip = true; // neighbours' networks are nobody's business
                if (skip && part == "SPAirPortDataType") continue;
                o.AppendLine(s);
            }
            o.AppendLine();
        }

        var apps = Apps();
        Head(o, $"INSTALLED APPS ({apps.Count})");
        foreach (var a in apps) o.AppendLine(a);

        Head(o, "TEST RESULTS");
        Results(o, logDir, runLog, runSoFar);
        return o.ToString();
    }

#endif

    static void Head(StringBuilder o, string text) => o.AppendLine().AppendLine(new string('=', 78)).AppendLine(text).AppendLine(new string('=', 78));
    /// <summary>The name in System Settings > General > Sharing, or else the one on the network.</summary>
    public static string Hostname()
    {
        if (_name is null)
        {
            _name = Mac.Pc == "Mac" && Mac.Is ? Mac.Run("/usr/sbin/scutil", "--get", "ComputerName").Trim() : "";
            if (_name == "") _name = Environment.MachineName;
            _name = string.Concat(_name.Select(c => c is '/' or ':' || char.IsControl(c) ? '-' : c)); // it goes into a file name
        }
        return _name;
    }
    static string? _name;

    /// <summary>This Mac's address on the local network. With more than one, each is named after its connection.</summary>
    static string LocalAddress()
    {
        try
        {
            var all = NetworkInterface.GetAllNetworkInterfaces()
                .Where(n => n.OperationalStatus == OperationalStatus.Up && n.NetworkInterfaceType != NetworkInterfaceType.Loopback)
                .Select(n => (n.Name, Props: n.GetIPProperties()))
                .SelectMany(n => n.Props.UnicastAddresses.Where(a => a.Address.AddressFamily == AddressFamily.InterNetwork && !a.Address.ToString().StartsWith("169.254."))
                    .Select(a => (n.Name, Address: a.Address.ToString(), Routed: n.Props.GatewayAddresses.Any(g => g.Address.AddressFamily == AddressFamily.InterNetwork && !g.Address.Equals(System.Net.IPAddress.Any))))).ToList();
            if (all.Any(a => a.Routed)) all.RemoveAll(a => !a.Routed); // drops the virtual networks of programs such as Parallels
            return all.Count switch { 0 => RouteAddress() ?? "not connected", 1 => all[0].Address, _ => string.Join(", ", all.Select(a => $"{a.Address} ({a.Name})")) };
        }
        catch (Exception e) when (e is NetworkInformationException or PlatformNotSupportedException or NotImplementedException) { return RouteAddress() ?? "could not be read"; }
    }

    /// <summary>The address macOS would use to reach the internet. Connecting a UDP socket only looks up the route; nothing is sent.</summary>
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

#if !LINUX
    /// <summary>What is in the Applications folders, with versions.</summary>
    static List<string> Apps()
    {
        var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        var found = new List<string>();
        foreach (var folder in new[] { "/Applications", "/Applications/Utilities", Path.Combine(home, "Applications") })
            try
            {
                foreach (var app in Directory.Exists(folder) ? Directory.GetDirectories(folder, "*.app") : [])
                {
                    var version = Mac.Run("/usr/bin/plutil", "-extract", "CFBundleShortVersionString", "raw", "-o", "-", Path.Combine(app, "Contents", "Info.plist")).Trim();
                    found.Add($"  {Path.GetFileNameWithoutExtension(app),-56} {(version.Length is > 0 and < 40 && !version.Contains('/') ? version : "")}".TrimEnd());
                }
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        return [.. found.Order(StringComparer.CurrentCultureIgnoreCase)];
    }

#endif

    // ---- tests ----

    sealed record Run(DateTime Start, string Result, string Length, List<string> Lines, string Work);

    /// <summary>Read back from the saved logs, so runs from before the app was last opened count too.</summary>
    static void Results(StringBuilder o, string logDir, string? runLog, string runSoFar)
    {
        var runs = new List<Run>();
        foreach (var f in Directory.Exists(logDir) ? Directory.GetFiles(logDir, "run_*.log") : [])
            try { if (Read(f, string.Equals(f, runLog, StringComparison.OrdinalIgnoreCase) ? runSoFar : null) is { } r) runs.Add(r); }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        if (runs.Count == 0) { o.AppendLine($"No test has been run on this {Mac.Pc}, or its logs were removed."); return; }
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
            if (s.StartsWith("PC Load Letter ") && s.IndexOf(" on ") is > 0 and var at && !s[(at + 4)..].Equals(Hostname(), StringComparison.OrdinalIgnoreCase)) return null;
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
        if (verdict == "") result = soFar ?? $"DID NOT FINISH: the app or the {Mac.Pc} closed during the test";
        else if (result == "") result = verdict;
        else if (verdict.StartsWith("Stopped early")) result += " (stopped early, no errors)";
        about.AddRange(errors.Take(20).Select(e => $"{"Error:",-18} {e}"));
        if (errors.Count > 20) about.Add($"{"",-18} and {errors.Count - 20} more, see {Path.GetFileName(file)}");
        return new(start, result, length, [.. about, .. readings], work);
    }
}
