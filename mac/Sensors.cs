using System.Diagnostics;
using System.Globalization;
using System.Text.Json;

namespace PCLoadMonitor;

public sealed record Battery(double Percent, double? Health, int? Cycles, int? RatedCycles, double? Volts, double? Amps, double? Temp, bool Charging, bool PluggedIn, double? AdapterWatts, double? FullMah, double? NewMah);
public sealed record TempReading(string Name, double Value);
public sealed record PowerItem(string Group, string Name, string Unit, double Value);

/// <summary>One round of readings. Anything this Mac does not give stays empty.</summary>
public sealed record Readings
{
    public double? Cpu { get; set; }
    public double? Gpu { get; set; }
    public double? CpuGhz { get; set; }
    public double? GpuMhz { get; set; }
    public double? GpuLoad { get; set; }
    public double? GpuWatts { get; set; }
    public double? CpuWatts { get; set; }
    public double? RamTemp { get; set; }
    /// <summary>Only for graphics with memory of their own.</summary>
    public VramInfo? Vram { get; set; }
    /// <summary>Whether the chip or the system says that heat is slowing it down. Empty where nothing says.</summary>
    public bool? CpuThrottled { get; set; }
    public bool? GpuThrottled { get; set; }
    /// <summary>What the whole Mac uses.</summary>
    public double? MacWatts { get; set; }
    public Battery? Battery { get; set; }
    /// <summary>Every temperature worth showing, most important first.</summary>
    public List<TempReading> Temps { get; set; } = [];
    /// <summary>Every voltage (V), current (A), power (W) and fan speed (RPM).</summary>
    public List<PowerItem> Powers { get; set; } = [];
    public List<DiskReport> Disks { get; set; } = [];
}

public static class Sensors
{
    public static double? Parse(string s) => double.TryParse(s, CultureInfo.InvariantCulture, out var v) ? v : null;
}

#if !LINUX // it has its own, in the linux folder
/// <summary>
/// The reader's side ("--sensors"): its own process, which prints one line of readings a second. Some of what it asks macOS for is not
/// documented by Apple, and differs from Mac to Mac. If one kind of reading ever crashes it, the app starts it again without that kind.
/// </summary>
sealed class SensorReader
{
    static readonly object Out = new();
    static void Send(string kind, string text) { lock (Out) { Console.Out.WriteLine(kind + ";" + text.ReplaceLineEndings(" ")); Console.Out.Flush(); } }
    static void Log(string text) => Send("LOG", text);

    readonly HashSet<string> _skip;
    DiskReader _disks = new();
    readonly HashSet<string> _tried = [];
    volatile int _shown = -1;
    volatile bool _reload, _report = true;

    SensorReader(string skip) => _skip = [.. skip.Split(',')];

    public static void Run(string skip, string _)
    {
        var r = new SensorReader(skip);
        new Thread(() =>
        {
            while (Console.In.ReadLine() is { } line)
                if (line.StartsWith("show ") && int.TryParse(line[5..], out int n)) r._shown = n;
                else if (line == "reload") r._reload = r._report = true;
            Environment.Exit(0); // the app has closed, or is gone
        }) { IsBackground = true }.Start();
        r.Loop();
    }

    /// <summary>One kind of reading. The first time, the app is told before and after, so it knows what to leave out if this process dies.</summary>
    void Try(string what, Action read)
    {
        if (_skip.Contains(what)) return;
        bool first = _tried.Add(what);
        if (first) Send("TRY", what);
        try { read(); }
        catch (Exception e) when (first || _report) { Log($"{what}: {e.GetType().Name}, {e.Message}"); if (e is DllNotFoundException or EntryPointNotFoundException) _skip.Add(what); }
        catch (Exception) { }
        if (first) Send("DID", what);
    }

