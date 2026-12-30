using System.Diagnostics;
using System.Globalization;
using System.Runtime.InteropServices;

namespace PCLoadMonitor;

public sealed record Sample(DateTime Time, double Cpu, double Mem, double? CpuTemp, double? GpuTemp)
{
    public double? CpuGhz { get; init; }
    public double? GpuMhz { get; init; }
    public double? GpuLoad { get; init; }
    public double? GpuWatts { get; init; }
    public double? CpuWatts { get; init; }
    public double? Fps { get; init; }
    public long NewErrors { get; init; }
    public double? Disk { get; init; }
    public double? ReadMb { get; init; }
    public double? WriteMb { get; init; }
    public double? DriveTemp { get; init; }
    /// <summary>What the Windows drive says about itself (SMART): GOOD, CAUTION, BAD or UNKNOWN; empty until it has been read.</summary>
    public string DriveHealth { get; init; } = "";
    public int? DriveLife { get; init; }
    public double? RamTemp { get; init; }
    public VramInfo? Vram { get; init; }
    public double? Volts12 { get; init; }
    public double? Volts5 { get; init; }
    public double? Volts3 { get; init; }
    /// <summary>The whole PC, where a power supply or battery measures it.</summary>
    public double? PcWatts { get; init; }
    public double MemUsedGb { get; init; }
    public double MemTotalGb { get; init; }
    public double DriveUsedGb { get; init; }
    public double DriveTotalGb { get; init; }
}

/// <summary>Running lowest, average and highest of one reading.</summary>
public sealed class Stat(string name, string unit, Func<Sample, double?> get)
{
    double _sum;
    public string Name => name;
    public string Unit => unit;
    public Func<Sample, double?> Get => get;
    public int Count { get; private set; }
    public double? Now { get; private set; }
    public double Min { get; private set; } = double.MaxValue;
    public double Max { get; private set; } = double.MinValue;
    public double Average => Count == 0 ? 0 : _sum / Count;
    public void Add(double? v)
    {
        Now = v;
        if (v is not { } x) return;
        (Count, _sum, Min, Max) = (Count + 1, _sum + x, Math.Min(Min, x), Math.Max(Max, x));
    }
    public string Format(double v) => unit is "V" ? v < 2 ? $"{v:0.000} V" : $"{v:0.00} V" : unit is "A" || (unit is "W" && v < 10) ? $"{v:0.0} {unit}" : unit == "GHz" ? $"{v:0.00} {unit}" : unit == "MB/s" && v < 10 ? $"{v:0.0} {unit}" : $"{v:0}{(unit is "%" or "°C" ? "" : " ")}{unit}";
}

/// <summary>One CPU stress worker, tied to one logical processor.</summary>
public sealed class Worker(int id)
{
    long _last;
    public int Id => id;
    public long Checks { get; private set; }
    public long Errors { get; private set; }
    public int Rate { get; private set; }
    public bool Live { get; private set; }
    /// <summary>Checks per second over the last 24 seconds, newest last.</summary>
    public int[] Pulse { get; } = new int[24];

    public void Reset() { (_last, Checks, Errors, Rate) = (0, 0, 0, 0); Array.Clear(Pulse); }

    public void Update(StressTest? t)
    {
        Live = t is { CpuWorkers: > 0 };
        if (Live) (Checks, Errors) = (t!.ChecksOf(id), t.ErrorsOf(id));
        (Rate, _last) = ((int)(Checks - _last), Checks);
        Array.Copy(Pulse, 1, Pulse, 0, Pulse.Length - 1);
        Pulse[^1] = Rate;
    }
}

