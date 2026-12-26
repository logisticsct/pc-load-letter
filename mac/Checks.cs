#if DEMO
using System.Diagnostics;
using System.Reflection;
namespace PCLoadMonitor;
/// <summary>Checks of the parts that can be tried away from a Mac. Not part of the Mac versions.</summary>
static class Checks
{
    static int _bad;
    static void Is(string what, object? got, object? want)
    {
        bool ok = got is double a && want is double b ? Math.Abs(a - b) < 1e-3 * Math.Max(1, Math.Abs(b)) : Equals(got, want);
        if (!ok) _bad++;
        Console.WriteLine($"{(ok ? "ok  " : "BAD ")} {what}: {got ?? "null"}{(ok ? "" : $", expected {want ?? "null"}")}");
    }

    public static int Run(string[] what)
    {
        foreach (var w in what) switch (w) { case "decode": Decode(); break; case "math": Math_(); break; case "client": Client(); break; case "disk": Disk(); break; default: Is("known check", w, "one of decode math client disk"); break; }
        Console.WriteLine(_bad == 0 ? "ALL OK" : $"{_bad} BAD");
        return _bad;
    }

    static void Decode()
    {
        Is("sp78 45.5", Smc.Value("sp78", [0x2d, 0x80]), 45.5);
        Is("sp78 -1", Smc.Value("sp78", [0xff, 0x00]), -1.0);
        Is("fpe2 2000 rpm", Smc.Value("fpe2", [0x1f, 0x40]), 2000.0);
        Is("flt", Smc.Value("flt ", BitConverter.GetBytes(61.25f)), 61.25);
        Is("ioft", Smc.Value("ioft", BitConverter.GetBytes(3L << 15)), 1.5);
        Is("ui32 key count", Smc.Value("ui32", [0, 0, 2, 1]), 513.0);
        Is("flt not a number", Smc.Value("flt ", BitConverter.GetBytes(float.NaN)), null);
        Is("text is no number", Smc.Value("ch8*", [1, 2]), null);
        Is("key there and back", Smc.Name(Smc.Code("TC0P")), "TC0P");

        var log = new byte[512];
        log[1] = 0x36; log[2] = 0x01; log[3] = 100; log[4] = 10; log[5] = 3; // 310 K
        BitConverter.GetBytes(20_000_000L).CopyTo(log, 48); BitConverter.GetBytes(1234L).CopyTo(log, 128);
        var h = Smart.FromNvme(log);
        Is("NVMe word", h.Word, "GOOD"); Is("NVMe life", h.Life, 97); Is("NVMe temp", h.Temp, 37.0); Is("NVMe written TB", h.WrittenTb, 10.24); Is("NVMe hours", h.Hours, 1234L);
        log[5] = 95; Is("NVMe worn", Smart.FromNvme(log).Word, "CAUTION");
        log[0] = 4; Is("NVMe unreliable", Smart.FromNvme(log).Word, "BAD");
        log[0] = 0; log[5] = 130; Is("NVMe life never below 0", Smart.FromNvme(log).Life, 0);

        byte[] Table(params uint[] v) => [.. v.SelectMany(x => BitConverter.GetBytes(x).Concat(new byte[4]))];
        Is("speeds in Hz (M1 to M3)", string.Join(",", SensorReader.Mhz(Table(600_000_000, 3_204_000_000))), "600,3204");
        Is("speeds in kHz (M4 on)", string.Join(",", SensorReader.Mhz(Table(1_020_000, 4_512_000))), "1020,4512");
        Is("no speeds", SensorReader.Mhz([]).Length, 0);
        List<(string, long)> s = [("IDLE", 50), ("DOWN", 0), ("V0P1", 25), ("V1P0", 25)];
        var a = SensorReader.Average(s, [1000, 3000]);
        Is("average speed", a?.Mhz, 2000.0); Is("awake", a?.Awake, 0.5);
        Is("wrong table", SensorReader.Average(s, [1, 2, 3]), null);
        Is("never woken", SensorReader.Average([("IDLE", 9), ("V0", 0)], [1000])?.Mhz, 0.0);
        Is("histogram", SensorReader.Watts([("0.25W", 0), ("0.5W", 50), ("1.5W", 50)]), 1.0);

        var arm = SensorReader.From(new() { ["BatteryInstalled"] = true, ["MaxCapacity"] = 100L, ["CurrentCapacity"] = 80L, ["AppleRawMaxCapacity"] = 4500L, ["DesignCapacity"] = 5000L, ["CycleCount"] = 120L, ["Voltage"] = 12000L, ["InstantAmperage"] = -1500L, ["Temperature"] = 3050L, ["ExternalConnected"] = false });
        Is("M battery %", arm?.Percent, 80.0); Is("M health", arm?.Health, 90.0); Is("M volts", arm?.Volts, 12.0); Is("M amps", arm?.Amps, -1.5); Is("M temp", arm?.Temp, 30.5); Is("M cycles", arm?.Cycles, 120);
        var intel = SensorReader.From(new() { ["MaxCapacity"] = 4200L, ["CurrentCapacity"] = 2100L, ["DesignCapacity"] = 6000L, ["ExternalConnected"] = true, ["AdapterDetails"] = new Dictionary<string, object?> { ["Watts"] = 87L } });
        Is("Intel battery %", intel?.Percent, 50.0); Is("Intel health", intel?.Health, 70.0);
        Is("no battery", SensorReader.From(new() { ["BatteryInstalled"] = false }), null);
    }

