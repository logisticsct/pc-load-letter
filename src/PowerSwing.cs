using System.Globalization;

namespace PCLoadMonitor;

/// <summary>
/// The power swing test: the processor and the graphics jump between idle and full load at the same moment, which is what a weak or
/// failing power supply cannot follow. It says when to hold still and when to go, and keeps a note on the drive about how far it got,
/// because a power supply that gives up takes the whole PC with it.
/// </summary>
public sealed class PowerSwing : IDisposable
{
    public static readonly (string Name, int Seconds)[] Steps = [("warm-up", 60), ("slow jumps", 180), ("fast jumps", 180), ("random jumps", 180)];
    public static readonly TimeSpan Length = TimeSpan.FromSeconds(Steps.Sum(s => s.Seconds));

    readonly Action<bool> _hold;
    readonly Action<string> _log;
    readonly Func<string> _parts;
    readonly string _runLog;
    readonly DateTime _runStarted, _started = DateTime.Now;
    readonly CancellationTokenSource _stop = new();
    readonly Task _work;

    public int Step { get; private set; }
    public int Jumps { get; private set; }
    public bool Done { get; private set; }
    /// <summary>Finished or given up.</summary>
    public bool Over => _work.IsCompleted;
    public bool Holding { get; private set; }
    public DateTime Ends => _started + Length / Speed;
    public string Now => $"Power swing: {Steps[Step].Name}, step {Step + 1} of {Steps.Length}";

    /// <param name="hold">Told true when everything must stand still, false when it must run flat out.</param>
    /// <param name="parts">How the parts are doing, for the note.</param>
    public PowerSwing(Action<bool> hold, Func<string> parts, DateTime runStarted, string runLog, Action<string> log)
    {
        (_hold, _parts, _runStarted, _runLog, _log) = (hold, parts, runStarted, runLog, log);
        PowerNote.Working = true;
        _work = Task.Factory.StartNew(Work, TaskCreationOptions.LongRunning);
    }

#if DEMO
    static readonly double Speed = double.TryParse(Environment.GetEnvironmentVariable("PLL_SWING"), NumberStyles.Float, CultureInfo.InvariantCulture, out var s) && s > 0 ? s : 1; // to try it out in less time
#else
    const double Speed = 1;
#endif

    void Work()
    {
        try
        {
            var dice = new Random();
            for (int i = 0; i < Steps.Length; i++)
            {
                Step = i;
                Write();
                _log($"Power swing: step {i + 1} of {Steps.Length}, {Steps[i].Name}");
                var ends = DateTime.UtcNow.AddSeconds(Steps[i].Seconds / Speed);
                while (DateTime.UtcNow < ends)
                {
                    if (i == 0) { Wait(TimeSpan.FromSeconds(5)); Write(); continue; }
                    double quiet = i == 1 ? 5 : i == 2 ? 1 : 0.2 + dice.NextDouble() * 2.8, loud = i == 1 ? 5 : i == 2 ? 1 : 0.2 + dice.NextDouble() * 2.8;
                    Set(true);
                    Wait(TimeSpan.FromSeconds(quiet / Math.Min(Speed, 5)));
                    Set(false);
                    Jumps++;
                    Wait(TimeSpan.FromSeconds(loud / Math.Min(Speed, 5)));
                    if (Environment.TickCount64 - _wrote > 8000) Write();
                }
            }
            Done = true;
            _log($"Power swing: done, {Jumps} jumps, and the {PowerNote.Pc} stayed on");
        }
        catch (OperationCanceledException) { }
        catch (Exception e) { _log("Power swing test stopped: " + e.Message); }
        finally { Set(false); PowerNote.Clear(); }
    }

    void Set(bool quiet) { if (Holding == quiet) return; Holding = quiet; _hold(quiet); }
    void Wait(TimeSpan t) { if (t > TimeSpan.Zero && _stop.Token.WaitHandle.WaitOne(t)) throw new OperationCanceledException(); }
    long _wrote;
    void Write() { _wrote = Environment.TickCount64; PowerNote.Write(new(Step, Jumps, DateTime.Now - _runStarted, _parts(), _runLog), _log); }

    public void Dispose()
    {
        _stop.Cancel();
        try { _work.Wait(3000); } catch (AggregateException) { }
    }
}

