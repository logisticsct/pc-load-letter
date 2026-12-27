using System.Runtime.InteropServices;
using System.Text;

namespace PCLoadMonitor;

/// <summary>Core Foundation, the plain C library under every Mac app: strings, lists and numbers as the system hands them out.</summary>
static unsafe partial class Cf
{
    const string Lib = "/System/Library/Frameworks/CoreFoundation.framework/CoreFoundation";
    [DllImport(Lib)] public static extern void CFRelease(nint o);
    [DllImport(Lib)] static extern nuint CFGetTypeID(nint o);
    [DllImport(Lib)] static extern nuint CFStringGetTypeID();
    [DllImport(Lib)] static extern nuint CFNumberGetTypeID();
    [DllImport(Lib)] static extern nuint CFBooleanGetTypeID();
    [DllImport(Lib)] static extern nuint CFDataGetTypeID();
    [DllImport(Lib)] static extern nuint CFArrayGetTypeID();
    [DllImport(Lib)] static extern nuint CFDictionaryGetTypeID();
    [DllImport(Lib)] static extern nint CFStringCreateWithCString(nint allocator, byte* text, uint encoding);
    [DllImport(Lib)] static extern byte CFStringGetCString(nint s, byte* to, nint size, uint encoding);
    [DllImport(Lib)] static extern nint CFStringGetLength(nint s);
    [DllImport(Lib)] static extern byte CFNumberGetValue(nint n, nint type, void* to);
    [DllImport(Lib)] static extern byte CFNumberIsFloatType(nint n);
    [DllImport(Lib)] static extern nint CFNumberCreate(nint allocator, nint type, void* value);
    [DllImport(Lib)] static extern byte CFBooleanGetValue(nint b);
    [DllImport(Lib)] static extern nint CFDataGetLength(nint d);
    [DllImport(Lib)] static extern byte* CFDataGetBytePtr(nint d);
    [DllImport(Lib)] public static extern nint CFArrayGetCount(nint a);
    [DllImport(Lib)] public static extern nint CFArrayGetValueAtIndex(nint a, nint i);
    [DllImport(Lib)] static extern nint CFDictionaryGetCount(nint d);
    [DllImport(Lib)] static extern void CFDictionaryGetKeysAndValues(nint d, nint* keys, nint* values);
    [DllImport(Lib)] public static extern nint CFDictionaryGetValue(nint d, nint key);
    [DllImport(Lib)] static extern nint CFDictionaryCreate(nint allocator, nint* keys, nint* values, nint count, nint keyCalls, nint valueCalls);
    [DllImport(Lib)] public static extern nint CFUUIDCreateFromString(nint allocator, nint text);
    [DllImport(Lib)] public static extern Uuid CFUUIDGetUUIDBytes(nint uuid);
    [StructLayout(LayoutKind.Sequential)] public struct Uuid { public ulong A, B; }

    const uint Utf8 = 0x08000100;
    static readonly Dictionary<string, nint> Known = [];

    /// <summary>A system string; the same one every time, kept until the process ends.</summary>
    public static nint Text(string s)
    {
        if (Known.TryGetValue(s, out var at)) return at;
        fixed (byte* b = Encoding.UTF8.GetBytes(s + "\0")) return Known[s] = CFStringCreateWithCString(0, b, Utf8);
    }

    public static string Read(nint s)
    {
        if (s == 0 || CFGetTypeID(s) != CFStringGetTypeID()) return "";
        int size = (int)CFStringGetLength(s) * 4 + 1;
        var b = new byte[size];
        fixed (byte* p = b) return CFStringGetCString(s, p, size, Utf8) != 0 ? Encoding.UTF8.GetString(b, 0, Array.IndexOf(b, (byte)0)) : "";
    }

