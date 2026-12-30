using System.Diagnostics;

namespace PCLoadMonitor;

/// <summary>Starts and stops the 3D test's process and hands over its pictures.</summary>
public sealed class GpuTest : IDisposable
{
    readonly Process _proc;
    readonly string _file = Path.Combine(Path.GetTempPath(), $"pc-load-letter-{Environment.ProcessId}-{Environment.TickCount64}.view");
    readonly SharedView _view;
    volatile bool _stopping;
    double _fps = -1;

    /// <summary>Test pictures that were compared with the right answer, and those that were wrong.</summary>
    public int Checked { get; private set; }
    public int Wrong { get; private set; }
    public int Errors => Wrong + (Failed ? 1 : 0);

    /// <summary>The 3D test was running and died with a graphics error.</summary>
    public bool Failed { get; private set; }

    public double? Fps => Volatile.Read(ref _fps) is >= 0 and var f && !_proc.HasExited ? f : null;

    /// <summary>Raised on another thread: the graphics are up, or its process is gone.</summary>
    public event Action? Ready, Ended;

    /// <summary>What it is doing, for the line under the picture.</summary>
    public string Note { get; private set; } = "Starting";
    /// <summary>The newest finished picture, and its number. 0 until there is one.</summary>
    public SharedView View => _view;

    public GpuTest(int level, Action<string> log)
    {
        _view = new SharedView(_file);
        _proc = Process.Start(new ProcessStartInfo(Environment.ProcessPath!, ["--printer", level.ToString(), _file])
            { UseShellExecute = false, RedirectStandardInput = true, RedirectStandardOutput = true })
            ?? throw new InvalidOperationException("The 3D test did not start.");
        _ = Task.Run(async () =>
        {
            bool failed = false, up = false;
            while (await _proc.StandardOutput.ReadLineAsync() is { } line)
            {
                var p = line.Split(';', 2);
                if (p.Length < 2) continue;
                if (p[0] == "READY") { up = true; Ready?.Invoke(); }
                else if (p[0] == "CHECK" && int.TryParse(p[1], out int bad))
                {
                    if (bad > 0) { Wrong++; if (Wrong <= 20) log($"3D test error: wrong picture, {bad:N0} of {TestPicture.Size * TestPicture.Size:N0} points"); }
                    Checked++;
                }
                else if (p[0] == "FPS") Volatile.Write(ref _fps, Sensors.Parse(p[1]) ?? 0);
                else if (p[0] == "ERR") { failed = true; Failed = up; log((up ? "3D test failed: " : "3D test did not start: ") + p[1]); }
                else if (p[0] == "NOTE") Note = p[1];
                else log("3D: " + p[1]);
            }
            // Nobody can close it by hand, so if it goes by itself, it crashed
            if (!_stopping && !failed)
            {
                Failed = up; // before that nothing had run yet, which says nothing about the chip
                log(up ? "3D test failed: it crashed. The graphics chip may be unstable" : $"3D test did not start: {Mac.Os} would not run it, {Mac.Version}" + (Mac.Major is > 0 and < 14 ? ". It is made for macOS 14 and newer" : ""));
            }
            Ended?.Invoke();
        });
    }

    /// <summary>Nothing moves while it is held: the power swing test's quiet moments.</summary>
    public void Hold(bool on)
    {
        try { _proc.StandardInput.WriteLine(on ? "HOLD;1" : "HOLD;0"); _proc.StandardInput.Flush(); }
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
        _view.Dispose();
        try { File.Delete(_file); } catch (IOException) { }
    }
}