/// <summary>How far the power swing test got before the PC went down.</summary>
public sealed record PowerDown(int Step, int Jumps, TimeSpan After, string Parts, string RunLog)
{
    public string Where => $"The {PowerNote.Pc} shut off at step {Math.Clamp(Step, 0, PowerSwing.Steps.Length - 1) + 1}, {PowerSwing.Steps[Math.Clamp(Step, 0, PowerSwing.Steps.Length - 1)].Name}, after about {(int)After.TotalMinutes} min {After.Seconds} s.";
}

/// <summary>The note on the drive. It is there only while the test runs, so finding one after a restart means that the PC went down.</summary>
public static class PowerNote
{
    // Two, written in turn: if the power goes in the middle of one, the other is still whole
    static readonly string[] Files = [.. new[] { "power-test-1.txt", "power-test-2.txt" }.Select(f => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "PC Load Letter", f))];
    static int _turn;
    static readonly object Gate = new();
#if MAC
    public static string Pc => Mac.Pc;
    static string Boot => Mac.BootId ?? "";
#else
    public const string Pc = "PC";
    static string Boot => "";
#endif
    static bool _working;
    /// <summary>True from the start of the test. Closing the app in any ordinary way then takes the note with it.</summary>
    public static bool Working
    {
        set
        {
            if (value && !_hooked) { _hooked = true; AppDomain.CurrentDomain.ProcessExit += (_, _) => { if (_working) Clear(); }; }
            _working = value;
        }
    }
    static bool _hooked;

    public static void Write(PowerDown d, Action<string> log)
    {
        lock (Gate)
            try
            {
                if (!_working) return;
                Directory.CreateDirectory(Path.GetDirectoryName(Files[0])!);
                var text = string.Join('\n', d.Step, d.Jumps, ((long)d.After.TotalSeconds), d.Parts, d.RunLog, DateTime.UtcNow.Ticks, Environment.TickCount64, Boot, "end");
                // Past every cache and onto the drive, or it would be gone together with the power
                using var f = new FileStream(Files[_turn++ % 2], FileMode.Create, FileAccess.Write, FileShare.Read, 4096, FileOptions.WriteThrough);
                f.Write(System.Text.Encoding.UTF8.GetBytes(text));
                f.Flush(true);
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { log("The power test's note could not be saved: " + e.Message); }
    }

    public static void Clear()
    {
        lock (Gate)
        {
            _working = false;
            foreach (var f in Files) try { File.Delete(f); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        }
    }

    /// <summary>Called once when the app starts. Returns what happened if the PC went down during the test, and takes the note away.</summary>
    public static PowerDown? Take()
    {
        try
        {
            var t = Files.Where(File.Exists).Select(f => File.ReadAllText(f).Split('\n')).Where(n => n.Length == 9 && n[8] == "end").MaxBy(n => long.Parse(n[5]));
            if (t is null) { if (!Files.Any(File.Exists) || Others()) return null; Clear(); return null; }
            bool restarted = Restarted(long.Parse(t[5]), long.Parse(t[6]), t[7]);
            // Another copy of the app may be in the middle of the test: then the note is still being written
            if (!restarted && Others()) return null;
            Clear();
            if (!restarted) return null; // only the app went away, not the PC
            var down = new PowerDown(int.Parse(t[0]), int.Parse(t[1]), TimeSpan.FromSeconds(long.Parse(t[2])), t[3], t[4]);
            try { if (File.Exists(down.RunLog)) File.AppendAllText(down.RunLog, $"{Environment.NewLine}{DateTime.Now:HH:mm:ss}  Result: FAIL. {down.Where} Possible power fault.{Environment.NewLine}"); }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
            return down;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or FormatException or OverflowException) { Clear(); return null; }
    }

    static bool Others()
    {
        using var me = System.Diagnostics.Process.GetCurrentProcess();
        return System.Diagnostics.Process.GetProcessesByName(me.ProcessName).Length > 1;
    }

    /// <summary>Whether the PC has started anew since the note: by its own name for this start where there is one, otherwise by how long it has been on.</summary>
    static bool Restarted(long at, long tick, string boot)
    {
        if (boot != "" && Boot != "") return boot != Boot;
        long now = Environment.TickCount64;
        return now < tick || (DateTime.UtcNow.Ticks - at) / TimeSpan.TicksPerMillisecond - (now - tick) > 30000; // a clock that was set right in between is off by less
    }
}
