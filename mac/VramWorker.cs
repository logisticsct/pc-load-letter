using System.Runtime.InteropServices;
using System.Runtime.InteropServices.Marshalling;
using System.Text;
using Silk.NET.WebGPU;
using Silk.NET.WebGPU.Extensions.WGPU;
using Buffer = Silk.NET.WebGPU.Buffer;

namespace PCLoadMonitor;

/// <summary>The video memory test on Linux and on Macs whose graphics have memory of their own, through WebGPU compute shaders.</summary>
public sealed unsafe class VramWorkerGpu : VramWorker
{
    /// <summary>src/Vram.hlsl has the same for Windows; change both together.</summary>
    const string Code = """
        struct Job { pattern: u32, round: u32, block: u32, wide: u32 }
        struct Found { words: atomic<u32>, at: u32, wrote: u32, read: u32 }
        @group(0) @binding(0) var<uniform> job: Job;
        @group(0) @binding(1) var<storage, read_write> memory: array<vec4u>;
        @group(0) @binding(2) var<storage, read_write> found: Found;

        fn want(at: u32) -> vec4u {
            var n = vec4u(at, at + 1u, at + 2u, at + 3u) + job.block * 0x9E3779B9u;
            if (job.pattern == 0u) { return vec4u(0u); }
            if (job.pattern == 1u) { return vec4u(0xFFFFFFFFu); }
            if (job.pattern == 2u) { return vec4u(0x55555555u); }
            if (job.pattern == 3u) { return vec4u(0xAAAAAAAAu); }
            if (job.pattern == 4u) { return n; }
            n = (n ^ (n >> vec4u(16u)) ^ vec4u(job.round * 0x85EBCA6Bu)) * 0x7FEB352Du;
            n = (n ^ (n >> vec4u(15u))) * 0x846CA68Bu;
            return n ^ (n >> vec4u(16u));
        }
        @compute @workgroup_size(256) fn fill(@builtin(workgroup_id) g: vec3u, @builtin(local_invocation_index) i: u32) {
            let at = (g.y * 256u + g.x) * 256u + i;
            memory[at] = want(at * 4u);
        }
        @compute @workgroup_size(256) fn check(@builtin(workgroup_id) g: vec3u, @builtin(local_invocation_index) i: u32) {
            let at = (g.y * 256u + g.x) * 256u + i;
            let right = want(at * 4u);
            let got = memory[at];
            let bad = got != right;
            if (!any(bad)) { return; }
            let many = dot(select(vec4u(0u), vec4u(1u), bad), vec4u(1u));
            let k = select(select(select(3u, 2u, bad.z), 1u, bad.y), 0u, bad.x);
            if (atomicAdd(&found.words, many) == 0u) { found.at = at * 4u + k; found.wrote = right[k]; found.read = got[k]; }
        }
        """;
    [StructLayout(LayoutKind.Sequential)] struct Job { public uint Pattern, Round, Block, None; }

    readonly WebGPU _gpu;
    readonly Wgpu _native;
    readonly Device* _dev;
    readonly Queue* _queue;
    readonly BindGroupLayout* _layout;
    readonly ComputePipeline* _fill, _check;
    readonly Buffer* _job, _found;
    readonly List<(nint Buffer, nint With)> _blocks = [];
    // Answers are looked at two blocks later, so the card always has the next block waiting
    readonly nint[] _back = new nint[3];
    readonly (int Block, int Pattern, int Pass, ulong Number)?[] _asked = new (int, int, int, ulong)?[3];
    readonly double _room;
    int _turn;

    static string? _fault;
    static readonly PfnErrorCallback Fault = PfnErrorCallback.From((type, message, _) => _fault ??= $"{type}: {Marshal.PtrToStringUTF8((nint)message)}");
    static bool _mapped;
    static readonly PfnBufferMapCallback Mapped = PfnBufferMapCallback.From((status, _) => { if (status == BufferMapAsyncStatus.Success) _mapped = true; else _fault ??= "an answer could not be read back: " + status; });

    static void Check() { if (_fault is { } f) throw new InvalidOperationException(f.Length > 400 ? f[..400] : f); }

