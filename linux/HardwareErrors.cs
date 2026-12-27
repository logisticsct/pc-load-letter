using System.Text.Json;

namespace PCLoadMonitor;

/// <summary>Finds the hardware faults Linux itself records in its kernel log: processor and memory errors, graphics resets, drives that fail.</summary>
public static class HardwareErrors
{
    /// <summary>New messages since the given time, with the part at fault (0 CPU, 1 RAM, 2 GPU, 3 SSD, -1 not named), or null if they cannot be read.</summary>
    public static List<(string Id, string Text, int Part)>? Since(DateTime start)
    {
        try
        {
            var text = Linux.Run("journalctl", "--dmesg", "--quiet", "--no-pager", "--output=json", $"--since=@{new DateTimeOffset(start).ToUnixTimeSeconds()}");
            var found = new List<(string, string, int)>();
            foreach (var line in text.Split('\n'))
            {
                if (line.Length < 3 || found.Count >= 200) continue;
                using var d = JsonDocument.Parse(line);
                if (!d.RootElement.TryGetProperty("MESSAGE", out var m) || m.ValueKind != JsonValueKind.String || m.GetString() is not { } said) continue;
                if (Part(said) is { } part) found.Add((d.RootElement.TryGetProperty("__CURSOR", out var c) ? c.GetString()! : line, said.Length > 160 ? said[..160] + "…" : said, part));
            }
            return found;
        }
        catch (Exception) { return null; } // optional information; never let it stop a test
    }

    /// <summary>The part a kernel message is about, or null if it is no hardware fault. One message for each fault: the kernel says more around it.</summary>
    internal static int? Part(string s)
    {
        bool Has(string what) => s.Contains(what, StringComparison.OrdinalIgnoreCase);
        if (Has("EDAC") && (Has(" CE ") || Has(" UE "))) return 1;
        if (Has("NVRM: Xid")) return 2;
        if ((Has("amdgpu") || Has("radeon")) && (Has("ring") && Has("timeout") || Has("GPU reset begin"))) return 2;
        if ((Has("i915") || Has("xe 0000")) && (Has("GPU HANG") || Has("Engine reset"))) return 2;
        if (Has("[Hardware Error]: Machine check events logged") || Has("mce: [Hardware Error]: CPU")) return 0;
        if (Has("Hardware Error]: Hardware error from APEI")) return -1;
        if (Has("critical medium error") || (Has("nvme") && (Has("controller is down") || (Has(" QID ") && Has("timeout"))))) return 3;
        return null;
    }
}
