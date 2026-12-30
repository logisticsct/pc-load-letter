using System.Diagnostics;
using System.Text.Json;

namespace PCLoadMonitor;

/// <summary>
/// The reader's side ("--sensors"): its own process, which prints one line of readings a second. Most of it comes from files that Linux
/// keeps under /sys, the same ones lm-sensors shows. It runs twice at first: once as you, at once, and once as administrator if you give
/// your password, for what Linux keeps from everybody else: drive health and the processor's power. It only reads.
/// </summary>
sealed class SensorReader
{
    static readonly object Out = new();
    static void Send(string kind, string text) { lock (Out) { Console.Out.WriteLine(kind + ";" + text.ReplaceLineEndings(" ")); Console.Out.Flush(); } }
    static void Log(string text) => Send("LOG", text);

    readonly HashSet<string> _skip;
    readonly string _home;
    readonly HashSet<string> _tried = [];
    DiskReader _disks;
    volatile int _shown = -1;
    volatile bool _reload, _report = true;

    SensorReader(string skip, string home) => (_skip, _home, _disks) = ([.. skip.Split(',')], home, new(home));

    public static void Run(string skip, string home)
    {
        var r = new SensorReader(skip, home);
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
#if DEMO
        while (true) { Send("DATA", JsonSerializer.Serialize(Demo.Readings())); Thread.Sleep(1000); }
#else
        if (_report) Log($"{Linux.Chip}, {Linux.Version}, {(Linux.Root ? "as administrator" : "without administrator rights")}");
        var next = Stopwatch.StartNew();
        while (true)
        {
            var r = new Readings();
            if (_reload) { _reload = false; _chips = null; _disks = new(_home); }
            Try("Hardware monitors", () => ReadChips(r));
            Try("NVIDIA", () => ReadNvidia(r));
            Try("Processor", () => ReadProcessor(r));
            Try("Battery", () => ReadBattery(r));
            Try("Drives", () => r.Disks = _disks.Read(_shown));
            Finish(r);
            if (_report) { _report = false; Tell(r); }
            Send("DATA", JsonSerializer.Serialize(r));
            int left = 1000 - (int)next.ElapsedMilliseconds;
            if (left > 0) Thread.Sleep(left);
            next.Restart();
        }
#endif
    }

    /// <summary>What was found, for the log: enough to see from afar what a certain PC does and does not give.</summary>
    void Tell(Readings r)
    {
        static string N(double? v, string unit) => v is { } x ? $"{x:0.#}{unit}" : "none";
        Log($"CPU {N(r.Cpu, "°C")} {N(r.CpuGhz, " GHz")}, GPU {N(r.Gpu, "°C")} {N(r.GpuLoad, "%")} {N(r.GpuMhz, " MHz")} {N(r.GpuWatts, " W")}, {r.Temps.Count} temperatures, {r.Powers.Count(p => p.Unit == "RPM")} fans, {r.Disks.Count} drives");
        Log("Monitoring chips: " + (_chips is { Count: > 0 } c ? string.Join(", ", c.Select(x => x.Name).Distinct()) : "none") + (_card is { } g ? $"; graphics: {g}" : ""));
        if (r.Battery is { } b) Log($"Battery: {b.Percent:0}% charged, {N(b.Health, "%")} of its original capacity, {b.Cycles?.ToString() ?? "unknown"} cycles");
        foreach (var d in r.Disks) Log(d.Line);
    }

    // ---- hwmon: every monitoring chip that Linux has a driver for ----

    sealed record Chip(string Name, string Folder, string Device, (string File, string Kind, int Number, string Label)[] Inputs);
    List<Chip>? _chips;
    string? _card; // the graphics card whose readings are shown