    public static void Start() => Run(() =>
    {
        var gpu = WebGPU.GetApi();
        if (!gpu.TryGetDeviceExtension(null, out Wgpu native)) throw new InvalidOperationException("The graphics library is incomplete.");
        var instance = gpu.CreateInstance(new InstanceDescriptor());
        Adapter* adapter = null;
        string? why = null;
        var wanted = new RequestAdapterOptions { PowerPreference = PowerPreference.HighPerformance };
        gpu.InstanceRequestAdapter(instance, in wanted, PfnRequestAdapterCallback.From((s, a, m, _) => { adapter = a; if (s != RequestAdapterStatus.Success) why = Marshal.PtrToStringUTF8((nint)m); }), null);
        if (adapter is null) throw new InvalidOperationException("No graphics chip that can run it was found. " + why);
        AdapterProperties about = default;
        gpu.AdapterGetProperties(adapter, &about);
        Send($"INFO;{Marshal.PtrToStringUTF8((nint)about.Name)} ({about.BackendType})");
        bool any = false;
#if DEMO
        any = Environment.GetEnvironmentVariable("PLL_VRAM_ANY") == "1";
#endif
        // Apple silicon and graphics built into the processor have no memory of their own; the RAM test covers what they use
        if (about.AdapterType != AdapterType.DiscreteGpu && !any) { Send($"SKIP;these graphics use the system RAM, which the RAM test checks"); return null; }
        var w = new VramWorkerGpu(gpu, native, adapter);
        return w.Reserve() ? w : null;
    });

    VramWorkerGpu(WebGPU gpu, Wgpu native, Adapter* adapter)
    {
        (_gpu, _native) = (gpu, native);
        SupportedLimits can = default;
        gpu.AdapterGetLimits(adapter, &can);
        while (BlockSize > 16 << 20 && (BlockSize > (long)Math.Min(can.Limits.MaxBufferSize, int.MaxValue) || BlockSize > (long)Math.Min(can.Limits.MaxStorageBufferBindingSize, int.MaxValue))) BlockSize /= 2;
        var limits = new RequiredLimits { Limits = can.Limits };
        var ask = new DeviceDescriptor { RequiredLimits = &limits };
        Device* dev = null;
        string? why = null;
        gpu.AdapterRequestDevice(adapter, in ask, PfnRequestDeviceCallback.From((s, d, m, _) => { dev = d; if (s != RequestDeviceStatus.Success) why = Marshal.PtrToStringUTF8((nint)m); }), null);
        if (dev is null) throw new InvalidOperationException("The graphics chip did not start. " + why);
        _dev = dev;
        gpu.DeviceSetUncapturedErrorCallback(dev, Fault, null);
        _queue = gpu.DeviceGetQueue(dev);
        AdapterProperties about = default;
        gpu.AdapterGetProperties(adapter, &about);
        _room = Mac.FreeVideoMemory(about.VendorID);

        var slots = stackalloc BindGroupLayoutEntry[3];
        slots[0] = new() { Binding = 0, Visibility = ShaderStage.Compute, Buffer = new() { Type = BufferBindingType.Uniform, MinBindingSize = 16 } };
        slots[1] = new() { Binding = 1, Visibility = ShaderStage.Compute, Buffer = new() { Type = BufferBindingType.Storage } };
        slots[2] = new() { Binding = 2, Visibility = ShaderStage.Compute, Buffer = new() { Type = BufferBindingType.Storage } };
        _layout = gpu.DeviceCreateBindGroupLayout(dev, new BindGroupLayoutDescriptor { EntryCount = 3, Entries = slots });
        var one = _layout;
        var pipes = gpu.DeviceCreatePipelineLayout(dev, new PipelineLayoutDescriptor { BindGroupLayoutCount = 1, BindGroupLayouts = &one });
        ShaderModule* module;
        fixed (byte* t = Encoding.UTF8.GetBytes(Code + "\0"))
        {
            var wgsl = new ShaderModuleWGSLDescriptor { Chain = new() { SType = SType.ShaderModuleWgslDescriptor }, Code = t };
            module = gpu.DeviceCreateShaderModule(dev, new ShaderModuleDescriptor { NextInChain = (ChainedStruct*)&wgsl });
        }
        Check();
        _fill = Pipeline(pipes, module, "fill");
        _check = Pipeline(pipes, module, "check");
        _job = Make(16, BufferUsage.Uniform | BufferUsage.CopyDst);
        _found = Make(16, BufferUsage.Storage | BufferUsage.CopySrc | BufferUsage.CopyDst);
        for (int i = 0; i < _back.Length; i++) _back[i] = (nint)Make(16, BufferUsage.MapRead | BufferUsage.CopyDst);
        Check();
    }

    ComputePipeline* Pipeline(PipelineLayout* pipes, ShaderModule* module, string name)
    {
        byte* n = Utf8StringMarshaller.ConvertToUnmanaged(name);
        var made = _gpu.DeviceCreateComputePipeline(_dev, new ComputePipelineDescriptor { Layout = pipes, Compute = new() { Module = module, EntryPoint = n } });
        Utf8StringMarshaller.Free(n);
        return made;
    }

    Buffer* Make(long size, BufferUsage usage) => _gpu.DeviceCreateBuffer(_dev, new BufferDescriptor { Size = (ulong)size, Usage = usage });

