#if DEMO
namespace PCLoadMonitor;

/// <summary>Feeds the readers what real hardware is documented to answer. For development only.</summary>
static class Checks
{
    public static int Run(string[] _)
    {
        int bad = 0;
        void Is(string what, object? got, object? want) { bool ok = Equals(got, want); if (!ok) bad++; Console.WriteLine($"{(ok ? "ok  " : "FAIL")} {what}: {got ?? "none"}{(ok ? "" : $", expected {want ?? "none"}")}"); }

        var n = new byte[512];
        n[1] = 0x3F; n[2] = 0x01; n[3] = 100; n[4] = 10; n[5] = 2; // 319 K
        BitConverter.GetBytes(35_937_500UL).CopyTo(n, 48); BitConverter.GetBytes(4210UL).CopyTo(n, 128);
        Is("NVMe good", Smart.FromNvme(n), new Smart.Health("GOOD", 98, 46, 18.4, 4210));
        n[0] = 4; Is("NVMe unreliable", Smart.FromNvme(n).Word, "BAD");
        n[0] = 0; n[3] = 5; Is("NVMe low spares", Smart.FromNvme(n).Word, "CAUTION");

        byte[] Page(params (byte Id, byte Flags, byte Value, long Raw)[] a) { var p = new byte[512]; for (int i = 0; i < a.Length; i++) { int o = 2 + i * 12; p[o] = a[i].Id; p[o + 1] = a[i].Flags; p[o + 3] = a[i].Value; BitConverter.GetBytes(a[i].Raw).AsSpan(0, 6).CopyTo(p.AsSpan(o + 5)); } return p; }
        var hdd = Page((5, 0x33, 100, 0), (9, 0x32, 60, 31220), (194, 0x22, 110, 0x001200220022 & 0xffffffffff), (197, 0x32, 200, 0));
        Is("Hard disk", Smart.FromAta(hdd, default, false, "WDC WD40EZRZ", false), new Smart.Health("GOOD", null, 34, null, 31220));
        Is("Hard disk that says it fails", Smart.FromAta(hdd, default, true, "WDC", false).Word, "BAD");
        Is("Hard disk with lost sectors", Smart.FromAta(Page((5, 0x33, 98, 8)), default, false, "WDC", false).Word, "CAUTION");
        var limits = new byte[512]; limits[2] = 5; limits[3] = 36;
        Is("Hard disk below its maker's limit", Smart.FromAta(Page((5, 0x33, 30, 900)), limits, null, "ST2000", false).Word, "BAD");
        Is("Samsung SSD", Smart.FromAta(Page((9, 0x32, 97, 9000), (177, 0x13, 93, 80), (190, 0x32, 70, 30), (241, 0x32, 99, 50_000_000_000)), default, false, "Samsung SSD 870 EVO", true), new Smart.Health("GOOD", 93, 30, 25.6, 9000));
        Is("eMMC", Smart.FromCard("0x01 0x02", "0x01")?.Life, 80);

        (string, int?)[] kernel = [("mce: [Hardware Error]: Machine check events logged", 0), ("EDAC MC0: 1 CE memory read error on CPU_SrcID#0_MC#0_Chan#0_DIMM#0 (channel:0 slot:0)", 1),
            ("NVRM: Xid (PCI:0000:01:00): 79, pid=1234, GPU has fallen off the bus.", 2), ("amdgpu 0000:03:00.0: amdgpu: ring gfx_0.0.0 timeout, signaled seq=1, emitted seq=3", 2), ("i915 0000:00:02.0: [drm] GPU HANG: ecode 12:1:85dffffb", 2),
            ("critical medium error, dev sda, sector 1234 op 0x0:(READ) flags 0x0 phys_seg 1 prio class 0", 3), ("nvme nvme0: I/O 12 QID 3 timeout, aborting", 3), ("nvme nvme0: 8/0/0 default/read/poll queues", null),
            ("EDAC MC: Ver: 3.0.0", null), ("EDAC MC0: Giving out device to module igen6_edac controller Intel_client_SoC MC#0", null), ("amdgpu 0000:03:00.0: amdgpu: SMU is initialized successfully!", null), ("mce: CPU0: Thermal monitoring enabled (TM1)", null), ("NVRM: loading NVIDIA UNIX x86_64 Kernel Module  570.86", null), ("i915 0000:00:02.0: [drm] Finished loading DMC firmware", null), ("Started Hardware Error Watcher", null)];
        foreach (var (text, part) in kernel) Is(text[..Math.Min(60, text.Length)], HardwareErrors.Part(text), part);

        var watt = new Dictionary<string, string> { ["capacity"] = "82", ["voltage_now"] = "11500000", ["power_now"] = "23000000", ["energy_full"] = "45000000", ["energy_full_design"] = "50000000", ["cycle_count"] = "212", ["status"] = "Discharging" };
        var b = SensorReader.From(f => watt.GetValueOrDefault(f), false)!;
        Is("Battery in watt-hours", $"{b.Percent} {b.Health} {b.Cycles} {b.Volts} {b.Amps} {b.PluggedIn}", "82 90 212 11.5 -2 False");
        var amp = new Dictionary<string, string> { ["capacity"] = "100", ["voltage_now"] = "17000000", ["current_now"] = "1500000", ["charge_full"] = "5000000", ["charge_full_design"] = "5000000", ["cycle_count"] = "0", ["status"] = "Charging" };
        b = SensorReader.From(f => amp.GetValueOrDefault(f), true)!;
        Is("Battery in amp-hours", $"{b.Percent} {b.Health} {b.Cycles?.ToString() ?? "-"} {b.Amps} {b.Charging} {b.PluggedIn}", "100 100 - 1.5 True True");
        Console.WriteLine(bad == 0 ? "ALL OK" : $"{bad} WRONG");
        return bad;
    }
}
#endif