    static List<Chip> Find()
    {
        var all = new List<Chip>();
        foreach (var h in Linux.In("/sys/class/hwmon"))
        {
            // Old drivers keep the files one folder further in
            var folder = File.Exists(h + "/name") ? h : h + "/device";
            if (Linux.Text(folder + "/name") is not { } name) continue;
            var inputs = new List<(string, string, int, string)>();
            foreach (var f in Linux.In(folder, "*_input").Concat(Linux.In(folder, "power*_average")))
            {
                var file = Path.GetFileName(f)!;
                string kind = new([.. file.TakeWhile(char.IsAsciiLetter)]);
                if (!int.TryParse(file[kind.Length..].Split('_')[0], out int n) || (file.EndsWith("_average") && File.Exists($"{folder}/power{n}_input"))) continue;
                inputs.Add((f, kind, n, Linux.Text($"{folder}/{kind}{n}_label") ?? ""));
            }
            string device = "";
            try { device = new DirectoryInfo(folder + "/device").ResolveLinkTarget(true)?.FullName ?? ""; } catch (IOException) { }
            all.Add(new(name, folder, device, [.. inputs.OrderBy(i => i.Item2).ThenBy(i => i.Item3)]));
        }
        return all;
    }

    static bool Sane(double v) => v is > 5 and < 130;
    static string Nice(string chip) => chip switch
    {
        _ when chip.StartsWith("nct") || chip.StartsWith("it8") || chip.StartsWith("w83") || chip.StartsWith("f71") || chip.StartsWith("asus") || chip.StartsWith("gigabyte") => "Main board",
        "dell_smm" or "dell_ddv" => "Dell", "thinkpad" => "ThinkPad", "hp" or "hp_wmi" => "HP", "acpitz" => "Main board", "iwlwifi_1" => "Wi-Fi", _ => chip,
    };