    void Loop()
    {
        if (!Mac.Is) { while (true) { Send("DATA", JsonSerializer.Serialize(Demo.Readings(_shown))); Thread.Sleep(1000); } }
        Log($"{Mac.Text("hw.model")}, {Mac.Chip}, macOS {Mac.Version}, {(Mac.Arm ? "Apple silicon" : Mac.Translated ? "Intel version on Apple silicon" : "Intel")} build");
        var next = Stopwatch.StartNew();
        while (true)
        {
            var r = new Readings();
            if (_reload) { _reload = false; _smc = null; _keys = null; _disks = new(); }
            Cf.Round(() =>
            {
                Try("SMC", () => ReadSmc(r));
                if (Mac.Arm) Try("Temperature sensors", () => ReadHid(r));
                if (Mac.Arm || Mac.Translated) Try("Energy counters", () => ReadReport(r));
                Try("Graphics", () => ReadGraphics(r));
                Try("Battery", () => ReadBattery(r));
                Try("Heat", () => { if (Io.SlowedByHeat()) r.CpuThrottled = true; }); // "no" is not certain: it only speaks up when it is serious
                Try("Drives", () => r.Disks = _disks.Read(_shown));
            });
            if (r.CpuGhz is null) Try("Clock speed", () => r.CpuGhz = Mac.TimeClock());
            Finish(r);
            if (_report) { _report = false; Tell(r); }
            Send("DATA", JsonSerializer.Serialize(r));
            int left = 1000 - (int)next.ElapsedMilliseconds;
            if (left > 0) Thread.Sleep(left);
            next.Restart();
        }
    }

    /// <summary>What was found, for the log: enough to see from afar what a certain model does and does not give.</summary>
    void Tell(Readings r)
    {
        static string N(double? v, string unit) => v is { } x ? $"{x:0.#}{unit}" : "none";
        Log($"CPU {N(r.Cpu, "°C")} {N(r.CpuGhz, " GHz")} {N(r.CpuWatts, " W")}, GPU {N(r.Gpu, "°C")} {N(r.GpuLoad, "%")} {N(r.GpuMhz, " MHz")} {N(r.GpuWatts, " W")}, whole Mac {N(r.MacWatts, " W")}, {r.Temps.Count} temperatures, {r.Powers.Count(p => p.Unit == "RPM")} fans, {r.Disks.Count} disks");
        if (r.Battery is { } b) Log($"Battery: {b.Percent:0}% charged, {N(b.Health, "%")} of its original capacity, {b.Cycles?.ToString() ?? "unknown"} cycles");
        foreach (var d in r.Disks) Log(d.Line);
        if (_keys is { } k && _smc is { } smc) Log($"SMC keys ({k.Total}): " + string.Join(" ", k.Shown.Select(n => smc.Read(n) is { } v ? $"{n}={v:0.##}" : null).Where(x => x != null)));
        if (_hid.Count > 0) Log("Listed sensors: " + string.Join(", ", _hid.Select(h => $"{h.Name}={h.Value:0.#}")));
        if (_seen != "") Log("Energy counters: " + _seen);
    }

    // ---- SMC ----

    Smc? _smc;
    (int Total, List<string> Shown, List<string> Cpu, List<string> Gpu)? _keys;
    double? _smcCpuWatts, _smcGpuWatts;

    // Names after exelban/stats (MIT)
    static readonly (string Key, string Name)[] Named =
    [
        ("TC0P", "CPU proximity"), ("TC0H", "CPU heatsink"), ("TCGC", "Intel graphics"), ("TGDD", "AMD graphics"), ("TG0D", "Graphics chip"), ("TG0P", "Graphics proximity"), ("TG0H", "Graphics heatsink"),
        ("TPCD", "Chipset"), ("TM0P", "Memory proximity"), ("Tm0P", "Main board"), ("Tm02", "Memory 1"), ("Tm06", "Memory 2"), ("Tm0p", "Memory proximity"), ("TH0A", "SSD A"), ("TH0B", "SSD B"), ("TH0C", "SSD C"), ("TH0x", "SSD"),
        ("Tp0P", "Power board"), ("TB0T", "Battery"), ("TB1T", "Battery cell 1"), ("TB2T", "Battery cell 2"), ("Th1H", "Heat pipe 1"), ("Th2H", "Heat pipe 2"), ("TaLC", "Airflow left"), ("TaRC", "Airflow right"), ("TaLP", "Airflow left"), ("TaRF", "Airflow right"),
        ("Ts0P", "Palm rest left"), ("Ts1P", "Palm rest right"), ("Ts0S", "Bottom case"), ("TTLD", "Thunderbolt left"), ("TTRD", "Thunderbolt right"), ("TW0P", "Wi-Fi"), ("TA0P", "Ambient"), ("TA0V", "Ambient"),
    ];
    static readonly (string Key, string Group, string Name, string Unit)[] Rails =
    [
        ("PSTR", "Whole Mac", "Total", "W"), ("PDTR", "Power adapter", "Coming in", "W"), ("PD0R", "Power adapter", "Coming in", "W"), ("VD0R", "Power adapter", "Voltage", "V"), ("ID0R", "Power adapter", "Current", "A"),
        ("PCPT", "Processor", "Package total", "W"), ("PCPC", "Processor", "Cores", "W"), ("PC0C", "Processor", "Cores", "W"), ("PCPG", "Processor", "Intel graphics", "W"), ("PC0R", "Processor", "Supply", "W"), ("VCAC", "Processor", "Core voltage", "V"), ("VC0C", "Processor", "Core voltage", "V"),
        ("PG0R", "Graphics", "Supply", "W"), ("PG0C", "Graphics", "Chip", "W"), ("VG0C", "Graphics", "Voltage", "V"), ("PMTR", "Memory", "Total", "W"), ("PM0R", "Memory", "Supply", "W"), ("VM0R", "Memory", "Voltage", "V"),
        ("PDBR", "Screen", "Backlight", "W"), ("PBwo", "Screen", "Backlight", "W"), ("PBLR", "Screen", "Backlight", "W"),
        ("VP0R", "Main board", "12V rail", "V"), ("VR3R", "Main board", "3.3V rail", "V"), ("VV1S", "Main board", "5V rail", "V"), ("VV2S", "Main board", "3V rail", "V"), ("VV9S", "Main board", "12V rail", "V"),
        ("PU1R", "Thunderbolt", "Left", "W"), ("PU2R", "Thunderbolt", "Right", "W"),
    ];

