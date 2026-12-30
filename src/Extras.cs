namespace PCLoadMonitor;

/// <summary>What the Windows version and the Mac and Linux versions share of the app itself: the parts of the result, the video memory test and the power swing test.</summary>
public sealed partial class MainForm
{
    public const int Vram = 4, Psu = 5;
    /// <summary>What the test covers. A fault that the system records without naming the part counts for the computer as a whole.</summary>
    public static readonly string[] PartNames = ["CPU", "RAM", "GPU", "SSD", "VRAM", "PSU"];
    static readonly int[] Boxes = [0, 1, 2, Vram, 3], ShownAll = [0, 1, 2, Vram, 3, Psu];
    readonly bool[] _chosen = new bool[6], _checked = new bool[6];
    /// <summary>The parts of the result in the order they are shown. The power supply is only there when its test is.</summary>
    public int[] Parts => Down != null || (Stats.Count > 0 ? _chosen[Psu] : PowerOn) ? ShownAll : Boxes;

    VramTest? _vramTest;
    PowerSwing? _swing;
    long _vramErrors;
    string? _vramBad;
    int _jumps;
    public VramTest? VramTest => _vramTest;
    public PowerSwing? Swing => _swing is { Over: false } ? _swing : null;
    /// <summary>Where bad video memory was found in this run.</summary>
    public string? VramBad => _vramTest?.FirstBad ?? _vramBad;
    /// <summary>The graphics have no memory of their own, so there is nothing to test. Known once it was tried.</summary>
    public bool VramShared { get; private set; }

    /// <summary>The PC went down during the last power swing test. Shown from the start until the next run.</summary>
    public PowerDown? Down { get; private set; }
    void LookForPowerDown() { if ((Down = PowerNote.Take()) != null) Verdict = "FAIL: PC went down: power test"; }

