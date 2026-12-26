using System.Diagnostics;
using System.Globalization;
using System.IO.Pipes;
using LibreHardwareMonitor.Hardware;

namespace PCLoadMonitor;

public readonly record struct Readings(double? Cpu, double? Gpu, double? GpuMhz, double? GpuLoad, double? GpuWatts, double? CpuWatts = null, double? DriveTemp = null, double? RamTemp = null)
{
    /// <summary>Every temperature sensor worth showing, most important first.</summary>
    public IReadOnlyList<(string Name, double Value)> Temps { get => field ?? []; init; } // a blank reading has no list
    /// <summary>Every voltage (V), current (A), power (W) and fan speed (RPM) sensor.</summary>
    public IReadOnlyList<(string Group, string Name, string Unit, double Value)> Powers { get => field ?? []; init; }
}

public static class Sensors
{
    public static double? Parse(string s) => double.TryParse(s, CultureInfo.InvariantCulture, out var v) ? v : null;
}

/// <summary>
/// Temperature sensors need admin rights; the rest of the app does not.
/// So the exe starts a second, elevated copy of itself that only reads sensors and sends the
/// numbers back over a named pipe. The main window stays unelevated.
/// </summary>
public sealed class SensorClient(Action<string> log, string keepFile) : IDisposable
{
    readonly CancellationTokenSource _cts = new();
    volatile object? _latest;
    long _latestAt;
    readonly HashSet<string> _told = [];
    string _status = "Starting";
    bool _running;

    public string Status => _running && Interlocked.Read(ref _latestAt) > 0 && Environment.TickCount64 - Interlocked.Read(ref _latestAt) > 8000 ? "The sensors stopped answering" : _status;
    /// <summary>True when there is no sensor reader and starting one again could help.</summary>
    public bool Stopped => !_running;
    /// <summary>True once readings have come in, so a missing driver is a fact and not just early days.</summary>
    public bool Answered => Interlocked.Read(ref _latestAt) > 0;
    public Readings Latest => _latest is Readings t && Environment.TickCount64 - Interlocked.Read(ref _latestAt) < 8000 ? t : default;

    public async void Start()
    {
        if (_running) return;
        _running = true;
        _status = "Waiting for the admin prompt";
        try { await Task.Run(RunAsync); }
        catch (System.ComponentModel.Win32Exception) { _status = "The admin prompt was declined"; }
        catch (OperationCanceledException) { _status = "The sensor reader stopped"; }
        catch (Exception e) { _status = "The sensor reader failed: " + e.Message; }
        _running = false;
        _ask = null;
        Finished();
        if (!_cts.IsCancellationRequested) log("Sensors: " + _status);
    }

    async Task RunAsync()
    {
        var name = "PCLoadLetter-" + Guid.NewGuid().ToString("N");
        using var pipe = new NamedPipeServerStream(name, PipeDirection.InOut, 1, PipeTransmissionMode.Byte, PipeOptions.Asynchronous);
        using var helper = Process.Start(new ProcessStartInfo(Environment.ProcessPath!, $"--sensors {name} 0 \"{keepFile}\"")
            { UseShellExecute = true, Verb = "runas", WindowStyle = ProcessWindowStyle.Hidden });
        _status = "Reading the hardware";
        // The reader replaces itself with a fresh copy after a driver install or a crash, so keep taking connections.
        while (true)
        {
            using (var limit = CancellationTokenSource.CreateLinkedTokenSource(_cts.Token))
            {
                limit.CancelAfter(75000); // removing the driver happens between two readers
                await pipe.WaitForConnectionAsync(limit.Token);
            }
            try
            {
                using var reader = new StreamReader(pipe, leaveOpen: true);
                _ask = new StreamWriter(pipe, leaveOpen: true) { AutoFlush = true };
                if (_wanted is { } again) { if (_tries++ < 2) await _ask.WriteLineAsync(again); else Finished(); } // the last reader left before finishing
                while (await reader.ReadLineAsync(_cts.Token) is { } line)
                    if (line.StartsWith('!')) _status = line[1..];
                    else if (line == "=done") Finished();
                    else if (line.StartsWith('#')) { if (_told.Add(line)) log(line[1..]); }
                    else Take(line);
            }
            catch (IOException) { /* it went away; wait for the next one */ }
            _ask = null;
            pipe.Disconnect();
        }
    }