    static bool Sane(double? v) => v is > 5 and < 130;

    void Find(Smc smc)
    {
        var all = smc.Keys();
        List<string> cpu = [], gpu = [], shown = [];
        bool m3 = Mac.Chip.Contains("M3");
        foreach (var k in all.Distinct().Order(StringComparer.Ordinal))
        {
            if (k[0] is not ('T' or 'F' or 'P' or 'V' or 'I') || k.Any(c => c is < ' ' or > '~')) continue;
            if (Rails.Any(r => r.Key == k) || (k[0] == 'F' && (k.EndsWith("Ac") || k.EndsWith("Mx")))) { shown.Add(k); continue; }
            if (k[0] != 'T' || !Sane(smc.Read(k))) continue;
            shown.Add(k);
            if (!Mac.Arm && !Mac.Translated)
            {
                // Cores are TC0C to TC9C or TC0c; the whole die is TC0D, TC0E, TC0F or TCXC
                if ((k.StartsWith("TC") && char.IsAsciiDigit(k[2]) && k[3] is 'C' or 'c') || k is "TC0D" or "TC0E" or "TC0F" or "TCXC" or "TCAD") cpu.Add(k);
                if (k is "TG0D" or "TGDD" or "TCGC") gpu.Add(k);
            }
            // Which key belongs to which core differs with every chip; these beginnings hold for all (after macmon and stats, both MIT)
            else if (k.StartsWith("Tp") || k.StartsWith("Te") || (k.StartsWith("Ts") && k[3] != 'P') || (m3 && k.StartsWith("Tf") && k[2] is '0' or '4')) cpu.Add(k);
            else if (k.StartsWith("Tg") || (m3 && k.StartsWith("Tf") && k[2] is '1' or '2')) gpu.Add(k);
        }
        _keys = (all.Count, shown, cpu, gpu);
    }

    static string CoreName(string k) => k switch { "TC0D" or "TC0E" or "TC0F" or "TCAD" => "CPU die", "TCXC" => "CPU package", _ => $"CPU core {k[2]}" };