    void ReadChips(Readings r)
    {
        _chips ??= Find();
        _card = null;
        int fans = 0, sticks = 0;
        foreach (var c in _chips)
        {
            double? Get(string kind, int n = 0, string label = "") => c.Inputs.FirstOrDefault(i => i.Kind == kind && (n == 0 || i.Number == n) && (label == "" || i.Label == label)) is { File: { } f } ? Linux.Number(f) : null;
            if (c.Name is "coretemp" or "k10temp" or "zenpower" or "cpu_thermal")
            {
                // Intel: the package, then every core. AMD: Tctl, which cooling goes by, and Tdie, the true one where they differ
                double? whole = (Get("temp", 0, "Tdie") ?? Get("temp", 0, "Tctl") ?? c.Inputs.Where(i => i.Kind == "temp" && i.Label.StartsWith("Package")).Select(i => Linux.Number(i.File)).FirstOrDefault() ?? Get("temp")) / 1000;
                if (whole is { } w && Sane(w)) { r.Cpu = Math.Max(r.Cpu ?? 0, w); if (r.Temps.All(t => t.Name != "CPU package")) r.Temps.Insert(0, new("CPU package", w)); }
                foreach (var i in c.Inputs.Where(i => i.Kind == "temp" && (i.Label.StartsWith("Core ") || i.Label.StartsWith("Tccd"))))
                    if (Linux.Number(i.File) / 1000 is { } v && Sane(v)) { var name = i.Label.StartsWith("Core ") ? "CPU core " + i.Label[5..] : "CPU chiplet " + i.Label[4..]; if (r.Temps.All(t => t.Name != name)) r.Temps.Add(new(name, v)); }
                if (c.Name == "zenpower" && c.Inputs.Where(i => i.Kind == "power").Select(i => Linux.Number(i.File) ?? 0).Sum() is > 0 and var uw) r.CpuWatts = uw / 1e6;
            }
            else if (c.Name is "amdgpu" or "radeon" or "nouveau" or "i915" or "xe") ReadCard(r, c);
            else if (c.Name is "jc42" or "spd5118") { if (Get("temp") / 1000 is { } v && Sane(v)) { r.Temps.Add(new($"Memory {++sticks}", v)); r.RamTemp = Math.Max(r.RamTemp ?? 0, v); } }
            else if (c.Name is "nvme" or "drivetemp" || c.Name.StartsWith("BAT") || c.Name.StartsWith("AC")) { } // read with the drives and the battery
            else
            {
                string place = Nice(c.Name);
                foreach (var i in c.Inputs)
                {
                    if (Linux.Number(i.File) is not { } v) continue;
                    if (i.Kind == "fan")
                    {
                        // Boards have more fan headers than fans; one that has never turned is shown only if its maker named it
                        if (v is < 0 or > 30000 || (v == 0 && i.Label == "" && !_turned.Contains(i.File))) continue;
                        if (v > 0) _turned.Add(i.File);
                        r.Powers.Add(new("Fans", i.Label != "" ? i.Label : $"Fan {++fans}", "RPM", v));
                    }
                    // Unnamed voltages pass through resistors that differ from board to board, so their numbers would mislead
                    else if (i.Kind == "in" && i.Label != "") r.Powers.Add(new(place, i.Label, "V", v / 1000));
                    else if (i.Kind == "curr" && i.Label != "") r.Powers.Add(new(place, i.Label, "A", v / 1000));
                    else if (i.Kind == "power" && i.Label != "" && v > 0) r.Powers.Add(new(place, i.Label, "W", v / 1e6));
                    else if (i.Kind == "temp" && Sane(v / 1000) && (i.Label != "" || !c.Name.StartsWith("nct")) && !i.Label.StartsWith("PCH_") && !i.Label.StartsWith("PECI"))
                    {
                        var name = i.Label == "" ? c.Inputs.Count(x => x.Kind == "temp") > 1 ? $"{place} {i.Number}" : place : i.Label is "CPU" or "SYSTIN" or "CPUTIN" ? $"{place} ({i.Label})" : i.Label;
                        if (r.Temps.All(t => t.Name != name)) r.Temps.Add(new(name, v / 1000));
                    }
                }
            }
        }
        if (r.Cpu is null) // virtual machines and some laptops give only this
            foreach (var z in Linux.In("/sys/class/thermal", "thermal_zone*"))
                if (Linux.Text(z + "/type") is "x86_pkg_temp" or "TCPU" or "cpu-thermal" && Linux.Number(z + "/temp") / 1000 is { } v && Sane(v)) { r.Cpu = v; r.Temps.Insert(0, new("CPU package", v)); break; }
        ReadBuiltIn(r);
    }
    readonly HashSet<string> _turned = [];

    // ---- graphics ----

    double _rank; // how likely the card seen so far is to be the one that runs the 3D test
    readonly Dictionary<string, (double Joules, long At)> _energy = [];

    double? Watts(string file)
    {
        if (Linux.Number(file) / 1e6 is not { } now) return null;
        long at = Stopwatch.GetTimestamp();
        double? w = _energy.TryGetValue(file, out var was) && Stopwatch.GetElapsedTime(was.At, at).TotalSeconds is > 0.2 and var s && now >= was.Joules ? (now - was.Joules) / s : null;
        _energy[file] = (now, at);
        return w is > 0 and < 2000 ? w : null;
    }

