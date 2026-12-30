using System.Runtime.InteropServices;

namespace PCLoadMonitor;

/// <summary>Reads an NVIDIA card through NVML, the library that comes with NVIDIA's own driver. Without that driver there is nothing here.</summary>
static unsafe class Nvidia
{
    const string Lib = "libnvidia-ml.so.1";
    [DllImport(Lib)] static extern int nvmlInit_v2();
    [DllImport(Lib)] static extern int nvmlDeviceGetCount_v2(uint* count);
    [DllImport(Lib)] static extern int nvmlDeviceGetHandleByIndex_v2(uint index, nint* device);
    [DllImport(Lib)] static extern int nvmlDeviceGetName(nint device, byte* name, uint length);
    [DllImport(Lib)] static extern int nvmlDeviceGetTemperature(nint device, int sensor, uint* celsius);
    [DllImport(Lib)] static extern int nvmlDeviceGetUtilizationRates(nint device, uint* gpuAndMemory);
    [DllImport(Lib)] static extern int nvmlDeviceGetPowerUsage(nint device, uint* milliwatts);
    [DllImport(Lib)] static extern int nvmlDeviceGetClockInfo(nint device, int type, uint* mhz);
    [DllImport(Lib)] static extern int nvmlDeviceGetMemoryInfo(nint device, ulong* totalFreeUsed);
    [DllImport(Lib)] static extern int nvmlDeviceGetNumFans(nint device, uint* fans);
    [DllImport(Lib)] static extern int nvmlDeviceGetFanSpeedRPM(nint device, uint* versionFanSpeed);

    [DllImport(Lib)] static extern int nvmlDeviceGetCurrentClocksThrottleReasons(nint device, ulong* reasons);

    public sealed record Card(string Name, double? Temp, double? Load, double? Watts, double? Mhz, double? MemoryMhz, double MemoryBytes, double MemoryUsed, double? MemoryTemp, List<double> Fans, bool? Slowed);

    static readonly bool Works = Start();
    static bool Start()
    {
        try { return nvmlInit_v2() == 0; }
        catch (Exception e) when (e is DllNotFoundException or EntryPointNotFoundException or BadImageFormatException) { return false; }
    }

    public static List<Card> Cards()
    {
        var all = new List<Card>();
        uint count = 0;
        if (!Works || nvmlDeviceGetCount_v2(&count) != 0) return all;
        var name = stackalloc byte[96];
        var two = stackalloc uint[2];
        var mem = stackalloc ulong[3];
        for (uint i = 0; i < count; i++)
        {
            nint d;
            if (nvmlDeviceGetHandleByIndex_v2(i, &d) != 0) continue;
            uint v;
            string called = nvmlDeviceGetName(d, name, 96) == 0 ? Marshal.PtrToStringUTF8((nint)name) ?? "NVIDIA" : "NVIDIA";
            double? temp = nvmlDeviceGetTemperature(d, 0, &v) == 0 ? v : null, load = nvmlDeviceGetUtilizationRates(d, two) == 0 ? two[0] : null,
                watts = nvmlDeviceGetPowerUsage(d, &v) == 0 ? v / 1000.0 : null, mhz = nvmlDeviceGetClockInfo(d, 0, &v) == 0 ? v : null, memMhz = nvmlDeviceGetClockInfo(d, 2, &v) == 0 ? v : null;
            double bytes = nvmlDeviceGetMemoryInfo(d, mem) == 0 ? mem[0] : 0, used = bytes > 0 ? mem[2] : 0;
            ulong why;
            bool? slowed = nvmlDeviceGetCurrentClocksThrottleReasons(d, &why) == 0 ? (why & 0x60) != 0 : null; // for heat, by the driver (0x20) or by the card itself (0x40)
            all.Add(new(called, temp, load, watts, mhz, memMhz, bytes, used, MemoryTemp(d), Fans(d), slowed));
        }
        return all;
    }

    [DllImport(Lib)] static extern int nvmlDeviceGetFieldValues(nint device, int count, Field* values);
    [StructLayout(LayoutKind.Sequential)] struct Field { public uint Id, Scope; public long Time, Took; public int Type, Result; public ulong Value; }
    static double? MemoryTemp(nint d)
    {
        var f = new Field { Id = 82 }; // NVML_FI_DEV_MEMORY_TEMP; most cards for the home do not give it
        try { return nvmlDeviceGetFieldValues(d, 1, &f) == 0 && f.Result == 0 && (uint)f.Value is > 5 and < 130 and var t ? t : null; }
        catch (EntryPointNotFoundException) { return null; }
    }

    static bool _noFans;
    static List<double> Fans(nint d)
    {
        var fans = new List<double>();
        if (_noFans) return fans;
        try
        {
            uint n = 0;
            if (nvmlDeviceGetNumFans(d, &n) != 0) return fans;
            var ask = stackalloc uint[3];
            for (uint f = 0; f < Math.Min(n, 6); f++)
            {
                (ask[0], ask[1], ask[2]) = (12 | 1 << 24, f, 0); // the size of this question, and its version
                if (nvmlDeviceGetFanSpeedRPM(d, ask) == 0) fans.Add(ask[2]);
            }
        }
        catch (EntryPointNotFoundException) { _noFans = true; } // drivers from before 2025 give only a percentage
        return fans;
    }

    public static double? MemoryBytes() { var c = Cards(); return c.Count == 0 ? null : c.Max(x => x.MemoryBytes); }
}
