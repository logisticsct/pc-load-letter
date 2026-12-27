using System.Globalization;

namespace PCLoadMonitor;

/// <summary>
/// Watches one chip for heat: over its amber or red temperature, or slowed down by it.
/// A slowdown comes from the chip's own flag where there is one. Without one it takes a speed well under what this run started with,
/// while the chip is near its limit and has not cooled down; a drop from the power limit cools it, so that does not count.
/// </summary>
public sealed class HeatWatch(string part, double near, string unit)
{
    public const int Patience = 10; // seconds of slowdown in a row before it is the result

    public string Part => part;
    /// <summary>Seconds in a row it has been slowed down, or 0.</summary>
    public int SlowFor { get; private set; }
    public int Longest { get; private set; }
    /// <summary>How many times it slowed down in this run.</summary>
    public int Times { get; private set; }
    public bool Throttled { get; private set; }
    public bool AtLimit { get; private set; }
    /// <summary>At the amber temperature or over it.</summary>
    public bool Warm { get; private set; }
    public double? Temp { get; private set; }
    public double Highest { get; private set; }
    public bool WasWarm { get; private set; }
    public bool Red => AtLimit || Throttled;
    public bool Amber => !Red && (SlowFor > 0 || Warm);

    readonly Queue<double> _speeds = [];
    double _normal;
    int _hot, _well, _busy, _quiet;

    public void Reset()
    {
        (SlowFor, Longest, Times, Throttled, AtLimit, Warm, WasWarm, Temp, Highest, _normal, _hot, _well, _busy, _quiet) = (0, 0, 0, false, false, false, false, null, 0, 0, 0, 0, 0, 0);
        _speeds.Clear();
    }

    /// <summary>The run is over: what was going on is now what happened.</summary>
    public void End() => (SlowFor, Warm) = (0, false);

    string Speed(double v) => unit == "GHz" ? v.ToString("0.0", CultureInfo.InvariantCulture) : v.ToString("N0", CultureInfo.InvariantCulture);

    /// <summary>Once a second. Working: the test keeps this chip busy, so its speed says something. Flag: what the chip itself says, if it can.</summary>
    public void Tick(double? temp, double? speed, bool working, bool? flag, double amber, double red, Action<string> log)
    {
        Temp = temp;
        Highest = Math.Max(Highest, temp ?? 0);
        _hot = temp >= red ? _hot + 1 : 0;
        if (_hot >= 3) AtLimit = true; // three seconds in a row, so that a single spike does not end the run
        Warm = temp >= amber;
        _quiet--;
        if (Warm)
        {
            if (_quiet <= 0) log($"{part}: hot, {temp:0}°C (warning from {amber:0}°C)");
            (_quiet, WasWarm) = (60, true);
        }

        _busy = working ? _busy + 1 : 0;
        bool measured = _busy > 5 && speed > 0; // the first seconds are faster than any chip can keep up
        bool slow = flag ?? measured && _normal > 0 && temp >= near && temp >= Highest - 3 && speed < _normal * 0.88;
        if (!working) slow = false;
        if (slow)
        {
            _well = 0;
            if (++SlowFor == 1)
            {
                Times++;
                log(_normal > 0 && speed < _normal * 0.97 ? $"{part}: possible thermal throttle, {Speed(_normal)} → {Speed(speed!.Value)} {unit}{At(temp)}" : $"{part}: possible thermal throttle{At(temp)}");
            }
            Longest = Math.Max(Longest, SlowFor);
            if (SlowFor >= Patience && !Throttled) { Throttled = true; log($"{part}: possible thermal throttle for {Patience} seconds in a row"); }
        }
        else if (SlowFor > 0)
        {
            if (++_well < 2 && working) SlowFor++; // one good second in between does not make it well
            else { log($"{part}: back to full speed after {Math.Max(1, SlowFor - 1)} s"); SlowFor = 0; }
        }
        if (!measured || slow) return;
        _speeds.Enqueue(speed!.Value);
        if (_speeds.Count > 5) _speeds.Dequeue();
        if (_speeds.Count == 5) _normal = Math.Max(_normal, _speeds.Average());
    }

    static string At(double? temp) => temp is { } t ? $" at {t:0}°C" : "";
}

/// <summary>What heat did in this run, to all parts together.</summary>
public sealed class Heat
{
    public const int SsdLimit = 85; // most drives slow themselves down a little below this
    public readonly HeatWatch Cpu, Gpu;
    double _cpuRed, _gpuRed;
    int _ssd;
    bool _ssdHot;