    void ReadCard(Readings r, Chip c)
    {
        double? At(string label) => c.Inputs.FirstOrDefault(i => i.Kind == "temp" && i.Label == label) is { File: { } f } ? Linux.Number(f) / 1000 : null;
        double? First(string kind) => c.Inputs.FirstOrDefault(i => i.Kind == kind) is { File: { } f } ? Linux.Number(f) : null;
        double rank = c.Name switch { "amdgpu" or "radeon" => 1e10 + (Linux.Number(c.Device + "/mem_info_vram_total") ?? 0), "nouveau" => 5e9, _ => c.Inputs.Any(i => i.Kind is "temp" or "fan") ? 8e9 : 1 };
        string label = c.Name switch { "amdgpu" or "radeon" => "AMD graphics", "nouveau" => "NVIDIA graphics", _ => "Intel graphics" };
        if (r.Temps.Any(x => x.Name == label) || r.Powers.Any(x => x.Name == label)) label += " 2";
        double? temp = At("edge") ?? At("pkg") ?? First("temp") / 1000, load = Linux.Number(c.Device + "/gpu_busy_percent"), mhz = c.Inputs.FirstOrDefault(i => i.Kind == "freq" && i.Label is "sclk" or "") is { File: { } f } ? Linux.Number(f) / 1e6 : null,
            watts = First("power") / 1e6 ?? (c.Inputs.FirstOrDefault(i => i.Kind == "energy") is { File: { } e } ? Watts(e) : null);
        if (temp is { } t && Sane(t)) r.Temps.Add(new(label, t)); else temp = null;
        if (At("junction") is { } hot && Sane(hot)) r.Temps.Add(new("GPU hot spot", hot));
        if (At("mem") is { } mem && Sane(mem)) r.Temps.Add(new("GPU memory", mem));
        foreach (var i in c.Inputs)
            if (i.Kind == "fan" && Linux.Number(i.File) is { } rpm) r.Powers.Add(new("Fans", "GPU fan", "RPM", rpm));
            else if (i.Kind == "in" && Linux.Number(i.File) is > 0 and var mv) r.Powers.Add(new("Graphics", i.Label == "vddgfx" || i.Label == "" ? "GPU voltage" : i.Label, "V", mv / 1000));
        if (watts is > 0) r.Powers.Add(new("Graphics", label, "W", watts.Value));
        if (_card != null && rank <= _rank) return;
        (_rank, _card) = (rank, label);
        // The one that is built into the processor shares its temperature sensor's fate, but not its name
        (r.Gpu, r.GpuLoad, r.GpuMhz, r.GpuWatts) = (temp, load, mhz is > 0 ? mhz : null, watts);
        // Graphics inside the processor also say "vram", but that is a piece of the RAM: only a card has a sensor for its memory's temperature
        double? own = Linux.Number(c.Device + "/mem_info_vram_total"), speed = c.Inputs.FirstOrDefault(i => i.Kind == "freq" && i.Label == "mclk") is { File: { } mf } ? Linux.Number(mf) / 1e6 : null;
        r.Vram = own is > 0 && At("mem") is { } warm ? new(Linux.Number(c.Device + "/mem_info_vram_used") / Gb, own / Gb, Sane(warm) ? warm : null, speed, Linux.Text(c.Device + "/product_name") ?? "") : null;
    }

    const double Gb = 1024.0 * 1024 * 1024;
    readonly Dictionary<string, (double Asleep, long At)> _sleep = [];

    /// <summary>Graphics inside an Intel processor: speed, and how much of the time they were awake. Their temperature is the processor's.</summary>
    void ReadBuiltIn(Readings r)
    {
        foreach (var card in Linux.In("/sys/class/drm", "card?"))
        {
            if (Linux.Text(card + "/device/vendor") != "0x8086") continue;
            double? mhz = Linux.Number(card + "/gt_act_freq_mhz") ?? Linux.Number(card + "/device/tile0/gt0/freq0/act_freq"), load = null;
            var rest = new[] { card + "/gt/gt0/rc6_residency_ms", card + "/power/rc6_residency_ms", card + "/device/tile0/gt0/gtidle/idle_residency_ms" }.FirstOrDefault(File.Exists);
            if (rest != null && Linux.Number(rest) is { } asleep)
            {
                long at = Stopwatch.GetTimestamp();
                if (_sleep.TryGetValue(card, out var was) && Stopwatch.GetElapsedTime(was.At, at).TotalMilliseconds is > 200 and var ms) load = Math.Clamp(100 - 100 * (asleep - was.Asleep) / ms, 0, 100);
                _sleep[card] = (asleep, at);
            }
            if (_card is not (null or "Intel graphics")) continue;
            _card = "Intel graphics";
            r.GpuLoad ??= load;
            r.GpuMhz ??= mhz is > 0 ? mhz : null;
        }
    }

