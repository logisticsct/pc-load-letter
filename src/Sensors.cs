using System.Diagnostics;
using System.Globalization;
using System.IO.Pipes;
using LibreHardwareMonitor.Hardware;

namespace PCLoadMonitor;

public readonly record struct Readings(double? Cpu, double? Gpu, double? GpuMhz, double? GpuLoad, double? GpuWatts, double? CpuWatts = null, double? DriveTemp = null, double? RamTemp = null, string DriveHealth = "", int? DriveLife = null)
{
    /// <summary>Whether the processor says that heat is slowing it down. Empty where it does not say.</summary>
    public bool? CpuThrottled { get; init; }
    public VramInfo? Vram { get; init; }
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
    volatile IReadOnlyList<DiskReport> _disks = [];
    /// <summary>Every disk in the PC, as of the last few seconds.</summary>
    public IReadOnlyList<DiskReport> Disks => _disks;
    int _shown = -1;
    long _reloadAt = -1;
    /// <summary>True from Refresh until the disks have been read again.</summary>
    public bool Reloading => _reloadAt >= 0 && Environment.TickCount64 - _reloadAt < 25000;

    /// <summary>Starts the sensor reader over, so it finds whatever was plugged in or out. The new reader inherits the admin rights: no second prompt.</summary>
    public void Reload()
    {
        if (Reloading) return;
        if (!_running) { Start(); return; } // the prompt was declined or the reader is gone: ask again
        _reloadAt = Environment.TickCount64;
        _told.Clear();
        Tell("reload");
    }

    /// <summary>The disk on screen is read every few seconds; the others only once, so idle drives can sleep.</summary>
    public void Show(int disk) { if (_shown != disk) { _shown = disk; Tell("show " + disk); } }

    async void Tell(string what)
    {
        if (_ask is not { } to) return;
        try { await to.WriteLineAsync(what); } catch (Exception e) when (e is IOException or ObjectDisposedException or InvalidOperationException) { /* the next reader is told when it connects */ }
    }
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
                if (_shown >= 0) await _ask.WriteLineAsync("show " + _shown);
                if (_wanted is { } again) { if (_tries++ < 2) await _ask.WriteLineAsync(again); else Finished(); } // the last reader left before finishing
                while (await reader.ReadLineAsync(_cts.Token) is { } line)
                    if (line.StartsWith('!')) _status = line[1..];
                    else if (line == "=done") Finished();
                    else if (line.StartsWith('#')) { if (_told.Add(line)) log(line[1..]); }
                    else if (line.StartsWith('$')) { _disks = [.. line[1..].Split('|').Select(DiskReport.Unpack).OfType<DiskReport>()]; _reloadAt = -1; }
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
        var t = new Readings(Sensors.Parse(p[0]), Sensors.Parse(p[1]), Sensors.Parse(p[2]), Sensors.Parse(p[3]), Sensors.Parse(p[4]), Sensors.Parse(p[5]), Sensors.Parse(p[6]), Sensors.Parse(p[7]), p.Length > 9 ? p[8] : "", p.Length > 9 ? (int?)Sensors.Parse(p[9]) : null)
        {
            CpuThrottled = p.Length > 10 ? p[10] switch { "1" => true, "0" => false, _ => null } : null,
            Vram = p.Length > 15 && p[15] != "" ? new(Sensors.Parse(p[11]), Sensors.Parse(p[12]), Sensors.Parse(p[13]), Sensors.Parse(p[14]), p[15]) : null,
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
    static volatile Action? _reload; // none while a driver is being installed or removed
    static volatile int _shownDisk = -1;
    static readonly AutoResetEvent _look = new(false);
    static async void Listen(Stream pipe)
    {
        try { using var r = new StreamReader(pipe, leaveOpen: true); while (await r.ReadLineAsync() is { } line)
                if (line == "reload") _reload?.Invoke();
                else if (line.StartsWith("show ") && int.TryParse(line[5..], out int n)) { _shownDisk = n; _look.Set(); }
                else _command = line; }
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
        try { pipe.Connect(10000); }
        catch (Exception e) when (e is TimeoutException or IOException) { CleanUp(); return; } // the app was closed while this reader was starting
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
            _reload = () => Again(AfterRemoval);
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
                    _look.WaitOne(5000);
                }
            }) { IsBackground = true }.Start();

            // USB fan controllers and coolers on a third: some wait forever for a device that does not answer.
            new Thread(() => { try { ReadControllers(); } catch (IOException) { /* the app closed */ } }) { IsBackground = true }.Start();

            for (int n = 0; ; n++)
            {
                Readings r = default;
                Try("reading", () => r = Read(pc));
                lock (_said) _out.WriteLine(string.Create(CultureInfo.InvariantCulture, $"{r.Cpu:0.0};{r.Gpu:0.0};{r.GpuMhz:0};{r.GpuLoad:0};{r.GpuWatts:0};{r.CpuWatts:0};{r.DriveTemp:0.0};{r.RamTemp:0.0};{r.DriveHealth};{r.DriveLife};{(r.CpuThrottled is { } slow ? slow ? "1" : "0" : "")};{r.Vram?.UsedGb:0.00};{r.Vram?.TotalGb:0.00};{r.Vram?.Temp:0};{r.Vram?.Mhz:0};{r.Vram?.Card}")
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
                    _reload = null;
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
                    _reload = () => Again(AfterRemoval);
                    lock (_said) _out.WriteLine("=done");
                }
                Thread.Sleep(1000);
            }
        }
        catch (IOException) { /* main window closed */ }
        // Windows only lets go of the driver once this process is gone, so a last copy does the removing.
        CleanUp();
        Environment.Exit(0);

        void CleanUp()
        {
            if (!File.Exists(keepFile))
                Process.Start(new ProcessStartInfo(Environment.ProcessPath!, $"--remove-driver {Environment.ProcessId}") { UseShellExecute = false, CreateNoWindow = true });
        }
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
    static (string State, int? Life) _health = ("", null);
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
        // Intel only: how far each core is from the temperature where it slows itself down
        var room = pc.Hardware.Where(h => h.HardwareType == HardwareType.Cpu).SelectMany(h => h.Sensors).Where(s => s.SensorType == SensorType.Temperature && s.Name.Contains("Distance") && s.Value != null).Select(s => s.Value!.Value).ToList();
        bool? throttled = room.Count > 0 ? room.Min() <= 0 : null;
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
                    Pick(SensorType.Load, hw, "GPU Core", "D3D 3D"), Pick(SensorType.Power, hw, "GPU Package", "GPU Core", ""), watts, _driveTemp, _ramTemp, _health.State, _health.Life) { CpuThrottled = throttled, Temps = temps, Vram = VideoMemory(pc, hw), Powers = [.. powers, .. _slowPowers, .. _controllers] };
        return new(cpu, null, null, null, null, watts, _driveTemp, _ramTemp, _health.State, _health.Life) { CpuThrottled = throttled, Temps = temps, Powers = [.. powers, .. _slowPowers, .. _controllers] };
    }

    /// <summary>The card with the most memory of its own.</summary>
    static VramInfo? VideoMemory(Computer pc, HardwareType hw)
    {
        double? Of(IHardware h, SensorType kind, params string[] names) => names.Select(n => h.Sensors.FirstOrDefault(s => s.SensorType == kind && s.Name.Contains(n, StringComparison.OrdinalIgnoreCase) && s.Value > 0)?.Value).FirstOrDefault(v => v != null);
        return pc.Hardware.Where(h => h.HardwareType == hw).Select(h => (Card: h.Name, Total: Of(h, SensorType.SmallData, "GPU Memory Total", "Dedicated Memory Total") / 1024, Hardware: h))
            .Where(c => c.Total is > 0).OrderByDescending(c => c.Total)
            .Select(c => (VramInfo?)new VramInfo(Of(c.Hardware, SensorType.SmallData, "GPU Memory Used", "Dedicated Memory Used") / 1024, c.Total,
                Of(c.Hardware, SensorType.Temperature, "Memory Junction", "Memory") is > 5 and < 130 and var t ? t : null, Of(c.Hardware, SensorType.Clock, "GPU Memory"), Clean(c.Card).Replace(';', ' '))).FirstOrDefault();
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
        var smart = new List<DiskInfoToolkit.Storage?>();
        var seen = new List<string>();
        var sticks = new List<double>();
        var powers = new List<(string, string, string, double)>();
        int dimm = 0;
        var found = new List<string>();
        foreach (var h in extra.Hardware)
        {
            var disk = (h as LibreHardwareMonitor.Hardware.Storage.StorageDevice)?.Storage;
            bool read = disk is null || number < 0 || disk.DriveNumber == number || disk.DriveNumber == _shownDisk || !_diskReads.ContainsKey(disk);
            if (read) Try("reading " + h.Name, h.Update);
            if (disk != null && read) _diskReads[disk] = _diskReads.GetValueOrDefault(disk) + 1;
            if (h.HardwareType == HardwareType.Psu) Power(powers, h, "Power supply");
            else if (h.HardwareType == HardwareType.Battery) Power(powers, h, "Battery");
            else if (h.Identifier.ToString().Contains("dimm")) Power(powers, h, "Memory", $"Stick {++dimm} ");
            // Drives also list their own warning and critical limits as "temperatures"
            var t = h.Sensors.Where(s => s.SensorType == SensorType.Temperature && !s.Name.Contains("Warning") && !s.Name.Contains("Critical") && !s.Name.Contains("Limit"))
                .OrderByDescending(s => s.Name is "Temperature" or "Composite Temperature").FirstOrDefault(s => s.Value is > 5 and < 115);
            bool drive = h.HardwareType == HardwareType.Storage;
            if (h.Identifier.ToString().Contains("dimm")) found.Add($"{h.Name.Trim()} {(h.Properties.TryGetValue("Memory Type", out var kind) ? kind : "")}".Trim());
            if (drive) seen.Add($"{h.Name.Trim()} [{h.Identifier}] {(t is null ? "no temperature" : "ok")}");
            if (t?.Value is { } v && (read || !drive))
            {
                bool ram = h.HardwareType == HardwareType.Memory;
                if (ram) sticks.Add(v);
                list.Add((ram ? $"RAM stick {sticks.Count}" : Clean(h.Name), v)); // sticks are often all named the same
            }
            if (drive) smart.Add(disk);
            if (drive) drives.Add((h.Name.Trim(), int.TryParse(h.Identifier.ToString().Split('/')[^1], out int n) ? n : -1, t?.Value)); // even without a temperature, or its twin would be taken for it
        }
        _driveTemp = Match(drives, model, number);
        if (Match([.. drives.Select((d, i) => (d.Name, d.Number, (double?)i))], model, number) is { } mine && smart[(int)mine]?.Smart is { } report)
        {
            _health = Judge(report);
        }
        if (_health.State == "" && ++_healthReads == 4) _health = ("UNKNOWN", null);
        Try("listing the disks", () => ListDisks(extra, number));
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
    static int _driveReads, _ramReads, _healthReads;

    static readonly Dictionary<DiskInfoToolkit.Storage, long> _diskReads = [];
    static List<DiskList.Entry> _entries = [];
    static int _listed;

    /// <summary>Sends every disk Windows has, with what its sensors said, and says each one in the log once.</summary>
    static void ListDisks(Computer extra, int windows)
    {
        var drives = extra.Hardware.OfType<LibreHardwareMonitor.Hardware.Storage.StorageDevice>().ToList();
        // Asking Windows is slow, so only now and then, or when a drive has just been plugged in
        if (_listed++ % 6 == 0 || drives.Any(d => _entries.All(e => e.Number != d.Storage.DriveNumber)))
        {
            List<DiskList.Entry> asked = [];
            Try("asking Windows for its disks", () => asked = DiskList.Read()); // that service is broken on some PCs
            _entries = DiskList.Join(asked, drives.Select(d => d.Storage).Where(d => d.TotalSize > 0).Select(d => new DiskList.Entry(d.DriveNumber, d.Model?.Trim() ?? "Unknown disk", d.TotalSize / (double)(1L << 30),
                [.. (d.Partitions ?? []).Where(x => x.DriveLetter != null).Select(x => char.ToUpperInvariant(x.DriveLetter!.Value) + ":").Distinct().Order()])));
        }
        var all = new List<DiskReport>();
        foreach (var e in _entries)
        {
            var d = drives.Find(x => x.Storage.DriveNumber == e.Number);
            double? Of(string name, double scale = 1) => d?.Sensors.FirstOrDefault(s => s.Name == name)?.Value is { } v && float.IsFinite(v) ? v * scale : null;
            var smart = d?.Storage.Smart;
            var (state, life) = smart is null ? ("UNKNOWN", null) : Judge(smart);
            bool twice = d != null && _diskReads.GetValueOrDefault(d.Storage) > 1; // rates and activity need two readings
            all.Add(new(e.Number, e.Model, string.Join(' ', e.Letters), e.SizeGb, DiskList.UsedGb(e.Letters), state, life, smart?.Temperature is > 5 and < 115 and { } t ? t : null,
                twice ? Of("Read Rate", 1.0 / (1 << 20)) : null, twice ? Of("Write Rate", 1.0 / (1 << 20)) : null, twice && Of("Total Activity") is { } busy ? Math.Clamp(busy, 0, 100) : null,
                smart?.HostWrites is > 0 and { } gb ? gb / 1024.0 : null, smart is null ? null : (long)Math.Max(smart.MeasuredPowerOnHours, smart.DetectedPowerOnHours), e.Number == windows || e.Letters.Contains(SystemStats.Drive.TrimEnd('\\')), d is null ? 0 : _diskReads.GetValueOrDefault(d.Storage)));
        }
        foreach (var d in all) if (_saidDisks.Add($"{d.Number} {d.Model} {d.Letters} {d.Health}")) Say(d.Line); // again when its health changes
        lock (_said) _out!.WriteLine("$" + string.Join('|', all.Select(d => d.Pack())));
    }
    static readonly HashSet<string> _saidDisks = [];

    static (string State, int? Life) Judge(DiskInfoToolkit.SmartInfo smart)
    {
        var warning = smart.SmartAttributes.Find(a => a.Info.Type == DiskInfoToolkit.Interop.Enums.SmartAttributeType.CriticalWarning)?.Attribute.RawValue;
        return Judge(smart.DiskStatus.ToString(), warning is { Length: > 0 } ? warning[0] : 0, smart.Life);
    }

    /// <summary>
    /// The library's verdict in the words the dashboard shows. NVMe drives also raise their "critical warning" just for running hot (bit 2),
    /// which a stress test may well cause; that says nothing about their health, and the temperature is shown beside it anyway.
    /// </summary>
    internal static (string State, int? Life) Judge(string status, int warning, int? life)
    {
        if (life is < 0 or > 100) life = null;
        if (status == "Bad" && warning == 2) status = life > 0 ? "Good" : "Caution";
        return status switch { "Good" or "Caution" or "Bad" => (status.ToUpperInvariant(), life), _ => ("UNKNOWN", null) };
    }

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