    StreamWriter? _ask;
    string? _wanted;
    int _tries;
    TaskCompletionSource? _finished;
    void Finished() { _wanted = null; _finished?.TrySetResult(); }

    /// <summary>Has the reader, which already has admin rights, "install" or "remove" the driver. False if there is no reader yet.</summary>
    public async Task<bool> Ask(string what)
    {
        if (_ask is not { } to) return false;
        (_wanted, _tries, _finished) = (what, 0, new(TaskCreationOptions.RunContinuationsAsynchronously));
        try { await to.WriteLineAsync(what); } catch (Exception e) when (e is IOException or ObjectDisposedException or InvalidOperationException) { /* sent again to the next reader */ }
        await Task.WhenAny(_finished.Task, Task.Delay(TimeSpan.FromMinutes(5)));
        _wanted = null;
        return true;
    }

    void Take(string line)
    {
        var parts = line.Split('|');
        var p = parts[0].Split(';');
        if (p.Length < 8) return;
        var t = new Readings(Sensors.Parse(p[0]), Sensors.Parse(p[1]), Sensors.Parse(p[2]), Sensors.Parse(p[3]), Sensors.Parse(p[4]), Sensors.Parse(p[5]), Sensors.Parse(p[6]), Sensors.Parse(p[7]))
        {
            Powers = parts.Skip(1).Where(x => x.StartsWith('~')).Select(x => x.Split('=')).Where(x => x.Length == 2 && Sensors.Parse(x[1]) != null)
                .Select(x => (Of: x[0].Split('~'), Value: Sensors.Parse(x[1])!.Value)).Where(x => x.Of.Length == 4).Select(x => (x.Of[1], x.Of[2], x.Of[3], x.Value)).ToList(),
            Temps = parts.Skip(1).Where(x => !x.StartsWith('~')).Select(x => x.Split('=')).Where(x => x.Length == 2 && Sensors.Parse(x[1]) != null)
                .Select(x => (x[0], Sensors.Parse(x[1])!.Value)).ToList(),
        };
        _latest = t;
        Interlocked.Exchange(ref _latestAt, Environment.TickCount64);
        _status = t.Cpu != null ? "OK" : CpuDriver.Installed ? "No CPU temperature yet; the log says what was found" : "CPU temperature needs a driver";
    }

    public void Dispose() => _cts.Cancel(); // closes the pipe, which ends the helper

    // ---- elevated helper process ----

    /// <summary>Counts as "do not install": the user has just removed the driver.</summary>
    public const int AfterRemoval = 9;

    public static void StartHelper(string pipeName, int attempt, string keepFile) =>
        Process.Start(new ProcessStartInfo(Environment.ProcessPath!, $"--sensors {pipeName} {attempt} \"{keepFile}\"") { UseShellExecute = false, CreateNoWindow = true });

    static volatile string? _command;
    static async void Listen(Stream pipe)
    {
        try { using var r = new StreamReader(pipe, leaveOpen: true); while (await r.ReadLineAsync() is { } line) _command = line; }
        catch (Exception e) when (e is IOException or ObjectDisposedException or InvalidOperationException) { /* the app closed */ }
    }

    static StreamWriter? _out;
    static readonly HashSet<string> _said = [];

    /// <summary>One line for the app's log, said once.</summary>
    static void Say(string text)
    {
        text = text.ReplaceLineEndings(" ");
        lock (_said) if (_said.Add(text)) _out!.WriteLine("#Sensors: " + text);
    }

    static void Try(string what, Action a)
    {
        try { a(); }
        catch (Exception e) when (e is not IOException { HResult: unchecked((int)0x800700E8) or unchecked((int)0x8007006D) }) // the app closed
        { Say($"{what}: {e.GetType().Name}, {e.Message} {e.StackTrace?.Split('\n')[0].Trim()}"); }
    }