    /// <summary>A copy in .NET's own types: string, double, long, bool, byte[], list or dictionary. Null for anything else.</summary>
    public static object? Copy(nint o)
    {
        if (o == 0) return null;
        var type = CFGetTypeID(o);
        if (type == CFStringGetTypeID()) return Read(o);
        if (type == CFBooleanGetTypeID()) return CFBooleanGetValue(o) != 0;
        if (type == CFNumberGetTypeID())
        {
            if (CFNumberIsFloatType(o) != 0) { double d; CFNumberGetValue(o, 13, &d); return d; }
            long n; // kCFNumberSInt64Type
            CFNumberGetValue(o, 4, &n);
            return n;
        }
        if (type == CFDataGetTypeID()) return new ReadOnlySpan<byte>(CFDataGetBytePtr(o), (int)CFDataGetLength(o)).ToArray();
        if (type == CFArrayGetTypeID())
        {
            var list = new List<object?>();
            for (nint i = 0; i < CFArrayGetCount(o); i++) list.Add(Copy(CFArrayGetValueAtIndex(o, i)));
            return list;
        }
        if (type == CFDictionaryGetTypeID())
        {
            int n = (int)CFDictionaryGetCount(o);
            nint[] keys = new nint[n + 1], values = new nint[n + 1];
            fixed (nint* k = keys, v = values) CFDictionaryGetKeysAndValues(o, k, v);
            var all = new Dictionary<string, object?>();
            for (int i = 0; i < n; i++) all[Read(keys[i])] = Copy(values[i]);
            return all;
        }
        return null;
    }

    /// <summary>A dictionary of numbers, for asking the system a question. The caller releases it.</summary>
    public static nint Numbers(params (string Key, int Value)[] all)
    {
        nint lib = NativeLibrary.Load(Lib), n = all.Length;
        nint* keys = stackalloc nint[all.Length], values = stackalloc nint[all.Length];
        for (int i = 0; i < all.Length; i++) { int v = all[i].Value; keys[i] = Text(all[i].Key); values[i] = CFNumberCreate(0, 3, &v); }
        var made = CFDictionaryCreate(0, keys, values, n, NativeLibrary.GetExport(lib, "kCFTypeDictionaryKeyCallBacks"), NativeLibrary.GetExport(lib, "kCFTypeDictionaryValueCallBacks"));
        for (int i = 0; i < all.Length; i++) CFRelease(values[i]);
        return made;
    }

    // What the system creates for the moment is let go of at the end of each round
    [DllImport("/usr/lib/libobjc.A.dylib")] static extern nint objc_autoreleasePoolPush();
    [DllImport("/usr/lib/libobjc.A.dylib")] static extern void objc_autoreleasePoolPop(nint pool);
    public static void Round(Action work) { var pool = objc_autoreleasePoolPush(); try { work(); } finally { objc_autoreleasePoolPop(pool); } }
}

/// <summary>IOKit, the Mac's list of hardware. Everything here only reads, and needs no password.</summary>
static unsafe class Io
{
    const string Lib = "/System/Library/Frameworks/IOKit.framework/IOKit";
    [DllImport(Lib)] static extern nint IOServiceMatching(string name);
    [DllImport(Lib)] static extern int IOServiceGetMatchingServices(uint port, nint matching, uint* found);
    [DllImport(Lib)] static extern uint IOIteratorNext(uint iterator);
    [DllImport(Lib)] public static extern int IOObjectRelease(uint o);
    [DllImport(Lib)] public static extern int IOObjectRetain(uint o);
    [DllImport(Lib)] static extern byte IOObjectConformsTo(uint o, string name);
    [DllImport(Lib)] static extern int IORegistryEntryGetName(uint entry, byte* name);
    [DllImport(Lib)] static extern int IORegistryEntryGetParentEntry(uint entry, string plane, uint* parent);
    [DllImport(Lib)] static extern int IORegistryEntryCreateCFProperties(uint entry, nint* all, nint allocator, uint options);
    [DllImport(Lib)] static extern nint IORegistryEntryCreateCFProperty(uint entry, nint key, nint allocator, uint options);
    [DllImport(Lib)] static extern nint IORegistryEntrySearchCFProperty(uint entry, string plane, nint key, nint allocator, uint options);
    [DllImport(Lib)] public static extern int IOServiceOpen(uint service, uint task, uint type, uint* connection);
    [DllImport(Lib)] public static extern int IOConnectCallStructMethod(uint connection, uint selector, void* input, nint inputSize, void* output, nint* outputSize);
    [DllImport(Lib)] public static extern int IOCreatePlugInInterfaceForService(uint service, nint pluginType, nint interfaceType, nint** plugin, int* score);

