using System.Diagnostics;
using System.Numerics;
using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

namespace PCLoadMonitor;

/// <summary>How hard the SSD test works. Writing wears an SSD, so each level has a limit on what one run may write.</summary>
public sealed record DriveLevel(string Name, int FileGb, int Workers, int Percent, int WriteLimitGb)
{
    public static readonly DriveLevel[] All = [new("Moderate", 4, 1, 50, 4), new("High", 16, 4, 100, 100), new("Max", 32, 8, 100, 500)];
}

/// <summary>
/// Fills a temporary file on the Mac's own drive with known random data, then reads it back past macOS's cache
/// and compares every byte. Once the write limit is reached it carries on reading and checking.
/// </summary>
public sealed unsafe class DriveTest : IDisposable
{
    const int Chunk = 4 * 1024 * 1024, Words = Chunk / 8;
    const long Gb = 1L << 30;
    const int KeepFreeGb = 10;

    static readonly string TestFile = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "PC Load Letter", "ssd-test.tmp");

    readonly CancellationTokenSource _cts = new();
    readonly DriveLevel _level;
    readonly Action<string> _log;
    readonly Thread _thread;
    readonly int _chunks;
    readonly nint _random; // one chunk of random data; every chunk in the file is this, scrambled by its own number
    int _next, _reported;
    long _errors, _written, _checked;

    public long Errors => Interlocked.Read(ref _errors);
    public double WrittenGb => Interlocked.Read(ref _written) / (double)Gb;
    public double CheckedGb => Interlocked.Read(ref _checked) / (double)Gb;
    public int Workers { get; private set; }
    /// <summary>What the test is doing now, for the drive card.</summary>
    public string Now { get; private set; } = "";

    /// <summary>File size in GB that fits while leaving room for macOS, or 0 if there is not enough space.</summary>
    public static int Fit(DriveLevel level)
    {
        long free = new DriveInfo(Path.GetDirectoryName(TestFile) is { } d && Directory.Exists(d) ? d : "/").AvailableFreeSpace / Gb;
        return (int)Math.Clamp(free - KeepFreeGb, 0, level.FileGb);
    }

    /// <summary>The file removes itself when closed; this is for one left by a Mac that crashed mid-test.</summary>
    public static void CleanUp()
    {
        try { File.Delete(TestFile); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
    }

    public DriveTest(DriveLevel level, Action<string> log)
    {
        (_level, _log) = (level, log);
        int gb = Fit(level);
        if (gb < 1) throw new IOException($"it needs at least {KeepFreeGb + 1} GB free");
        _chunks = (int)(gb * Gb / Chunk);
        Directory.CreateDirectory(Path.GetDirectoryName(TestFile)!);
        var file = File.OpenHandle(TestFile, FileMode.Create, FileAccess.ReadWrite, FileShare.None,
            FileOptions.DeleteOnClose, gb * Gb);
        if (!Mac.NoCache(file.DangerousGetHandle())) log($"SSD: {Mac.Os} would not switch its cache off, so some reads may come from memory");
        _random = (nint)NativeMemory.AlignedAlloc(Chunk, 4096);
        new Random().NextBytes(new Span<byte>((void*)_random, Chunk));
        log($"SSD: {level.Name}, {gb} GB test file on the {Mac.Pc}'s drive, writes at most {Math.Max(gb, level.WriteLimitGb)} GB this run, every byte checked");
        _thread = new Thread(() => Run(file)) { IsBackground = true };
        _thread.Start();
    }

    void Run(SafeFileHandle file)
    {
        try
        {
            int fill = 0;
            bool limited = false;
            var said = Stopwatch.StartNew();
            for (int pass = 1; !_cts.IsCancellationRequested; pass++)
            {
                long size = (long)_chunks * Chunk;
                if (fill == 0 || _written + size <= _level.WriteLimitGb * Gb)
                {
                    fill++;
                    _log($"SSD: pass {pass}, writing {size / Gb} GB");
                    // The first fill goes in order from one worker; otherwise macOS pads the gaps with extra writes.
                    if (!Sweep(file, pass, fill, write: true, fill == 1 ? 1 : _level.Workers)) return;
                }
                else if (!limited)
                {
                    limited = true;
                    said.Restart();
                    _log("SSD: write limit reached to spare the drive; reading and checking from here on");
                }
                bool say = !limited || said.ElapsedMilliseconds >= 30_000; // read-only passes can take under a second
                if (!limited) _log($"SSD: pass {pass}, reading back and checking");
                var clock = Stopwatch.StartNew();
                if (!Sweep(file, pass, fill, write: false, _level.Workers)) return;
                if (!say) continue;
                said.Restart();
                _log($"SSD: pass {pass} checked at {size / 1e6 / clock.Elapsed.TotalSeconds:N0} MB/s, {Errors} error{(Errors == 1 ? "" : "s")}");
            }
        }
        finally { file.Dispose(); Workers = 0; }
    }

    /// <summary>Goes through the whole file once. False if the test was stopped on the way.</summary>
    bool Sweep(SafeFileHandle file, int pass, int fill, bool write, int workers)
    {
        _next = 0;
        Workers = workers;
        var threads = Enumerable.Range(0, workers).Select(_ => new Thread(() => Work(file, pass, fill, write)) { IsBackground = true }).ToList();
        threads.ForEach(t => t.Start());
        threads.ForEach(t => t.Join());
        return !_cts.IsCancellationRequested;
    }

    void Work(SafeFileHandle file, int pass, int fill, bool write)
    {
        var buffer = (ulong*)NativeMemory.AlignedAlloc(Chunk, 4096); // unbuffered access needs aligned memory
        var clock = new Stopwatch();
        try
        {
            while (!_cts.IsCancellationRequested)
            {
                int n = Interlocked.Increment(ref _next) - 1;
                if (n >= _chunks) return;
                clock.Restart();
                Now = $"pass {pass}, {(write ? "writing" : "checking")} {100L * n / _chunks}%";
                long at = (long)n * Chunk;
                ulong tag = ((ulong)(uint)n << 32 | (uint)fill) * 0x9E3779B97F4A7C15;
                try
                {
                    if (write)
                    {
                        Scramble(buffer, tag);
                        RandomAccess.Write(file, new ReadOnlySpan<byte>(buffer, Chunk), at);
                        Interlocked.Add(ref _written, Chunk);
                    }
                    else
                    {
                        Read(file, buffer, at);
                        int bad = FirstBad(buffer, tag);
                        if (bad >= 0)
                        {
                            ulong got = buffer[bad], want = ((ulong*)_random)[bad] ^ tag;
                            Read(file, buffer, at);
                            Report($"SSD ERROR: wrong data at {(at + bad * 8L) / 1048576.0:N1} MB in the test file, bits 0x{got ^ want:X16}, {(FirstBad(buffer, tag) >= 0 ? "still wrong" : "correct")} when read again");
                        }
                        Interlocked.Add(ref _checked, Chunk);
                    }
                }
                catch (Exception e) when (e is IOException or UnauthorizedAccessException)
                {
                    Report($"SSD ERROR: {Mac.Os} could not {(write ? "write" : "read")} the test file: {e.Message}");
                    _cts.Token.WaitHandle.WaitOne(500); // a failing drive should not flood the log
                }
                if (_level.Percent < 100) _cts.Token.WaitHandle.WaitOne((int)Math.Max(1, clock.ElapsedMilliseconds * (100 - _level.Percent) / _level.Percent));
            }
        }
        finally { NativeMemory.AlignedFree(buffer); }
    }

    static void Read(SafeFileHandle file, ulong* buffer, long at)
    {
        int got = RandomAccess.Read(file, new Span<byte>(buffer, Chunk), at);
        if (got != Chunk) throw new IOException($"only {got:N0} of {Chunk:N0} bytes came back");
    }

    void Scramble(ulong* to, ulong tag)
    {
        var from = (ulong*)_random;
        var t = new Vector<ulong>(tag);
        for (int i = 0; i < Words; i += Vector<ulong>.Count) (Vector.Load(from + i) ^ t).Store(to + i);
    }

    /// <summary>Index of the first wrong 8-byte word, or -1.</summary>
    int FirstBad(ulong* data, ulong tag)
    {
        var want = (ulong*)_random;
        var t = new Vector<ulong>(tag);
        for (int i = 0; i < Words; i += Vector<ulong>.Count)
            if ((Vector.Load(want + i) ^ t) != Vector.Load(data + i))
                for (int j = i; ; j++) if (data[j] != (want[j] ^ tag)) return j;
        return -1;
    }

    void Report(string text)
    {
        Interlocked.Increment(ref _errors);
        int n = Interlocked.Increment(ref _reported);
        if (n <= 50) _log(text);
        else if (n == 51) _log("SSD ERROR: more than 50; the rest are only counted");
    }

    public void Dispose()
    {
        _cts.Cancel();
        // A drive that has stopped answering must not hang the app: give up and leave the memory to macOS.
        if (_thread.Join(20_000)) NativeMemory.AlignedFree((void*)_random);
        else _log("SSD: the drive is not responding");
    }
}