    /// <param name="keepFile">While this file exists, the driver stays installed when the app closes.</param>
    /// <param name="attempt">How many times the reader has already started over looking for a CPU temperature.</param>
    public static void RunHelper(string pipeName, int attempt, string keepFile)
    {
        var pipe = new NamedPipeClientStream(".", pipeName, PipeDirection.InOut, PipeOptions.Asynchronous);
        pipe.Connect(10000);
        _out = new StreamWriter(pipe) { AutoFlush = true };
        Listen(pipe);
        void Again(int next)
        {
            // A fresh process is the only sure way to pick up a new driver. Already elevated, so there is no second prompt.
            pipe.Dispose();
            StartHelper(pipeName, next, keepFile);
            Environment.Exit(0);
        }

        try
        {
            bool fresh = false;
            Try("installing the CPU temperature driver", () => fresh = CpuDriver.Prepare(attempt == 0, () => _out.WriteLine("!Setting up CPU temperature")));
            bool driverAtStart = CpuDriver.Installed;
            if (fresh) Say("CPU temperature driver installed" + (File.Exists(keepFile) ? "" : "; it is removed when the app closes"));
            else if (!driverAtStart && attempt == 0) Say("the CPU temperature driver could not be installed silently; the button in the Sensors card runs its installer");
            // One part at a time, processor first: opened together, a fault in one part skips everything after it.
            var pc = new Computer();
            Try("opening the hardware", pc.Open);
            Try("opening the processor", () => pc.IsCpuEnabled = true);
            Try("opening the graphics card", () => pc.IsGpuEnabled = true);
            Try("opening the motherboard", () => pc.IsMotherboardEnabled = true);

            // Drives and memory modules are slower and more trouble, so they get their own thread: they must not cost us the CPU.
            new Thread(() =>
            {
                var extra = new Computer();
                try
                {
                    Try("opening the hardware", extra.Open);
                    Try("opening the drives", () => extra.IsStorageEnabled = true);
                    Try("opening the memory modules", () => extra.IsMemoryEnabled = true);
                    Try("opening the power supply", () => extra.IsPsuEnabled = true); // the few with a USB data port
                    Try("opening the battery", () => extra.IsBatteryEnabled = true);
                }
                catch (IOException) { return; }
                while (true)
                {
                    try { Try("drives and memory", () => _slow = SlowTemps(extra)); } catch (IOException) { return; }
                    Thread.Sleep(5000);
                }
            }) { IsBackground = true }.Start();

            // USB fan controllers and coolers on a third: some wait forever for a device that does not answer.
            new Thread(() => { try { ReadControllers(); } catch (IOException) { /* the app closed */ } }) { IsBackground = true }.Start();

            for (int n = 0; ; n++)
            {
                Readings r = default;
                Try("reading", () => r = Read(pc));
                lock (_said) _out.WriteLine(string.Create(CultureInfo.InvariantCulture, $"{r.Cpu:0.0};{r.Gpu:0.0};{r.GpuMhz:0};{r.GpuLoad:0};{r.GpuWatts:0};{r.CpuWatts:0};{r.DriveTemp:0.0};{r.RamTemp:0.0}")
                    + string.Concat(r.Temps.Select(t => string.Create(CultureInfo.InvariantCulture, $"|{t.Name}={t.Value:0.0}")))
                    + string.Concat(r.Powers.Select(t => string.Create(CultureInfo.InvariantCulture, $"|~{t.Group}~{t.Name}~{t.Unit}={t.Value:0.000}"))));
                if (n == 3) Describe(pc, r);
                if (r.Cpu is null && n >= 5)
                {
                    if (!driverAtStart && CpuDriver.Installed) { CpuDriver.Appeared(); Again(1); } // the driver was just installed
                    if (driverAtStart && (fresh || attempt > 0) && attempt < 6) Again(attempt + 1);          // ...and may take a moment to be ready
                }
                if (_command is { } command)
                {
                    _command = null;
                    if (command == "remove" && CpuDriver.Installed)
                    {
                        // Windows only lets go of the driver once this process is gone: another copy removes it, then starts a new reader.
                        Process.Start(new ProcessStartInfo(Environment.ProcessPath!, $"--remove-driver {Environment.ProcessId} force {pipeName} \"{keepFile}\"") { UseShellExecute = false, CreateNoWindow = true });
                        Environment.Exit(0);
                    }
                    if (command == "install" && !CpuDriver.Installed)
                    {
                        Try("installing the CPU temperature driver", () => CpuDriver.Prepare(true, () => { }));
                        if (!CpuDriver.Installed) Try("installing the CPU temperature driver", CpuDriver.RunInstaller); // shows what is wrong
                        if (CpuDriver.Installed) Again(1);
                    }
                    lock (_said) _out.WriteLine("=done");
                }
                Thread.Sleep(1000);
            }
        }
        catch (IOException) { /* main window closed */ }
        // Windows only lets go of the driver once this process is gone, so a last copy does the removing.
        if (!File.Exists(keepFile))
            Process.Start(new ProcessStartInfo(Environment.ProcessPath!, $"--remove-driver {Environment.ProcessId}") { UseShellExecute = false, CreateNoWindow = true });
        Environment.Exit(0);
    }

