using System.Diagnostics;
using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Platform.Storage;
using Avalonia.Threading;
using Point = System.Drawing.Point;
using Size = System.Drawing.Size;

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
    /// <summary>What the Mac's drive says about itself (SMART): GOOD, CAUTION, BAD or UNKNOWN; empty until it has been read.</summary>
    public string DriveHealth { get; init; } = "";
    public int? DriveLife { get; init; }
    public double? RamTemp { get; init; }
    public VramInfo? Vram { get; init; }
    /// <summary>The whole Mac, as its own controller measures it.</summary>
    public double? MacWatts { get; init; }
    public double? Battery { get; init; }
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

/// <summary>One CPU stress worker. There is one for each core or thread; macOS decides which one it runs on.</summary>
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

/// <summary>One voltage, current, power or fan speed sensor, with its lowest and highest so far.</summary>
public sealed record PowerReading(string Group, Stat Stat);

/// <summary>The app itself: the window, the readings and the test. The dashboard and the drawers show what is in here.</summary>
public sealed partial class MainForm
{
    // Apple's own places for these. The Documents folder would do too, but macOS asks for permission before an app may use it.
    static readonly string LogDir = Mac.Os == "Linux" ? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "PC Load Letter", "Logs") : Mac.Is ? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Library", "Logs", "PC Load Letter") : Path.Combine(Path.GetTempPath(), "PC Load Letter logs");

    readonly List<Sample> _data = [];
    readonly SensorClient _sensors;
    readonly AgentGlass _agents = new();
    readonly System.Windows.Forms.Timer _timer = new() { Interval = 1000 };
    readonly Graph _cpu, _mem, _temp;
    readonly Dashboard _dash;
    readonly FansMenu _fansMenu;
    readonly GpuMenu _gpuMenu;
    readonly PowerMenu _powerMenu;
    readonly SettingsMenu _settings;
    readonly Drawer _panel, _powerPanel, _fansPanel, _gpuPanel;
    bool _exporting;
    readonly List<PowerReading> _powers = [];
    public IReadOnlyList<PowerReading> Powers => _powers;
    public List<PowerReading> Fans => _powers.Where(p => p.Stat.Unit == "RPM").ToList();
    public Sample? Last => _data.Count > 0 ? _data[^1] : null;

    public PowerReading? WholeMac => _powers.Find(p => p.Stat is { Unit: "W", Now: not null } && p.Group == "Whole " + Mac.Pc);
    public Battery? Battery { get; private set; }

    void TakePowers(Readings t)
    {
        foreach (var p in _powers) if (!t.Powers.Any(n => n.Group == p.Group && n.Name == p.Stat.Name && n.Unit == p.Stat.Unit)) p.Stat.Add(null);
        foreach (var n in t.Powers)
        {
            if (_powers.Find(p => p.Group == n.Group && p.Stat.Name == n.Name && p.Stat.Unit == n.Unit) is not { } known) _powers.Add(known = new(n.Group, new Stat(n.Name, n.Unit, _ => null)));
            known.Stat.Add(n.Value);
        }
        if (_powerPanel.IsOpen) _powerMenu.Invalidate();
        if (_fansPanel.IsOpen) _fansMenu.Invalidate();
    }
    StressTest? _test;
    DriveTest? _driveTest;
    GpuTest? _gpuTest;
    CancellationTokenSource? _run;
    DateTime _started, _ends;
    int _macErrors, _gpuErrors;
    string _why = "";
    StreamWriter? _text;
    readonly HashSet<string> _seenEvents = [];
    IDisposable? _awake;
    StreamWriter? _csv;
    bool _closing;

    // What the dashboard can see and do.
    public Dashboard Dash => _dash;
    public GpuTest? Gpu => _gpuTest;
    public bool Running => _run != null;
    public TimeSpan Elapsed { get; private set; }

    public string Verdict { get; private set; } = "";
    public bool Failed { get; private set; }
    public long Errors => (_test?.CpuErrors ?? _done.Cpu) + (_test?.MemoryErrors ?? _done.Memory) + (_driveTest?.Errors ?? _done.Drive) + _macErrors + _macFound.Sum() + _gpuErrors + VramErrors;
    public string MemoryNow => _test?.MemoryNow ?? "";
    public bool SensorsStopped => _sensors.Stopped;
    public void StartSensors() => _sensors.Start();

    // ---- disks ----

    readonly List<DiskView> _disks = [];
    IReadOnlyList<DiskReport>? _taken;
    int _disk = -1; // the number of the one on screen
    public IReadOnlyList<DiskView> Disks => _disks;
    /// <summary>The disk on screen: the one macOS is on, until another is picked.</summary>
    public DiskView? Disk => _disks.Find(d => d.Now.Number == _disk) ?? _disks.Find(d => d.Now.System) ?? _disks.FirstOrDefault();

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
    readonly int[] _macFound = new int[6];
    /// <summary>What heat does to the test. The number is where chips that do not say so themselves can be expected to slow down.</summary>
    public readonly Heat Heat = new(Mac.Pc == "Mac" ? 95 : 88, Mac.Pc == "Mac" ? 95 : 80);

    public long PartErrors(int part) => _macFound[part] + part switch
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
    /// <summary>Speed where macOS gives it, otherwise the kind: Apple silicon Macs only say "LPDDR5".</summary>
    public string MemoryKind { get; private set; } = "--";
    public bool GpuRunning => _gpuTest?.Fps != null;
    public Worker[] Workers { get; } = Enumerable.Range(0, Environment.ProcessorCount).Select(i => new Worker(i)).ToArray();
    readonly List<Stat> _temps = [];

    static Stat[] NewStats() =>
    [
        new("CPU temp", "°C", x => x.CpuTemp), new("GPU temp", "°C", x => x.GpuTemp), new("CPU speed", "GHz", x => x.CpuGhz), new("GPU speed", "MHz", x => x.GpuMhz),
        new("CPU power", "W", x => x.CpuWatts), new("GPU power", "W", x => x.GpuWatts), new("Memory used", "%", x => x.Mem), new("3D frame rate", "FPS", x => x.Fps),
        new("CPU load", "%", x => x.Cpu), new("GPU load", "%", x => x.GpuLoad),
        new($"Whole {Mac.Pc} power", "W", x => x.MacWatts), new("Battery", "%", x => x.Battery),
        new("RAM temp", "°C", x => x.RamTemp),
        new("VRAM used", "%", x => x.Vram?.Percent), new("VRAM temp", "°C", x => x.Vram?.Temp),
        new("Drive temp", "°C", x => x.DriveTemp), new("Drive read", "MB/s", x => x.ReadMb), new("Drive write", "MB/s", x => x.WriteMb), new("Drive busy", "%", x => x.Disk),
    ];
    readonly Stat[] _sinceOpened = NewStats();
    /// <summary>Average, lowest and highest: since the app opened, or of the current or last run once there is one.</summary>
    public Stat Reading(string name) => (Stats.Count > 0 ? Stats : _sinceOpened).First(s => s.Name == name);
    public string ReadingSpan => Running ? "this run" : Stats.Count > 0 ? "last run" : "since opened";
    public bool HaltOnError { get; set; } = true;
    long _lastErrors;
    (long Cpu, long Memory, long Drive) _done;

    public bool MemoryOn { get; set; } = true;
    /// <summary>How much of the free memory to test, in percent.</summary>
    public int MemoryShare { get; set; } = 50;
    public int Minutes { get; set; } = 10;
    public bool CanToggle { get; private set; } = true;
    public TimeSpan Remaining => _ends > DateTime.Now ? _ends - DateTime.Now : TimeSpan.Zero;
    /// <summary>MacBooks normally run at 95 to 100°C under full load and look after themselves, so their limit is above that.</summary>
    /// <summary>The test stops at these. A Mac is made to run hotter than a PC.</summary>
    public double CpuLimit { get; set; } = Mac.Pc == "Mac" ? 105 : 95;
    public double GpuLimit { get; set; } = Mac.Pc == "Mac" ? 105 : 90;
    /// <summary>The warning starts at these.</summary>
    public double CpuAmber => Heat.AmberFrom(CpuLimit, Mac.Pc == "Mac" ? 100 : 90);
    public double GpuAmber => Heat.AmberFrom(GpuLimit, Mac.Pc == "Mac" ? 100 : 85);
    // 0 is off, then the levels in order
    int _ssdChoice;
    public int SsdChoice { get => _ssdChoice; set { _ssdChoice = value; SsdChosen(value); _settings.Invalidate(); } } // off unless asked for: the test writes to the drive, which wears it
    public int CpuChoice { get; set; } = 1;
    void ChoicesChanged() { _settings.Invalidate(); _powerMenu.Invalidate(); _dash.Refreshed(); }
    static string LowestRail() => ""; // these systems seldom say
    int _gpuChoice = 1;
    public int GpuChoice { get => _gpuChoice; set { _gpuChoice = value; _gpuMenu.Invalidate(); _settings.Invalidate(); } }
    public async void Toggle() { if (_run is null) await RunAsync(); else Stop("Stopped by you"); }
    public void OpenLogs() { try { Directory.CreateDirectory(LogDir); Mac.Open(LogDir); } catch (Exception e) { Log(e.Message); } }
    public async void ExportSpecs()
    {
        if (_exporting) return;
        _exporting = true;
        try
        {
            var start = await Window.StorageProvider.TryGetWellKnownFolderAsync(WellKnownFolder.Desktop);
            var to = await Window.StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions
            {
                Title = "Export Specs", SuggestedStartLocation = start, DefaultExtension = "txt", ShowOverwritePrompt = true,
                SuggestedFileName = $"{Mac.Pc} specs {Specs.Hostname()} {DateTime.Now:yyyy-MM-dd}.txt", FileTypeChoices = [new("Text file") { Patterns = ["*.txt"], AppleUniformTypeIdentifiers = ["public.plain-text"] }],
            });
            if (to is null) return;
            Log("Exporting specs...");
            string? current = Running ? Path.Combine(LogDir, $"run_{_started:yyyy-MM-dd_HH-mm-ss}.log") : null;
            string soFar = $"STILL RUNNING: {Word} after {Span(Elapsed)}, {Errors} errors";
            var text = await Task.Run(() => Specs.Build(LogDir, current, soFar, _disks.Select(d => d.Now).ToList()));
            await using (var s = await to.OpenWriteAsync())
            {
                if (s.CanSeek) s.SetLength(0);
                await using var w = new StreamWriter(s, new System.Text.UTF8Encoding(false));
                await w.WriteAsync(text);
            }
            Log("Specs exported to " + (to.TryGetLocalPath() ?? to.Name));
            if (Pinned) { Pin(false); _dash.Refreshed(); } // or the dashboard would cover the file
            if (to.TryGetLocalPath() is { } path) Mac.Open(path);
        }
        catch (Exception e) { Log("Export Specs failed: " + e.Message); }
        finally { _exporting = false; }
    }
    /// <summary>Hours do not start over after a day.</summary>
    public static string Span(TimeSpan t) => $"{(int)t.TotalHours}:{t:mm\\:ss}";
    public bool SettingsOpen => _panel.IsOpen;
    public void ToggleSettings() => Toggle(_panel);
    public bool GpuOpen => _gpuPanel.IsOpen;
    public void ToggleGpu() => Toggle(_gpuPanel);
    public bool PowerOpen => _powerPanel.IsOpen;
    public void TogglePower() => Toggle(_powerPanel);
    public bool FansOpen => _fansPanel.IsOpen;
    public void ToggleFans() => Toggle(_fansPanel);
    /// <summary>The 3D test should be running but is not.</summary>
    public bool GpuStopped { get; private set; }
    static readonly string[] Levels = ["Off", "Moderate", "High", "Max"];

    /// <summary>The 3D test draws in its own process, so that a graphics crash stays there. The drawer shows the pictures it hands over.</summary>
    void StartGpu()
    {
        GpuStopped = false;
        var test = _gpuTest = new GpuTest(GpuChoice - 1, Log);
        test.Ended += () => Dispatcher.UIThread.Post(() => { if (_gpuTest == test) { GpuStopped = true; _gpuMenu.Invalidate(); } });
    }

    public void UseSkin(Skin skin)
    {
        try { Theme.Use(skin); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { Log("Could not save the skin: " + e.Message); }
        _stage.Back = Theme.Page;
        foreach (var d in _drawers) { d.Content.Invalidate(); d.Tab.Invalidate(); }
        _dash.SkinChanged();
        Lang.Follow(skin);
        ColorWindow(Window);
        if (_history != null) { ColorWindow(_history); _historyStage!.Back = Theme.Page; foreach (var g in new[] { _cpu, _mem, _temp }) { g.BackColor = Theme.Surface; g.Invalidate(); } }
        if (_credits != null) { ColorWindow(_credits); ((Stage)_credits.Content!).Refresh(); }
    }

    static void ColorWindow(Window w)
    {
        w.RequestedThemeVariant = Theme.Chosen.Dark ? Avalonia.Styling.ThemeVariant.Dark : Avalonia.Styling.ThemeVariant.Light; // the title bar
        w.Background = new Avalonia.Media.SolidColorBrush(Avalonia.Media.Color.FromRgb(Theme.Page.R, Theme.Page.G, Theme.Page.B));
    }

    // ---- the window ----

    /// <summary>One window: the dashboard, the tabs on its right edge, and, where the screen has room, the open drawer beside them.</summary>
    public Window Window { get; }
    readonly Stage _stage = new();
    readonly Drawer[] _drawers;
    Window? _history, _credits;
    Stage? _historyStage;
    int _dashWide; // in pixels
    int _beside; // how much wider than the dashboard and its tabs the window was made for the open drawers
    int? _waitFor; // the width the window has been asked to take
    (int Full, int Beside) _late; // the same after giving up on it: on a busy computer it can still come
    double _opacity = 1;

    public bool Hidden => Window.WindowState == WindowState.Minimized || !Window.IsVisible;
    public bool Pinned { get; private set; }
    public void Pin(bool on) { Pinned = Window.Topmost = on; if (_history != null) _history.Topmost = on; if (_credits != null) _credits.Topmost = on; }

    public double Opacity
    {
        get => _opacity;
        set
        {
            _opacity = Math.Clamp(value, 0.4, 1);
            if (_opacity < 1 && Window.TransparencyLevelHint.Count == 0) Window.TransparencyLevelHint = [WindowTransparencyLevel.Transparent];
            if (_opacity < 1) Window.Background = Avalonia.Media.Brushes.Transparent; else ColorWindow(Window);
            _stage.Opacity = _opacity;
        }
    }

    float Px => _stage.Scale;
    int TabWide => (int)(30 * Px);

    void Toggle(Drawer d) => Toggle(d, !d.IsOpen);
    void Toggle(Drawer d, bool open)
    {
        if (d.IsOpen == open) return;
        d.IsOpen = open;
        if (open)
            // The drawers share one edge: where they do not all fit, opening one closes the others in its way
            foreach (var o in _drawers)
                if (o != d && o.IsOpen && (d.Low == o.Low || d.Height + o.Height > _dash.Height / _dash.K)) { o.IsOpen = false; o.Tab.Invalidate(); }
        d.Tab.Invalidate();
        d.Content.Invalidate();
        Fit();
        _dash.Refreshed();
    }

    /// <summary>Makes the window as wide as the open drawers need, if the screen has room to its right. The dashboard stays where it is.</summary>
    void Fit()
    {
        int widest = _drawers.Where(d => d.IsOpen).Select(d => d.Width).DefaultIfEmpty(0).Max(), want = (int)(widest * _dash.K), now = _stage.Pixels.Width;
        if (want > 0 && (Window.WindowState != WindowState.Normal || Window.Screens.ScreenFromWindow(Window) is not { } screen || Window.Position.X + _dashWide + TabWide + want > screen.WorkingArea.Right)) want = 0;
        if (want == _beside) { _stage.Relay(); return; }
        _beside = want;
        int full = _dashWide + TabWide + want;
        (_waitFor, _late) = (full, default);
        Window.Width = full / Px;
        // Normally the new size arrives at once and everything is put in its place then. If the window may not change, make do with what there is.
        DispatcherTimer.RunOnce(() => { if (_waitFor == full) { _waitFor = null; if (Math.Abs(_stage.Pixels.Width - full) > 4) (_late, _beside) = ((full, want), 0); _stage.Relay(); } }, TimeSpan.FromMilliseconds(250));
        _stage.Relay();
    }

    void Arrange(Size all)
    {
        if (_waitFor is { } w)
        {
            if (Math.Abs(all.Width - w) <= 4) _waitFor = null;
        }
        else if (_late.Full > 0 && Math.Abs(all.Width - _late.Full) <= 4) (_beside, _late) = (_late.Beside, default);
        if (_waitFor is null) _dashWide = Math.Max(100, all.Width - TabWide - _beside);
        _dash.Bounds = new(0, 0, _dashWide, all.Height);
        float k = _dash.K;
        int gap = (int)(3 * k), tall = (all.Height - gap * 3) / 4;
        for (int i = 0; i < _drawers.Length; i++)
        {
            var d = _drawers[i];
            d.Tab.Bounds = new(_dashWide, i * (tall + gap), TabWide, i == 3 ? all.Height - 3 * (tall + gap) : tall);
            var size = new Size((int)(d.Width * k), (int)(d.Height * k));
            // Beside the tabs, or, with no room there, over the dashboard's right-hand side
            d.Content.Bounds = new(new(_beside > 0 ? _dashWide + TabWide : _dashWide - size.Width, d.Low ? all.Height - size.Height : 0), size);
            d.Content.Visible = d.IsOpen;
        }
    }

    public void ShowHistory()
    {
        if (_history is null)
        {
            _historyStage = new Stage { Back = Theme.Page };
            _historyStage.Crashed += Crashed;
            var all = new[] { _cpu, _mem, _temp };
            foreach (var g in all) { g.BackColor = Theme.Surface; _historyStage.Add(g); }
            _historyStage.Arrange = s =>
            {
                int p = (int)(12 * _historyStage.Scale), h = (s.Height - p * 4) / 3;
                for (int i = 0; i < 3; i++) all[i].Bounds = new(p, p + i * (h + p), s.Width - p * 2, h);
            };
            _history = new Window { Title = "PC Load Letter: history", Width = 1000, Height = 640, MinWidth = 640, MinHeight = 420, Content = _historyStage, Topmost = Pinned, WindowStartupLocation = WindowStartupLocation.CenterOwner };
            ColorWindow(_history);
            _history.Closed += (_, _) => { _history = null; _historyStage = null; };
            _history.Show(Window);
        }
        _history.Activate();
    }

    public void ShowCredits()
    {
        if (_credits is null)
        {
            var stage = new Stage { Back = Theme.Page };
            stage.Crashed += Crashed;
            var view = stage.Add(new Credits());
            stage.Arrange = s => view.Bounds = new(0, 0, s.Width, s.Height);
            var room = Window.Screens.ScreenFromWindow(Window) is { } screen ? screen.WorkingArea.Height / screen.Scaling - 40 : 800;
            view.Columns = Credits.Needs(1).Height > room ? 2 : 1; // two columns instead of a scroll bar
            var size = Credits.Needs(view.Columns);
            _credits = new Window { Title = "PC Load Letter: credits", Width = size.Width, Height = Math.Min(size.Height, room), CanResize = false, Content = stage, Topmost = Pinned, WindowStartupLocation = WindowStartupLocation.CenterOwner };
            ColorWindow(_credits);
            _credits.KeyDown += (_, e) => { if (e.Key == Avalonia.Input.Key.Escape) _credits?.Close(); };
            _credits.Closed += (_, _) => _credits = null;
            _credits.Show(Window);
        }
        _credits.Activate();
    }

    public MainForm()
    {
        _sensors = new SensorClient(SensorLog);
        _dash = new Dashboard(this);
        _fansMenu = new FansMenu(this);
        _powerMenu = new PowerMenu(this);
        _gpuMenu = new GpuMenu(this);
        _settings = new SettingsMenu(this);
        Func<Color> first = () => Theme.LineA, second = () => Theme.LineB;
        _cpu = new Graph("CPU usage", "%", _data, 300, new Series("CPU", first, s => s.Cpu));
        _mem = new Graph("Memory usage", "%", _data, 300, new Series("Memory", first, s => s.Mem));
        _temp = new Graph("Temperature", "°C", _data, 300, new Series("CPU", first, s => s.CpuTemp), new Series("GPU", second, s => s.GpuTemp));

        _drawers =
        [
            _panel = new("SETTINGS", _settings, SettingsMenu.W, SettingsMenu.H), _powerPanel = new("POWER", _powerMenu, 320, 468),
            _fansPanel = new("FANS", _fansMenu, 320, 468), _gpuPanel = new("3D TEST", _gpuMenu, GpuMenu.ViewSize, GpuMenu.ViewSize + GpuMenu.HudSize, low: true),
        ];
        _stage.Back = Theme.Page;
        _stage.Crashed += Crashed;
        _stage.Arrange = Arrange;
        _stage.Add(_dash);
        foreach (var d in _drawers) { _stage.Add(d.Content).Visible = false; d.Tab = _stage.Add(new Tab(d, () => Toggle(d))); }

        Window = new Window { Title = "PC Load Letter", Content = _stage, MinWidth = 900, MinHeight = 560, WindowStartupLocation = WindowStartupLocation.Manual, TransparencyLevelHint = [] };
        ColorWindow(Window);
        // As large as fits, up to a comfortable size, and leaving room on the right for an open drawer if the screen is that wide
        if ((Window.Screens.Primary ?? Window.Screens.All.FirstOrDefault()) is { } p)
        {
            double s = p.Scaling, left = p.WorkingArea.X / s, top = p.WorkingArea.Y / s, wide = p.WorkingArea.Width / s, high = p.WorkingArea.Height / s;
            double bar = 32, h = Math.Min(990, high - bar), k = h / 925, w = Math.Min(1440, wide - 30), drawer = 420 * k + 2;
            if (wide - 30 - drawer >= 1360 * k) w = Math.Min(w, wide - 30 - drawer);
            (Window.Width, Window.Height) = (w + 30, h);
            double x = Math.Min((wide - w - 30) / 2, wide - w - 30 - drawer); // it never moves by itself, so start where a drawer fits beside it
            if (x < 0) x = (wide - w - 30) / 2;
            Window.Position = new PixelPoint((int)((left + x) * s), (int)((top + Math.Max(0, (high - bar - h) / 2)) * s));
        }
        else (Window.Width, Window.Height) = (1390, 900);
        Window.KeyDown += (_, e) => { if (e.Key == Avalonia.Input.Key.Escape && Array.FindLast(_drawers, d => d.IsOpen) is { } d) Toggle(d); };
        Lang.Changed += () => { _dash.Refreshed(); foreach (var d in _drawers) { d.Content.Invalidate(); d.Tab.Invalidate(); } };
        Window.ScalingChanged += (_, _) => { _dash.Refreshed(); foreach (var d in _drawers) { d.Content.Invalidate(); d.Tab.Invalidate(); } };
        _timer.Tick += (_, _) => { try { Tick(); } catch (Exception e) { Crashed(e); } };
        Window.Opened += (_, _) =>
        {
            _timer.Start();
            _sensors.Start();
            Task.Run(() => { var kind = Specs.MemoryKind(); Dispatcher.UIThread.Post(() => MemoryKind = kind); });
            _agents.Start();
            LookForPowerDown();
            if (Mac.Translated)
            {
                Verdict = "Please use the Apple silicon (M-series) version on this Mac";
                Log("This is the Intel version, running on an Apple silicon Mac through a translator. Tests and readings would not be right: download the Apple silicon version instead.");
            }
            Log("Ready. Nothing is running; press START when you are.");
        };
        Window.Closing += (_, e) =>
        {
            _closing = true;
            PowerNote.Clear(); // the PC may be on its way down, but because someone asked for it
            if (_run is null) { _sensors.Dispose(); _agents.Dispose(); return; }
            e.Cancel = true; // shut the test down first; it closes the window when done
            Stop("Window closed");
        };
    }

    void Log(string msg) => Dispatcher.UIThread.Post(() =>
    {
        var now = DateTime.Now;
        _dash.AddLog(now, msg);
        try { _text?.Write($"{now:HH:mm:ss}  {msg}{Environment.NewLine}"); } catch (IOException) { _text = null; }
    });

    void Tick()
    {
        var mem = Mac.Memory();
        var t = _sensors.Latest;
        var space = Mac.DriveSpace();
        long errors = Errors, fresh = Math.Max(0, errors - _lastErrors);
        _lastErrors = errors;
        TakePowers(t);
        TakeDisks();
        if (t.Battery != null) Battery = t.Battery;
        var own = _disks.Find(d => d.Now.System)?.Now;
        var s = new Sample(DateTime.Now, Mac.CpuPercent(), mem.Percent, t.Cpu, t.Gpu)
        {
            CpuGhz = t.CpuGhz, Disk = own?.Busy, ReadMb = own?.ReadMb, WriteMb = own?.WriteMb, DriveTemp = own?.Temp, DriveHealth = own?.Health ?? "", DriveLife = own?.Life, RamTemp = t.RamTemp, Vram = t.Vram, MacWatts = t.MacWatts, Battery = t.Battery?.Percent, GpuMhz = t.GpuMhz, GpuLoad = t.GpuLoad, GpuWatts = t.GpuWatts, CpuWatts = t.CpuWatts, Fps = _gpuTest?.Fps, NewErrors = fresh,
            MemUsedGb = mem.UsedGb, MemTotalGb = mem.TotalGb, DriveUsedGb = space.UsedGb, DriveTotalGb = space.TotalGb,
        };
        foreach (var gone in _temps.Where(x => t.Temps.All(n => n.Name != x.Name))) gone.Add(null);
        foreach (var (name, value) in t.Temps)
        {
            if (_temps.Find(x => x.Name == name) is not { } st) _temps.Add(st = new Stat(name, "°C", _ => null));
            st.Add(value);
        }
        foreach (var w in Workers) w.Update(_test);
        if (_run is { IsCancellationRequested: false }) Track(s);
        else if (Stats.Count == 0) foreach (var st in _sinceOpened) st.Add(st.Get(s));
        _dash.Show(s, _agents.Latest);
        if (_gpuPanel.IsOpen) _gpuMenu.Invalidate();
        _data.Add(s);
        if (_data.Count > 1200) _data.RemoveRange(0, _data.Count - 900);

        _mem.Detail = $"{mem.UsedGb:0.0} of {mem.TotalGb:0.0} GB";
        _temp.Detail = _sensors.Status == "OK" ? "" : _sensors.Status;
        foreach (var g in new[] { _cpu, _mem, _temp }) g.Invalidate();

        if (_run is null || _run.IsCancellationRequested) return;
        try
        {
            _csv?.WriteLine(string.Create(CultureInfo.InvariantCulture,
                $"{s.Time:yyyy-MM-dd HH:mm:ss},{s.Cpu:0.0},{s.Mem:0.0},{mem.UsedGb:0.00},{s.CpuTemp:0.0},{s.GpuTemp:0.0},{s.CpuGhz:0.00},{s.GpuMhz:0},{s.GpuLoad:0},{s.GpuWatts:0.0},{s.Disk:0},{s.Fps:0.0},{s.CpuWatts:0.0},{Errors},{s.ReadMb:0.0},{s.WriteMb:0.0},{s.DriveTemp:0},{s.RamTemp:0},{s.MacWatts:0.0},{s.Battery:0},{s.Vram?.Percent:0},{s.Vram?.Temp:0}"));
        }
        catch (IOException e) { Log("Logging stopped: " + e.Message); _csv = null; }

        var tooHot = Heat.Tick(s, CpuLimit, CpuAmber, GpuLimit, GpuAmber, t.CpuThrottled, t.GpuThrottled, CpuChoice > 0 && Steady(t.CpuThrottled), _gpuTest?.Fps > 0 && Steady(t.GpuThrottled), _driveTest != null, HaltOnError, Log);
        if (tooHot != "") Stop(tooHot);
        else if (TimeUp) Stop("");
    }

    void Stop(string why)
    {
        if (_run is null || _run.IsCancellationRequested) return;
        _why = why;
        Log(why == "" ? "Time is up" : why);
        CanToggle = false;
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
            Log($"Not started: the SSD test needs at least 11 GB free on this {Mac.Pc}. Free some space or set SSD to Off.");
            return;
        }
        Toggle(_panel, false);
        var run = _run = new CancellationTokenSource();
        (_started, _macErrors, _gpuErrors, _done, _why, Verdict, Failed) = (DateTime.Now, 0, 0, default, "", "", false);
        Elapsed = TimeSpan.Zero;
        Totals = "";
        foreach (var a in new Array[] { _checked, _macFound }) Array.Clear(a);
        Heat.Reset();
        ResetExtras();
        (_chosen[0], _chosen[1], _chosen[2], _chosen[3]) = (CpuChoice > 0, MemoryOn, GpuChoice > 0, SsdChoice > 0);
        _seenEvents.Clear();
        foreach (var w in Workers) w.Reset();
        Stats = NewStats();
        _powers.Clear(); // lowest and highest of this run
        _awake = Mac.Awake(); // keep the Mac and its screen on during the test
        _ends = _started.AddMinutes(Minutes);
        _settings.Invalidate();
        string? csvPath = null;
        try
        {
            try
            {
                Directory.CreateDirectory(LogDir);
                csvPath = Path.Combine(LogDir, $"run_{_started:yyyy-MM-dd_HH-mm-ss}.csv");
                _text = new StreamWriter(Path.ChangeExtension(csvPath, ".log")) { AutoFlush = true };
                _csv = new StreamWriter(csvPath) { AutoFlush = true };
                _csv.WriteLine("time,cpu_percent,memory_percent,memory_used_gb,cpu_temp_c,gpu_temp_c,cpu_ghz,gpu_mhz,gpu_load_percent,gpu_watts,disk_busy_percent,fps,cpu_watts,errors,drive_read_mb_s,drive_write_mb_s,drive_temp_c,ram_temp_c," + Mac.Pc.ToLowerInvariant() + "_watts,battery_percent,vram_percent,vram_temp_c");
            }
            catch (Exception e) { csvPath = null; Log("No log file: " + e.Message); }

            Log($"PC Load Letter {System.Windows.Forms.Application.ProductVersion} on {Specs.Hostname()}");
            Log($"{Mac.Chip}, {(Mac.Pc == "Mac" ? "macOS " : "")}{Mac.Version}");
            Log($"Levels: CPU {Levels[CpuChoice]}, memory {(MemoryOn ? "On" : "Off")}, 3D GPU {Levels[GpuChoice]}, SSD {Levels[SsdChoice]}, for {Span(TimeSpan.FromMinutes(Minutes))}");
            Log($"STARTED for {Span(TimeSpan.FromMinutes(Minutes))}. Stops at CPU {CpuLimit:0}°C, GPU {GpuLimit:0}°C{(HaltOnError ? " or on the first error" : "; errors are counted, not stopped on")}.");
            var cpu = CpuChoice > 0 ? PowerOn ? CpuLevel.Swing : CpuLevel.All[CpuChoice - 1] : null;
            if (VramOn || PowerOn) Log($"Also on: {string.Join(", ", new[] { VramOn ? "video memory test" : "", PowerOn ? "power swing test" : "" }.Where(x => x != ""))}");
            int ram = MemoryOn ? MemoryShare : 0;
            _test = await Task.Run(() => new StressTest(cpu, ram, Log));
            if (_sensors.Latest.Cpu is null)
                Log(_sensors.Latest.Gpu is null ? "No temperature readings: heat cutoff is OFF" : "No CPU temperature: heat cutoff only watches the GPU");

            if (GpuChoice > 0)
            {
                try { StartGpu(); Toggle(_gpuPanel, true); }
                catch (Exception e) { Log("3D test did not start: " + e.Message); }
            }
            if (SsdChoice > 0)
            {
                var level = DriveLevel.All[SsdChoice - 1];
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
                if (!_closing) Toggle(_gpuPanel, false);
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
            await CheckMac();
            Summarize(csvPath);
            _awake?.Dispose();
            _awake = null;
            run.Dispose();
            _run = null;
            CanToggle = true;
            _settings.Invalidate();
            _gpuMenu.Invalidate();
            _dash.Refreshed();
            if (_closing) Dispatcher.UIThread.Post(Window.Close); // after the log lines above are written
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
        if ((int)Elapsed.TotalSeconds % 15 == 14) _ = CheckMac();
        if (HaltOnError && Errors > 0) { Stop("HALTED: an error was found"); return; }
        // A heartbeat, so the log alone tells the story
        if ((int)Elapsed.TotalSeconds % 30 == 29)
            Log($"Status: CPU {s.Cpu:0}% {Show(s.CpuTemp, "°C")}, GPU {Show(s.GpuLoad, "%")} {Show(s.GpuTemp, "°C")}, memory {s.Mem:0}%, {Errors} errors");
    }

    static string Show(double? v, string unit) => v is { } x ? $"{x:0}{unit}" : "--";

    static string TotalsText(StressTest t, DriveTest? d) => $"{t.CpuChecks:N0} CPU checks, {t.MemoryTestedGb:N0} GB memory traffic, {t.Passes} full passes"
        + (d is null ? "" : $", SSD {d.WrittenGb:0.0} GB written and {d.CheckedGb:0.0} GB checked");

    async Task CheckMac()
    {
        var from = _started;
        if (await Task.Run(() => HardwareErrors.Since(from)) is not { } found || from != _started) return;
        foreach (var (id, text, part) in found)
            if (_seenEvents.Add(id)) { if (part >= 0) _macFound[part]++; else _macErrors++; Log(Mac.Os.ToUpperInvariant() + " ERROR: " + text); }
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
        foreach (var (_, st) in Fans.Where(f => f.Stat.Count > 0)) Log($"  {st.Name} speed: average {st.Format(st.Average)}, lowest {st.Format(st.Min)}, highest {st.Format(st.Max)}");
        if (csvPath != null) Log("Saved " + Path.GetFileName(csvPath) + " and .log");
        Dispatcher.UIThread.Post(() => { _text?.Dispose(); _text = null; }); // after the lines above are written
    }


}