    [DllImport(Lib)] static extern int IOPMCopyCPUPowerStatus(nint* status);
    const string Objects = "/usr/lib/libobjc.A.dylib";
    [DllImport(Objects)] static extern nint objc_getClass(string name);
    [DllImport(Objects)] static extern nint sel_registerName(string name);
    [DllImport(Objects)] static extern nint objc_msgSend(nint to, nint what);
    static nint _process;

    /// <summary>macOS says so itself: an Intel Mac with a speed limit under 100%, any Mac with a thermal state of serious or critical.</summary>
    public static bool SlowedByHeat()
    {
        nint status = 0;
        if (IOPMCopyCPUPowerStatus(&status) == 0 && status != 0 && Take(status) is Dictionary<string, object?> d && d.Number("CPU_Speed_Limit") < 100) return true;
        if (_process == 0)
        {
            NativeLibrary.Load("/System/Library/Frameworks/Foundation.framework/Foundation");
            _process = objc_msgSend(objc_getClass("NSProcessInfo"), sel_registerName("processInfo"));
        }
        return _process != 0 && objc_msgSend(_process, sel_registerName("thermalState")) >= 2;
    }

    /// <summary>Every device of a class. The caller releases each.</summary>
    public static List<uint> All(string kind)
    {
        var list = new List<uint>();
        uint i, one;
        if (IOServiceGetMatchingServices(0, IOServiceMatching(kind), &i) != 0) return list;
        while ((one = IOIteratorNext(i)) != 0) list.Add(one);
        _ = IOObjectRelease(i);
        return list;
    }

    public static string Name(uint entry) { var b = stackalloc byte[128]; return IORegistryEntryGetName(entry, b) == 0 ? Marshal.PtrToStringUTF8((nint)b) ?? "" : ""; }
    public static bool Is(uint entry, string kind) => IOObjectConformsTo(entry, kind) != 0;
    public static uint Parent(uint entry) { uint p; return IORegistryEntryGetParentEntry(entry, "IOService", &p) == 0 ? p : 0; }

    static object? Take(nint o) { if (o == 0) return null; var copy = Cf.Copy(o); Cf.CFRelease(o); return copy; }
    public static object? Get(uint entry, string key) => Take(IORegistryEntryCreateCFProperty(entry, Cf.Text(key), 0, 0));
    /// <summary>The same, also asking what the device is attached to.</summary>
    public static object? Above(uint entry, string key) => Take(IORegistryEntrySearchCFProperty(entry, "IOService", Cf.Text(key), 0, 3));
    public static Dictionary<string, object?> Everything(uint entry)
    {
        nint all = 0;
        return IORegistryEntryCreateCFProperties(entry, &all, 0, 0) == 0 && Take(all) is Dictionary<string, object?> d ? d : [];
    }

    public static double? Number(this Dictionary<string, object?>? d, string key) => d?.GetValueOrDefault(key) switch { double v => v, long v => v, _ => null };
    public static string? String(this Dictionary<string, object?>? d, string key) => (d?.GetValueOrDefault(key) as string)?.Trim();
    public static Dictionary<string, object?>? Inner(this Dictionary<string, object?>? d, string key) => d?.GetValueOrDefault(key) as Dictionary<string, object?>;
}

