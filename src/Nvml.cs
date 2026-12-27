using System.Runtime.InteropServices;

namespace PCLoadMonitor;

/// <summary>Asks NVIDIA's own driver whether heat is slowing the card down. Without an NVIDIA card there is nothing here.</summary>
static class Nvml
{
    const string Lib = "nvml.dll";
    [DllImport(Lib)] static extern int nvmlInit_v2();
    [DllImport(Lib)] static extern int nvmlDeviceGetCount_v2(out uint count);
    [DllImport(Lib)] static extern int nvmlDeviceGetHandleByIndex_v2(uint index, out nint device);
    [DllImport(Lib)] static extern int nvmlDeviceGetCurrentClocksThrottleReasons(nint device, out ulong reasons);

    static bool? _works;

    /// <summary>True or false if the driver says so, null if there is no driver to ask.</summary>
    public static bool? Throttled()
    {
        if (_works == false) return null;
        try
        {
            if (_works is null && !(_works = nvmlInit_v2() == 0).Value) return null;
            if (nvmlDeviceGetCount_v2(out uint count) != 0) return null;
            bool? hot = null;
            for (uint i = 0; i < count; i++)
                if (nvmlDeviceGetHandleByIndex_v2(i, out var card) == 0 && nvmlDeviceGetCurrentClocksThrottleReasons(card, out ulong why) == 0)
                    hot = hot == true || (why & 0x60) != 0; // slowed down for heat, by the driver (0x20) or by the card itself (0x40)
            return hot;
        }
        catch (Exception e) when (e is DllNotFoundException or EntryPointNotFoundException or BadImageFormatException) { _works = false; return null; }
    }
}