    void ReadNvidia(Readings r)
    {
        var cards = Nvidia.Cards();
        for (int i = 0; i < cards.Count; i++)
        {
            var c = cards[i];
            string name = cards.Count == 1 ? "GPU" : $"GPU {i + 1}";
            if (c.Temp is { } t && Sane(t)) r.Temps.Add(new(name, t));
            if (c.Watts is > 0) r.Powers.Add(new("Graphics", cards.Count == 1 ? "NVIDIA card" : $"NVIDIA card {i + 1}", "W", c.Watts.Value));
            for (int f = 0; f < c.Fans.Count; f++) r.Powers.Add(new("Fans", c.Fans.Count == 1 ? $"{name} fan" : $"{name} fan {f + 1}", "RPM", c.Fans[f]));
        }
        if (cards.MaxBy(c => c.MemoryBytes) is not { } best) return;
        _card = best.Name; // this one runs the 3D test, whatever else is in the PC
        (r.Gpu, r.GpuLoad, r.GpuMhz, r.GpuWatts) = (best.Temp, best.Load, best.Mhz, best.Watts);
        r.GpuThrottled = best.Slowed;
        r.Vram = new(best.MemoryUsed / Gb, best.MemoryBytes / Gb, best.MemoryTemp, best.MemoryMhz, best.Name);
    }

    // ---- processor ----

    double? _slowed;
    /// <summary>Intel processors count how long, or on older kernels how often, heat has slowed them down. Null where nothing counts it.</summary>
    bool? SlowedByHeat()
    {
        double? all = null;
        foreach (var part in new[] { "core", "package" })
        {
            double? most = null; // every core of a package counts the same slowdown
            foreach (var cpu in Linux.In("/sys/devices/system/cpu", "cpu?*"))
                if ((Linux.Number($"{cpu}/thermal_throttle/{part}_throttle_total_time_ms") ?? Linux.Number($"{cpu}/thermal_throttle/{part}_throttle_count") * 50) is { } v) most = Math.Max(most ?? 0, v);
            if (most is { } m) all = (all ?? 0) + m;
        }
        var before = _slowed;
        _slowed = all;
        return all is null ? null : all - before >= 50; // a few thousandths of a second change nothing that anyone could notice
    }

    void ReadProcessor(Readings r)
    {
        // The fastest core: at rest most of them idle, and small ones never go as fast
        double top = Linux.In("/sys/devices/system/cpu", "cpu?*").Select(c => Linux.Number(c + "/cpufreq/scaling_cur_freq") ?? 0).DefaultIfEmpty().Max();
        if (top <= 0)
            foreach (var line in (Linux.Text("/proc/cpuinfo") ?? "").Split('\n'))
                if (line.StartsWith("cpu MHz") && Sensors.Parse(line.Split(':', 2)[1].Trim()) is { } mhz) top = Math.Max(top, mhz * 1000);
        if (top > 100_000) r.CpuGhz = top / 1e6;
        r.CpuThrottled = SlowedByHeat();

        // The energy counters inside Intel and AMD processors; Linux shows them to administrators only
        double whole = 0;
        foreach (var p in Linux.In("/sys/class/powercap", "intel-rapl:*"))
        {
            var id = Path.GetFileName(p)!["intel-rapl:".Length..];
            var name = Linux.Text(p + "/name") ?? "";
            if (Watts(p + "/energy_uj") is not { } w) continue;
            if (!id.Contains(':')) { if (name.StartsWith("package")) whole += w; if (name == "psys") r.Powers.Add(new("Processor", "Platform", "W", w)); }
            else if (id.StartsWith("0:")) r.Powers.Add(new(name == "dram" ? "Memory" : "Processor", name switch { "core" => "Cores", "uncore" => "Built-in graphics", "dram" => "Memory", _ => name }, "W", w));
        }
        if (whole > 0) r.CpuWatts = whole;
        if (r.CpuWatts is { } cw) r.Powers.Add(new("Processor", "Package total", "W", cw));
    }

