namespace PCLoadMonitor;

/// <summary>Finds the hardware faults macOS itself records: graphics restarts, and crashes of the whole Mac.</summary>
public static class HardwareErrors
{
    /// <summary>New reports since the given time, with the part at fault (2 GPU, -1 not named), or null if they cannot be read.</summary>
    public static List<(string Id, string Text, int Part)>? Since(DateTime start)
    {
        if (!Mac.Is) return [];
        try
        {
            var found = new List<(string, string, int)>();
            foreach (var f in new DirectoryInfo("/Library/Logs/DiagnosticReports").EnumerateFiles())
            {
                if (f.CreationTime < start || f.LastWriteTime < start || f.Name.StartsWith('.')) continue;
                if (f.Name.StartsWith("gpuEvent", StringComparison.OrdinalIgnoreCase) || f.Extension == ".gpuRestart") found.Add((f.Name, "the graphics stopped responding and were restarted", 2));
                else if (f.Extension == ".panic" || f.Name.StartsWith("panic-full")) found.Add((f.Name, "macOS itself crashed (kernel panic)", -1));
            }
            return found;
        }
        catch (Exception) { return null; } // optional information; never let it stop a test
    }
}