/// <summary>The System Management Controller: the chip that knows a Mac's temperatures, fans, voltages and watts, each under a four-letter key.</summary>
sealed unsafe class Smc
{
    [StructLayout(LayoutKind.Explicit, Size = 80)]
    struct Message
    {
        [FieldOffset(0)] public uint Key;
        [FieldOffset(28)] public uint Size;
        [FieldOffset(32)] public uint Type;
        [FieldOffset(40)] public byte Result;
        [FieldOffset(42)] public byte Command;
        [FieldOffset(44)] public uint Index;
        [FieldOffset(48)] public fixed byte Data[32];
    }

    readonly uint _connection;
    readonly Dictionary<string, (uint Size, string Type)> _kinds = [];
    Smc(uint connection) => _connection = connection;

    public static Smc? Open()
    {
        foreach (var kind in new[] { "AppleSMC", "AppleSMCKeysEndpoint" })
            foreach (var service in Io.All(kind))
            {
                uint c = 0;
                int bad = Io.IOServiceOpen(service, Mac.Task, 0, &c);
                _ = Io.IOObjectRelease(service);
                if (bad == 0 && new Smc(c) is var smc && smc.Count > 0) return smc;
            }
        return null;
    }

    bool Call(ref Message m)
    {
        Message answer = default;
        nint size = sizeof(Message);
        fixed (Message* q = &m) if (Io.IOConnectCallStructMethod(_connection, 2, q, size, &answer, &size) != 0 || answer.Result != 0) return false;
        m = answer;
        return true;
    }

    internal static uint Code(string key) => (uint)key[0] << 24 | (uint)key[1] << 16 | (uint)key[2] << 8 | key[3];
    internal static string Name(uint code) => new([(char)(code >> 24), (char)(code >> 16 & 255), (char)(code >> 8 & 255), (char)(code & 255)]);
    public int Count => (int)(Read("#KEY") ?? 0);

    public List<string> Keys()
    {
        var all = new List<string>();
        for (int i = 0, n = Count; i < n; i++)
        {
            var m = new Message { Command = 8, Index = (uint)i };
            if (Call(ref m)) all.Add(Name(m.Key));
        }
        return all;
    }

    public double? Read(string key)
    {
        if (key.Length != 4) return null;
        if (!_kinds.TryGetValue(key, out var kind))
        {
            var ask = new Message { Key = Code(key), Command = 9 };
            kind = Call(ref ask) ? (ask.Size, Name(ask.Type)) : default;
            _kinds[key] = kind;
        }
        if (kind.Size is 0 or > 32) return null;
        var m = new Message { Key = Code(key), Size = kind.Size, Command = 5 };
        return Call(ref m) ? Value(kind.Type, new ReadOnlySpan<byte>(m.Data, (int)kind.Size)) : null;
    }

    /// <summary>Intel Macs mostly use fixed-point numbers, highest byte first; Apple silicon uses ordinary floats.</summary>
    internal static double? Value(string type, ReadOnlySpan<byte> b)
    {
        double Whole(ReadOnlySpan<byte> b) { double v = 0; foreach (var x in b) v = v * 256 + x; return v; }
        double? v = type switch
        {
            "flt " when b.Length == 4 => BitConverter.ToSingle(b),
            "ioft" when b.Length == 8 => BitConverter.ToInt64(b) / 65536.0,
            "ui8 " or "ui16" or "ui32" => Whole(b),
            "si8 " when b.Length == 1 => (sbyte)b[0],
            "si16" when b.Length == 2 => (short)(b[0] << 8 | b[1]),
            // sp78: a sign, 7 bits before the point and 8 after; fpe2: 14 bits before the point and 2 after
            _ when b.Length == 2 && type.StartsWith("sp") && Bits(type[3]) is { } after => (short)(b[0] << 8 | b[1]) / Math.Pow(2, after),
            _ when b.Length == 2 && type.StartsWith("fp") && Bits(type[3]) is { } after => (ushort)(b[0] << 8 | b[1]) / Math.Pow(2, after),
            _ => null,
        };
        return v is { } d && double.IsFinite(d) ? v : null;
    }
    static int? Bits(char c) => Uri.IsHexDigit(c) ? Convert.ToInt32(c.ToString(), 16) : null;
}