    void ReadSmc(Readings r)
    {
        _smc ??= Smc.Open();
        if (_smc is not { } smc) return;
        if (_keys is null) Find(smc);
        var (_, shown, cpuKeys, gpuKeys) = _keys!.Value;
        var cpu = cpuKeys.Select(k => (Key: k, Value: smc.Read(k))).Where(x => Sane(x.Value)).Select(x => (x.Key, Value: x.Value!.Value)).ToList();
        var gpu = gpuKeys.Select(k => smc.Read(k)).Where(Sane).Select(v => v!.Value).ToList();
        if (Mac.Arm || Mac.Translated)
        {
            Summary(r, cpu.Where(c => c.Key[1] != 'e').Select(c => c.Value).ToList(), cpu.Where(c => c.Key[1] == 'e').Select(c => c.Value).ToList(), gpu);
        }
        else
        {
            if (cpu.Count > 0) r.Cpu = cpu.Max(c => c.Value);
            foreach (var c in cpu.OrderBy(c => c.Key[3] is 'C' or 'c' && char.IsAsciiDigit(c.Key[2]) ? 1 : 0)) if (r.Temps.All(t => t.Name != CoreName(c.Key))) r.Temps.Add(new(CoreName(c.Key), c.Value));
            // With two graphics chips, the AMD one does the 3D test
            r.Gpu = new[] { "TGDD", "TG0D", "TCGC" }.Select(k => gpuKeys.Contains(k) ? smc.Read(k) : null).FirstOrDefault(Sane);
        }
        foreach (var (key, name) in Named)
        {
            if (!shown.Contains(key) || (key[1] == 'p' && Mac.Arm) || smc.Read(key) is not { } v || !Sane(v) || r.Temps.Any(t => t.Name == name)) continue;
            r.Temps.Add(new(name, v));
            if (name.StartsWith("Memory")) r.RamTemp = Math.Max(r.RamTemp ?? 0, v);
        }
        foreach (var (key, group, name, unit) in Rails)
            if (shown.Contains(key) && smc.Read(key) is > 0.001 and < 1000 and var v && !r.Powers.Any(p => p.Group == group && p.Name == name)) r.Powers.Add(new(group, name, unit, v));
        r.MacWatts = smc.Read("PSTR") is > 0.1 and var w ? w : null;
        _smcCpuWatts = new[] { "PCPT", "PCPC", "PC0C", "PC0R" }.Select(smc.Read).FirstOrDefault(v => v > 0.01);
        _smcGpuWatts = new[] { "PG0R", "PG0C", "PCPG" }.Select(smc.Read).FirstOrDefault(v => v > 0.01);

        int fans = (int)(smc.Read("FNum") ?? 0);
        for (int i = 0; i < Math.Max(fans, 0) && i < 10; i++)
            if (smc.Read($"F{i}Ac") is >= 0 and < 20000 and var rpm) r.Powers.Add(new("Fans", fans == 2 ? i == 0 ? "Left fan" : "Right fan" : fans == 1 ? "Fan" : $"Fan {i + 1}", "RPM", rpm));
    }

    /// <summary>An M-series chip has dozens of sensors with no names worth showing; this makes sense of them. The hottest few count, as that is what the chip acts on.</summary>
    static void Summary(Readings r, List<double> fast, List<double> small, List<double> gpu)
    {
        static double Top(List<double> v) => v.OrderDescending().Take(Math.Max(1, v.Count / 4)).Average();
        var all = fast.Concat(small).ToList();
        if (all.Count > 0 && r.Cpu is null) { r.Cpu = Top(all); r.Temps.Add(new("CPU hottest", all.Max())); r.Temps.Add(new("CPU average", all.Average())); }
        if (small.Count > 0 && fast.Count > 0) r.Temps.Add(new("Efficiency cores", small.Average()));
        if (gpu.Count > 0 && r.Gpu is null) { r.Gpu = Top(gpu); r.Temps.Add(new("GPU hottest", gpu.Max())); r.Temps.Add(new("GPU average", gpu.Average())); }
    }

    // ---- sensors listed as input devices ----

    List<(string Name, double Value)> _hid = [];

    void ReadHid(Readings r)
    {
        _hid = Hid.Temperatures();
        List<double> Of(params string[] starts) => [.. _hid.Where(h => starts.Any(h.Name.StartsWith) && Sane(h.Value)).Select(h => h.Value)];
        Summary(r, Of("pACC MTR", "SOC MTR"), Of("eACC MTR"), Of("GPU MTR"));
        var die = Of("PMU tdie", "PMU2 tdie", "PMGR SOC Die");
        // Some chips name none of their sensors after the cores; then the hottest spot on the chip stands for the CPU
        if (die.Count > 0) { r.Cpu ??= die.Max(); r.Temps.Add(new("Chip hottest", die.Max())); r.Temps.Add(new("Chip average", die.Average())); }
        if (Of("NAND") is { Count: > 0 } nand && r.Temps.All(t => t.Name != "SSD")) r.Temps.Add(new("SSD", nand.Max()));
        if (Of("gas gauge battery") is { Count: > 0 } cell && r.Temps.All(t => !t.Name.StartsWith("Battery"))) r.Temps.Add(new("Battery", cell.Max()));
    }

    // ---- energy and speeds, Apple silicon ----

    Report? _counters;
    bool _opened;
    string _seen = "";
    (double[] Small, double[] Fast, double[] Gpu)? _speeds;

