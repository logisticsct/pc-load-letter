#if DEMO
namespace PCLoadMonitor;

/// <summary>Made-up readings, so that the screens can be worked on in a virtual machine, which has no sensors. Not part of the Linux version.</summary>
static class Demo
{
    static readonly Random Dice = new(4);
    static double _t;
    static long _reads;
    static double Wave(double mid, double by, double speed) => mid + by * Math.Sin(_t * speed) + Dice.NextDouble() * by * 0.2;
    public static Readings Readings()
    {
        _t += 0.1;
        double cpu = Wave(69, 4, 0.4), gpu = Wave(66, 3, 0.3), cw = Wave(118, 9, 0.6), gw = Wave(241, 12, 0.7);
        return new Readings
        {
            Cpu = cpu, Gpu = gpu, CpuGhz = Wave(5.1, 0.1, 0.9), GpuMhz = Wave(2520, 30, 0.8), GpuLoad = Wave(95, 3, 1), GpuWatts = gw, CpuWatts = cw, RamTemp = 44,
            Temps = [new("CPU package", cpu), new("GPU", gpu), new("SSD", 46), new("Memory 1", 44), new("Memory 2", 43), new("CPU chiplet 1", cpu - 4), new("Main board (SYSTIN)", 38), new("Wi-Fi", 41)],
            Powers = [new("Processor", "Package total", "W", cw), new("Processor", "Cores", "W", cw - 21), new("Graphics", "NVIDIA card", "W", gw), new("Fans", "Fan 1", "RPM", Wave(1280, 40, 0.3)), new("Fans", "Fan 2", "RPM", Wave(890, 20, 0.2)), new("Fans", "GPU fan 1", "RPM", Wave(1490, 50, 0.2))],
            Disks = [new(0, "Samsung SSD 990 PRO 2TB (nvme0n1)", "System", 1863, 742, "GOOD", 98, 46, 0.4, 1.2, 3, 18.4, 4210, true, true, ++_reads), new(1, "WDC WD40EZRZ-00GXCB0 (sda)", "Backup", 3726, 2100, "GOOD", null, 34, 0, 0, 0, null, 31220, false, true, _reads)],
        };
    }
}
#endif
