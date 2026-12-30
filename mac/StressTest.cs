using System.Diagnostics;
using System.Numerics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Runtime.Intrinsics;
using System.Runtime.Intrinsics.Arm;
using System.Runtime.Intrinsics.X86;

namespace PCLoadMonitor;

/// <summary>How hard the CPU test works: share of the time each thread is busy, and whether it runs the heaviest math the chip has.</summary>
public sealed record CpuLevel(string Name, int Percent, bool Heavy)
{
    public static readonly CpuLevel[] All = [new("Moderate", 50, false), new("High", 100, false), new("Max", 100, true)];
    /// <summary>What the power swing test jumps to: everything the processor can draw.</summary>
    public static readonly CpuLevel Swing = new("Power swing", 100, true);
}

/// <summary>
/// The CPU and memory part of the test. Both check their own work: a stable PC never produces
/// a wrong answer, so any error counted here points at a hardware or overclock/XMP problem.
/// </summary>
public sealed unsafe class StressTest : IDisposable
{
    const int Block = 256 * 1024 * 1024, Chunk = 1024 * 1024; // sizes in bytes; blocks are bigger than any CPU cache
    static readonly (string Name, ulong Value)[] Patterns =
        [("all zeros", 0), ("all ones", ulong.MaxValue), ("0101", 0x5555555555555555), ("1010", 0xAAAAAAAAAAAAAAAA), ("own address", 0), ("random", 0)];

    readonly CancellationTokenSource _cts = new();
    readonly ManualResetEventSlim _go = new(true);
    /// <summary>Nothing moves while it is held: the power swing test's quiet moments.</summary>
    public void Hold(bool on) { if (on) _go.Reset(); else _go.Set(); }
    readonly List<Thread> _threads = [];
    readonly List<nint> _blocks = [];
    readonly Action<string> _log;
    readonly long[] _checks = new long[Environment.ProcessorCount], _errors = new long[Environment.ProcessorCount];
    int _blocksDone;
    long _cpuChecks, _cpuErrors, _memErrors, _memBytes;
    int _reported;
    bool _loose;

    public long CpuChecks => Interlocked.Read(ref _cpuChecks);
    public long CpuErrors => Interlocked.Read(ref _cpuErrors);
    public long MemoryErrors => Interlocked.Read(ref _memErrors);
    public double MemoryTestedGb => Interlocked.Read(ref _memBytes) / (1024.0 * 1024 * 1024);
    public int Passes { get; private set; }
    public long ChecksOf(int worker) => Volatile.Read(ref _checks[worker]);
    public long ErrorsOf(int worker) => Volatile.Read(ref _errors[worker]);
    public int CpuWorkers { get; }
    public int MemoryWorkers { get; }
    /// <summary>Six patterns, each written then checked: twelve steps to a pass. -1 until memory is reserved.</summary>
    public int Step { get; private set; } = -1;
    public double StepDone => _blocks.Count == 0 ? 0 : Math.Min(1.0, (double)Volatile.Read(ref _blocksDone) / _blocks.Count);
    public static IEnumerable<string> PatternNames => Patterns.Select(p => p.Name);
    /// <summary>What the memory test is doing this moment, with the address it is at.</summary>
    public string MemoryNow { get; private set; } = "";

    public StressTest(CpuLevel? cpu, int memoryPercentOfFree, Action<string> log)
    {
        _log = log;
        CpuWorkers = cpu != null ? Environment.ProcessorCount : 0;
        MemoryWorkers = memoryPercentOfFree > 0 ? Math.Clamp(Environment.ProcessorCount / 4, 1, 6) : 0;
        if (cpu != null)
        {
            var (kernel, math) = !cpu.Heavy ? ((Func<ulong>)Kernel, "mixed math") : Avx512F.IsSupported ? (Heavy512, "AVX-512 math")
                : Fma.IsSupported ? (Heavy256, "AVX2 math") : AdvSimd.Arm64.IsSupported ? (HeavyNeon, "NEON math") : (Kernel, "mixed math, the heaviest this CPU supports");
            var expected = kernel(); // the right answer, worked out before anything is under load
            if (kernel() != expected) { _cpuErrors++; log("CPU ERROR: wrong result before the load even started"); }
            log($"CPU: {Environment.ProcessorCount} threads, {cpu.Name}: {cpu.Percent}% load, {math}, every result checked");
            for (int i = 0; i < Environment.ProcessorCount; i++) { int n = i; Start(() => Cpu(n, cpu.Percent, kernel, expected)); }
        }
        if (memoryPercentOfFree > 0) Start(() => Memory(memoryPercentOfFree));
    }