    /// <summary>Says what was found, so a missing temperature can be explained from the log.</summary>
    static void Describe(Computer pc, Readings r)
    {
        var cpus = pc.Hardware.Where(h => h.HardwareType == HardwareType.Cpu).ToList();
        if (cpus.Count == 0) Say("no processor was recognised");
        foreach (var c in cpus)
        {
            var temps = c.Sensors.Where(s => s.SensorType == SensorType.Temperature).ToList();
            Say($"{c.Name}, PawnIO {CpuDriver.Version ?? "not installed"}, CPU temperature {(r.Cpu is { } v ? $"{v:0}°C" : "not available")}"
                + (r.Cpu is null ? $" ({temps.Count} temperature sensors: {string.Join(", ", temps.Take(4).Select(s => $"{s.Name} {(s.Value is { } x ? $"{x:0}" : "blank")}"))})" : ""));
        }
    }

    static volatile List<(string, double)> _slow = [];
    static volatile List<(string, string, string, double)> _slowPowers = [];
    static double? _driveTemp, _ramTemp;
    static (string Model, int Number)? _windowsDrive;

    static Readings Read(Computer pc)
    {
        var all = new List<(HardwareType Hw, SensorType Kind, string Name, double Value)>();
        var powers = new List<(string, string, string, double)>();
        void Visit(IHardware h, HardwareType type)
        {
            Try("reading " + h.Name, h.Update);
            foreach (var s in h.Sensors)
                if (s.Value is { } v && !(s.SensorType == SensorType.Temperature && (v is <= 5 or >= 130 || s.Name.Contains("Distance"))))
                    all.Add((type, s.SensorType, s.Name, v));
            Power(powers, h, type switch { HardwareType.Cpu => "Processor", HardwareType.Motherboard => "Motherboard", _ => Clean(h.Name) });
            foreach (var sub in h.SubHardware) Visit(sub, type);
        }
        foreach (var h in pc.Hardware) Visit(h, h.HardwareType);
        if (pc.Hardware.FirstOrDefault(h => h.HardwareType == HardwareType.Motherboard) is { } board) Try("working out the 12V and 5V rails", () => FindRails(pc, board, powers));

        // Highest value among the first name that matches.
        double? Pick(SensorType kind, HardwareType hw, params string[] names)
        {
            foreach (var n in names)
            {
                var hit = all.Where(a => a.Hw == hw && a.Kind == kind && a.Name.Contains(n, StringComparison.OrdinalIgnoreCase)).ToList();
                if (hit.Count > 0) return hit.Max(a => a.Value);
            }
            return null;
        }

        var cpu = Pick(SensorType.Temperature, HardwareType.Cpu, "Package", "Tctl", "Tdie", "Core Max", "")
            ?? Pick(SensorType.Temperature, HardwareType.Motherboard, "CPU");
        var temps = new List<(string, double)>();
        // Per-core sensors are left out: the package and hottest-core values already cover them.
        foreach (var a in all.Where(a => a.Kind == SensorType.Temperature && a.Hw != HardwareType.Motherboard && !a.Name.Contains('#')).DistinctBy(a => (a.Hw, a.Name)))
            temps.Add((Clean(a.Name.StartsWith("GPU") || a.Name.StartsWith("CPU") ? a.Name : (a.Hw == HardwareType.Cpu ? "CPU " : "GPU ") + a.Name), a.Value));
        temps.AddRange(_slow);
        foreach (var a in all.Where(a => a.Kind == SensorType.Temperature && a.Hw == HardwareType.Motherboard && a.Value < 115).DistinctBy(a => a.Name))
            temps.Add((Clean("Board " + a.Name), a.Value));
        var watts = Pick(SensorType.Power, HardwareType.Cpu, "Package");

        // With both a graphics card and built-in graphics, prefer the card, and take every reading from the same one.
        foreach (var hw in new[] { HardwareType.GpuNvidia, HardwareType.GpuAmd, HardwareType.GpuIntel })
            if (all.Any(a => a.Hw == hw))
                return new(cpu, Pick(SensorType.Temperature, hw, "GPU Core", ""), Pick(SensorType.Clock, hw, "GPU Core"),
                    Pick(SensorType.Load, hw, "GPU Core", "D3D 3D"), Pick(SensorType.Power, hw, "GPU Package", "GPU Core", ""), watts, _driveTemp, _ramTemp) { Temps = temps, Powers = [.. powers, .. _slowPowers, .. _controllers] };
        return new(cpu, null, null, null, null, watts, _driveTemp, _ramTemp) { Temps = temps, Powers = [.. powers, .. _slowPowers, .. _controllers] };
    }

