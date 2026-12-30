using System.Diagnostics;
using System.Globalization;

namespace PCLoadMonitor;

/// <summary>Starts and stops the 3D window's process and passes readings to it.</summary>
public sealed class GpuTest : IDisposable
{
    readonly Process _proc;
    volatile bool _stopping;
    double _fps = -1;

    /// <summary>Test pictures that were compared with the right answer, and those that were wrong.</summary>
    public int Checked { get; private set; }
    public int Wrong { get; private set; }
    public int Errors => Wrong + (Failed ? 1 : 0);

    /// <summary>The 3D test died with a graphics error.</summary>
    public bool Failed { get; private set; }

    public double? Fps => Volatile.Read(ref _fps) is >= 0 and var f && !_proc.HasExited ? f : null;

    /// <summary>Raised on another thread: its window is up, or its process is gone.</summary>
    public event Action? Ready, Ended;

    public GpuTest(int level, Action<string> log)
    {
        _proc = Process.Start(new ProcessStartInfo(Environment.ProcessPath!, $"--printer {level}")
            { UseShellExecute = false, RedirectStandardInput = true, RedirectStandardOutput = true })
            ?? throw new InvalidOperationException("The 3D window did not start.");
        _ = Task.Run(async () =>
        {
            bool failed = false;
            while (await _proc.StandardOutput.ReadLineAsync() is { } line)
            {
                var p = line.Split(';', 2);
                if (p.Length < 2) continue;
                if (p[0] == "READY") Ready?.Invoke();
                else if (p[0] == "CHECK" && int.TryParse(p[1], out int bad))
                {
                    if (bad > 0) { Wrong++; if (Wrong <= 20) log($"3D test error: wrong picture, {bad:N0} of {TestPicture.Size * TestPicture.Size:N0} points"); }
                    Checked++;
                }
                else if (p[0] == "FPS") Volatile.Write(ref _fps, Sensors.Parse(p[1]) ?? 0);
                else if (p[0] == "ERR") { failed = Failed = true; log("3D test failed: " + p[1]); }
                else log("3D: " + p[1]);
            }
            // Nobody can close it by hand, so if it goes by itself, it crashed
            if (!_stopping && !failed) { Failed = true; log("3D test failed: it crashed. The graphics card or its driver may be unstable"); }
            Ended?.Invoke();
        });
    }

    public void Place(SidePanel.GuestPlace p) => Tell($"PLACE;{p.Area.X};{p.Area.Y};{p.Area.Width};{p.Area.Height};{p.FullWidth};{(p.Visible ? 1 : 0)};{(p.OnTop ? 1 : 0)}");

    public void Send(Sample s) =>
        Tell(string.Create(CultureInfo.InvariantCulture, $"{s.GpuTemp:0.0};{s.GpuLoad:0};{s.GpuMhz:0};{s.GpuWatts:0}"));

    /// <summary>Nothing moves while it is held: the power swing test's quiet moments.</summary>
    public void Hold(bool on) => Tell(on ? "HOLD;1" : "HOLD;0");
    /// <summary>The language changed.</summary>
    public void Speak() => Tell("LANG;");

    void Tell(string line)
    {
        try
        {
            _proc.StandardInput.WriteLine(line);
            _proc.StandardInput.Flush();
        }
        catch (Exception e) when (e is IOException or InvalidOperationException) { /* window was closed */ }
    }

    public void Dispose()
    {
        _stopping = true;
        try
        {
            _proc.StandardInput.Close(); // the window closes itself when its input ends
            if (!_proc.WaitForExit(6000)) _proc.Kill();
        }
        catch (Exception e) when (e is IOException or InvalidOperationException) { }
        _proc.Dispose();
    }
}