public sealed partial class MainForm : Form
{
    static readonly string DataDir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "PC Load Letter");
    static readonly string LogDir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "PC Load Letter");
    static readonly string KeepDriverFile = Path.Combine(DataDir, "keep-driver"); // there = leave PawnIO installed

    readonly List<Sample> _data = [];
    readonly SystemStats _stats = new();
    readonly SensorClient _sensors;
    readonly AgentGlass _agents = new();
    readonly System.Windows.Forms.Timer _timer = new() { Interval = 1000 };
    readonly Graph _cpu, _mem, _temp;
    readonly NumericUpDown _ram = Num(5, 90, 50, 5),
        _minutes = Num(1, 1440, 10), _cpuLimit = Num(60, 110, 95), _gpuLimit = Num(60, 105, 90);
    readonly ComboBox _ssd = new() { Font = new Font("Segoe UI", 11f), DropDownStyle = ComboBoxStyle.DropDownList, FlatStyle = FlatStyle.Flat, Width = 146, BackColor = Theme.Surface, ForeColor = Theme.Ink };
    readonly ComboBox _cpuLevel = new() { Font = new Font("Segoe UI", 11f), DropDownStyle = ComboBoxStyle.DropDownList, FlatStyle = FlatStyle.Flat, Width = 146, BackColor = Theme.Surface, ForeColor = Theme.Ink };
    readonly ComboBox _gpu = new() { Font = new Font("Segoe UI", 11f), DropDownStyle = ComboBoxStyle.DropDownList, FlatStyle = FlatStyle.Flat, Width = 146, BackColor = Theme.Surface, ForeColor = Theme.Ink };
    readonly ComboBox _vram = new() { Font = new Font("Segoe UI", 11f), DropDownStyle = ComboBoxStyle.DropDownList, FlatStyle = FlatStyle.Flat, Width = 146, BackColor = Theme.Surface, ForeColor = Theme.Ink };
    readonly ComboBox _memory = new() { Font = new Font("Segoe UI", 11f), DropDownStyle = ComboBoxStyle.DropDownList, FlatStyle = FlatStyle.Flat, Width = 146, BackColor = Theme.Surface, ForeColor = Theme.Ink };
    readonly ComboBox _skin = new() { Font = new Font("Segoe UI", 11f), DropDownStyle = ComboBoxStyle.DropDownList, FlatStyle = FlatStyle.Flat, Width = 146 };
    readonly Label _driver = new() { Size = new Size(350, 46), Margin = new Padding(3, 10, 3, 3) };
    readonly Button _install = new() { Text = "Install driver", AutoSize = true, FlatStyle = FlatStyle.Flat }, _remove = new() { Text = "Remove driver", AutoSize = true, FlatStyle = FlatStyle.Flat };
    bool _exporting;
    readonly CheckBox _keep = new() { Text = "Keep the CPU temp driver installed", AutoSize = true };
    readonly CheckBox _look = new() { Text = "Check for updates when the app opens", AutoSize = true, Margin = new Padding(3, 12, 3, 3) };
    readonly Label _news = new() { AutoSize = true, MaximumSize = new Size(350, 0), Margin = new Padding(3, 2, 3, 4) };
    readonly Button _check = new() { AutoSize = true, FlatStyle = FlatStyle.Flat };
    readonly Updates _updates = new(Path.Combine(DataDir, "no-update-check"));
    readonly Dashboard _dash;
    readonly SidePanel _panel, _powerPanel, _fansPanel, _gpuPanel;
    readonly FansMenu _fansMenu;
    readonly GpuMenu _gpuMenu;
    readonly PowerMenu _powerMenu;
    readonly List<PowerReading> _powers = [];
    public IReadOnlyList<PowerReading> Powers => _powers;
    readonly HashSet<string> _spun = []; // fans that have turned since the app opened
    /// <summary>A motherboard reports every fan header, so one that never turned most likely has nothing on it.</summary>
    public List<PowerReading> Fans => _powers.Where(p => p.Stat.Unit == "RPM" && (p.Group != "Motherboard" || _spun.Contains(p.Stat.Name))).OrderBy(p => p.Group == "Motherboard" ? 0 : 1).ToList();
    public Sample? Last => _data.Count > 0 ? _data[^1] : null;

    static readonly string[] Three = ["+3.3V", "3VCC", "VCC3V", "VCC3"];
    /// <summary>One of the main rails. The power supply's own reading is better than the motherboard's.</summary>
    public PowerReading? Rail(double volts) => _powers.Where(p => p.Stat is { Unit: "V", Now: not null } && p.Group is "Power supply" or "Motherboard"
        && (volts == 12 ? p.Stat.Name is "+12V" or "+12V (est.)" : volts == 5 ? p.Stat.Name is "+5V" or "+5V (est.)" : Three.Contains(p.Stat.Name))).OrderBy(p => p.Group == "Power supply" ? 0 : 1).FirstOrDefault();
    public PowerReading? WholePc => _powers.FirstOrDefault(p => p.Stat is { Unit: "W", Now: not null } && ((p.Group == "Power supply" && p.Stat.Name is "Total watts" or "PSU Out") || (p.Group == "Battery" && p.Stat.Name == "Discharge Rate")));

    void TakePowers(Readings t)
    {
        foreach (var p in _powers) if (!t.Powers.Any(n => n.Group == p.Group && n.Name == p.Stat.Name && n.Unit == p.Stat.Unit)) p.Stat.Add(null);
        foreach (var n in t.Powers)
        {
            if (_powers.Find(p => p.Group == n.Group && p.Stat.Name == n.Name && p.Stat.Unit == n.Unit) is not { } known) _powers.Add(known = new(n.Group, new Stat(n.Name, n.Unit, _ => null)));
            known.Stat.Add(n.Value);
            if (n.Unit == "RPM" && n.Value > 0) _spun.Add(n.Name);
        }
        if (_powerPanel.IsOpen) _powerMenu.Invalidate();
        if (_fansPanel.IsOpen) _fansMenu.Invalidate();
    }
    StressTest? _test;
    DriveTest? _driveTest;
    GpuTest? _gpuTest;
    readonly Button _go = new() { Text = "Start", Height = 46, Dock = DockStyle.Fill, FlatStyle = FlatStyle.Flat, BackColor = Theme.Mint, ForeColor = Theme.Page };
    readonly Label _status = new() { AutoSize = true, ForeColor = Theme.Muted, Text = "Idle", MaximumSize = new Size(270, 0) };
    readonly TextBox _log = new() { Dock = DockStyle.Fill, BackColor = Theme.Surface, ForeColor = Theme.Ink, BorderStyle = BorderStyle.None, Multiline = true, ReadOnly = true, TabStop = false };

    CancellationTokenSource? _run;
    DateTime _started, _ends;
    int _windowsErrors, _gpuErrors;
    string _why = "";
    StreamWriter? _text;
    readonly HashSet<long> _seenEvents = [];
    readonly SynchronizationContext _ui;
    [DllImport("kernel32.dll")] static extern uint SetThreadExecutionState(uint flags);
    StreamWriter? _csv;
    bool _closing;

    // What the dashboard can see and do.
    public new bool Closing => _closing;
    public Dashboard Dash => _dash;
    public bool Running => _run != null;
    public TimeSpan Elapsed { get; private set; }
    public bool NeedsCpuDriver { get; private set; }
    public bool InstallingDriver { get; private set; }

    public void InstallCpuDriver() => ChangeDriver(true);

    async void ChangeDriver(bool install)
    {
        if (InstallingDriver || Running) return; // never lose the temperatures, and with them the heat limit, during a test
        if (_sensors.Stopped && install) { StartSensors(); return; } // it installs the driver itself
        InstallingDriver = true;
        ShowDriver();
        bool pinned = _dash.TopMost;
        Pin(false); // or it would sit on top of the installer
        Log(install ? "Installing the CPU temperature driver" : "Removing the CPU temperature driver");
        try
        {
            bool asked = !_sensors.Stopped;
            if (!asked) await CpuDriver.RemoveAsync(); else asked = await _sensors.Ask(install ? "install" : "remove");
            Log(CpuDriver.Installed == install ? install ? "PawnIO installed. The CPU temperature should appear in a few seconds." : "PawnIO removed. The CPU temperature is off until it is installed again."
                : !asked && !_sensors.Stopped ? "The sensors are still starting. Try again in a moment."
                : install ? "PawnIO was not installed; no CPU temperature." : "PawnIO could not be removed. Close other programs that show temperatures, then try again.");
        }
        catch (System.ComponentModel.Win32Exception) { Log("Nothing changed: the admin prompt was declined."); }
        catch (Exception e) { Log("The driver was not changed: " + e.Message); }
        InstallingDriver = false;
        Pin(pinned);
        ShowDriver();
    }

    void RemoveCpuDriver()
    {
        if (!CpuDriver.InstalledByUs && MessageBox.Show(_panel, Lang.T("PawnIO was not installed by PC Load Letter. Another program, such as FanControl, may need it. Remove it anyway?"),
            Lang.T("Remove the CPU temp driver"), MessageBoxButtons.YesNo, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2) != DialogResult.Yes) return;
        ChangeDriver(false);
    }

    void ShowDriver()
    {
        var version = CpuDriver.Version;
        _driver.Text = InstallingDriver ? Lang.T("CPU temp driver: working...") : version is null ? Lang.T("CPU temp driver: not installed")
            : Lang.T($"CPU temp driver: PawnIO {version}") + "\n" + Lang.T(!CpuDriver.InstalledByUs ? "Not installed by this app, so it is left alone" : _keep.Checked ? "Stays when the app closes" : "Removed when the app closes");
        _install.Enabled = version is null && !InstallingDriver && !Running;
        _remove.Enabled = version != null && !InstallingDriver && !Running;
    }

    // ---- updates ----

    void ShowUpdate()
    {
        var (say, color) = _updates.Now switch
        {
            Updates.State.Checking => ("Checking for updates", Theme.Muted),
            Updates.State.Latest => ($"You have the latest version, {Application.ProductVersion}", Theme.Mint),
            Updates.State.Found => ($"Version {_updates.Newer!.Version} is available", Theme.Accent),
            Updates.State.Offline => ("Connect to the internet to check for updates", Theme.Muted),
            Updates.State.Trouble => ("GitHub gave no usable answer. Try again later", Theme.Muted),
            _ => ($"Version {Application.ProductVersion}, not checked", Theme.Muted),
        };
        bool found = _updates.Now == Updates.State.Found;
        (_news.Text, _news.ForeColor) = (Lang.T(say), color);
        _news.RightToLeft = Lang.Arabic(_news.Text) ? RightToLeft.Yes : RightToLeft.No;
        _check.Text = Lang.T(found ? "Update..." : "Check now");
        (_check.BackColor, _check.ForeColor) = found ? (Theme.Button, Theme.On(Theme.Button)) : (Theme.Raised, Theme.Ink);
        _check.Enabled = !Running && _updates.Now != Updates.State.Checking; // nothing but the test while a test runs
        _panel.Place(); // the text may now take another line
    }

    async Task CheckForUpdates()
    {
        var check = _updates.Check();
        ShowUpdate();
        await check;
        if (_closing) return;
        ShowUpdate();
        OfferUpdate();
    }

    /// <summary>Not during a test: then Settings shows it, and the button there opens the window later.</summary>
    void OfferUpdate()
    {
        if (_updates.Newer is not { } newer || Running || _closing) return;
        using var window = new UpdateWindow(_updates, newer) { TopMost = _dash.TopMost };
        if (window.ShowDialog(_dash) == DialogResult.OK) _dash.Close(); // the new version is starting
    }

    /// <summary>Puts the current skin on this window's controls and redraws the dashboard.</summary>
    void ApplySkin()
    {
        void Paint(Control c)
        {
            (c.BackColor, c.ForeColor) = c switch
            {
                Button b when b == _go => (Theme.Button, Theme.On(Theme.Button)),
                Button => (Theme.Raised, Theme.Ink),
                TextBox or ComboBox or NumericUpDown or Graph => (Theme.Surface, Theme.Ink),
                _ => (Theme.Page, c == _status || c == _driver ? Theme.Muted : Theme.Ink),
            };
            if (c is LinkLabel l) (l.LinkColor, l.ActiveLinkColor) = (Theme.Muted, Theme.Ink);
            if (c is Button { FlatAppearance: { } f }) f.BorderColor = Theme.Edge;
            if (c is not NumericUpDown) foreach (Control inner in c.Controls) Paint(inner);
        }
        Paint(this);
        Paint(_panel);
        _panel.Invalidate(true);
        _gpuPanel.BackColor = _powerPanel.BackColor = _fansPanel.BackColor = Theme.Page;
        _powerPanel.Invalidate(true);
        _fansPanel.Invalidate(true);
        _gpuPanel.Invalidate(true);
        Ui.TitleBar(this);
        Ui.ScrollBar(_log);
        Invalidate(true);
        ShowUpdate();
        _dash.SkinChanged();
    }

    public string Verdict { get; private set; } = "";
    public bool Failed { get; private set; }
    public long Errors => (_test?.CpuErrors ?? _done.Cpu) + (_test?.MemoryErrors ?? _done.Memory) + (_driveTest?.Errors ?? _done.Drive) + _windowsErrors + _windowsFound.Sum() + _gpuErrors + VramErrors;
    public string MemoryNow => _test?.MemoryNow ?? "";
    public bool SensorsStopped => _sensors.Stopped;
    public void StartSensors() => _sensors.Start();

    // ---- disks ----

    readonly List<DiskView> _disks = [];
    IReadOnlyList<DiskReport>? _taken;
    int _disk = -1; // the number of the one on screen
    public IReadOnlyList<DiskView> Disks => _disks;
    /// <summary>The disk on screen: the one Windows is on, until another is picked.</summary>
    public DiskView? Disk => _disks.Find(d => d.Now.Number == _disk) ?? _disks.Find(d => d.Now.Windows) ?? _disks.FirstOrDefault();

    public void NextDisk(int step)
    {
        if (_disks.Count == 0 || Disk is not { } now) return;
        _disk = _disks[(_disks.IndexOf(now) + step + _disks.Count) % _disks.Count].Now.Number;
        _sensors.Show(_disk);
    }

    void TakeDisks()
    {
        if (ReferenceEquals(_taken, _sensors.Disks)) return;
        _taken = _sensors.Disks;
        _disks.RemoveAll(d => !_taken.Any(d.Same)); // unplugged
        foreach (var r in _taken)
        {
            if (_disks.Find(d => d.Same(r)) is not { } view) _disks.Add(view = new(r));
            view.Take(r);
        }
        _disks.Sort((a, b) => a.Now.Number - b.Now.Number);
    }

    public bool Reloading => _sensors.Reloading;
    /// <summary>Reads all the hardware anew, for a drive or fan plugged in since.</summary>
    public void ReloadSensors()
    {
        if (_sensors.Reloading) return;
        Log("Refreshing all sensors and drives");
        if (!Running) _powers.Clear(); // what was unplugged goes away
        _sensors.Reload();
    }

    /// <summary>Sensor messages also go to sensors.txt: they are long, and come before any run has a log file.</summary>
    void SensorLog(string msg)
    {
        Log(msg);
        lock (_crashes)
            try { Directory.CreateDirectory(LogDir); File.AppendAllText(Path.Combine(LogDir, "sensors.txt"), $"{DateTime.Now:yyyy-MM-dd HH:mm:ss}  {msg}{Environment.NewLine}"); }
            catch (Exception x) when (x is IOException or UnauthorizedAccessException) { }
    }

    readonly HashSet<string> _crashes = [];
    public void Crashed(Exception e)
    {
        if (!_crashes.Add(e.GetType().Name + e.StackTrace)) return; // the same fault every second is one fault
        Log($"App problem: {e.Message} Details are in app-errors.txt in the Logs folder.");
        try
        {
            Directory.CreateDirectory(LogDir);
            File.AppendAllText(Path.Combine(LogDir, "app-errors.txt"), $"{DateTime.Now:yyyy-MM-dd HH:mm:ss}  {e}{Environment.NewLine}{Environment.NewLine}");
        }
        catch (Exception x) when (x is IOException or UnauthorizedAccessException) { }
    }

    public string SensorStatus => _sensors.Status;
    public IReadOnlyList<Stat> Stats { get; private set; } = [];
    public string Totals { get; private set; } = "";
    readonly int[] _windowsFound = new int[6];
    /// <summary>What heat does to the test. The number is where chips that do not say so themselves can be expected to slow down.</summary>
    public readonly Heat Heat = new(88, 80);

    public long PartErrors(int part) => _windowsFound[part] + part switch
    {
        0 => _test?.CpuErrors ?? _done.Cpu, 1 => _test?.MemoryErrors ?? _done.Memory, 2 => _gpuErrors, 3 => _driveTest?.Errors ?? _done.Drive, Vram => VramErrors, _ => 0,
    };
    public bool StoppedEarly => !Running && _why != "";

    void NoteChecked(StressTest? t, DriveTest? d)
    {
        _checked[0] |= t is { CpuChecks: > 0 };
        _checked[1] |= t is not null && (t.Passes > 0 || t.Step >= 2); // one pattern written and read back
        _checked[2] |= _gpuTest?.Checked > 0; // a test picture came out right, or its errors are counted
        _checked[3] |= d is { CheckedGb: > 0 };
    }
    public IReadOnlyList<Stat> Temps => _temps;
    public IReadOnlyList<Sample> History => _data;
    public StressTest? Test => _test;
    public DriveTest? DriveTest => _driveTest;
    public int? MemorySpeed { get; private set; }
    public bool GpuRunning => _gpuTest?.Fps != null;
    public Worker[] Workers { get; } = Enumerable.Range(0, Environment.ProcessorCount).Select(i => new Worker(i)).ToArray();
    readonly List<Stat> _temps = [];

    static Stat[] NewStats() =>
    [
        new("CPU temp", "°C", x => x.CpuTemp), new("GPU temp", "°C", x => x.GpuTemp), new("CPU speed", "GHz", x => x.CpuGhz), new("GPU speed", "MHz", x => x.GpuMhz),
        new("CPU power", "W", x => x.CpuWatts), new("GPU power", "W", x => x.GpuWatts), new("Memory used", "%", x => x.Mem), new("3D frame rate", "FPS", x => x.Fps),
        new("CPU load", "%", x => x.Cpu), new("GPU load", "%", x => x.GpuLoad),
        new("12V rail", "V", x => x.Volts12), new("5V rail", "V", x => x.Volts5), new("3.3V rail", "V", x => x.Volts3), new("Whole PC power", "W", x => x.PcWatts),
        new("RAM temp", "°C", x => x.RamTemp),
        new("VRAM used", "%", x => x.Vram?.Percent), new("VRAM temp", "°C", x => x.Vram?.Temp),
        new("Drive temp", "°C", x => x.DriveTemp), new("Drive read", "MB/s", x => x.ReadMb), new("Drive write", "MB/s", x => x.WriteMb), new("Drive busy", "%", x => x.Disk),
    ];
    readonly Stat[] _sinceOpened = NewStats();
    /// <summary>Average, lowest and highest: since the app opened, or of the current or last run once there is one.</summary>
    public Stat Reading(string name) => (Stats.Count > 0 ? Stats : _sinceOpened).First(s => s.Name == name);
    public string ReadingSpan => Running ? "this run" : Stats.Count > 0 ? "last run" : "since opened";
    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    public bool HaltOnError { get; set; } = true;
    long _lastErrors;
    (long Cpu, long Memory, long Drive) _done;

    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    public bool MemoryOn { get => _memory.SelectedIndex > 0; set => _memory.SelectedIndex = value ? 1 : 0; }
    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    public int Minutes { get => (int)_minutes.Value; set => _minutes.Value = value; }
    public bool CanToggle => _go.Enabled;
    public TimeSpan Remaining => _ends > DateTime.Now ? _ends - DateTime.Now : TimeSpan.Zero;
    /// <summary>The test stops at these.</summary>
    public double CpuLimit => (double)_cpuLimit.Value;
    public double GpuLimit => (double)_gpuLimit.Value;
    /// <summary>The warning starts at these.</summary>
    public double CpuAmber => Heat.AmberFrom(CpuLimit, 90);
    public double GpuAmber => Heat.AmberFrom(GpuLimit, 85);
    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    public int SsdChoice { get => _ssd.SelectedIndex; set => _ssd.SelectedIndex = value; }
    void ChoicesChanged() { _vram.SelectedIndex = VramOn ? 1 : 0; _powerMenu.Invalidate(); _dash.Refreshed(); }
    string LowestRail() => Stats.Count > 0 && Reading("12V rail") is { Count: > 0 } v ? $", 12V never below {v.Min.ToString("0.00", CultureInfo.InvariantCulture)} V" : "";
    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    public int CpuChoice { get => _cpuLevel.SelectedIndex; set => _cpuLevel.SelectedIndex = value; }
    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    public int GpuChoice { get => _gpu.SelectedIndex; set => _gpu.SelectedIndex = value; }
    public async void Toggle() { if (_run is null) await RunAsync(); else Stop("Stopped by you"); }
    public void OpenLogs() { try { Directory.CreateDirectory(LogDir); Process.Start(new ProcessStartInfo("explorer.exe", $"\"{LogDir}\"")); } catch (Exception e) { Log(e.Message); } }
    async void ExportSpecs()
    {
        if (_exporting) return;
        using var ask = new SaveFileDialog
        {
            Title = "Export Specs", Filter = "Text file (*.txt)|*.txt", DefaultExt = "txt", InitialDirectory = Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory),
            FileName = $"PC specs {Environment.MachineName} {DateTime.Now:yyyy-MM-dd}.txt",
        };
        if (ask.ShowDialog(_panel) != DialogResult.OK) return;
        _exporting = true;
        Log("Exporting specs...");
        try
        {
            string? current = Running ? Path.Combine(LogDir, $"run_{_started:yyyy-MM-dd_HH-mm-ss}.log") : null;
            string soFar = $"STILL RUNNING: {Word} after {Span(Elapsed)}, {Errors} errors";
            await Task.Run(() => File.WriteAllText(ask.FileName, Specs.Build(LogDir, current, soFar), System.Text.Encoding.UTF8));
            Log("Specs exported to " + ask.FileName);
            if (_dash.TopMost) { Pin(false); _dash.Refreshed(); } // or the dashboard would cover the file
            Process.Start(new ProcessStartInfo(ask.FileName) { UseShellExecute = true });
        }
        catch (Exception e) { Log("Export Specs failed: " + e.Message); MessageBox.Show(_panel, e.Message, "Export Specs", MessageBoxButtons.OK, MessageBoxIcon.Warning); }
        finally { _exporting = false; }
    }
    /// <summary>Hours do not start over after a day.</summary>
    public static string Span(TimeSpan t) => $"{(int)t.TotalHours}:{t:mm\\:ss}";
    public bool SettingsOpen => _panel.IsOpen;
    public void ToggleSettings() => _panel.Toggle();
    public bool GpuOpen => _gpuPanel.IsOpen;
    public void ToggleGpu() => _gpuPanel.Toggle();
    public bool PowerOpen => _powerPanel.IsOpen;
    public void TogglePower() => _powerPanel.Toggle();
    public bool FansOpen => _fansPanel.IsOpen;
    public void ToggleFans() => _fansPanel.Toggle();
    /// <summary>The 3D test should be running but is not.</summary>
    public bool GpuStopped { get; private set; }

    /// <summary>The drawers share one edge: where they do not all fit, opening one closes the others in its way.</summary>
    void MakeRoom(SidePanel opened)
    {
        if (!opened.IsOpen) return;
        foreach (var other in new[] { _panel, _powerPanel, _fansPanel, _gpuPanel })
            if (other != opened && other.IsOpen && (opened.Tall + other.Tall > _dash.ClientSize.Height || (opened != _gpuPanel && other != _gpuPanel))) other.Toggle(false, false);
    }

    /// <summary>The 3D test draws in its own process, so that a graphics crash stays there. Its window is kept in the drawer's place.</summary>
    void StartGpu()
    {
        GpuStopped = false;
        var test = _gpuTest = new GpuTest(_gpu.SelectedIndex - 1, Log);
        test.Ready += () => _ui.Post(_ => { if (_gpuTest == test) _gpuPanel.Host(test.Place); }, null);
        test.Ended += () => _ui.Post(_ => { if (_gpuTest == test) { GpuStopped = true; _gpuPanel.Host(null); _gpuMenu.Invalidate(); } }, null);
    }
    void ShowHistory()
    {
        Owner = _dash; // keeps it in front of the dashboard
        Show();
        if (WindowState == FormWindowState.Minimized) WindowState = FormWindowState.Normal;
        TopMost = _dash.TopMost; // a pinned dashboard would otherwise cover it
        BringToFront();
        Activate();
    }
    /// <summary>The other windows follow the dashboard's pin, so none of them can fall behind it.</summary>
    public void Pin(bool on) { _dash.TopMost = _panel.TopMost = _powerPanel.TopMost = _fansPanel.TopMost = _gpuPanel.TopMost = TopMost = on; _gpuPanel.Place(); }

    static NumericUpDown Num(int min, int max, int val, int inc = 1) => new()
    { Minimum = min, Maximum = max, Value = val, Increment = inc, Width = 90, BackColor = Theme.Surface, ForeColor = Theme.Ink, BorderStyle = BorderStyle.FixedSingle };

    public MainForm()
    {
        Text = "PC Load Letter: history";
        Icon = Ui.AppIcon;
        _ui = SynchronizationContext.Current ?? new WindowsFormsSynchronizationContext();
        _sensors = new SensorClient(SensorLog, KeepDriverFile);
        AutoScaleMode = AutoScaleMode.Dpi;
        AutoScaleDimensions = new SizeF(96, 96);
        Font = new Font("Segoe UI", 11f);
        ClientSize = new Size(1180, 740);
        MinimumSize = new Size(860, 560);
        BackColor = Theme.Page;
        ForeColor = Theme.Ink;
        StartPosition = FormStartPosition.CenterScreen;

        Func<Color> first = () => Theme.LineA, second = () => Theme.LineB;
        _cpu = new Graph("CPU usage", "%", _data, 300, new Series("CPU", first, s => s.Cpu));
        _mem = new Graph("Memory usage", "%", _data, 300, new Series("Memory", first, s => s.Mem));
        _temp = new Graph("Temperature", "°C", _data, 300, new Series("CPU", first, s => s.CpuTemp), new Series("GPU", second, s => s.GpuTemp));

        var graphs = new TableLayoutPanel { Dock = DockStyle.Fill, RowCount = 3, ColumnCount = 1, Padding = new Padding(12, 12, 12, 4) };
        foreach (var gr in new[] { _cpu, _mem, _temp }) { graphs.RowStyles.Add(new RowStyle(SizeType.Percent, 33.3f)); graphs.Controls.Add(gr); }

        static TableLayoutPanel Column(int left)
        {
            var t = new TableLayoutPanel { Width = 390, ColumnCount = 2, Padding = new Padding(left, 12, 12, 12) };
            t.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            t.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            return t;
        }
        var settings = Column(12);
        settings.AutoScroll = true;
        var side = settings; // where Row and Wide put things
        void Row(string label, Control c)
        {
            side.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            side.Controls.Add(new Label { Text = label, AutoSize = true, Anchor = AnchorStyles.Left });
            side.Controls.Add(c);
        }
        void Wide(Control c, bool fill = false)
        {
            side.RowStyles.Add(fill ? new RowStyle(SizeType.Percent, 100) : new RowStyle(SizeType.AutoSize));
            side.Controls.Add(c);
            side.SetColumnSpan(c, 2);
        }
        foreach (var skin in Skin.All) _skin.Items.Add(skin.Name);
        _skin.SelectedIndex = Array.IndexOf(Skin.All, Theme.Now);
        Row("Skin", _skin);
        _gpu.Items.Add("Off");
        foreach (var l in GpuLevel.All) _gpu.Items.Add(l.Name);
        _gpu.SelectedIndex = 1; // Moderate
        Row("3D GPU test", _gpu);
        _cpuLevel.Items.Add("Off");
        foreach (var l in CpuLevel.All) _cpuLevel.Items.Add(l.Name);
        _cpuLevel.SelectedIndex = 1; // Moderate
        Row("CPU test", _cpuLevel);
        _ssd.Items.Add("Off");
        foreach (var l in DriveLevel.All) _ssd.Items.Add(l.Name);
        _ssd.SelectedIndex = 0; // off unless asked for: the test writes to the drive, which wears it
        Row("SSD test (Windows drive)", _ssd);
        _memory.Items.AddRange(["Off", "On"]);
        _memory.SelectedIndex = 1;
        Row("Memory test", _memory);
        _vram.Items.AddRange(["Off", "On"]);
        _vram.SelectedIndex = 0; // off unless asked for
        Row("Video memory test", _vram);
        _vram.SelectedIndexChanged += (_, _) => { if (VramOn != _vram.SelectedIndex > 0) VramOn = _vram.SelectedIndex > 0; };
        _ssd.SelectedIndexChanged += (_, _) => { SsdChosen(_ssd.SelectedIndex); _dash?.Refreshed(); };
        Row("Memory to test (% of free)", _ram);
        Row("Run for (minutes)", _minutes);
        Row("Stop if CPU hits (°C)", _cpuLimit);
        Row("Stop if GPU hits (°C)", _gpuLimit);
        Wide(_driver);
        var buttons = new FlowLayoutPanel { AutoSize = true, Margin = new Padding(0) };
        buttons.Controls.Add(_install);
        buttons.Controls.Add(_remove);
        Wide(buttons);
        _install.Click += (_, _) => InstallCpuDriver();
        _remove.Click += (_, _) => RemoveCpuDriver();
        _keep.Checked = File.Exists(KeepDriverFile);
        _keep.CheckedChanged += (_, _) =>
        {
            try { if (_keep.Checked) { Directory.CreateDirectory(DataDir); File.WriteAllText(KeepDriverFile, ""); } else File.Delete(KeepDriverFile); }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { Log("Could not save that setting: " + e.Message); }
            ShowDriver();
        };
        Wide(_keep);
        _look.Checked = _updates.AtOpening;
        _look.CheckedChanged += (_, _) =>
        {
            try { _updates.AtOpening = _look.Checked; }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { Log("Could not save that setting: " + e.Message); }
        };
        _check.Click += async (_, _) => { if (_updates.Newer is null) await CheckForUpdates(); else OfferUpdate(); };
        Wide(_look);
        Wide(_news);
        Wide(_check);
        var more = new FlowLayoutPanel { AutoSize = true, MaximumSize = new Size(362, 0), Margin = new Padding(0, 4, 0, 0) };
        more.Controls.Add(Link("History charts", ShowHistory));
        more.Controls.Add(Link("Export Specs", ExportSpecs));
        more.Controls.Add(Link("Logs", OpenLogs));
        more.SetFlowBreak(more.Controls[^1], true);   // About and Credits stay together on the second line
        more.Controls.Add(Link("About PC Load Letter", () => About.Open(_dash!)));
        more.Controls.Add(Link("Credits", () => Credits.Open(_dash!)));
        Wide(more);

        side = Column(4);
        side.Dock = DockStyle.Right;
        Wide(_go);
        Wide(_status);
        Wide(_log, true);
        var links = new FlowLayoutPanel { AutoSize = true, Dock = DockStyle.Fill, Margin = new Padding(0) };
        links.Controls.Add(Link("Logs", OpenLogs));
        Wide(links);

        Controls.Add(graphs);
        Controls.Add(side);

        _ = Handle; // timers and logging need it even while this window is hidden
        _go.Click += (_, _) => Toggle();
        _timer.Tick += (_, _) => Tick();
        _timer.Start();
        _log.ScrollBars = ScrollBars.Vertical;
        _dash = new Dashboard(this);
        _gpuMenu = new GpuMenu(this);
        _panel = new SidePanel(_dash, "SETTINGS", settings, 0);
        _powerMenu = new PowerMenu(this);
        _powerPanel = new SidePanel(_dash, "POWER", _powerMenu, 1);
        _fansMenu = new FansMenu(this);
        _fansPanel = new SidePanel(_dash, "FANS", _fansMenu, 2);
        _gpuPanel = new SidePanel(_dash, "3D TEST", _gpuMenu, 3, low: true);
        _fansPanel.Changed += () => { MakeRoom(_fansPanel); _fansMenu.Invalidate(); _dash.Refreshed(); };
        _powerPanel.Changed += () => { MakeRoom(_powerPanel); _powerMenu.Invalidate(); _dash.Refreshed(); };
        _panel.Changed += () => { ShowDriver(); MakeRoom(_panel); _dash.Refreshed(); };
        _gpuPanel.Changed += () => { MakeRoom(_gpuPanel); _dash.Refreshed(); };
        _gpu.SelectedIndexChanged += (_, _) => _gpuMenu.Invalidate();
        ApplySkin();
        ApplyLanguage();
        Lang.Changed += ApplyLanguage;
        _skin.SelectedIndexChanged += (_, _) =>
        {
            try { Theme.Use(Skin.All[_skin.SelectedIndex]); }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { Log("Could not save the skin: " + e.Message); }
            ApplySkin();
            Lang.Follow(Skin.All[_skin.SelectedIndex]);
        };
        _dash.Shown += (_, _) =>
        {
            _sensors.Start();
            Task.Run(() => MemorySpeed = SystemStats.MemorySpeed());
            _agents.Start();
            LookForPowerDown();
            Log("Ready. Nothing is running; press START when you are.");
            _ = Updates.CleanUp();
            if (_updates.AtOpening) _ = CheckForUpdates();
        };
        FormClosing += (_, e) => { if (e.CloseReason == CloseReason.UserClosing) { e.Cancel = true; Hide(); } }; // the app lives in the dashboard
        _dash.FormClosing += (_, e) =>
        {
            _closing = true;
            PowerNote.Clear(); // the PC may be on its way down, but because someone asked for it
            if (_run is null) { _sensors.Dispose(); _agents.Dispose(); return; }
            e.Cancel = true; // shut the test down first; it closes the window when done
            Stop("Window closed");
        };
    }

    readonly Dictionary<Control, (string English, string Shown)> _words = [];
    readonly Dictionary<Control, Font> _plain = []; // the controls' own fonts while the dots are on

    /// <summary>Puts the chosen language on this window's and the settings drawer's controls; what is drawn follows by itself.</summary>
    void ApplyLanguage()
    {
        void Say(Control c)
        {
            if (c is Label or Button or CheckBox && c != _driver && c != _news && c != _check && c.Text != "")
            {
                var english = _words.TryGetValue(c, out var w) && w.Shown == c.Text ? w.English : c.Text;
                _words[c] = (english, Lang.T(english));
                c.Text = Lang.T(english);
                c.RightToLeft = Lang.Arabic(c.Text) ? RightToLeft.Yes : RightToLeft.No;
            }
            if (c is ComboBox list && list != _skin)
            {
                if (!list.FormattingEnabled) { list.FormattingEnabled = true; list.Format += (_, e) => e.Value = Lang.T(e.ListItem as string ?? ""); }
                list.FormatString = Lang.Code; // a change makes it ask for its texts again
            }
            if (c is Label or ButtonBase or ComboBox or TextBox && c != _skin) // Windows' own controls cannot draw the dots with their own font
            {
                if (Lang.InDots) { if (_plain.TryAdd(c, c.Font)) c.Font = Lang.ForControl(c.Font); }
                else if (_plain.Remove(c, out var plain)) c.Font = plain;
            }
            foreach (Control inner in c.Controls) Say(inner);
        }
        Text = Lang.T("PC Load Letter: history");
        Say(this);
        Say(_panel);
        ShowDriver();
        ShowUpdate();
        _gpuTest?.Speak();
        foreach (var p in new[] { _panel, _powerPanel, _fansPanel, _gpuPanel }) p.Invalidate(true);
        _dash.Refreshed();
        Invalidate(true);
    }

    static LinkLabel Link(string text, Action click)
    {
        var l = new LinkLabel { Text = text, AutoSize = true, LinkColor = Theme.Muted, ActiveLinkColor = Theme.Ink };
        l.LinkClicked += (_, _) => { try { click(); } catch (Exception e) { MessageBox.Show(e.Message); } };
        return l;
    }

    void Log(string msg) => _ui.Post(_ =>
    {
        var now = DateTime.Now;
        var line = $"{now:HH:mm:ss}  {msg}{Environment.NewLine}";
        if (_log.TextLength > 60000) _log.Text = _log.Text[^30000..];
        if (!_log.IsDisposed) _log.AppendText($"{now:HH:mm:ss}  {Lang.T(msg)}{Environment.NewLine}");
        _dash?.AddLog(now, msg);
        try { _text?.Write(line); } catch (IOException) { _text = null; }
    }, null);

    void Tick()
    {
        var mem = SystemStats.Memory();
        var t = _sensors.Latest;
        var (ghz, disk, read, write) = _stats.Counters();
        var space = SystemStats.DriveSpace();
        long errors = Errors, fresh = Math.Max(0, errors - _lastErrors);
        _lastErrors = errors;
        TakePowers(t);
        TakeDisks();
        var s = new Sample(DateTime.Now, _stats.CpuPercent(), mem.Percent, t.Cpu, t.Gpu)
        {
            CpuGhz = ghz, Disk = disk, ReadMb = read, WriteMb = write, DriveTemp = t.DriveTemp, DriveHealth = t.DriveHealth ?? "", DriveLife = t.DriveLife, RamTemp = t.RamTemp, Vram = t.Vram, Volts12 = Rail(12)?.Stat.Now, Volts5 = Rail(5)?.Stat.Now, Volts3 = Rail(3.3)?.Stat.Now, PcWatts = WholePc?.Stat.Now, GpuMhz = t.GpuMhz, GpuLoad = t.GpuLoad, GpuWatts = t.GpuWatts, CpuWatts = t.CpuWatts, Fps = _gpuTest?.Fps, NewErrors = fresh,
            MemUsedGb = mem.UsedGb, MemTotalGb = mem.TotalGb, DriveUsedGb = space.UsedGb, DriveTotalGb = space.TotalGb,
        };
        foreach (var (name, value) in t.Temps)
        {
            if (_temps.Find(x => x.Name == name) is not { } st) _temps.Add(st = new Stat(name, "°C", _ => null));
            st.Add(value);
        }
        if (_panel.IsOpen && !InstallingDriver) ShowDriver();
        NeedsCpuDriver = s.CpuTemp is null && _sensors.Answered && !CpuDriver.Installed;
        foreach (var w in Workers) w.Update(_test);
        if (_run is { IsCancellationRequested: false }) Track(s);
        else if (Stats.Count == 0) foreach (var st in _sinceOpened) st.Add(st.Get(s));
        _dash.Show(s, _agents.Latest);
        _gpuTest?.Send(s);
        _data.Add(s);
        if (_data.Count > 1200) _data.RemoveRange(0, _data.Count - 900);

        _mem.Detail = $"{mem.UsedGb:0.0} of {mem.TotalGb:0.0} GB";
        _temp.Detail = _sensors.Status == "OK" ? "" : _sensors.Status;
        foreach (var g in new[] { _cpu, _mem, _temp }) g.Invalidate();

        if (_run is null || _run.IsCancellationRequested) return;
        try
        {
            _csv?.WriteLine(string.Create(CultureInfo.InvariantCulture,
                $"{s.Time:yyyy-MM-dd HH:mm:ss},{s.Cpu:0.0},{s.Mem:0.0},{mem.UsedGb:0.00},{s.CpuTemp:0.0},{s.GpuTemp:0.0},{s.CpuGhz:0.00},{s.GpuMhz:0},{s.GpuLoad:0},{s.GpuWatts:0},{s.Disk:0},{s.Fps:0.0},{s.CpuWatts:0},{Errors},{s.ReadMb:0.0},{s.WriteMb:0.0},{s.DriveTemp:0},{s.RamTemp:0},{s.Volts12:0.00},{s.Volts5:0.00},{s.Volts3:0.00},{s.PcWatts:0},{s.Vram?.Percent:0},{s.Vram?.Temp:0}"));
        }
        catch (IOException e) { Log("Logging stopped: " + e.Message); _csv = null; }

        var gpuSlow = Nvml.Throttled();
        var tooHot = Heat.Tick(s, CpuLimit, CpuAmber, GpuLimit, GpuAmber, t.CpuThrottled, gpuSlow, CpuChoice > 0 && Steady(t.CpuThrottled), _gpuTest?.Fps > 0 && Steady(gpuSlow), _driveTest != null, HaltOnError, Log);
        if (tooHot != "") Stop(tooHot);
        else if (TimeUp) Stop("");
        else _status.Text = Lang.T($"Running, {Errors} errors, {Span(_ends - DateTime.Now)} left");
    }

    void Stop(string why)
    {
        if (_run is null || _run.IsCancellationRequested) return;
        _why = why;
        Log(why == "" ? "Time is up" : why);
        _status.Text = Lang.T("Stopping...");
        _go.Enabled = false;
        _run.Cancel();
    }

    async Task RunAsync()
    {
        if (CpuChoice <= 0 && GpuChoice <= 0 && SsdChoice <= 0 && !MemoryOn && !VramOn)
        {
            Verdict = "Nothing selected to test";
            Log("Not started: everything is off. Turn on Memory, CPU, 3D GPU or SSD first.");
            return;
        }
        if (PowerOn && CpuChoice <= 0 && GpuChoice <= 0)
        {
            Verdict = "The power test needs the CPU or 3D test";
            Log("Not started: the power swing test needs the CPU test or the 3D test, better both. Turn one of them on.");
            return;
        }
        if (SsdChoice > 0 && DriveTest.Fit(DriveLevel.All[SsdChoice - 1]) < 1)
        {
            Verdict = "Not enough free space for the SSD test";
            Log("Not started: the SSD test needs at least 11 GB free on the Windows drive. Free some space or set SSD to Off.");
            return;
        }
        _panel.Toggle(false);
        var run = _run = new CancellationTokenSource();
        (_started, _windowsErrors, _gpuErrors, _done, _why, Verdict, Failed) = (DateTime.Now, 0, 0, default, "", "", false);
        Elapsed = TimeSpan.Zero;
        Totals = "";
        foreach (var a in new Array[] { _checked, _windowsFound }) Array.Clear(a);
        Heat.Reset();
        ResetExtras();
        (_chosen[0], _chosen[1], _chosen[2], _chosen[3]) = (CpuChoice > 0, MemoryOn, GpuChoice > 0, SsdChoice > 0);
        _seenEvents.Clear();
        foreach (var w in Workers) w.Reset();
        Stats = NewStats();
        _powers.Clear(); // lowest and highest of this run
        SetThreadExecutionState(0x80000003); // keep the PC and screen awake during the test
        _ends = _started.AddMinutes((double)_minutes.Value);
        _go.Text = Lang.T("Stop");
        SetInputs(false);
        string? csvPath = null;
        try
        {
            try
            {
                Directory.CreateDirectory(LogDir);
                csvPath = Path.Combine(LogDir, $"run_{_started:yyyy-MM-dd_HH-mm-ss}.csv");
                _text = new StreamWriter(Path.ChangeExtension(csvPath, ".log")) { AutoFlush = true };
                _csv = new StreamWriter(csvPath) { AutoFlush = true };
                _csv.WriteLine("time,cpu_percent,memory_percent,memory_used_gb,cpu_temp_c,gpu_temp_c,cpu_ghz,gpu_mhz,gpu_load_percent,gpu_watts,disk_busy_percent,fps,cpu_watts,errors,drive_read_mb_s,drive_write_mb_s,drive_temp_c,ram_temp_c,rail_12v,rail_5v,rail_3v3,pc_watts,vram_percent,vram_temp_c");
            }
            catch (Exception e) { csvPath = null; Log("No log file: " + e.Message); }

            Log($"PC Load Letter {Application.ProductVersion} on {Environment.MachineName}");
            Log($"Levels: CPU {_cpuLevel.SelectedItem}, memory {_memory.SelectedItem}, 3D GPU {_gpu.SelectedItem}, SSD {_ssd.SelectedItem}, for {Span(TimeSpan.FromMinutes((double)_minutes.Value))}");
            Log($"STARTED for {Span(TimeSpan.FromMinutes((double)_minutes.Value))}. Stops at CPU {CpuLimit:0}°C, GPU {GpuLimit:0}°C{(HaltOnError ? " or on the first error" : "; errors are counted, not stopped on")}.");
            var cpu = _cpuLevel.SelectedIndex > 0 ? PowerOn ? CpuLevel.Swing : CpuLevel.All[_cpuLevel.SelectedIndex - 1] : null;
            if (VramOn || PowerOn) Log($"Also on: {string.Join(", ", new[] { VramOn ? "video memory test" : "", PowerOn ? "power swing test" : "" }.Where(x => x != ""))}");
            int ram = MemoryOn ? (int)_ram.Value : 0;
            _test = await Task.Run(() => new StressTest(cpu, ram, Log));
            if (_sensors.Latest.Cpu is null)
                Log(_sensors.Latest.Gpu is null ? "No temperature readings: heat cutoff is OFF" : "No CPU temperature: heat cutoff only watches the GPU");

            if (_gpu.SelectedIndex > 0)
            {
                try { StartGpu(); _gpuMenu.Invalidate(); _gpuPanel.Toggle(true, false); }
                catch (Exception e) { Log("3D test did not start: " + e.Message); }
            }
            if (_ssd.SelectedIndex > 0)
            {
                var level = DriveLevel.All[_ssd.SelectedIndex - 1];
                try { _driveTest = await Task.Run(() => new DriveTest(level, Log)); }
                catch (Exception e) { Log("SSD test did not start: " + e.Message); }
            }

            await StartExtras(csvPath is null ? "" : Path.ChangeExtension(csvPath, ".log"), run.Token);
            await Task.Delay(Timeout.Infinite, run.Token);
        }
        catch (OperationCanceledException) { }
        catch (Exception e) { Log("Error: " + e.Message); }
        finally
        {
            await EndExtras();
            if (_gpuTest is { } gt)
            {
                _gpuTest = null;
                _gpuPanel.Host(null);
                if (!_closing) _gpuPanel.Toggle(false, false);
                _gpuErrors = Math.Max(_gpuErrors, gt.Errors);
                await Task.Run(gt.Dispose);
            }
            if (_test is { } test)
            {
                var drive = _driveTest;
                await Task.Run(() => { test.Dispose(); drive?.Dispose(); });
                _done = (test.CpuErrors, test.MemoryErrors, drive?.Errors ?? 0);
                Totals = TotalsText(test, drive) + _extraTotals;
                NoteChecked(test, drive);
                _driveTest = null;
                if (drive != null) Log("SSD test file removed");
                _test = null;
                Log("Memory released");
            }
            _csv?.Dispose();
            _csv = null;
            await CheckWindows();
            Summarize(csvPath);
            SetThreadExecutionState(0x80000000);
            run.Dispose();
            _run = null;
            _go.Text = Lang.T("Start");
            _go.Enabled = true;
            SetInputs(true);
            _gpuMenu.Invalidate();
            if (_closing) _ui.Post(_ => _dash.Close(), null); // after the log lines above are written
        }
    }

    void Track(Sample s)
    {
        Elapsed = DateTime.Now - _started;
        foreach (var st in Stats) st.Add(st.Get(s));
        if (_test is { } t) Totals = TotalsText(t, _driveTest) + _extraTotals;
        NoteChecked(_test, _driveTest);
        if (_gpuTest is { } g) _gpuErrors = Math.Max(_gpuErrors, g.Errors);
        TrackExtras();
        if ((int)Elapsed.TotalSeconds % 15 == 14) _ = CheckWindows();
        if (HaltOnError && Errors > 0) { Stop("HALTED: an error was found"); return; }
        // A heartbeat, so the log alone tells the story
        if ((int)Elapsed.TotalSeconds % 30 == 29)
            Log($"Status: CPU {s.Cpu:0}% {Show(s.CpuTemp, "°C")}, GPU {Show(s.GpuLoad, "%")} {Show(s.GpuTemp, "°C")}, memory {s.Mem:0}%, {Errors} errors");
    }

    static string Show(double? v, string unit) => v is { } x ? $"{x:0}{unit}" : "--";

    static string TotalsText(StressTest t, DriveTest? d) => $"{t.CpuChecks:N0} CPU checks, {t.MemoryTestedGb:N0} GB memory traffic, {t.Passes} full passes"
        + (d is null ? "" : $", SSD {d.WrittenGb:0.0} GB written and {d.CheckedGb:0.0} GB checked");

    async Task CheckWindows()
    {
        var from = _started;
        if (await Task.Run(() => HardwareErrors.Since(from)) is not { } found || from != _started) return;
        foreach (var (id, text, part) in found)
            if (_seenEvents.Add(id)) { if (part >= 0) _windowsFound[part]++; else _windowsErrors++; Log("WINDOWS ERROR: " + text); }
    }

    void Summarize(string? csvPath)
    {
        Heat.End();
        long errors = Errors;
        Failed = errors > 0;
        Verdict = Failed ? $"FAIL{(_why.StartsWith("HALTED") ? ", halted" : "")}: {errors} error{(errors == 1 ? "" : "s")}" : Heat.Red ? $"HEAT: {Heat.Line}" : _why == "" ? Word == "INCOMPLETE" ? "INCOMPLETE: no errors, but not tested: " + string.Join(", ", Parts.Where(n => PartState(n) == "NOT RUN").Select(n => PartNames[n])) : "STABLE: no errors" : "Stopped early, no errors";
        Log($"{Verdict}. Ran {Span(Elapsed)}. {Totals}");
        Log($"Result: {Word}. " + string.Join(", ", Parts.Select(n => $"{PartNames[n]} {PartState(n)}")));
        foreach (var line in Heat.Summary()) Log(line);
        foreach (var st in Stats.Where(x => x.Count > 0)) Log($"  {st.Name}: average {st.Format(st.Average)}, lowest {st.Format(st.Min)}, highest {st.Format(st.Max)}");
        foreach (var (of, st) in Fans.Where(f => f.Stat.Count > 0)) Log($"  {(of == "Motherboard" || st.Name.StartsWith("GPU") ? "" : of + " ")}{st.Name} speed: average {st.Format(st.Average)}, lowest {st.Format(st.Min)}, highest {st.Format(st.Max)}");
        if (csvPath != null) Log("Saved " + Path.GetFileName(csvPath) + " and .log");
        _status.Text = Lang.T(Verdict);
        _ui.Post(_ => { _text?.Dispose(); _text = null; }, null); // after the lines above are written
    }

    void SetInputs(bool on) { foreach (var c in new Control[] { _memory, _vram, _cpuLevel, _ssd, _ram, _minutes, _gpu }) c.Enabled = on; ShowUpdate(); }
}