    /// <summary>The speeds each kind of core can run at, in MHz, slowest first. Residency is counted against these.</summary>
    static (double[] Small, double[] Fast, double[] Gpu) Speeds()
    {
        double[] small = [], fast = [], gpu = [];
        foreach (var node in Io.All("AppleARMIODevice"))
        {
            if (Io.Name(node) is "pmgr" or "pmgr-child")
            {
                double[] Table(string key) => Io.Get(node, key) is byte[] b ? Mhz(b) : [];
                // M1 to M4 keep them in fixed places; later chips say which table belongs to which cores
                var kinds = Io.Get(node, "acc-clusters") is byte[] c ? Enumerable.Range(0, c.Length / 8).Select(i => (Kind: c[i * 8 + 1], Table: c[i * 8])).OrderBy(x => x.Kind).ToList() : [];
                if (small.Length == 0) small = Table("voltage-states1-sram") is { Length: > 0 } a ? a : kinds.Count > 1 ? Table($"voltage-states{kinds[^2].Table}-sram") : [];
                if (fast.Length == 0) fast = Table("voltage-states5-sram") is { Length: > 0 } b2 ? b2 : kinds.Count > 0 ? Table($"voltage-states{kinds[^1].Table}-sram") : [];
                if (gpu.Length == 0) gpu = Table("voltage-states9");
            }
            _ = Io.IOObjectRelease(node);
        }
        return (small, fast, gpu);
    }

    /// <summary>Pairs of speed and voltage. The speed is in Hz up to M3 and in kHz for the processor from M4 on.</summary>
    internal static double[] Mhz(byte[] b)
    {
        var raw = Enumerable.Range(0, b.Length / 8).Select(i => (double)BitConverter.ToUInt32(b, i * 8)).ToArray();
        return raw.Length == 0 || raw.Max() <= 0 ? [] : [.. raw.Select(v => v / (raw.Max() > 50_000_000 ? 1e6 : 1e3))];
    }

    /// <summary>Average speed while awake, and the share of the time awake. Null when the table does not belong to these states.</summary>
    internal static (double Mhz, double Awake)? Average(List<(string State, long Time)> states, double[] speeds)
    {
        int idle = states.TakeWhile(s => s.State is "IDLE" or "DOWN" or "OFF").Count();
        if (speeds.Length == 0 || idle == 0 || states.Count - idle < speeds.Length) return null;
        double busy = 0, sum = 0, all = states.Sum(s => (double)s.Time);
        for (int i = 0; i < speeds.Length; i++) { busy += states[idle + i].Time; sum += states[idle + i].Time * speeds[i]; }
        return all <= 0 ? null : (busy > 0 ? sum / busy : 0, busy / all);
    }

    void ReadReport(Readings r)
    {
        if (!_opened)
        {
            _opened = true;
            var wanted = new List<(string, string?)> { ("Energy Model", null), ("CPU Stats", "CPU Core Performance States"), ("GPU Stats", "GPU Performance States") };
            if (Mac.Major >= 27) wanted.Add(("PMP", "Energy")); // there the first can stand still
            _counters = Report.Open([.. wanted]);
            _speeds = Speeds();
        }
        if (_counters is null) return;
        var (channels, seconds) = _counters.Read();
        if (seconds <= 0) { _report = true; return; } // the first round has nothing to compare with
        var (small, fast, gpu) = _speeds!.Value;
        double cpuWatts = 0, gpuWatts = 0, neural = 0, memory = 0, histogram = 0;
        List<(double Mhz, double Awake)> fastCores = [], smallCores = [];
        foreach (var c in channels)
        {
            if (c.Group == "Energy Model")
            {
                double watts = Math.Max(0, c.Value) / seconds / (c.Unit switch { "mJ" => 1e3, "uJ" => 1e6, "nJ" => 1e9, _ => double.PositiveInfinity });
                if (c.Name.EndsWith("CPU Energy")) cpuWatts += watts;
                else if (c.Name == "GPU Energy") gpuWatts += watts;
                else if (c.Name.StartsWith("ANE")) neural += watts;
                else if (c.Name.StartsWith("DRAM")) memory += watts;
            }
            else if (c.Group == "CPU Stats" && c.Sub == "CPU Core Performance States")
            {
                if (c.Name.Contains("PCPU")) { if (Average(c.States, fast) is { } a) fastCores.Add(a); }
                else if ((Average(c.States, small) ?? (c.Name.Contains("MCPU") ? Average(c.States, fast) : null)) is { } a) smallCores.Add(a);
            }
            else if (c.Group == "GPU Stats" && c.Name == "GPUPH" && gpu.Length > 1 && Average(c.States, gpu[1..]) is { } g) { if (g.Mhz > 0) r.GpuMhz = g.Mhz; r.GpuLoad = g.Awake * 100; }
            else if (c.Group == "PMP" && c.Name.Length >= 4 && c.Name[1..4] == "ACC") histogram += Watts(c.States);
        }
        static double Mean(List<(double Mhz, double Awake)> cores) => cores.Sum(c => c.Awake) is > 0.002 and var all ? cores.Sum(c => c.Mhz * c.Awake) / all : 0;
        double f = Mean(fastCores), s = Mean(smallCores);
        if ((f > 0 ? f : s) is > 0 and var now) r.CpuGhz = now / 1000;
        // No part can use much more than the whole Mac does: a counter that stood still catches up in one jump
        bool Real(double w) => w > 0 && (r.MacWatts is not { } total || w < 3 * total + 50);
        r.CpuWatts = Real(cpuWatts) ? cpuWatts : histogram > 0 ? histogram : null;
        r.GpuWatts = Real(gpuWatts) ? gpuWatts : null;
        void Add(string group, string name, string unit, double v) { if (v > 0) r.Powers.Add(new(group, name, unit, v)); }
        Add("Processor", "CPU cores", "W", r.CpuWatts ?? 0);
        Add("Processor", "Fast cores", "GHz", f / 1000);
        Add("Processor", "Small cores", "GHz", s / 1000);
        Add("Graphics", "GPU", "W", r.GpuWatts ?? 0);
        Add("Neural Engine", "Neural Engine", "W", Real(neural) ? neural : 0);
        Add("Memory", "Memory", "W", Real(memory) ? memory : 0);
        if (_report) _seen = $"tables {small.Length}/{fast.Length}/{gpu.Length}; " + string.Join(", ", channels.Where(c => c.Group != "Energy Model" || c.Value > 0).Select(c => $"{c.Name}{(c.States.Count > 0 ? $" ({c.States.Count} states)" : "")}").Distinct().Take(60));
    }