    static string Clean(string s) => s.Replace('|', ' ').Replace('=', ' ').Replace('~', ' ').Trim();

    /// <summary>
    /// On a board the library has no entry for, the 12V and 5V inputs come in as unnamed, scaled-down voltages. Makers wire them the same way
    /// on nearly all of their boards: these are the (input, factor) pairs that LibreHardwareMonitor's own board entries use.
    /// </summary>
    static (int In12, double By12, int In5, double By5)[] Wiring(string chip, string maker)
    {
        bool asrock = maker.StartsWith("ASRock", StringComparison.OrdinalIgnoreCase);
        if (chip.Contains("NCT6771F") || chip.Contains("NCT6776F")) return asrock ? [(1, 6.6, 5, 3)] : [(1, 12, 4, 5)];
        if (chip.Contains("NCT67")) return asrock ? [(4, 6.6, 12, 3), (4, 6.6, 1, 3), (4, 12, 1, 3), (1, 6.6, 4, 3)] : [(4, 12, 1, 5)];
        if (chip.Contains("IT86") || chip.Contains("IT8728") || chip.Contains("IT8721") || chip.Contains("IT877")) return [(2, 6, 3, 2.5), (2, 4.09, 3, 1.715)];
        return [];
    }

    /// <summary>The wiring for which both rails come out near the right voltage, or null if none or more than one does.</summary>
    static (int In12, double By12, int In5, double By5)? Fits(string chip, string maker, Func<int, double?> input)
    {
        var fit = Wiring(chip, maker).Where(w => input(w.In12) * w.By12 is > 10.8 and < 13.2 && input(w.In5) * w.By5 is > 4.5 and < 5.5).ToList();
        return fit.Count == 1 ? fit[0] : null;
    }

    static readonly Dictionary<string, (int In12, double By12, int In5, double By5)> _wiring = [];
    static int _boardReads;