    bool Reserve()
    {
        int want = (int)Math.Clamp(_room * VramTest.Share / BlockSize, 1, 1024);
#if DEMO
        if (Environment.GetEnvironmentVariable("PLL_VRAM_BLOCKS") is { } few) want = int.Parse(few); // to try it out where there is no video memory
#endif
        var e = stackalloc BindGroupEntry[3];
        for (int i = 0; i < want && !Quit; i++)
        {
            var b = Make(BlockSize, BufferUsage.Storage | BufferUsage.CopyDst);
            if (_fault != null || b is null) { if (i == 0) Check(); _fault = null; break; } // full; use what fits
            e[0] = new() { Binding = 0, Buffer = _job, Size = 16 };
            e[1] = new() { Binding = 1, Buffer = b, Size = (ulong)BlockSize };
            e[2] = new() { Binding = 2, Buffer = _found, Size = 16 };
            var with = _gpu.DeviceCreateBindGroup(_dev, new BindGroupDescriptor { Layout = _layout, EntryCount = 3, Entries = e });
            if (_fault != null) { if (i == 0) Check(); _fault = null; break; }
            _blocks.Add(((nint)b, (nint)with));
            Blocks = _blocks.Count;
            Work(i, 0, 0, false); // so that the card really hands it out
            Drain();
        }
        Send($"SIZE;{Blocks * (double)BlockSize / (1L << 30):0.00};{_room / (1L << 30):0.00}");
        return Blocks > 0;
    }

    protected override void Work(int block, int pattern, int pass, bool check)
    {
        var job = new Job { Pattern = (uint)pattern, Round = (uint)pass, Block = (uint)block };
        var none = new Job();
        _gpu.QueueWriteBuffer(_queue, _job, 0, &job, 16);
        _gpu.QueueWriteBuffer(_queue, _found, 0, &none, 16);
#if DEMO
        // To see that a wrong bit is found: spoils one word between writing and checking
        if (check && block == 0 && Environment.GetEnvironmentVariable("PLL_HEAT") is { } f && File.Exists(f + ".badvram")) { uint junk = 0x12345678; _gpu.QueueWriteBuffer(_queue, (Buffer*)_blocks[block].Buffer, 4096, &junk, 4); }
#endif
        var enc = _gpu.DeviceCreateCommandEncoder(_dev, new CommandEncoderDescriptor());
        var run = _gpu.CommandEncoderBeginComputePass(enc, new ComputePassDescriptor());
        _gpu.ComputePassEncoderSetPipeline(run, check ? _check : _fill);
        _gpu.ComputePassEncoderSetBindGroup(run, 0, (BindGroup*)_blocks[block].With, 0, null);
        _gpu.ComputePassEncoderDispatchWorkgroups(run, 256, (uint)(BlockSize / (256 * 256 * 16)), 1);
        _gpu.ComputePassEncoderEnd(run);
        _gpu.ComputePassEncoderRelease(run);
        int now = _turn++ % _back.Length;
        _gpu.CommandEncoderCopyBufferToBuffer(enc, _found, 0, (Buffer*)_back[now], 0, 16);
        var commands = _gpu.CommandEncoderFinish(enc, new CommandBufferDescriptor());
        ulong number = _native.QueueSubmitForIndex(_queue, 1, &commands);
        _gpu.CommandBufferRelease(commands);
        _gpu.CommandEncoderRelease(enc);
        _asked[now] = (block, pattern, pass, number);
        Answer(_turn % _back.Length); // the oldest one still open
    }

    protected override void Drain() { for (int i = 0; i < _back.Length; i++) Answer((_turn + i) % _back.Length); }

    void Answer(int which)
    {
        if (_asked[which] is not { } a) { Check(); return; }
        _asked[which] = null;
        var back = (Buffer*)_back[which];
        _mapped = false;
        _gpu.BufferMapAsync(back, MapMode.Read, 0, 16, Mapped, null);
        var until = new WrappedSubmissionIndex { Queue = _queue, SubmissionIndex = a.Number };
        _native.DevicePoll(_dev, true, &until);
        for (int i = 0; i < 100 && !_mapped; i++) { _native.DevicePoll(_dev, true, null); Check(); }
        if (!_mapped) throw new InvalidOperationException("an answer could not be read back");
        var v = (uint*)_gpu.BufferGetConstMappedRange(back, 0, 16);
        var (words, at, wrote, read) = (v[0], v[1], v[2], v[3]);
        _gpu.BufferUnmap(back);
        Check();
        if (words > 0) Wrong(a.Block, a.Pattern, a.Pass, words, at, wrote, read);
    }
}