    /// <param name="cpuNear">Without a flag from the chip, a slowdown only counts as heat from this temperature on.</param>
    public Heat(double cpuNear, double gpuNear) => (Cpu, Gpu) = (new("CPU", cpuNear, "GHz"), new("GPU", gpuNear, "MHz"));

    /// <summary>The temperature where the warning starts: the usual one, or 5 below a limit that was set lower than that.</summary>
    public static double AmberFrom(double red, double usual) => red > usual ? usual : red - 5;

    public void Reset() { Cpu.Reset(); Gpu.Reset(); (_ssd, _ssdHot) = (0, false); }
    public void End() { Cpu.End(); Gpu.End(); }

    public bool Red => Cpu.Red || Gpu.Red || _ssdHot;
    public bool Amber => !Red && (Cpu.Amber || Gpu.Amber);
    HeatWatch? Of(int part) => part switch { 0 => Cpu, 2 => Gpu, _ => null };
    public bool RedAt(int part) => part == 3 ? _ssdHot : Of(part)?.Red == true;
    public bool At(int part) => part == 3 ? _ssdHot : Of(part) is { } w && (w.Red || w.Amber);
    /// <summary>A word or two for the part's own box.</summary>
    public string Say(int part) => Of(part) is not { AtLimit: false } w ? "at limit" : w.Throttled || w.SlowFor > 0 ? "throttled" : $"{w.Temp:0}°C";

    /// <summary>The line in the big box while the word is HEAT.</summary>
    public string Line
    {
        get
        {
            if (Cpu.AtLimit) return $"Reached the {_cpuRed:0}°C limit";
            if (Gpu.AtLimit) return $"Reached the {_gpuRed:0}°C limit";
            if (_ssdHot) return $"Reached the {SsdLimit}°C limit";
            if (Cpu.Throttled || Gpu.Throttled) return "Possible thermal throttle";
            if (Math.Max(Cpu.SlowFor, Gpu.SlowFor) is > 0 and var s) return $"Possible thermal throttle, {s} s";
            var w = Cpu.Warm ? Cpu : Gpu;
            return $"{w.Part} is at {w.Temp:0}°C";
        }
    }

    /// <summary>The line under STABLE, if heat did something that is worth knowing.</summary>
    public string Note
    {
        get
        {
            int times = Cpu.Times + Gpu.Times;
            if (times > 0) return times == 1 ? "Slowed down from heat 1 time" : $"Slowed down from heat {times} times";
            var w = Cpu.WasWarm ? Cpu : Gpu;
            return w.WasWarm ? $"No errors, {w.Part} got to {w.Highest:0}°C" : "";
        }
    }

    /// <summary>For the log at the end.</summary>
    public IEnumerable<string> Summary()
    {
        foreach (var w in new[] { Cpu, Gpu })
        {
            if (w.Times > 0) yield return $"{w.Part}: slowed down from heat {w.Times} time{(w.Times == 1 ? "" : "s")}, at most {w.Longest} s in a row";
            if (w.WasWarm) yield return $"{w.Part}: got to {w.Highest:0}°C";
        }
    }

    /// <summary>Once a second while testing. Returns why the test must stop, or nothing.</summary>
    public string Tick(Sample s, double cpuRed, double cpuAmber, double gpuRed, double gpuAmber, bool? cpuFlag, bool? gpuFlag, bool cpuWorks, bool gpuWorks, bool ssdWorks, bool halt, Action<string> log)
    {
        (_cpuRed, _gpuRed) = (cpuRed, gpuRed);
        Cpu.Tick(s.CpuTemp, s.CpuGhz, cpuWorks, cpuFlag, cpuAmber, cpuRed, log);
        Gpu.Tick(s.GpuTemp, s.GpuMhz, gpuWorks, gpuFlag, gpuAmber, gpuRed, log);
        _ssd = ssdWorks && s.DriveTemp >= SsdLimit ? _ssd + 1 : 0;
        if (Cpu.AtLimit && s.CpuTemp >= cpuRed) return $"Stopped: CPU reached {cpuRed:0}°C";
        if (Gpu.AtLimit && s.GpuTemp >= gpuRed) return $"Stopped: GPU reached {gpuRed:0}°C";
        if (_ssd >= 3) { _ssdHot = true; return $"Stopped: SSD reached {SsdLimit}°C"; }
        if (halt && (Cpu.Throttled || Gpu.Throttled)) return $"Stopped: possible thermal throttle, {(Cpu.Throttled ? Cpu : Gpu).Part}";
        return "";
    }
}