    /// <summary>A power histogram: the time spent at 0.25 W, at 0.5 W and so on. The lowest is where an idle cluster sits.</summary>
    internal static double Watts(List<(string State, long Time)> bins)
    {
        double all = 0, sum = 0;
        for (int i = 0; i < bins.Count; i++)
        {
            if (!bins[i].State.Trim().EndsWith('W') || Sensors.Parse(bins[i].State.Trim()[..^1]) is not { } w) return 0;
            all += bins[i].Time;
            if (i > 0) sum += w * bins[i].Time;
        }
        return all > 0 ? sum / all : 0;
    }

    // ---- graphics, battery ----

    void ReadGraphics(Readings r)
    {
        double best = -1;
        foreach (var card in Io.All("IOAccelerator"))
        {
            if (Io.Get(card, "PerformanceStatistics") is Dictionary<string, object?> s)
            {
                double? load = s.Number("Device Utilization %") ?? s.Number("GPU Activity(%)");
                bool amd = s.ContainsKey("Core Clock(MHz)") || s.ContainsKey("Total Power(W)"); // of two chips, this one runs the test
                if (load is { } l && (amd ? 1000 : 0) + l > best)
                {
                    best = (amd ? 1000 : 0) + l;
                    r.GpuLoad = Math.Clamp(l, 0, 100);
                    if (amd && Io.Above(card, "VRAM,totalMB") is long mb and > 256) r.Vram = new((s.Number("inUseVidMemoryBytes") ?? s.Number("vramUsedBytes")) / 1073741824, mb / 1024.0, null, s.Number("Memory Clock(MHz)"), "");
                    if (s.Number("Core Clock(MHz)") is > 0 and var mhz) r.GpuMhz = mhz;
                    if (s.Number("Total Power(W)") is > 0 and var w) r.GpuWatts = w;
                    if (s.Number("Temperature(C)") is > 5 and < 130 and var t) r.Gpu ??= t;
                }
            }
            _ = Io.IOObjectRelease(card);
        }
    }

    void ReadBattery(Readings r)
    {
        foreach (var one in Io.All("AppleSmartBattery"))
        {
            var d = Io.Everything(one);
            _ = Io.IOObjectRelease(one);
            r.Battery = From(d);
        }
        if (r.Battery is not { } b) return;
        void Add(string name, string unit, double? v) { if (v is { } x) r.Powers.Add(new("Battery", name, unit, x)); }
        Add("Charge", "%", b.Percent);
        Add("Health", "%", b.Health);
        Add(b.Charging ? "Charging with" : "Drawn", "W", b.Volts * Math.Abs(b.Amps ?? 0) is > 0.05 and var w ? w : null);
        Add("Voltage", "V", b.Volts);
        Add("Current", "A", b.Amps is { } a && Math.Abs(a) > 0.005 ? Math.Abs(a) : null);
        if (b.Temp is { } t && r.Temps.All(x => !x.Name.StartsWith("Battery"))) r.Temps.Add(new("Battery", t));
    }

