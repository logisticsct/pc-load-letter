using System.Diagnostics;
using System.Globalization;

namespace PCLoadMonitor;

/// <summary>What is known about the graphics card's own memory. Anything the card does not say stays empty.</summary>
public readonly record struct VramInfo(double? UsedGb, double? TotalGb, double? Temp, double? Mhz, string Card)
{
    public double? Percent => UsedGb is { } u && TotalGb is > 0 and { } t ? Math.Clamp(100 * u / t, 0, 100) : null;

    /// <summary>The kind of memory, for cards that only ever came with one kind; otherwise its clock speed, which the card reports itself.</summary>
    public string Kind
    {
        get
        {
            string c = Card.ToUpperInvariant();
            bool Has(params string[] any) => any.Any(c.Contains);
            bool laptop = Has("LAPTOP", "MOBILE", "MAX-Q");
            if (Has("RTX 5060", "RTX 5070", "RTX 5080", "RTX 5090")) return "GDDR7";
            if (!laptop && Has("RTX 4080", "RTX 4090", "RTX 3080", "RTX 3090")) return "GDDR6X";
            if (Has("RTX 4060", "RTX 4050", "RTX 3060 LAPTOP", "RX 6600", "RX 6700", "RX 6800", "RX 6900", "RX 6950", "RX 7600", "RX 7700", "RX 7800", "RX 7900", "RX 9060", "RX 9070")) return "GDDR6";
            return Mhz is > 0 and { } m ? $"{m:0} MHz" : "--";
        }
    }
}

/// <summary>
/// The video memory test. It works in a process of its own ("--vram"), so that a graphics crash cannot take the monitor down, and
/// writes the memory test's patterns with the graphics chip itself. This class starts and stops that process and listens to it.
/// </summary>
public sealed class VramTest : IDisposable
{
    public const int BlockBytes = 256 * 1024 * 1024;
    /// <summary>How much of the free video memory is tested.</summary>
    public const double Share = 0.8;

    readonly Process _proc;
    readonly Action<string> _log;
    volatile bool _stopping;
    long _bad;

    /// <summary>Six patterns, each written then checked: twelve steps to a pass. -1 until the memory is reserved.</summary>
    public int Step { get; private set; } = -1;
    public double StepDone { get; private set; }
    public int Passes { get; private set; }
    /// <summary>How much is being tested, and how much has been read back and compared so far.</summary>
    public double SizeGb { get; private set; }
    public double CheckedGb { get; private set; }
    /// <summary>Why there is nothing to test, such as graphics without memory of their own.</summary>
    public string? Skipped { get; private set; }
    /// <summary>Where the first wrong word was.</summary>
    public string? FirstBad { get; private set; }
    public bool Failed { get; private set; }
    public long Errors => Interlocked.Read(ref _bad) + (Failed ? 1 : 0);

    public VramTest(Action<string> log)
    {
        _log = log;
        _proc = Process.Start(new ProcessStartInfo(Environment.ProcessPath!, "--vram") { UseShellExecute = false, RedirectStandardInput = true, RedirectStandardOutput = true })
            ?? throw new InvalidOperationException("The video memory test did not start.");
        _ = Task.Run(Listen);
    }