/// <summary>Temperature sensors Apple silicon also lists as input devices; on early versions of macOS 12 and 13 the only way to the M1's.</summary>
static class Hid
{
    const string Lib = "/System/Library/Frameworks/IOKit.framework/IOKit";
    [DllImport(Lib)] static extern nint IOHIDEventSystemClientCreate(nint allocator);
    [DllImport(Lib)] static extern int IOHIDEventSystemClientSetMatching(nint client, nint matching);
    [DllImport(Lib)] static extern nint IOHIDEventSystemClientCopyServices(nint client);
    [DllImport(Lib)] static extern nint IOHIDServiceClientCopyProperty(nint service, nint key);
    [DllImport(Lib)] static extern nint IOHIDServiceClientCopyEvent(nint service, long type, int options, long time);
    [DllImport(Lib)] static extern double IOHIDEventGetFloatValue(nint e, long field);
    static nint _client;

    public static List<(string Name, double Value)> Temperatures()
    {
        const long temperature = 15;
        var found = new List<(string, double)>();
        if (_client == 0)
        {
            _client = IOHIDEventSystemClientCreate(0);
            if (_client == 0) return found;
            var ask = Cf.Numbers(("PrimaryUsagePage", 0xff00), ("PrimaryUsage", 5));
            _ = IOHIDEventSystemClientSetMatching(_client, ask);
            Cf.CFRelease(ask);
        }
        var services = IOHIDEventSystemClientCopyServices(_client);
        if (services == 0) return found;
        for (nint i = 0; i < Cf.CFArrayGetCount(services); i++)
        {
            var s = Cf.CFArrayGetValueAtIndex(services, i);
            var name = IOHIDServiceClientCopyProperty(s, Cf.Text("Product"));
            if (name == 0) continue;
            var e = IOHIDServiceClientCopyEvent(s, temperature, 0, 0);
            if (e != 0)
            {
                double v = IOHIDEventGetFloatValue(e, temperature << 16);
                if (v is > 1 and < 150) found.Add((Cf.Read(name), v));
                Cf.CFRelease(e);
            }
            Cf.CFRelease(name);
        }
        Cf.CFRelease(services);
        return found;
    }
}

/// <summary>Apple silicon's own counters: energy used, and how long each core and the graphics spent at each speed.</summary>
sealed unsafe class Report
{
    const string Lib = "/usr/lib/libIOReport.dylib";
    [DllImport(Lib)] static extern nint IOReportCopyChannelsInGroup(nint group, nint sub, ulong a, ulong b, ulong c);
    [DllImport(Lib)] static extern void IOReportMergeChannels(nint into, nint from, nint none);
    [DllImport(Lib)] static extern nint IOReportCreateSubscription(nint none, nint channels, nint* subscribed, ulong id, nint no);
    [DllImport(Lib)] static extern nint IOReportCreateSamples(nint subscription, nint channels, nint none);
    [DllImport(Lib)] static extern nint IOReportCreateSamplesDelta(nint before, nint after, nint none);
    [DllImport(Lib)] static extern nint IOReportChannelGetGroup(nint c);
    [DllImport(Lib)] static extern nint IOReportChannelGetSubGroup(nint c);
    [DllImport(Lib)] static extern nint IOReportChannelGetChannelName(nint c);
    [DllImport(Lib)] static extern nint IOReportChannelGetUnitLabel(nint c);
    [DllImport(Lib)] static extern long IOReportSimpleGetIntegerValue(nint c, int i);
    [DllImport(Lib)] static extern int IOReportStateGetCount(nint c);
    [DllImport(Lib)] static extern nint IOReportStateGetNameForIndex(nint c, int i);
    [DllImport(Lib)] static extern long IOReportStateGetResidency(nint c, int i);