    internal static Battery? From(Dictionary<string, object?> d)
    {
        if (d.Count == 0 || d.GetValueOrDefault("BatteryInstalled") is false) return null;
        var more = d.Inner("BatteryData");
        double? Get(string key) => d.Number(key) ?? more.Number(key);
        double? full = Get("AppleRawMaxCapacity") ?? Get("NominalChargeCapacity"), design = Get("DesignCapacity"), max = d.Number("MaxCapacity"), now = d.Number("CurrentCapacity");
        if (full is null && max > 150) full = max; // Intel Macs count in mAh, Apple silicon in percent
        double percent = now is { } c ? max is > 0 and var m ? 100 * c / m : c : 0;
        bool plugged = d.GetValueOrDefault("ExternalConnected") is true;
        return new(Math.Clamp(percent, 0, 100), full > 0 && design > 0 ? Math.Clamp(100 * full.Value / design.Value, 0, 120) : null, (int?)Get("CycleCount"), (int?)Get("DesignCycleCount9C"),
            Get("Voltage") / 1000, (d.Number("InstantAmperage") ?? d.Number("Amperage")) / 1000, Get("Temperature") is > 0 and var t ? t / 100 : null, d.GetValueOrDefault("IsCharging") is true, plugged,
            plugged ? d.Inner("AdapterDetails").Number("Watts") : null, full, design);
    }

    void Finish(Readings r)
    {
        r.CpuWatts ??= _smcCpuWatts;
        r.GpuWatts ??= _smcGpuWatts;
        // On the battery, what comes out of it is what the whole Mac uses
        if (r.MacWatts is null && r.Battery is { PluggedIn: false, Volts: { } v, Amps: < 0 and var a }) r.MacWatts = -a * v;
        if (r.Disks.Find(d => d.System)?.Temp is { } ssd && r.Temps.All(t => !t.Name.StartsWith("SSD"))) r.Temps.Add(new("SSD", ssd));
        int Rank(string n) => n switch { _ when n.StartsWith("CPU") => 0, _ when n.StartsWith("Eff") => 1, _ when n.Contains("GPU") || n.Contains("raphics") => 2, _ when n.StartsWith("SSD") => 3, _ when n.StartsWith("Mem") => 4, _ when n.StartsWith("Batt") => 5, _ when n.StartsWith("Chip") => 6, _ => 7 };
        r.Temps = [.. r.Temps.OrderBy(t => Rank(t.Name))];
    }
}

#endif

/// <summary>The app's side: starts the reader, keeps the latest readings, and starts it again if it stops.</summary>
public sealed class SensorClient(Action<string> log) : IDisposable
{
    readonly List<string> _skip = [];
    Process? _reader;
    volatile Readings? _latest;
    volatile IReadOnlyList<DiskReport> _disks = [];
    long _latestAt, _heardAt;
    volatile bool _closing;
    int _starts;

    public Readings Latest => Environment.TickCount64 - Volatile.Read(ref _latestAt) < 5000 ? _latest ?? new() : new();
    public IReadOnlyList<DiskReport> Disks => _disks;
    public bool Answered => _latest != null;
    public bool Stopped { get; private set; }
    public bool Reloading => Environment.TickCount64 < _reloadUntil;
    long _reloadUntil;
    public string Status { get; private set; } = "Starting the sensors";

    public void Start()
    {
        Stopped = false;
        _starts = 0;
        new Thread(Keep) { IsBackground = true }.Start();
#if LINUX
        if (!_asked) { _asked = true; new Thread(AskAdmin) { IsBackground = true }.Start(); }
#endif
    }

#if LINUX
    bool _asked;
    volatile bool _admin; // the reader with administrator rights has taken over
    Process? _plain;

