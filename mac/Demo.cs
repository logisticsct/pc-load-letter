#if DEMO
namespace PCLoadMonitor;

/// <summary>Made-up readings, so that the screens can be worked on away from a Mac. Not part of the Mac versions.</summary>
static class Demo
{
    static readonly Random Dice = new(4);
    static double _t;
    static double Wave(double mid, double by, double speed) => mid + by * Math.Sin(_t * speed) + Dice.NextDouble() * by * 0.2;
    public static double Cpu() { _t += 0.1; return Math.Clamp(Wave(62, 25, 1.3), 0, 100); }
    public static MemoryInfo Memory()
    {
        var m = File.ReadLines("/proc/meminfo").Take(3).Select(l => double.Parse(l.Split(' ', StringSplitOptions.RemoveEmptyEntries)[1]) / 1048576).ToArray();
        return new(100 * (m[0] - m[2]) / m[0], m[0] - m[2], m[0]);
    }
    static long _reads;
    public static Readings Readings(int shown)
    {
        _t += 0.1;
        var r = new Readings
        {
            Cpu = Wave(88, 9, 0.4), Gpu = Wave(74, 8, 0.3), CpuGhz = Wave(3.4, 0.4, 0.9), GpuMhz = Wave(1290, 100, 0.8), GpuLoad = Wave(80, 19, 1), GpuWatts = Wave(14, 3, 0.7), CpuWatts = Wave(28, 6, 0.6), MacWatts = Wave(61, 7, 0.5),
            Battery = new(86, 91.4, 212, 1000, 12.61, -1.42, 33.1, false, true, 96, 5320, 5820),
        };
        r.Temps = [new("CPU hottest", r.Cpu.Value + 4), new("CPU average", r.Cpu.Value - 7), new("Efficiency cores", 71), new("GPU hottest", r.Gpu.Value + 3), new("GPU average", r.Gpu.Value - 2), new("SSD", 43), new("Memory 1", 58), new("Battery cell 1", 33), new("Airflow left", 46), new("Wi-Fi", 48)];
        r.Powers = [new("Whole Mac", "Total", "W", r.MacWatts.Value), new("Fans", "Left fan", "RPM", Wave(3300, 400, 0.2)), new("Fans", "Right fan", "RPM", Wave(3560, 420, 0.2)), new("Processor", "CPU cores", "W", r.CpuWatts.Value), new("Processor", "Fast cores", "GHz", r.CpuGhz.Value), new("Processor", "Small cores", "GHz", 2.41), new("Graphics", "GPU", "W", r.GpuWatts.Value), new("Memory", "Memory", "W", 2.2),
            new("Battery", "Charge", "%", 86), new("Battery", "Health", "%", 91.4), new("Battery", "Drawn", "W", 17.9), new("Battery", "Voltage", "V", 12.61), new("Battery", "Current", "A", 1.42), new("Power adapter", "Coming in", "W", 71), new("Power adapter", "Voltage", "V", 20.1), new("Screen", "Backlight", "W", 3.1)];
        _reads++;
        r.Disks = [new(0, "APPLE SSD AP0512Q", "Macintosh HD", 465.9, 211, "GOOD", 98, 41, Wave(300, 200, 1), Wave(120, 90, 1), 34, 21.4, 1830, true, true, _reads), new(4, "Samsung PSSD T7", "Backup", 931.5, 512, "UNKNOWN", null, null, 0, 0, 0, null, null, false, false, _reads)];
        return r;
    }
}
#else
namespace PCLoadMonitor;
static class Demo
{
    public static double Cpu() => 0;
    public static MemoryInfo Memory() => default;
    public static Readings Readings(int _) => new();
}
#endif