    static double N(string s) => double.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out var v) ? v : 0;

    async Task Listen()
    {
        bool up = false, over = false;
        try
        {
            while (await _proc.StandardOutput.ReadLineAsync() is { } line)
            {
                var p = line.Split(';');
                switch (p[0])
                {
                    case "SIZE" when p.Length > 2: up = true; SizeGb = N(p[1]); _log($"Video memory: testing {SizeGb:0.00} GB of {N(p[2]):0.0} GB free"); break;
                    case "AT" when p.Length > 4: // pass, step, share of the step, GB checked
                        int pass = (int)N(p[1]), step = (int)N(p[2]);
                        if (pass > Passes + 1) { Passes = pass - 1; if (Environment.TickCount64 - _told > 30000) { _told = Environment.TickCount64; _log($"Video memory: pass {Passes} complete, {Errors} error{(Errors == 1 ? "" : "s")}"); } }
                        (Step, StepDone, CheckedGb) = (step, N(p[3]), N(p[4]));
                        break;
                    case "BAD" when p.Length > 6: // words, GB from the start, pattern, pass, written, read
                        Interlocked.Add(ref _bad, (long)N(p[1]));
                        string where = $"at {N(p[2]):0.00} GB, pattern {p[3]}, pass {p[4]}";
                        if (FirstBad is null) { FirstBad = where; _log("Possible bad video memory: " + where); }
                        if (_reported++ < 50) _log($"VIDEO MEMORY ERROR {where}: wrote {p[5]}, read {p[6]}, {N(p[1]):N0} wrong in this block");
                        break;
                    case "SKIP": over = true; Skipped = line[5..]; _log("Video memory: not tested, " + Skipped); break;
                    case "ERR": over = true; Failed = up; _log((up ? "Video memory test failed: " : "Video memory test did not start: ") + line[4..]); break;
                    case "INFO": _log("Video memory: " + line[5..]); break;
                }
            }
        }
        catch (Exception e) when (e is IOException or InvalidOperationException) { }
        if (_stopping || over) return;
        Failed = up; // before that nothing had run yet, which says nothing about the card
        _log(up ? "Video memory test failed: it crashed. The graphics card or its driver may be unstable" : "Video memory test did not start");
    }
    int _reported;
    long _told = -40000; // a pass takes only seconds; the log needs one now and then

    /// <summary>Nothing moves while it is held: the power swing test's quiet moments.</summary>
    public void Hold(bool on) => Tell(on ? "HOLD;1" : "HOLD;0");

    void Tell(string line)
    {
        try { _proc.StandardInput.WriteLine(line); _proc.StandardInput.Flush(); }
        catch (Exception e) when (e is IOException or InvalidOperationException) { /* it is gone */ }
    }

    public void Dispose()
    {
        _stopping = true;
        try
        {
            _proc.StandardInput.Close(); // it ends by itself when its input ends
            if (!_proc.WaitForExit(6000)) _proc.Kill();
        }
        catch (Exception e) when (e is IOException or InvalidOperationException) { }
        _proc.Dispose();
    }
}

/// <summary>What both kinds of worker share: the order of the work, and the lines sent to the monitor.</summary>
public abstract class VramWorker
{
    public static readonly string[] Patterns = [.. StressTest.PatternNames];
    static readonly object Gate = new();
    static volatile bool _quit;
    static readonly ManualResetEventSlim Go = new(true);
    protected static bool Quit => _quit;

    protected static void Send(FormattableString s) { lock (Gate) try { Console.Out.WriteLine(s.ToString(CultureInfo.InvariantCulture)); Console.Out.Flush(); } catch (IOException) { } }

    protected int Blocks;
    protected long BlockSize = VramTest.BlockBytes;
    /// <summary>Queues one block's work. The answer for an earlier block may come with it.</summary>
    protected abstract void Work(int block, int pattern, int pass, bool check);
    /// <summary>Waits for everything that is queued, and hands in the last answers.</summary>
    protected abstract void Drain();
    /// <summary>Called before anything is written: gives back what others need more.</summary>
    protected virtual void Shrink() { }

    protected void Wrong(int block, int pattern, int pass, uint words, uint at, uint wrote, uint read) =>
        Send($"BAD;{words};{(block * (double)BlockSize + at * 4.0) / (1L << 30):0.000};{Patterns[pattern]};{pass};{wrote:X8};{read:X8}");

    /// <summary>Runs until the monitor closes its end. Start reserves the memory, or says why there is nothing to test and returns false.</summary>
    protected static void Run(Func<VramWorker?> start)
    {
        new Thread(() =>
        {
            try { while (Console.In.ReadLine() is { } line) if (line.StartsWith("HOLD;")) { if (line.EndsWith('1')) Go.Reset(); else Go.Set(); } }
            catch (IOException) { }
            _quit = true;
            Go.Set();
        }) { IsBackground = true }.Start();
        try { start()?.Loop(); }
        catch (Exception e) { Send($"ERR;{e.Message.ReplaceLineEndings(" ")}"); Environment.Exit(1); }
        Environment.Exit(0); // leaves the driver's cleanup to the system, which cannot hang
    }

    void Loop()
    {
        double gb = BlockSize / (double)(1L << 30), done = 0;
        var clock = Stopwatch.StartNew();
        for (int pass = 1; !_quit; pass++)
            for (int step = 0; step < Patterns.Length * 2 && !_quit; step++)
            {
                if (step % 2 == 0) Shrink();
                // Fill everything first, then read it all back, so each value has to survive in the memory itself
                for (int b = 0; b < Blocks && !_quit; b++)
                {
                    Go.Wait();
                    Work(b, step / 2, pass, step % 2 == 1);
                    if (step % 2 == 1) done += gb;
                    if (clock.ElapsedMilliseconds < 250 && b > 0) continue;
                    Send($"AT;{pass};{step};{(b + 1.0) / Blocks:0.000};{done:0.00}");
                    clock.Restart();
                }
                Drain();
            }
    }
}
