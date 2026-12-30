#if DEMO
namespace PCLoadMonitor;

/// <summary>Made-up readings, so that the screens can be worked on in a virtual machine, which has no sensors. Not part of the Linux version.</summary>
static class Demo
{
    static readonly Random Dice = new(4);
    static double _t;
    static long _reads;
    static double Wave(double mid, double by, double speed) => mid + by * Math.Sin(_t * speed) + Dice.NextDouble() * by * 0.2;
    /// <summary>To try out what heat does: "CPU °C;GPU °C;CPU GHz;CPU slowed 1 or 0;GPU slowed 1 or 0" in the file that PLL_HEAT names. Parts may be left empty.</summary>
    static double? Set(int i)
    {
        try { return Environment.GetEnvironmentVariable("PLL_HEAT") is { } f && File.ReadAllText(f).Split(';') is var p && i < p.Length ? Sensors.Parse(p[i]) : null; }
        catch (IOException) { return null; }
    }
    public static Readings Readings()
    {
        _t += 0.1;
        double cpu = Set(0) ?? Wave(69, 4, 0.4), gpu = Set(1) ?? Wave(66, 3, 0.3), cw = Wave(118, 9, 0.6), gw = Wave(241, 12, 0.7);
        return new Readings
        {
            Cpu = cpu, Gpu = gpu, CpuGhz = Set(2) ?? Wave(5.1, 0.1, 0.9), CpuThrottled = Set(3) is { } a ? a == 1 : null, GpuThrottled = Set(4) is { } b ? b == 1 : null, GpuMhz = Wave(2520, 30, 0.8), GpuLoad = Wave(95, 3, 1), GpuWatts = gw, CpuWatts = cw, RamTemp = 44, Vram = new(Set(5) ?? 1.9, 32, 62, 14000, "NVIDIA GeForce RTX 5090"),
            Temps = [new("CPU package", cpu), new("GPU", gpu), new("SSD", 46), new("Memory 1", 44), new("Memory 2", 43), new("CPU chiplet 1", cpu - 4), new("Main board (SYSTIN)", 38), new("Wi-Fi", 41)],
            Powers = [new("Processor", "Package total", "W", cw), new("Processor", "Cores", "W", cw - 21), new("Graphics", "NVIDIA card", "W", gw), new("Fans", "Fan 1", "RPM", Wave(1280, 40, 0.3)), new("Fans", "Fan 2", "RPM", Wave(890, 20, 0.2)), new("Fans", "GPU fan 1", "RPM", Wave(1490, 50, 0.2))],
            Disks = [new(0, "Samsung SSD 990 PRO 2TB (nvme0n1)", "System", 1863, 742, "GOOD", 98, 46, 0.4, 1.2, 3, 18.4, 4210, true, true, ++_reads), new(1, "WDC WD40EZRZ-00GXCB0 (sda)", "Backup", 3726, 2100, "GOOD", null, 34, 0, 0, 0, null, 31220, false, true, _reads)],
        };
    }
}
#endif