    void Start(Action work)
    {
        var t = new Thread(() => { Mac.FastCores(); work(); }) { IsBackground = true };
        _threads.Add(t);
        t.Start();
    }

    // ---- CPU ----

    /// <summary>A few hundred microseconds of vector floating point and integer work with one correct answer.</summary>
    static ulong Kernel()
    {
        Vector<double> a = new(1.1), b = new(1.2), c = new(1.3), d = new(1.4), e = new(1.5), f = new(1.6);
        Vector<double> m = new(0.999999), k = new(0.000123);
        ulong h = 0x9E3779B97F4A7C15;
        for (int i = 0; i < 100_000; i++)
        {
            a = a * m + k; b = b * m + a; c = c * m + k; d = d * m + c; e = e * m + k; f = f * m + e;
            b *= m; d *= m; f *= m;
            h = BitOperations.RotateLeft(h * 0xBF58476D1CE4E5B9, 31) ^ (ulong)i;
            if ((i & 1023) == 0) { b = Vector.SquareRoot(b); d = Vector.SquareRoot(d); f = Vector.SquareRoot(f); }
        }
        var sum = a + b + c + d + e + f;
        for (int i = 0; i < Vector<double>.Count; i++) h = (h ^ BitConverter.DoubleToUInt64Bits(sum[i])) * 0x100000001B3;
        return h;
    }

    // The Max level: nothing but independent fused multiply-adds held in registers, enough of them to keep every
    // vector unit busy on every cycle. That is what draws the most power.
    // Each loop is alone in its method: any call beside it makes the compiler copy the registers to memory on every step.
    static ulong Heavy256()
    {
        double* r = stackalloc double[12 * 4];
        Burn256(r);
        ulong h = 0xCBF29CE484222325;
        for (int i = 0; i < 12 * 4; i++) h = (h ^ BitConverter.DoubleToUInt64Bits(r[i])) * 0x100000001B3;
        return h;
    }

    [MethodImpl(MethodImplOptions.AggressiveOptimization | MethodImplOptions.NoInlining)]
    static void Burn256(double* r)
    {
        var m = Vector256.Create(0.999999); var k = Vector256.Create(0.000123);
        var v0 = Vector256.Create(1.1); var v1 = Vector256.Create(1.2); var v2 = Vector256.Create(1.3); var v3 = Vector256.Create(1.4); var v4 = Vector256.Create(1.5); var v5 = Vector256.Create(1.6); var v6 = Vector256.Create(1.7); var v7 = Vector256.Create(1.8); var v8 = Vector256.Create(1.9); var v9 = Vector256.Create(2.0); var v10 = Vector256.Create(2.1); var v11 = Vector256.Create(2.2);
        for (int i = 0; i < 100_000; i++)
        {
            v0 = Fma.MultiplyAdd(v0, m, k); v1 = Fma.MultiplyAdd(v1, m, k); v2 = Fma.MultiplyAdd(v2, m, k); v3 = Fma.MultiplyAdd(v3, m, k); v4 = Fma.MultiplyAdd(v4, m, k); v5 = Fma.MultiplyAdd(v5, m, k); v6 = Fma.MultiplyAdd(v6, m, k); v7 = Fma.MultiplyAdd(v7, m, k); v8 = Fma.MultiplyAdd(v8, m, k); v9 = Fma.MultiplyAdd(v9, m, k); v10 = Fma.MultiplyAdd(v10, m, k); v11 = Fma.MultiplyAdd(v11, m, k);
        }
        v0.Store(r + 0); v1.Store(r + 4); v2.Store(r + 8); v3.Store(r + 12); v4.Store(r + 16); v5.Store(r + 20); v6.Store(r + 24); v7.Store(r + 28); v8.Store(r + 32); v9.Store(r + 36); v10.Store(r + 40); v11.Store(r + 44);
    }

    static ulong Heavy512()
    {
        double* r = stackalloc double[12 * 8];
        Burn512(r);
        ulong h = 0xCBF29CE484222325;
        for (int i = 0; i < 12 * 8; i++) h = (h ^ BitConverter.DoubleToUInt64Bits(r[i])) * 0x100000001B3;
        return h;
    }

