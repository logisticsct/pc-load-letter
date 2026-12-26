using System.Diagnostics.Eventing.Reader;

namespace PCLoadMonitor;

/// <summary>Counts hardware faults Windows itself records (WHEA: CPU, memory and PCIe errors, plus graphics driver resets).</summary>
public static class HardwareErrors
{
    /// <summary>New entries since the given time, with the part at fault (0 CPU, 1 RAM, 2 GPU, -1 not named), or null if the event log cannot be read.</summary>
    public static List<(long Id, string Text, int Part)>? Since(DateTime start)
    {
        try
        {
            var utc = start.ToUniversalTime().ToString("yyyy-MM-ddTHH:mm:ss.fffZ");
            var q = new EventLogQuery("System", PathType.LogName,
                $"*[System[(Provider[@Name='Microsoft-Windows-WHEA-Logger'] or (Provider[@Name='Display'] and EventID=4101)) and TimeCreated[@SystemTime>='{utc}']]]");
            using var reader = new EventLogReader(q);
            var found = new List<(long, string, int)>();
            while (found.Count < 200 && reader.ReadEvent() is { } e)
                using (e)
                    found.Add((e.RecordId ?? 0, e.ProviderName == "Display" ? "graphics driver stopped responding and was reset" : $"hardware error reported by Windows (WHEA event {e.Id})",
                        e.ProviderName == "Display" ? 2 : e.Id switch { 18 or 19 => 0, 46 or 47 => 1, _ => -1 })); // processor core, memory
            return found;
        }
        catch (Exception) { return null; } // the log is optional information; never let it stop a test
    }
}