    public sealed record Channel(string Group, string Sub, string Name, string Unit, long Value, List<(string State, long Time)> States);

    readonly nint _subscription, _channels;
    nint _before;
    long _at;

    Report(nint subscription, nint channels) => (_subscription, _channels) = (subscription, channels);

    public static Report? Open(params (string Group, string? Sub)[] wanted)
    {
        nint all = 0;
        foreach (var (group, sub) in wanted)
        {
            var some = IOReportCopyChannelsInGroup(Cf.Text(group), sub is null ? 0 : Cf.Text(sub), 0, 0, 0);
            if (some == 0) continue;
            if (all == 0) { all = some; continue; }
            IOReportMergeChannels(all, some, 0);
            Cf.CFRelease(some);
        }
        if (all == 0) return null;
        nint subscribed = 0, subscription = IOReportCreateSubscription(0, all, &subscribed, 0, 0);
        return subscription == 0 || subscribed == 0 ? null : new(subscription, subscribed);
    }

    /// <summary>What was counted since the last call, and over how many seconds.</summary>
    public (List<Channel> Channels, double Seconds) Read()
    {
        var list = new List<Channel>();
        var now = IOReportCreateSamples(_subscription, _channels, 0);
        long at = System.Diagnostics.Stopwatch.GetTimestamp();
        if (now == 0) return (list, 0);
        var (before, since) = (_before, _at);
        (_before, _at) = (now, at);
        if (before == 0) return (list, 0);
        var delta = IOReportCreateSamplesDelta(before, now, 0);
        Cf.CFRelease(before);
        if (delta == 0) return (list, 0);
        var items = Cf.CFDictionaryGetValue(delta, Cf.Text("IOReportChannels"));
        for (nint i = 0; items != 0 && i < Cf.CFArrayGetCount(items); i++)
        {
            var c = Cf.CFArrayGetValueAtIndex(items, i);
            string group = Cf.Read(IOReportChannelGetGroup(c)), sub = Cf.Read(IOReportChannelGetSubGroup(c)), name = Cf.Read(IOReportChannelGetChannelName(c)), unit = Cf.Read(IOReportChannelGetUnitLabel(c)).Trim();
            var states = new List<(string, long)>();
            long value = 0;
            if (unit is "mJ" or "uJ" or "nJ" && group == "Energy Model") value = IOReportSimpleGetIntegerValue(c, 0);
            else if (group is "CPU Stats" or "GPU Stats" || (group == "PMP" && sub == "Energy"))
                for (int n = 0, all = IOReportStateGetCount(c); n < all; n++) states.Add((Cf.Read(IOReportStateGetNameForIndex(c, n)), IOReportStateGetResidency(c, n)));
            list.Add(new(group, sub, name, unit, value, states));
        }
        Cf.CFRelease(delta);
        return (list, System.Diagnostics.Stopwatch.GetElapsedTime(since, at).TotalSeconds);
    }
}

/// <summary>What a drive says about its own health (SMART), through the interfaces macOS gives for it.</summary>
static unsafe class Smart
{
    public sealed record Health(string Word, int? Life, double? Temp, double? WrittenTb, long? Hours);

    /// <summary>Null when the drive, or what it is plugged into, does not pass this on; most USB enclosures do not.</summary>
    public static Health? Read(uint media)
    {
        _ = Io.IOObjectRetain(media);
        for (uint at = media; at != 0;)
        {
            bool nvme = Io.Get(at, "NVMe SMART Capable") is true, ata = !nvme && Io.Get(at, "SMART Capable") is true;
            if (nvme || ata) { var h = Ask(at, nvme); _ = Io.IOObjectRelease(at); return h; }
            uint up = Io.Parent(at);
            _ = Io.IOObjectRelease(at);
            at = up;
        }
        return null;
    }