    bool _vramOn, _powerOn;
    /// <summary>Off unless asked for.</summary>
    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)] public bool VramOn { get => _vramOn; set { _vramOn = value; ChoicesChanged(); } }
    /// <summary>Off unless asked for. Never together with the SSD test: a PC that goes down while it writes could lose files.</summary>
    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)] public bool PowerOn { get => _powerOn; set { _powerOn = value; if (value && SsdChoice > 0) SsdChoice = 0; ChoicesChanged(); } }
    void SsdChosen(int level) { if (level > 0 && _powerOn) { _powerOn = false; ChoicesChanged(); } }

    /// <summary>OK, FAIL, HEAT, OFF, WAIT (nothing checked yet), NOT RUN, or -- before the first run.</summary>
    public string PartState(int part)
    {
        if (Down is { } d) return part == Psu ? "FAIL" : d.Parts.Split(',') is var was && part < was.Length ? was[part] == "WAIT" ? "NOT RUN" : was[part] : "--";
        return Stats.Count == 0 ? "--" : PartErrors(part) > 0 ? "FAIL" : Heat.At(part) ? "HEAT" : !_chosen[part] ? "OFF" : _checked[part] ? "OK" : _run is { IsCancellationRequested: false } ? "WAIT" : "NOT RUN";
    }

    /// <summary>The whole computer in a word. STABLE needs every chosen part to have been checked without an error.</summary>
    public string Word
    {
        get
        {
            if (Down != null) return "FAIL";
            var all = ShownAll.Select(PartState).ToList();
            return Stats.Count == 0 ? "READY" : Errors > 0 ? "FAIL" : all.Contains("HEAT") ? "HEAT" : all.Contains("WAIT") ? "TESTING" : all.Contains("NOT RUN") || all.TrueForAll(s => s == "OFF") ? Running ? "TESTING" : "INCOMPLETE" : "STABLE";
        }
    }

    /// <summary>The number of errors for a part's own box. A graphics fault while its memory is under test counts for the memory.</summary>
    long VramErrors => Math.Max(_vramErrors, _vramTest?.Errors ?? 0);

    /// <summary>The tests that come after the others are up. The 3D test first takes the video memory it needs, then the rest of it can be tested.</summary>
    async Task StartExtras(string runLog, CancellationToken stop)
    {
        if (PowerOn)
        {
            _swing = new PowerSwing(Hold, () => string.Join(',', Enumerable.Range(0, PartNames.Length).Select(PartState)), _started, runLog, Log);
            if (_swing.Ends > _ends) { _ends = _swing.Ends.AddSeconds(12); Log($"Running for {Span(_ends - _started)}, which is what the power swing test needs"); }
        }
        if (!VramOn) return;
        for (int i = 0; i < 80 && _gpuTest is { Fps: null } && !GpuStopped; i++) await Task.Delay(500, stop);
        try { _vramTest = new VramTest(Log); if (_swing?.Holding == true) _vramTest.Hold(true); }
        catch (Exception e) when (e is System.ComponentModel.Win32Exception or InvalidOperationException) { Log("Video memory test did not start: " + e.Message); }
    }

    /// <summary>All at once: stand still, or run flat out.</summary>
    void Hold(bool on)
    {
        _test?.Hold(on);
        _gpuTest?.Hold(on);
        _vramTest?.Hold(on);
    }

    /// <summary>The run is over. This comes before the other tests are stopped, so that none of them is left standing still.</summary>
    async Task EndExtras()
    {
        if (_swing is { } swing)
        {
            await Task.Run(swing.Dispose);
            (_checked[Psu], _jumps) = (swing.Done, swing.Jumps);
            _swing = null;
        }
        if (_vramTest is { } vram)
        {
            await Task.Run(vram.Dispose);
            TrackExtras();
            _vramTest = null;
            Log("Video memory released");
        }
    }

    void ResetExtras()
    {
        (Down, _vramErrors, _vramBad, _jumps, _extraTotals, _cpuChecks, _vramGb) = (null, 0, null, 0, "", 0, 0);
        (_chosen[Vram], _chosen[Psu]) = (VramOn, PowerOn);
    }

    void TrackExtras()
    {
        if (_test is { } test) _cpuChecks = test.CpuChecks;
        if (_swing is { } s) (_checked[Psu], _jumps) = (s.Done, s.Jumps);
        if (_vramTest is { } v)
        {
            _vramErrors = Math.Max(_vramErrors, v.Errors);
            _vramBad ??= v.FirstBad;
            _vramGb = v.CheckedGb;
            _checked[Vram] |= v.Passes > 0 || v.Step >= 2; // one pattern written and read back
            if (v.Skipped != null)
            {
                VramShared = true;
                _chosen[Vram] = false; // nothing to test is not a fault
                if (_chosen.All(c => !c)) Stop("Stopped: these graphics use the system RAM, so there was nothing to test");
            }
        }
        _extraTotals = (_vramTest is { CheckedGb: > 0 } w ? $", {w.CheckedGb:N0} GB video memory checked" : "") + (_chosen[Psu] ? $", {_jumps} jumps" + LowestRail() : "");
    }
    string _extraTotals = "";

    /// <summary>For the line under the result: what the added tests did, or what they found.</summary>
    public string Finding => Down is { } d ? d.Where : VramBad is { } bad ? "Possible bad video memory: " + bad
        : (_chosen[Psu] || _chosen[Vram]) && Stats.Count > 0 ? string.Join(", ", Short().Select(Lang.T)) : Totals;

    IEnumerable<string> Short()
    {
        long checks = _test?.CpuChecks ?? _cpuChecks;
        if (checks > 0) yield return $"{checks:N0} CPU checks";
        double gb = _vramTest?.CheckedGb ?? _vramGb;
        if (_chosen[Vram] && gb >= 1) yield return $"{gb:N0} GB video memory checked";
        if (!_chosen[Psu]) yield break;
        yield return $"{_jumps} jumps";
        if (LowestRail() is { Length: > 2 } rail) yield return rail[2..];
    }
    long _cpuChecks;
    double _vramGb;

    /// <summary>While the load jumps, a lower speed says nothing about heat unless the chip itself says so.</summary>
    bool Steady(bool? flag) => flag != null || _swing is null or { Over: true } or { Step: 0 };
    bool TimeUp => DateTime.Now >= _ends && (_swing is null || _swing.Over);
}