    [MethodImpl(MethodImplOptions.AggressiveOptimization | MethodImplOptions.NoInlining)]
    static void Burn512(double* r)
    {
        var m = Vector512.Create(0.999999); var k = Vector512.Create(0.000123);
        var v0 = Vector512.Create(1.1); var v1 = Vector512.Create(1.2); var v2 = Vector512.Create(1.3); var v3 = Vector512.Create(1.4); var v4 = Vector512.Create(1.5); var v5 = Vector512.Create(1.6); var v6 = Vector512.Create(1.7); var v7 = Vector512.Create(1.8); var v8 = Vector512.Create(1.9); var v9 = Vector512.Create(2.0); var v10 = Vector512.Create(2.1); var v11 = Vector512.Create(2.2);
        for (int i = 0; i < 100_000; i++)
        {
            v0 = Avx512F.FusedMultiplyAdd(v0, m, k); v1 = Avx512F.FusedMultiplyAdd(v1, m, k); v2 = Avx512F.FusedMultiplyAdd(v2, m, k); v3 = Avx512F.FusedMultiplyAdd(v3, m, k); v4 = Avx512F.FusedMultiplyAdd(v4, m, k); v5 = Avx512F.FusedMultiplyAdd(v5, m, k); v6 = Avx512F.FusedMultiplyAdd(v6, m, k); v7 = Avx512F.FusedMultiplyAdd(v7, m, k); v8 = Avx512F.FusedMultiplyAdd(v8, m, k); v9 = Avx512F.FusedMultiplyAdd(v9, m, k); v10 = Avx512F.FusedMultiplyAdd(v10, m, k); v11 = Avx512F.FusedMultiplyAdd(v11, m, k);
        }
        v0.Store(r + 0); v1.Store(r + 8); v2.Store(r + 16); v3.Store(r + 24); v4.Store(r + 32); v5.Store(r + 40); v6.Store(r + 48); v7.Store(r + 56); v8.Store(r + 64); v9.Store(r + 72); v10.Store(r + 80); v11.Store(r + 88);
    }

    /// <summary>For Apple silicon, which has four units of 128 bits that each take four steps: at least sixteen sums must be going at once.</summary>
    static ulong HeavyNeon()
    {
        double* r = stackalloc double[24 * 2];
        BurnNeon(r);
        ulong h = 0xCBF29CE484222325;
        for (int i = 0; i < 24 * 2; i++) h = (h ^ BitConverter.DoubleToUInt64Bits(r[i])) * 0x100000001B3;
        return h;
    }