    static void FindRails(Computer pc, IHardware board, List<(string Group, string Name, string Unit, double Value)> powers)
    {
        string maker = pc.SMBios?.Board?.ManufacturerName ?? "", name = $"{maker} {pc.SMBios?.Board?.ProductName}".Trim();
        bool Has(string rail) => powers.Any(p => p.Group == "Motherboard" && p.Name == rail);
        bool known = Has("+12V") && Has("+5V");
        foreach (var chip in board.SubHardware)
        {
            if (known) break;
            double? Input(int i) => chip.Sensors.FirstOrDefault(s => s.SensorType == SensorType.Voltage && s.Index == i)?.Value;
            // Once found it stays, so a rail that sags later still shows
            if (!_wiring.ContainsKey(chip.Name) && Fits(chip.Name, maker, Input) is { } found) _wiring[chip.Name] = found;
            if (!_wiring.TryGetValue(chip.Name, out var w)) continue;
            if (!Has("+12V") && Input(w.In12) is { } a) powers.Add(("Motherboard", "+12V (est.)", "V", a * w.By12));
            if (!Has("+5V") && Input(w.In5) is { } b) powers.Add(("Motherboard", "+5V (est.)", "V", b * w.By5));
            break;
        }
        if (++_boardReads != 4) return;
        var chips = board.SubHardware.Select(c => c.Name + (known ? "" : " inputs " + string.Join(" ", c.Sensors.Where(s => s.SensorType == SensorType.Voltage).OrderBy(s => s.Index)
            .Select(s => string.Create(CultureInfo.InvariantCulture, $"{s.Index}={s.Value:0.000}"))))).ToList();
        Say($"motherboard {name}: " + (chips.Count == 0 ? "no monitoring chip found, so no 12V, 5V or 3.3V" + (CpuDriver.Installed ? "" : " (it needs the CPU temperature driver)")
            : (known ? "12V and 5V known" : _wiring.Count > 0 ? "12V and 5V worked out from the usual wiring" : "12V and 5V not labeled for this board") + $" ({string.Join("; ", chips)})"));
    }

    static void Power(List<(string Group, string Name, string Unit, double Value)> to, IHardware h, string group, string before = "")
    {
        foreach (var s in h.Sensors)
        {
            var unit = s.SensorType switch { SensorType.Power => "W", SensorType.Voltage => "V", SensorType.Current => "A", SensorType.Fan => "RPM", _ => null };
            // Inputs the board does not use read zero or are called unused
            if (unit is null || s.Value is not { } v || !float.IsFinite(v) || s.IsDefaultHidden || s.Name.Contains("Unused") || (v == 0 && unit == "V")) continue;
            var name = Clean(before + s.Name);
            var where = h.HardwareType == HardwareType.Cpu && name.Contains('#') ? "CPU cores" : group;
            // Some boards have two sensor chips that use the same names
            var plain = name;
            for (int n = 2; to.Any(t => t.Group == where && t.Name == name && t.Unit == unit); n++) name = $"{plain} ({n})";
            to.Add((where, name, unit, v));
        }
    }


    static volatile List<(string, string, string, double)> _controllers = [];

    /// <summary>Only reads: a stress test must never change how fast somebody's fans turn.</summary>
    static void ReadControllers()
    {
        // The library sets every fan of this one to 40% as soon as it finds it, so then none are opened
        bool grid = true;
        Try("looking for fan controllers", () => grid = HidSharp.DeviceList.Local.GetHidDevices(0x1e71, 0x1711).Any());
        if (grid) { Say("USB fan controllers are not read, because reading an NZXT GRID+ V3 would change its fan speeds"); return; }
        var usb = new Computer();
        Try("opening the hardware", usb.Open);
        Try("opening the fan controllers", () => usb.IsControllerEnabled = true);
        while (usb.Hardware.Count > 0)
        {
            var found = new List<(string, string, string, double)>();
            foreach (var h in usb.Hardware)
            {
                Try("reading " + h.Name, h.Update);
                Power(found, h, Clean(h.Name));
                foreach (var sub in h.SubHardware) { Try("reading " + sub.Name, sub.Update); Power(found, sub, Clean(h.Name)); }
            }
            _controllers = found;
            Thread.Sleep(2000);
        }
    }

