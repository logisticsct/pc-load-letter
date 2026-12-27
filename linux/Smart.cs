using System.Runtime.InteropServices;
using System.Text;

namespace PCLoadMonitor;

/// <summary>What a drive says about its own health (SMART), asked for the way smartmontools does. Linux lets only an administrator ask.</summary>
static unsafe class Smart
{
    public sealed record Health(string Word, int? Life, double? Temp, double? WrittenTb, long? Hours);

    [DllImport("libc", SetLastError = true)] static extern int open(string path, int flags);
    [DllImport("libc")] static extern int close(int file);
    [DllImport("libc", SetLastError = true)] static extern int ioctl(int file, nuint request, void* data);

    /// <param name="name">As in /dev: nvme0n1, sda, mmcblk0.</param>
    /// <param name="asleep">The drive has stopped spinning and was left alone.</param>
    public static Health? Read(string name, string model, out bool asleep)
    {
        asleep = false;
        var folder = "/sys/block/" + name;
        if (name.StartsWith("mmcblk")) return FromCard(Linux.Text(folder + "/device/life_time"), Linux.Text(folder + "/device/pre_eol_info"));
        if (!Linux.Root || !(name.StartsWith("nvme") || name.StartsWith("sd"))) return null;
        if (name.StartsWith("sd") && Linux.Text(folder + "/removable") == "1") return null; // memory sticks do not have it, and some choke on the question
        int file = open("/dev/" + name, 0x800 | 0x80000); // read only, without waiting
        if (file < 0) return null;
        try { return name.StartsWith("nvme") ? AskNvme(file) : AskAta(file, model, Linux.Text(folder + "/queue/rotational") == "0", out asleep); }
        finally { _ = close(file); }
    }

    // ---- NVMe ----

    static Health? AskNvme(int file)
    {
        var page = stackalloc byte[512];
        new Span<byte>(page, 512).Clear();
        var ask = stackalloc uint[18];
        new Span<uint>(ask, 18).Clear();
        ask[0] = 0x02; // give a log page
        ask[1] = uint.MaxValue; // of the whole drive
        *(ulong*)(ask + 6) = (ulong)page;
        ask[9] = 512;
        ask[10] = 0x02 | 127u << 16; // the health page, 128 words of it
        ask[16] = 5000; // ms
        return ioctl(file, 0xC0484E41, ask) == 0 ? FromNvme(new ReadOnlySpan<byte>(page, 512)) : null;
    }

    internal static Health FromNvme(ReadOnlySpan<byte> b)
    {
        byte warning = b[0], spare = b[3], least = b[4], worn = b[5];
        double kelvin = BitConverter.ToUInt16(b[1..]);
        bool bad = (warning & 0b1100) != 0, watch = (warning & 1) != 0 || worn >= 90 || spare < least; // unreliable or read-only; low on spares or nearly worn out
        return new(bad ? "BAD" : watch ? "CAUTION" : "GOOD", Math.Max(0, 100 - worn), kelvin is > 250 and < 420 ? kelvin - 273 : null,
            BitConverter.ToUInt64(b[48..]) * 512000.0 / 1e12, (long)BitConverter.ToUInt64(b[128..]));
    }

    // ---- SATA, also behind most USB enclosures ----

    [StructLayout(LayoutKind.Explicit, Size = 88)]
    struct ScsiRequest
    {
        [FieldOffset(0)] public int Id;
        [FieldOffset(4)] public int Direction;
        [FieldOffset(8)] public byte CommandLength;
        [FieldOffset(9)] public byte SenseLength;
        [FieldOffset(12)] public uint Length;
        [FieldOffset(16)] public void* Data;
        [FieldOffset(24)] public byte* Command;
        [FieldOffset(32)] public byte* Sense;
        [FieldOffset(40)] public uint Timeout;
        [FieldOffset(64)] public byte Status;
        [FieldOffset(68)] public ushort Host;
        [FieldOffset(70)] public ushort Driver;
    }

    /// <summary>Hands the drive one ATA command inside a SCSI one. True if it was carried out.</summary>
    static bool Ata(int file, byte command, byte feature, byte* data, byte* sense)
    {
        var c = stackalloc byte[16];
        new Span<byte>(c, 16).Clear();
        c[0] = 0x85;
        c[1] = (byte)(data != null ? 4 << 1 : 3 << 1); // data to read, or none
        c[2] = (byte)(data != null ? 0x0E : 0x20); // one sector, or the drive's answer in its registers
        c[4] = feature;
        c[6] = (byte)(data != null ? 1 : 0);
        if (command == 0xB0) (c[10], c[12]) = (0x4F, 0xC2); // the key to SMART
        c[14] = command;
        new Span<byte>(sense, 32).Clear();
        var r = new ScsiRequest { Id = 'S', Direction = data != null ? -3 : -1, CommandLength = 16, SenseLength = 32, Length = data != null ? 512u : 0, Data = data, Command = c, Sense = sense, Timeout = 5000 };
        if (ioctl(file, 0x2285, &r) != 0 || r.Host != 0) return false;
        return data != null ? r.Status == 0 : (sense[0] & 0x7F) == 0x72 && sense[8] == 0x09;
    }