    [MethodImpl(MethodImplOptions.AggressiveOptimization | MethodImplOptions.NoInlining)]
    static void BurnNeon(double* r)
    {
        var m = Vector128.Create(0.999999); var k = Vector128.Create(0.000123);
        var v0 = Vector128.Create(1.1); var v1 = Vector128.Create(1.2); var v2 = Vector128.Create(1.3); var v3 = Vector128.Create(1.4); var v4 = Vector128.Create(1.5); var v5 = Vector128.Create(1.6); var v6 = Vector128.Create(1.7); var v7 = Vector128.Create(1.8); var v8 = Vector128.Create(1.9); var v9 = Vector128.Create(2.0); var v10 = Vector128.Create(2.1); var v11 = Vector128.Create(2.2); var v12 = Vector128.Create(2.3); var v13 = Vector128.Create(2.4); var v14 = Vector128.Create(2.5); var v15 = Vector128.Create(2.6); var v16 = Vector128.Create(2.7); var v17 = Vector128.Create(2.8); var v18 = Vector128.Create(2.9); var v19 = Vector128.Create(3.0); var v20 = Vector128.Create(3.1); var v21 = Vector128.Create(3.2); var v22 = Vector128.Create(3.3); var v23 = Vector128.Create(3.4);
        for (int i = 0; i < 100_000; i++)
        {
            v0 = AdvSimd.Arm64.FusedMultiplyAdd(k, v0, m); v1 = AdvSimd.Arm64.FusedMultiplyAdd(k, v1, m); v2 = AdvSimd.Arm64.FusedMultiplyAdd(k, v2, m); v3 = AdvSimd.Arm64.FusedMultiplyAdd(k, v3, m); v4 = AdvSimd.Arm64.FusedMultiplyAdd(k, v4, m); v5 = AdvSimd.Arm64.FusedMultiplyAdd(k, v5, m); v6 = AdvSimd.Arm64.FusedMultiplyAdd(k, v6, m); v7 = AdvSimd.Arm64.FusedMultiplyAdd(k, v7, m); v8 = AdvSimd.Arm64.FusedMultiplyAdd(k, v8, m); v9 = AdvSimd.Arm64.FusedMultiplyAdd(k, v9, m); v10 = AdvSimd.Arm64.FusedMultiplyAdd(k, v10, m); v11 = AdvSimd.Arm64.FusedMultiplyAdd(k, v11, m); v12 = AdvSimd.Arm64.FusedMultiplyAdd(k, v12, m); v13 = AdvSimd.Arm64.FusedMultiplyAdd(k, v13, m); v14 = AdvSimd.Arm64.FusedMultiplyAdd(k, v14, m); v15 = AdvSimd.Arm64.FusedMultiplyAdd(k, v15, m); v16 = AdvSimd.Arm64.FusedMultiplyAdd(k, v16, m); v17 = AdvSimd.Arm64.FusedMultiplyAdd(k, v17, m); v18 = AdvSimd.Arm64.FusedMultiplyAdd(k, v18, m); v19 = AdvSimd.Arm64.FusedMultiplyAdd(k, v19, m); v20 = AdvSimd.Arm64.FusedMultiplyAdd(k, v20, m); v21 = AdvSimd.Arm64.FusedMultiplyAdd(k, v21, m); v22 = AdvSimd.Arm64.FusedMultiplyAdd(k, v22, m); v23 = AdvSimd.Arm64.FusedMultiplyAdd(k, v23, m);
        }
        v0.Store(r + 0); v1.Store(r + 2); v2.Store(r + 4); v3.Store(r + 6); v4.Store(r + 8); v5.Store(r + 10); v6.Store(r + 12); v7.Store(r + 14); v8.Store(r + 16); v9.Store(r + 18); v10.Store(r + 20); v11.Store(r + 22); v12.Store(r + 24); v13.Store(r + 26); v14.Store(r + 28); v15.Store(r + 30); v16.Store(r + 32); v17.Store(r + 34); v18.Store(r + 36); v19.Store(r + 38); v20.Store(r + 40); v21.Store(r + 42); v22.Store(r + 44); v23.Store(r + 46);
    }

    void Cpu(int thread, int percent, Func<ulong> kernel, ulong expected)
    {
        var sw = new Stopwatch();
        while (!_cts.IsCancellationRequested)
        {
            sw.Restart();
            do
            {
                if (kernel() != expected)
                {
                    Interlocked.Increment(ref _cpuErrors);
                    _errors[thread]++;
                    Report($"CPU ERROR: wrong result in CPU worker {thread}");
                }
                Interlocked.Increment(ref _cpuChecks);
                _checks[thread]++;
            } while (sw.ElapsedMilliseconds < percent && _go.IsSet && !_cts.IsCancellationRequested);
            if (!_go.IsSet) { _go.Wait(); continue; }
            if (percent < 100) Thread.Sleep((int)Math.Max(1, sw.ElapsedMilliseconds * (100 - percent) / percent));
        }
    }

    // ---- memory ----