    static nint Id(string text) => Cf.CFUUIDCreateFromString(0, Cf.Text(text));
    static readonly nint Plugin = Id("C244E858-109C-11D4-91D4-0050E4C6426F"),
        NvmeClient = Id("AA0FA6F9-C2D6-457F-B10B-59A13253292F"), Nvme = Id("CCD1DB19-FD9A-4DAF-BF95-12454B230AB6"),
        AtaClient = Id("24514B7A-2804-11D6-8A02-003065704866"), Ata = Id("08ABE21C-20D4-11D6-8DF6-0003935A76B2");

    // Both are COM-style objects: a pointer to a table of functions, the first four being spare, QueryInterface, AddRef and Release
    static Health? Ask(uint device, bool nvme)
    {
        nint* plugin = null;
        int score;
        if (Io.IOCreatePlugInInterfaceForService(device, nvme ? NvmeClient : AtaClient, Plugin, &plugin, &score) != 0 || plugin == null) return null;
        try
        {
            nint* smart = null;
            var table = (nint*)*plugin;
            if (((delegate* unmanaged<nint*, Cf.Uuid, nint**, int>)table[1])(plugin, Cf.CFUUIDGetUUIDBytes(nvme ? Nvme : Ata), &smart) != 0 || smart == null) return null;
            try { return nvme ? AskNvme(smart) : AskAta(smart); }
            finally { ((delegate* unmanaged<nint*, uint>)((nint*)*smart)[3])(smart); }
        }
        finally { ((delegate* unmanaged<nint*, uint>)((nint*)*plugin)[3])(plugin); }
    }

    static Health? AskNvme(nint* smart)
    {
        var b = stackalloc byte[4096];
        new Span<byte>(b, 4096).Clear();
        if (((delegate* unmanaged<nint*, void*, int>)((nint*)*smart)[5])(smart, b) != 0) return null;
        return FromNvme(new ReadOnlySpan<byte>(b, 512));
    }

    internal static Health FromNvme(ReadOnlySpan<byte> b)
    {
        byte warning = b[0], spare = b[3], least = b[4], worn = b[5];
        double kelvin = BitConverter.ToUInt16(b[1..]);
        bool bad = (warning & 0b1100) != 0, watch = (warning & 1) != 0 || worn >= 90 || spare < least; // unreliable or read-only; low on spares or nearly worn out
        return new(bad ? "BAD" : watch ? "CAUTION" : "GOOD", Math.Max(0, 100 - worn), kelvin is > 250 and < 420 ? kelvin - 273 : null,
            BitConverter.ToUInt64(b[48..]) * 512000.0 / 1e12, (long)BitConverter.ToUInt64(b[128..]));
    }

    static Health? AskAta(nint* smart)
    {
        var table = (nint*)*smart;
        byte over = 0;
        ((delegate* unmanaged<nint*, byte, int>)table[5])(smart, 1); // switches the drive's own reporting on, which it normally is
        if (((delegate* unmanaged<nint*, byte*, int>)table[7])(smart, &over) != 0) return null;
        double? temp = null;
        long? hours = null;
        var b = stackalloc byte[512];
        new Span<byte>(b, 512).Clear();
        if (((delegate* unmanaged<nint*, void*, int>)table[9])(smart, b) == 0)
            for (int i = 2; i < 2 + 30 * 12; i += 12)
                if (b[i] is 194 or 190 && temp is null && b[i + 5] is > 5 and < 100) temp = b[i + 5];
                else if (b[i] == 9) hours = *(uint*)(b + i + 5) & 0xffffff;
        return new(over != 0 ? "BAD" : "GOOD", null, temp, null, hours);
    }
}