    static List<(string, double)> SlowTemps(Computer extra)
    {
        _windowsDrive ??= WindowsDrive() ?? ("", -1);
        var (model, number) = _windowsDrive.Value;
        var list = new List<(string, double)>();
        var drives = new List<(string Name, int Number, double? Value)>();
        var seen = new List<string>();
        var sticks = new List<double>();
        var powers = new List<(string, string, string, double)>();
        int dimm = 0;
        var found = new List<string>();
        foreach (var h in extra.Hardware)
        {
            Try("reading " + h.Name, h.Update);
            if (h.HardwareType == HardwareType.Psu) Power(powers, h, "Power supply");
            else if (h.HardwareType == HardwareType.Battery) Power(powers, h, "Battery");
            else if (h.Identifier.ToString().Contains("dimm")) Power(powers, h, "Memory", $"Stick {++dimm} ");
            // Drives also list their own warning and critical limits as "temperatures"
            var t = h.Sensors.Where(s => s.SensorType == SensorType.Temperature && !s.Name.Contains("Warning") && !s.Name.Contains("Critical") && !s.Name.Contains("Limit"))
                .OrderByDescending(s => s.Name is "Temperature" or "Composite Temperature").FirstOrDefault(s => s.Value is > 5 and < 115);
            bool drive = h.HardwareType == HardwareType.Storage;
            if (h.Identifier.ToString().Contains("dimm")) found.Add($"{h.Name.Trim()} {(h.Properties.TryGetValue("Memory Type", out var kind) ? kind : "")}".Trim());
            if (drive) seen.Add($"{h.Name.Trim()} [{h.Identifier}] {(t is null ? "no temperature" : "ok")}");
            if (t?.Value is { } v)
            {
                bool ram = h.HardwareType == HardwareType.Memory;
                if (ram) sticks.Add(v);
                list.Add((ram ? $"RAM stick {sticks.Count}" : Clean(h.Name), v)); // sticks are often all named the same
            }
            if (drive) drives.Add((h.Name.Trim(), int.TryParse(h.Identifier.ToString().Split('/')[^1], out int n) ? n : -1, t?.Value)); // even without a temperature, or its twin would be taken for it
        }
        _driveTemp = Match(drives, model, number);
        _slowPowers = powers;
        _ramTemp = sticks.Count > 0 ? sticks.Max() : null; // the hottest one
        if (_ramTemp != null) Say($"RAM temperature found on {sticks.Count} stick{(sticks.Count == 1 ? "" : "s")}");
        else if (++_ramReads == 4) Say("no RAM temperature: " + (!CpuDriver.Installed ? "it needs the same driver as the CPU temperature"
            : found.Count == 0 ? "the sticks could not be reached through this motherboard" : $"none of these sticks has a sensor: {string.Join(", ", found)}"));
        // Drives can take a few reads to wake up, so do not complain about the first ones
        if (_driveTemp != null || ++_driveReads == 4)
            Say($"Windows drive is {(model == "" ? "unknown" : model)}, disk {number}: temperature {(_driveTemp != null ? "found" : "not available")} (drives: {string.Join("; ", seen)})");
        return list;
    }
    static int _driveReads, _ramReads;

    /// <summary>The temperature of the drive Windows is on. Model first; the disk number decides between identical ones.</summary>
    internal static double? Match(List<(string Name, int Number, double? Value)> drives, string model, int number)
    {
        // Windows and the drive do not always spell the model the same: "Samsung SSD 860 EVO 1TB ATA Device"
        static string Plain(string s) => new(s.Where(char.IsLetterOrDigit).Select(char.ToUpperInvariant).ToArray());
        var want = Plain(model);
        var mine = want == "" ? [] : drives.Where(d => Plain(d.Name) is { Length: > 3 } n && (n.Contains(want) || want.Contains(n))).ToList();
        if (mine.Count == 0) mine = drives;
        if (mine.Count > 1) mine = mine.Where(d => d.Number == number && number >= 0).ToList();
        return mine.Count == 1 ? mine[0].Value : null;
    }

    static (string, int)? WindowsDrive()
    {
        try
        {
            var letter = SystemStats.Drive.TrimEnd('\\');
            using var parts = new System.Management.ManagementObjectSearcher($"ASSOCIATORS OF {{Win32_LogicalDisk.DeviceID='{letter}'}} WHERE AssocClass=Win32_LogicalDiskToPartition");
            foreach (var p in parts.Get())
            {
                using var disks = new System.Management.ManagementObjectSearcher($"SELECT Model FROM Win32_DiskDrive WHERE Index={p["DiskIndex"]}");
                foreach (var d in disks.Get()) return (d["Model"]?.ToString()?.Trim() ?? "", Convert.ToInt32(p["DiskIndex"]));
            }
        }
        catch (Exception) { /* only costs the drive temperature */ }
        return null;
    }
}