    void Memory(int percent)
    {
        var info = Mac.Memory();
        double freeGb = info.TotalGb - info.UsedGb;
        int want = Math.Max(1, (int)(freeGb * percent / 100 * 1024 / 256));
        _log($"Memory: reserving {want * 0.25:0.0} GB of {freeGb:0.0} GB free");
        for (int i = 0; i < want && !_cts.IsCancellationRequested; i++)
        {
            // Never squeeze macOS: stop at 92% in use, whatever was asked for.
            if (Mac.Memory().Percent > 92) { _log($"Memory: stopping at 92% in use to keep the {Mac.Pc} responsive"); break; }
            void* p;
            try { p = NativeMemory.AlignedAlloc(Block, 4096); }
            catch (OutOfMemoryException) { _log($"Memory: {Mac.Os} would not give any more"); break; }
            _blocks.Add((nint)p);
            bool held = Mac.Hold((nint)p, Block); // in the chips, or macOS would compress it and the test would check the CPU instead
            if (!held && Mac.Is && !_loose) { _loose = true; _log($"Memory: {Mac.Os} will not reserve more in the chips; it may move some of the rest around"); }
            MemoryNow = $"Reserving  0x{(nint)p:X12}";
            for (long o = 0; o < Block && !_cts.IsCancellationRequested; o += Chunk) new Span<byte>((byte*)p + o, Chunk).Clear();
        }
        if (_blocks.Count == 0) return;
        _log($"Memory: testing {_blocks.Count * 0.25:0.00} GB, addresses 0x{_blocks.Min():X12} to 0x{_blocks.Max() + Block - 1:X12}");

        for (int pass = 1; !_cts.IsCancellationRequested; pass++)
        {
            var clock = Stopwatch.StartNew();
            for (int p = 0; p < Patterns.Length && !_cts.IsCancellationRequested; p++)
            {
                // Fill everything first, then read it all back, so each value has to survive in the RAM itself.
                (_blocksDone, Step) = (0, p * 2);
                _log($"Memory: pass {pass}, writing \"{Patterns[p].Name}\"");
                ForEachBlock(b => Walk(b, p, pass, write: true));
                if (_cts.IsCancellationRequested) break;
                (_blocksDone, Step) = (0, p * 2 + 1);
                _log($"Memory: pass {pass}, checking \"{Patterns[p].Name}\"");
                ForEachBlock(b => Walk(b, p, pass, write: false));
            }
            if (_cts.IsCancellationRequested) return;
            Passes = pass;
            _log($"Memory: pass {pass} complete in {clock.Elapsed:m\\:ss}, {MemoryErrors} error{(MemoryErrors == 1 ? "" : "s")}");
        }
    }

    void ForEachBlock(Action<int> work) =>
        Parallel.For(0, _blocks.Count, new ParallelOptions { MaxDegreeOfParallelism = MemoryWorkers },
            b => { if (!_cts.IsCancellationRequested) { work(b); Interlocked.Increment(ref _blocksDone); } });

    static ulong Next(ref ulong x) { x ^= x << 13; x ^= x >> 7; x ^= x << 17; return x; }

    void Walk(int block, int pattern, int pass, bool write)
    {
        var start = (byte*)_blocks[block];
        ulong value = Patterns[pattern].Value;
        ulong seed = (ulong)(block + 1) * 0x9E3779B97F4A7C15 ^ (ulong)pass;
        for (long o = 0; o < Block && !_cts.IsCancellationRequested; o += Chunk)
        {
            if (!_go.IsSet) _go.Wait();
            var q = (ulong*)(start + o);
            const int words = Chunk / 8;
            if ((o & (16 * Chunk - 1)) == 0) MemoryNow = $"{(write ? "Writing " : "Checking")}  0x{(nint)q:X12}  block {block + 1}/{_blocks.Count}  {Patterns[pattern].Name}";
            if (pattern < 4)
            {
                var span = new Span<ulong>(q, words);
                if (write) span.Fill(value);
                else
                    for (int from = 0; ;)
                    {
                        int hit = span[from..].IndexOfAnyExcept(value);
                        if (hit < 0) break;
                        from += hit;
                        Bad(q + from, value, q[from]);
                        if (++from >= words) break;
                    }
            }
            else
                for (int i = 0; i < words; i++)
                {
                    ulong want = pattern == 4 ? (ulong)(q + i) : Next(ref seed);
                    if (write) q[i] = want;
                    else if (q[i] != want) Bad(q + i, want, q[i]);
                }
            Interlocked.Add(ref _memBytes, Chunk);
        }
    }

    void Bad(ulong* at, ulong expected, ulong got)
    {
        Interlocked.Increment(ref _memErrors);
        Report($"MEMORY ERROR at 0x{(nint)at:X12}: wrote {expected:X16}, read {got:X16}");
    }

    void Report(string s)
    {
        int n = Interlocked.Increment(ref _reported);
        if (n <= 50) _log(s);
        else if (n == 51) _log("More errors follow; they are counted but no longer listed");
    }

    public void Dispose()
    {
        _cts.Cancel();
        _go.Set();
        foreach (var t in _threads) t.Join();
        foreach (var b in _blocks) { Mac.LetGo(b, Block); NativeMemory.AlignedFree((void*)b); }
        _blocks.Clear();
    }
}