    /// <summary>
    /// Starts a second reader through Linux's own password window. Until the password is typed, and if it never is, the first one carries on;
    /// without a password there is no drive health and no processor power.
    /// </summary>
    void AskAdmin()
    {
        try
        {
            var start = new ProcessStartInfo("pkexec", [Environment.ProcessPath!, "--sensors", "", Linux.Home]) { UseShellExecute = false, RedirectStandardInput = true, RedirectStandardOutput = true, RedirectStandardError = true };
            using var p = Process.Start(start)!;
            _ = p.StandardError.ReadToEndAsync();
            while (p.StandardOutput.ReadLine() is { } line)
            {
                if (_closing) break;
                if (!_admin && line.StartsWith("DATA;"))
                {
                    _admin = true;
                    (_plain, _reader) = (_reader, p);
                    Hush(_plain);
                }
                Heard(line);
            }
            Hush(p); // it ends when its input does; only an administrator could end it by force
            if (_closing) return;
            if (!_admin) { log("Sensors: No password given: no drive health, no processor watts. The rest works."); return; }
            log("Sensors: the administrator's reader stopped; carrying on without it");
        }
        catch (Exception e) when (e is System.ComponentModel.Win32Exception or IOException or InvalidOperationException or JsonException or ObjectDisposedException)
        {
            if (_closing) return;
            log(_admin ? "Sensors: " + e.Message : "Sensors: this Linux has no password window (pkexec), so no drive health and no processor power");
            if (!_admin) return;
        }
        _admin = false;
        _starts = 0;
        Keep();
    }

    static void Hush(Process? p) { try { p?.StandardInput.Close(); } catch (Exception e) when (e is IOException or InvalidOperationException or ObjectDisposedException) { } }
#else
    static readonly bool _admin = false;
#endif

    /// <summary>One line from a reader.</summary>
    void Heard(string line)
    {
        var part = line.Split(';', 2);
        if (part.Length < 2) return;
        if (part[0] == "LOG") log("Sensors: " + part[1]);
        else if (part[0] == "DATA" && JsonSerializer.Deserialize<Readings>(part[1]) is { } r)
        {
            if (r.Disks.Count > 0) _disks = r.Disks;
            _latest = r;
            Volatile.Write(ref _latestAt, Environment.TickCount64);
            Status = "OK";
        }
    }

    void Keep()
    {
        while (!_closing && !_admin && ++_starts <= 8)
        {
            string? trying = null;
            try
            {
                using var p = _reader = Process.Start(new ProcessStartInfo(Environment.ProcessPath!, ["--sensors", string.Join(',', _skip), Environment.GetFolderPath(Environment.SpecialFolder.UserProfile)])
                    { UseShellExecute = false, RedirectStandardInput = true, RedirectStandardOutput = true }) ?? throw new InvalidOperationException("no process");
                Volatile.Write(ref _heardAt, Environment.TickCount64);
                using var watch = new System.Threading.Timer(_ => { if (Environment.TickCount64 - Volatile.Read(ref _heardAt) > 25_000) try { p.Kill(); } catch (InvalidOperationException) { } }, null, 5000, 5000);
                while (p.StandardOutput.ReadLine() is { } line)
                {
                    Volatile.Write(ref _heardAt, Environment.TickCount64);
                    if (_admin) continue;
                    if (line.StartsWith("TRY;")) trying = line[4..];
                    else if (line.StartsWith("DID;")) trying = null;
                    else Heard(line);
                }
            }
            catch (Exception e) when (e is System.ComponentModel.Win32Exception or IOException or InvalidOperationException or JsonException or ObjectDisposedException) { if (!_closing && !_admin) log("Sensors: " + e.Message); }
            if (_closing || _admin) return;
            if (trying != null) { _skip.Add(trying); log($"Sensors: \"{trying}\" does not work on this {Mac.Pc}, so it is left out"); }
            else log("Sensors: the reader stopped; starting it again");
            Status = "Starting the sensors again";
            Thread.Sleep(1000);
        }
        if (!_closing && !_admin) { Stopped = true; Status = $"The sensors could not be read on this {Mac.Pc}"; log("Sensors: given up. Press Refresh to try again"); }
    }

    void Ask(string what)
    {
        try { _reader?.StandardInput.WriteLine(what); _reader?.StandardInput.Flush(); }
        catch (Exception e) when (e is IOException or InvalidOperationException or ObjectDisposedException) { }
    }

    /// <summary>The disk on screen is read more often than the rest.</summary>
    public void Show(int disk) => Ask($"show {disk}");
    public void Reload()
    {
        _reloadUntil = Environment.TickCount64 + 2000;
        if (Stopped) { _skip.Clear(); Start(); } else Ask("reload");
    }

    public void Dispose()
    {
        _closing = true;
        try { _reader?.StandardInput.Close(); } catch (Exception e) when (e is IOException or InvalidOperationException or ObjectDisposedException) { }
    }
}