    static Health? AskAta(int file, string model, bool ssd, out bool asleep)
    {
        var sense = stackalloc byte[32];
        var page = stackalloc byte[512];
        var limits = stackalloc byte[512];
        asleep = false;
        if (!ssd && Ata(file, 0xE5, 0, null, sense) && sense[13] == 0x00) { asleep = true; return null; } // would have to spin up for this
        new Span<byte>(page, 512).Clear();
        if (!Ata(file, 0xB0, 0xD0, page, sense) || !Whole(page)) return null;
        bool? failing = Ata(file, 0xB0, 0xDA, null, sense) ? (sense[17], sense[19]) switch { (0x4F, 0xC2) => false, (0xF4, 0x2C) => true, _ => null } : null;
        new Span<byte>(limits, 512).Clear();
        bool known = Ata(file, 0xB0, 0xD1, limits, sense) && Whole(limits);
        return FromAta(new(page, 512), known ? new(limits, 512) : default, failing, model, ssd);
    }

    /// <summary>The last byte makes the sum of the page zero. Some enclosures answer with something else altogether.</summary>
    static bool Whole(byte* page)
    {
        byte sum = 0, any = 0;
        for (int i = 0; i < 512; i++) { sum += page[i]; any |= page[i]; }
        return sum == 0 && any != 0;
    }

    internal static Health FromAta(ReadOnlySpan<byte> b, ReadOnlySpan<byte> limits, bool? failing, string model, bool ssd)
    {
        double? temp = null, written = null;
        long? hours = null;
        bool watch = false, below = false;
        var values = new Dictionary<byte, byte>();
        for (int i = 2; i < 2 + 30 * 12; i += 12)
        {
            byte id = b[i], value = b[i + 3];
            if (id == 0) continue;
            values[id] = value;
            long raw = BitConverter.ToUInt32(b[(i + 5)..]) | (long)BitConverter.ToUInt16(b[(i + 9)..]) << 32;
            if (id is 194 or 190 && (temp is null || id == 194) && b[i + 5] is > 5 and < 100) temp = b[i + 5];
            else if (id == 9) hours = raw & 0xffffff;
            else if (id is 5 or 197 or 198 && (raw & 0xffffffff) != 0) watch = true; // sectors that were given up on, or could not be read
            if ((id == 241 && model.Contains("Samsung", StringComparison.OrdinalIgnoreCase)) || (id == 246 && model.StartsWith("CT"))) written = raw * 512.0 / 1e12;
            for (int l = 2; !limits.IsEmpty && l < 2 + 30 * 12; l += 12)
                if (limits[l] == id && limits[l + 1] is > 0 and < 254 && value <= limits[l + 1] && (b[i + 1] & 1) != 0) below = true; // of the kind that comes before a failure
        }
        // Each maker keeps the life left somewhere else
        byte at = model.Contains("Samsung", StringComparison.OrdinalIgnoreCase) ? (byte)177 : model.StartsWith("CT") || model.Contains("Micron") ? (byte)202 : model.Contains("INTEL") ? (byte)233 : (byte)231;
        int? life = ssd && values.TryGetValue(at, out var left) && left is > 0 and <= 100 ? left : null;
        return new(failing == true || below ? "BAD" : watch || life <= 10 ? "CAUTION" : "GOOD", life, temp, written, hours);
    }

    // ---- eMMC, in small laptops ----

    /// <summary>Wear in steps of ten percent, for each of two kinds of cells: "0x01 0x02".</summary>
    internal static Health? FromCard(string? life, string? end)
    {
        static int Hex(string? s) { try { return Convert.ToInt32(s, 16); } catch (Exception e) when (e is FormatException or ArgumentException or OverflowException) { return 0; } }
        int worn = (life ?? "").Split(' ', StringSplitOptions.RemoveEmptyEntries).Select(Hex).DefaultIfEmpty().Max(), spare = end is { Length: > 0 } ? Hex(end) : 0;
        if (worn is < 1 or > 11) return null;
        return new(spare == 3 || worn == 11 ? "BAD" : spare == 2 || worn == 10 ? "CAUTION" : "GOOD", Math.Max(0, 100 - worn * 10), null, null, null);
    }
}