    // ---- battery ----

    static double? Micro(string folder, string file) => Linux.Number(folder + "/" + file) / 1e6;

    void ReadBattery(Readings r)
    {
        bool plugged = false, mains = false;
        foreach (var p in Linux.In("/sys/class/power_supply"))
            if (Linux.Text(p + "/type") is "Mains" or "USB" && Linux.Number(p + "/online") is { } on) { mains = true; plugged |= on > 0; }
        foreach (var p in Linux.In("/sys/class/power_supply"))
        {
            if (Linux.Text(p + "/type") != "Battery" || Linux.Text(p + "/scope") == "Device" || Linux.Text(p + "/present") == "0") continue; // a mouse has one too
            r.Battery = From(f => Linux.Text(p + "/" + f), mains ? plugged : null);
            if (r.Battery != null) break;
        }
        if (r.Battery is not { } b) return;
        void Add(string name, string unit, double? v) { if (v is { } x) r.Powers.Add(new("Battery", name, unit, x)); }
        Add("Charge", "%", b.Percent);
        Add("Health", "%", b.Health);
        Add(b.Charging ? "Charging with" : "Drawn", "W", b.Volts * Math.Abs(b.Amps ?? 0) is > 0.05 and var w ? w : null);
        Add("Voltage", "V", b.Volts);
        Add("Current", "A", b.Amps is { } a && Math.Abs(a) > 0.005 ? Math.Abs(a) : null);
        if (b.Temp is { } t) r.Temps.Add(new("Battery", t));
        // On the battery, what comes out of it is what the whole PC uses
        if (!b.PluggedIn && b.Volts * -b.Amps is > 0.5 and var all) { r.MacWatts = all; r.Powers.Add(new("Whole PC", "Total", "W", all)); }
    }

    /// <summary>Some batteries count in watt-hours, others in amp-hours.</summary>
    internal static Battery? From(Func<string, string?> read, bool? plugged)
    {
        double? Get(string f) => Sensors.Parse(read(f) ?? "") is { } v ? v : null;
        if (Get("capacity") is not { } percent) return null;
        double? volts = Get("voltage_now") / 1e6, full = Get("energy_full") ?? Get("charge_full"), design = Get("energy_full_design") ?? Get("charge_full_design"),
            amps = Get("current_now") is { } c ? Math.Abs(c) / 1e6 : volts > 0 ? Math.Abs(Get("power_now") ?? 0) / 1e6 / volts : null;
        string state = read("status") ?? "";
        bool charging = state == "Charging";
        if (state == "Discharging") amps = -amps;
        return new(Math.Clamp(percent, 0, 100), full > 0 && design > 0 ? Math.Clamp(100 * full.Value / design.Value, 0, 120) : null, Get("cycle_count") is > 0 and var n ? (int)n : null, null,
            volts, amps, Get("temp") is > 0 and var t ? t / 10 : null, charging, plugged ?? state != "Discharging", null, null, null);
    }

    void Finish(Readings r)
    {
        if (r.Disks.Find(d => d.System)?.Temp is { } ssd && r.Temps.All(t => !t.Name.StartsWith("SSD"))) r.Temps.Add(new("SSD", ssd));
        int Rank(string n) => n switch { "CPU package" => 0, _ when n.StartsWith("GPU") || n.Contains("graphics") => 1, _ when n.StartsWith("SSD") => 2, _ when n.StartsWith("Mem") => 3, _ when n.StartsWith("CPU") => 4, _ when n.StartsWith("Batt") => 5, _ => 6 };
        r.Temps = [.. r.Temps.OrderBy(t => Rank(t.Name))];
    }
}