    // Every kind of math this chip can do: the same answer each time, and the loop itself worked out slowly by hand
    static unsafe void Math_()
    {
        const BindingFlags any = BindingFlags.NonPublic | BindingFlags.Static;
        bool arm = System.Runtime.Intrinsics.Arm.AdvSimd.Arm64.IsSupported;
        Is("chip", arm ? "ARM" : "Intel", System.Runtime.InteropServices.RuntimeInformation.ProcessArchitecture == System.Runtime.InteropServices.Architecture.Arm64 ? "ARM" : "Intel");
        foreach (var name in arm ? new[] { "Kernel", "HeavyNeon" } : ["Kernel", "Heavy256"])
        {
            var f = typeof(StressTest).GetMethod(name, any)!.CreateDelegate<Func<ulong>>();
            ulong first = f();
            bool same = true;
            for (int i = 0; i < 40; i++) same &= f() == first;
            Is($"{name} gives {first:X16} each time", same, true);
        }
        int sums = arm ? 24 : 12, wide = arm ? 2 : 4;
        double* r = stackalloc double[48];
        var burn = typeof(StressTest).GetMethod(arm ? "BurnNeon" : "Burn256", any)!;
        burn.Invoke(null, [Pointer.Box(r, typeof(double*))]);
        int right = 0;
        for (int v = 0; v < sums; v++)
        {
            double x = double.Parse((1.1 + v * 0.1).ToString("0.0"));
            for (int i = 0; i < 100_000; i++) x = Math.FusedMultiplyAdd(x, 0.999999, 0.000123);
            for (int l = 0; l < wide; l++) if (r[v * wide + l] == x) right++;
        }
        Is("sums that match the slow way", right, sums * wide);
        foreach (var level in CpuLevel.All)
        {
            using var t = new StressTest(level, 0, Console.WriteLine);
            Thread.Sleep(2500);
            Is($"{level.Name} errors", t.CpuErrors, 0L); Is($"{level.Name} did work", t.CpuChecks > 0, true);
        }
    }

    // The reader is killed twice; each time it has to come back with readings
    static void Client()
    {
        var log = new List<string>();
        using var c = new SensorClient(s => { lock (log) log.Add(s); });
        var reader = typeof(SensorClient).GetField("_reader", BindingFlags.NonPublic | BindingFlags.Instance)!;
        c.Start();
        for (int i = 0; i < 3; i++)
        {
            var clock = Stopwatch.StartNew();
            Thread.Sleep(2500);
            while (c.Latest.Temps.Count == 0 && clock.ElapsedMilliseconds < 9000) Thread.Sleep(50);
            var p = (Process)reader.GetValue(c)!;
            Is($"readings, round {i + 1}", c.Latest.Temps.Count > 0 && !p.HasExited, true);
            if (i < 2) p.Kill();
        }
        Is("restarts told in the log", log.Count(l => l.Contains("starting it again")), 2);
        var last = Process.GetProcessById(((Process)reader.GetValue(c)!).Id);
        c.Dispose();
        Is("reader gone after closing", last.WaitForExit(5000), true);
    }

    static void Disk()
    {
        using (var t = new DriveTest(DriveLevel.All[0], Console.WriteLine))
        {
            var clock = Stopwatch.StartNew();
            while (clock.Elapsed.TotalSeconds < 45 && t.CheckedGb < 0.5) Thread.Sleep(250);
            Console.WriteLine($"written {t.WrittenGb:0.00} GB, checked {t.CheckedGb:0.00} GB, {t.Now}");
            Is("drive errors", t.Errors, 0L); Is("something was read back", t.CheckedGb >= 0.5, true); Is("within the write limit", t.WrittenGb <= 4.1, true);
        }
        Thread.Sleep(1500);
    }
}
#endif
