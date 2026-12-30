using System.Diagnostics;
using System.Globalization;
using System.IO.MemoryMappedFiles;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.Marshalling;
using System.Text;
using Silk.NET.WebGPU;
using Silk.NET.WebGPU.Extensions.WGPU;
using Buffer = Silk.NET.WebGPU.Buffer;

namespace PCLoadMonitor;

/// <summary>How hard the 3D test works. Resolution is the render size; the drawer shows it shrunk down.</summary>
public sealed record GpuLevel(string Name, int Resolution, int Passes, int TextureSize, double MemoryShare, int MaxTextures)
{
    public static readonly GpuLevel[] All =
    [
        new("Moderate", 1536, 2, 4096, 0.10, 4),
        new("High", 2560, 4, 8192, 0.40, 32),
        new("Max", 3840, 8, 16384, 0.75, 20),
    ];
}

/// <summary>
/// The finished pictures, handed from the 3D process to the dashboard through a small shared file.
/// Two pictures take turns, and the number at the start says which one is complete.
/// </summary>
public sealed unsafe class SharedView : IDisposable
{
    public const int Size = 840, Bytes = Size * Size * 4, Header = 64;
    readonly MemoryMappedFile _file;
    readonly MemoryMappedViewAccessor _view;
    readonly byte* _at;

    public SharedView(string path)
    {
        _file = MemoryMappedFile.CreateFromFile(path, FileMode.OpenOrCreate, null, Header + 2L * Bytes);
        _view = _file.CreateViewAccessor();
        _view.SafeMemoryMappedViewHandle.AcquirePointer(ref _at);
    }

    public int Number => Volatile.Read(ref *(int*)_at);
    public ReadOnlySpan<byte> Latest => new(_at + Header + (long)(Number & 1) * Bytes, Bytes);
    public Span<byte> Next => new(_at + Header + (long)((Number + 1) & 1) * Bytes, Bytes);
    public void Done() => Volatile.Write(ref *(int*)_at, Number + 1);

    public void Dispose() { _view.SafeMemoryMappedViewHandle.ReleasePointer(); _view.Dispose(); _file.Dispose(); }
}

/// <summary>
/// The 3D test's own process ("--printer level file"), so that a graphics crash cannot take the monitor down.
/// It has no window: it draws out of sight, puts the pictures in the shared file, and reports on stdout until stdin closes.
/// </summary>
public static class Printer3D
{
    static volatile bool _quit;
    static readonly ManualResetEventSlim Go = new(true); // closed while the power swing test wants quiet
    static readonly Lock Out = new();
    static void Send(string s) { lock (Out) try { Console.Out.WriteLine(s); Console.Out.Flush(); } catch (IOException) { } }

    public static void Run(string level, string file)
    {
        // "size,passes,texture,memoryShare,maxTextures" is accepted too, for custom loads.
        var p = level.Split(',');
        var l = int.TryParse(p[0], out var i) && p.Length == 1 ? GpuLevel.All[Math.Clamp(i, 0, GpuLevel.All.Length - 1)]
            : new GpuLevel("Custom", int.Parse(p[0]), int.Parse(p[1]), int.Parse(p[2]), double.Parse(p[3], CultureInfo.InvariantCulture), int.Parse(p[4]));
        new Thread(() => { try { while (Console.In.ReadLine() is { } line) if (line.StartsWith("HOLD;")) { if (line.EndsWith('1')) Go.Reset(); else Go.Set(); } } catch (IOException) { } _quit = true; Go.Set(); }) { IsBackground = true }.Start();
        try { Work(l, file); }
        catch (Exception e) { Send("ERR;" + e.Message.ReplaceLineEndings(" ")); Environment.Exit(1); }
        Environment.Exit(0); // leaves the driver's cleanup to the system, which cannot hang
    }

    static void Work(GpuLevel level, string file)
    {
        using var view = new SharedView(file);
        var r = new PrinterRenderer(level);
        Send("INFO;" + r.AdapterName);
        Send("READY;");
        _ = TestPicture.Right;
        r.LoadTextures(() => _quit, gb => Send(string.Create(CultureInfo.InvariantCulture, $"NOTE;Loading textures: {gb:0.0} GB")));
        var note = $"{level.Resolution}×{level.Resolution}, {level.Passes} rays/pixel, {r.TextureCount} × {r.TextureSize / 1024}K textures, {r.TextureGb:0.0} GB";
        Send("INFO;" + note);
        Send("NOTE;" + note);
        var clock = Stopwatch.StartNew();
        double mark = 0, shown = -1, checkedAt = -1;
        int frames = 0;
        while (!_quit)
        {
            if (!Go.IsSet) { Go.Wait(); (mark, frames) = (clock.Elapsed.TotalSeconds, 0); }
            if (!r.Frame((float)clock.Elapsed.TotalSeconds, () => _quit)) break;
            frames++;
            double now = clock.Elapsed.TotalSeconds;
            if (now - shown > 0.03) { r.Picture(view.Next); view.Done(); shown = now; }
            now = clock.Elapsed.TotalSeconds;
            if (now - checkedAt > 0.25) { Send($"CHECK;{r.CheckPicture()}"); checkedAt = now; }
            if (now - mark < 1) continue;
            Send(string.Create(CultureInfo.InvariantCulture, $"FPS;{frames / (now - mark):0.00}"));
            (mark, frames) = (now, 0);
        }
    }
}

/// <summary>Draws the scene through WebGPU, which is Metal on a Mac.</summary>
sealed unsafe class PrinterRenderer
{
    [StructLayout(LayoutKind.Sequential)]
    struct FrameData { public float Time; public uint Pass, FrameNo; public float TexSize, Weight, Res, Seed, Pad, GlowR, GlowG, GlowB, Style; }

    const TextureFormat Color = TextureFormat.Rgba8Unorm, Light = TextureFormat.Rgba16float;
    const int Uniforms = 256, Slots = 64;
    readonly WebGPU _gpu;
    readonly Wgpu _native;
    readonly Adapter* _adapter;
    readonly Device* _dev;
    readonly Queue* _queue;
    readonly BindGroupLayout* _layout;
    readonly PipelineLayout* _pipes;
    readonly RenderPipeline* _gen, _scene, _present, _check, _shrinkColor, _shrinkLight;
    readonly Buffer* _cb, _back, _checkBack;
    readonly Sampler* _wrap;
    readonly Texture* _hdr, _out, _drawn;
    readonly TextureView* _pics, _hdrTop, _hdrAll, _outView, _drawnView;
    readonly BindGroup* _presentWith, _checkWith;
    readonly List<(nint Tex, nint View)> _textures = [];
    readonly Dictionary<(int, int), nint> _pairs = [];
    readonly GpuLevel _level;
    readonly uint _largest;
    readonly bool _ownMemory;
    static string? _fault;
    static readonly PfnErrorCallback Fault = PfnErrorCallback.From((type, message, _) => _fault ??= $"{type}: {Marshal.PtrToStringUTF8((nint)message)}");
    static bool _mapped;
    static readonly PfnBufferMapCallback Mapped = PfnBufferMapCallback.From((status, _) => { if (status == BufferMapAsyncStatus.Success) _mapped = true; else _fault ??= "the picture could not be read back: " + status; });
    uint _frame;
    int _next, _slot;
    double _lines = 32; // how many rows of pixels go to the graphics chip at a time

    public string AdapterName { get; }
    public int TextureSize { get; private set; }
    public int TextureCount => _textures.Count;
    public double TextureGb => _textures.Count * Bytes(TextureSize) / (1024.0 * 1024 * 1024);
    static double Bytes(int size) => 4.0 * size * size * 4 / 3; // RGBA8 plus mip levels

    public PrinterRenderer(GpuLevel level)
    {
        _level = level;
        _gpu = WebGPU.GetApi();
        if (!_gpu.TryGetDeviceExtension(null, out _native)) throw new InvalidOperationException("The graphics library is incomplete.");
        var instance = _gpu.CreateInstance(new InstanceDescriptor());
        Adapter* adapter = null;
        string? why = null;
        var wanted = new RequestAdapterOptions { PowerPreference = PowerPreference.HighPerformance }; // the AMD chip in a MacBook Pro that has two
        _gpu.InstanceRequestAdapter(instance, in wanted, PfnRequestAdapterCallback.From((s, a, m, _) => { adapter = a; if (s != RequestAdapterStatus.Success) why = Marshal.PtrToStringUTF8((nint)m); }), null);
        if (adapter is null) throw new InvalidOperationException("No graphics chip that can run the 3D test was found. " + why);
        _adapter = adapter;
        AdapterProperties about = default;
        _gpu.AdapterGetProperties(adapter, &about);
        AdapterName = $"{Marshal.PtrToStringUTF8((nint)about.Name)} ({about.BackendType})";
        _ownMemory = about.AdapterType == AdapterType.DiscreteGpu;

        SupportedLimits can = default;
        _gpu.AdapterGetLimits(adapter, &can);
        _largest = can.Limits.MaxTextureDimension2D;
        var limits = new RequiredLimits { Limits = can.Limits };
        var ask = new DeviceDescriptor { RequiredLimits = &limits };
        Device* dev = null;
        _gpu.AdapterRequestDevice(adapter, in ask, PfnRequestDeviceCallback.From((s, d, m, _) => { dev = d; if (s != RequestDeviceStatus.Success) why = Marshal.PtrToStringUTF8((nint)m); }), null);
        if (dev is null) throw new InvalidOperationException("The graphics chip did not start. " + why);
        _dev = dev;
        _gpu.DeviceSetUncapturedErrorCallback(dev, Fault, null);
        _queue = _gpu.DeviceGetQueue(dev);

        // The same five things for every shader: settings, two textures, the skin's pictures and a sampler
        var slots = stackalloc BindGroupLayoutEntry[5];
        slots[0] = new() { Binding = 0, Visibility = ShaderStage.Fragment, Buffer = new() { Type = BufferBindingType.Uniform, HasDynamicOffset = true, MinBindingSize = (ulong)sizeof(FrameData) } };
        for (uint i = 1; i <= 3; i++) slots[i] = new() { Binding = i, Visibility = ShaderStage.Fragment, Texture = new() { SampleType = TextureSampleType.Float, ViewDimension = TextureViewDimension.Dimension2D } };
        slots[4] = new() { Binding = 4, Visibility = ShaderStage.Fragment, Sampler = new() { Type = SamplerBindingType.Filtering } };
        _layout = _gpu.DeviceCreateBindGroupLayout(dev, new BindGroupLayoutDescriptor { EntryCount = 5, Entries = slots });
        var one = _layout;
        _pipes = _gpu.DeviceCreatePipelineLayout(dev, new PipelineLayoutDescriptor { BindGroupLayoutCount = 1, BindGroupLayouts = &one });

        var vs = Shader("FullscreenVS");
        var shrink = Shader(ShrinkCode);
        _gen = Pipeline(vs, "FullscreenVS", Shader("TextureGenPS"), "TextureGenPS", Color);
        string scene = Cutouts.SceneOf(Theme.Now);
        _scene = Pipeline(vs, "FullscreenVS", Shader(scene), scene, Light, add: true);
        _present = Pipeline(vs, "FullscreenVS", Shader("PresentPS"), "PresentPS", Color);
        _check = Pipeline(vs, "FullscreenVS", Shader("CheckPS"), "CheckPS", Color);
        _shrinkColor = Pipeline(shrink, "vs", shrink, "fs", Color);
        _shrinkLight = Pipeline(shrink, "vs", shrink, "fs", Light);
        Check();

        _cb = _gpu.DeviceCreateBuffer(dev, new BufferDescriptor { Size = Uniforms * Slots, Usage = BufferUsage.Uniform | BufferUsage.CopyDst });
        _back = _gpu.DeviceCreateBuffer(dev, new BufferDescriptor { Size = (ulong)Pitch * SharedView.Size, Usage = BufferUsage.MapRead | BufferUsage.CopyDst });
        _wrap = _gpu.DeviceCreateSampler(dev, new SamplerDescriptor
        {
            AddressModeU = AddressMode.Repeat, AddressModeV = AddressMode.Repeat, AddressModeW = AddressMode.Repeat,
            MagFilter = FilterMode.Linear, MinFilter = FilterMode.Linear, MipmapFilter = MipmapFilterMode.Linear, LodMinClamp = 0, LodMaxClamp = 32, MaxAnisotropy = 1,
        });
        // The pictures cut out for this skin's scene, or a single point where there are none
        var (wide, high, points) = Cutouts.FileOf(Theme.Now) is { } file ? Cutouts.Load(file) : (1, 1, new byte[4]);
        var pics = _gpu.DeviceCreateTexture(dev, new TextureDescriptor { Dimension = TextureDimension.Dimension2D, Format = Color, Usage = TextureUsage.TextureBinding | TextureUsage.CopyDst, MipLevelCount = 1, SampleCount = 1, Size = new((uint)wide, (uint)high, 1) });
        var picsAt = new ImageCopyTexture { Texture = pics, Aspect = TextureAspect.All };
        var picsRows = new TextureDataLayout { BytesPerRow = (uint)wide * 4, RowsPerImage = (uint)high };
        var picsSize = new Extent3D((uint)wide, (uint)high, 1);
        fixed (byte* from = points) _gpu.QueueWriteTexture(_queue, in picsAt, from, (nuint)points.Length, in picsRows, in picsSize);
        _pics = Level(pics, Color, 0);
        _hdr = Make(level.Resolution, Light, TextureUsage.RenderAttachment | TextureUsage.TextureBinding);
        _out = Make(SharedView.Size, Color, TextureUsage.RenderAttachment | TextureUsage.CopySrc, mips: false);
        _hdrTop = Level(_hdr, Light, 0);
        _hdrAll = Level(_hdr, Light, 0, Mips(level.Resolution));
        _outView = Level(_out, Color, 0);
        _presentWith = Bind(_hdrAll, _hdrAll);
        // The test picture: its pattern in the graphics chip's memory, where it is drawn, and a copy the processor can read
        var known = Make(TestPicture.TextureSize, Color, TextureUsage.TextureBinding | TextureUsage.CopyDst, mips: false);
        var knownAt = new ImageCopyTexture { Texture = known, Aspect = TextureAspect.All };
        var knownRows = new TextureDataLayout { BytesPerRow = TestPicture.TextureSize * 4, RowsPerImage = TestPicture.TextureSize };
        var knownSize = new Extent3D(TestPicture.TextureSize, TestPicture.TextureSize, 1);
        fixed (uint* from = TestPicture.Texture) _gpu.QueueWriteTexture(_queue, in knownAt, from, (nuint)TestPicture.Texture.Length * 4, in knownRows, in knownSize);
        var knownView = Level(known, Color, 0);
        _checkWith = Bind(knownView, knownView);
        _drawn = Make(TestPicture.Size, Color, TextureUsage.RenderAttachment | TextureUsage.CopySrc, mips: false);
        _drawnView = Level(_drawn, Color, 0);
        _checkBack = _gpu.DeviceCreateBuffer(dev, new BufferDescriptor { Size = TestPicture.Size * TestPicture.Size * 4, Usage = BufferUsage.MapRead | BufferUsage.CopyDst });
        Check();
    }

    const int Pitch = (SharedView.Size * 4 + 255) / 256 * 256; // copies out of a texture need rows of a multiple of 256 bytes

    const string ShrinkCode = """
        @group(0) @binding(1) var source: texture_2d<f32>;
        @group(0) @binding(4) var smooth_: sampler;
        struct V { @builtin(position) at: vec4f, @location(0) uv: vec2f }
        @vertex fn vs(@builtin(vertex_index) i: u32) -> V {
            let p = vec2f(select(-1.0, 3.0, i == 1u), select(-1.0, 3.0, i == 2u));
            return V(vec4f(p, 0.0, 1.0), vec2f(p.x * 0.5 + 0.5, 0.5 - p.y * 0.5));
        }
        @fragment fn fs(v: V) -> @location(0) vec4f { return textureSampleLevel(source, smooth_, v.uv, 0.0); }
        """;

    void Check()
    {
        if (_fault is { } f) throw new InvalidOperationException(f.Length > 400 ? f[..400] : f);
    }

    ShaderModule* Shader(string name)
    {
        if (name.Contains("fn "))
        {
            var text = Encoding.UTF8.GetBytes(name + "\0");
            fixed (byte* t = text)
            {
                var wgsl = new ShaderModuleWGSLDescriptor { Chain = new() { SType = SType.ShaderModuleWgslDescriptor }, Code = t };
                return _gpu.DeviceCreateShaderModule(_dev, new ShaderModuleDescriptor { NextInChain = (ChainedStruct*)&wgsl });
            }
        }
        using var s = typeof(PrinterRenderer).Assembly.GetManifestResourceStream(name + ".spv")!;
        var b = new byte[s.Length];
        s.ReadExactly(b);
        fixed (byte* code = b)
        {
            var spirv = new ShaderModuleSPIRVDescriptor { Chain = new() { SType = SType.ShaderModuleSpirvDescriptor }, CodeSize = (uint)b.Length / 4, Code = (uint*)code };
            return _gpu.DeviceCreateShaderModule(_dev, new ShaderModuleDescriptor { NextInChain = (ChainedStruct*)&spirv });
        }
    }

    RenderPipeline* Pipeline(ShaderModule* vs, string vsName, ShaderModule* ps, string psName, TextureFormat to, bool add = false)
    {
        byte* v = Utf8StringMarshaller.ConvertToUnmanaged(vsName), p = Utf8StringMarshaller.ConvertToUnmanaged(psName);
        var sum = new BlendComponent { Operation = BlendOperation.Add, SrcFactor = BlendFactor.One, DstFactor = BlendFactor.One };
        var blend = new BlendState { Color = sum, Alpha = sum };
        var target = new ColorTargetState { Format = to, WriteMask = ColorWriteMask.All, Blend = add ? &blend : null };
        var fragment = new FragmentState { Module = ps, EntryPoint = p, TargetCount = 1, Targets = &target };
        var made = _gpu.DeviceCreateRenderPipeline(_dev, new RenderPipelineDescriptor
        {
            Layout = _pipes, Vertex = new() { Module = vs, EntryPoint = v }, Fragment = &fragment,
            Primitive = new() { Topology = PrimitiveTopology.TriangleList, FrontFace = FrontFace.Ccw, CullMode = CullMode.None }, Multisample = new() { Count = 1, Mask = uint.MaxValue },
        });
        Utf8StringMarshaller.Free(v);
        Utf8StringMarshaller.Free(p);
        return made;
    }

    static int Mips(int size) => (int)Math.Log2(size) + 1;

    Texture* Make(int size, TextureFormat format, TextureUsage usage, bool mips = true) => _gpu.DeviceCreateTexture(_dev, new TextureDescriptor
    {
        Dimension = TextureDimension.Dimension2D, Format = format, Usage = usage, MipLevelCount = mips ? (uint)Mips(size) : 1, SampleCount = 1, Size = new((uint)size, (uint)size, 1),
    });

    TextureView* Level(Texture* t, TextureFormat format, int from, int count = 1) => _gpu.TextureCreateView(t, new TextureViewDescriptor
        { Format = format, Dimension = TextureViewDimension.Dimension2D, BaseMipLevel = (uint)from, MipLevelCount = (uint)count, BaseArrayLayer = 0, ArrayLayerCount = 1, Aspect = TextureAspect.All });

    BindGroup* Bind(TextureView* a, TextureView* b)
    {
        var e = stackalloc BindGroupEntry[5];
        e[0] = new() { Binding = 0, Buffer = _cb, Size = Uniforms };
        e[1] = new() { Binding = 1, TextureView = a };
        e[2] = new() { Binding = 2, TextureView = b };
        e[3] = new() { Binding = 3, TextureView = _pics };
        e[4] = new() { Binding = 4, Sampler = _wrap };
        return _gpu.DeviceCreateBindGroup(_dev, new BindGroupDescriptor { Layout = _layout, EntryCount = 5, Entries = e });
    }

    /// <summary>One draw over the whole target or a band of it, in a command buffer of its own. Returns its number, to wait for.</summary>
    ulong Draw(TextureView* target, RenderPipeline* pipeline, BindGroup* with, int w, int top, int rows, in FrameData data, bool clear, CommandEncoder* into = null)
    {
        uint at = (uint)(_slot++ % Slots) * Uniforms;
        var copy = data;
        _gpu.QueueWriteBuffer(_queue, _cb, at, &copy, (nuint)sizeof(FrameData));
        var enc = into != null ? into : _gpu.DeviceCreateCommandEncoder(_dev, new CommandEncoderDescriptor());
        var color = new RenderPassColorAttachment { View = target, LoadOp = clear ? LoadOp.Clear : LoadOp.Load, StoreOp = StoreOp.Store };
        var pass = _gpu.CommandEncoderBeginRenderPass(enc, new RenderPassDescriptor { ColorAttachmentCount = 1, ColorAttachments = &color });
        _gpu.RenderPassEncoderSetPipeline(pass, pipeline);
        _gpu.RenderPassEncoderSetBindGroup(pass, 0, with, 1, &at);
        _gpu.RenderPassEncoderSetScissorRect(pass, 0, (uint)top, (uint)w, (uint)rows);
        _gpu.RenderPassEncoderDraw(pass, 3, 1, 0, 0);
        _gpu.RenderPassEncoderEnd(pass);
        _gpu.RenderPassEncoderRelease(pass);
        return into != null ? 0 : Submit(enc);
    }

    ulong Submit(CommandEncoder* enc)
    {
        var commands = _gpu.CommandEncoderFinish(enc, new CommandBufferDescriptor());
        ulong number = _native.QueueSubmitForIndex(_queue, 1, &commands);
        _gpu.CommandBufferRelease(commands);
        _gpu.CommandEncoderRelease(enc);
        return number;
    }

    void Wait(ulong number)
    {
        var until = new WrappedSubmissionIndex { Queue = _queue, SubmissionIndex = number };
        _native.DevicePoll(_dev, true, &until);
        Check();
    }

    /// <summary>
    /// Goes down the target in bands, each sized to take about 12 ms. The screen itself is drawn by the same chip, and one long
    /// job would freeze it. Two bands are always queued, so the chip never waits for the next.
    /// </summary>
    bool Bands(TextureView* target, RenderPipeline* pipeline, BindGroup* with, int size, FrameData data, bool clear, Func<bool> quit)
    {
        var clock = Stopwatch.StartNew();
        ulong? before = null;
        double last = 0;
        int earlier = 0;
        for (int y = 0; y < size;)
        {
            if (quit()) return false;
            int rows = Math.Min(size - y, Math.Clamp((int)_lines, 1, size));
            ulong mine = Draw(target, pipeline, with, size, y, rows, data, clear && y == 0);
            y += rows;
            if (before is { } b)
            {
                Wait(b);
                double now = clock.Elapsed.TotalMilliseconds, took = Math.Max(now - last, 0.05);
                last = now;
                if (earlier >= (int)_lines / 2) _lines = Math.Clamp(_lines * Math.Clamp(12 / took, 0.5, 1.5), 4, 4096); // a short last band says little
            }
            (before, earlier) = (mine, rows);
        }
        if (before is { } end) Wait(end);
        return true;
    }

    void MakeMips(Texture* t, TextureFormat format, int size)
    {
        var enc = _gpu.DeviceCreateCommandEncoder(_dev, new CommandEncoderDescriptor());
        var pipeline = format == Color ? _shrinkColor : _shrinkLight;
        var made = new List<(nint, nint)>();
        for (int m = 1; m < Mips(size); m++)
        {
            TextureView* from = Level(t, format, m - 1), to = Level(t, format, m);
            var with = Bind(from, from);
            Draw(to, pipeline, with, Math.Max(1, size >> m), 0, Math.Max(1, size >> m), default, true, enc);
            _gpu.BindGroupRelease(with);
            _gpu.TextureViewRelease(from);
            _gpu.TextureViewRelease(to);
        }
        Wait(Submit(enc));
    }

    public void LoadTextures(Func<bool> quit, Action<double> progress)
    {
        double room = Mac.GraphicsMemory(_ownMemory) * _level.MemoryShare;
        TextureSize = (int)Math.Min(_level.TextureSize, _largest);
        while (TextureSize > 1024 && Bytes(TextureSize) * 2 > room) TextureSize /= 2; // less memory: smaller textures
        int count = (int)Math.Clamp(room / Bytes(TextureSize), 2, _level.MaxTextures);
        var none = Make(1, Color, TextureUsage.TextureBinding, mips: false);
        var blank = Level(none, Color, 0);
        var empty = Bind(blank, blank);
        for (int i = 0; i < count && !quit(); i++)
        {
            var t = Make(TextureSize, Color, TextureUsage.RenderAttachment | TextureUsage.TextureBinding);
            if (_fault is { } f && i >= 2 && f.Contains("memory", StringComparison.OrdinalIgnoreCase)) { _fault = null; break; } // full; use what fits
            Check();
            var top = Level(t, Color, 0);
            _lines = Math.Min(_lines, 512);
            if (!Bands(top, _gen, empty, TextureSize, new FrameData { TexSize = TextureSize, Seed = i }, true, quit)) return;
            _gpu.TextureViewRelease(top);
            MakeMips(t, Color, TextureSize);
            _textures.Add(((nint)t, (nint)Level(t, Color, 0, Mips(TextureSize))));
            progress(TextureGb);
        }
        _lines = 32;
        Check();
    }

    /// <summary>False if it was stopped part of the way.</summary>
    public bool Frame(float time, Func<bool> quit)
    {
        if (_textures.Count == 0) return false;
        for (uint p = 0; p < _level.Passes; p++)
        {
            // Walk through every texture so all of the filled memory is really being read.
            var pair = (_next++ % _textures.Count, _next++ % _textures.Count);
            _next %= _textures.Count;
            if (!_pairs.TryGetValue(pair, out var with)) _pairs[pair] = with = (nint)Bind((TextureView*)_textures[pair.Item1].View, (TextureView*)_textures[pair.Item2].View);
            var data = new FrameData
            {
                Time = Cutouts.Clock(Theme.Now, time), Pass = p, FrameNo = _frame, TexSize = TextureSize, Weight = 1f / _level.Passes, Res = _level.Resolution,
                GlowR = Theme.Now.Glow.R / 255f, GlowG = Theme.Now.Glow.G / 255f, GlowB = Theme.Now.Glow.B / 255f, Style = Theme.Now.Festive ? 1 : Theme.Now.Hacker ? 2 : Theme.Now.Black ? 3 : 0,
            };
            if (!Bands(_hdrTop, _scene, (BindGroup*)with, _level.Resolution, data, p == 0, quit)) return false;
        }
        _frame++;
        return true;
    }

    /// <summary>Shrinks the last frame to the size of the drawer and copies it out.</summary>
    public void Picture(Span<byte> to)
    {
        MakeMips(_hdr, Light, _level.Resolution);
        var enc = _gpu.DeviceCreateCommandEncoder(_dev, new CommandEncoderDescriptor());
        Draw(_outView, _present, _presentWith, SharedView.Size, 0, SharedView.Size, new FrameData { Res = SharedView.Size, Pad = MathF.Log2((float)_level.Resolution / SharedView.Size) }, true, enc);
        CopyOut(enc, _out, _back, SharedView.Size, Pitch, to, SharedView.Size * 4);
    }

    /// <summary>Draws the test picture and counts the points that are wrong.</summary>
    public int CheckPicture()
    {
#if DEMO
        if (Environment.GetEnvironmentVariable("PLL_HEAT") is { } f && File.Exists(f + ".bad")) _picture2 ^= 1; // to try out what a wrong picture does
#endif
        var enc = _gpu.DeviceCreateCommandEncoder(_dev, new CommandEncoderDescriptor());
        Draw(_drawnView, _check, _checkWith, TestPicture.Size, 0, TestPicture.Size, default, true, enc);
        CopyOut(enc, _drawn, _checkBack, TestPicture.Size, TestPicture.Size * 4, _picture, TestPicture.Size * 4);
#if DEMO
        _picture[1000] ^= _picture2;
#endif
        return TestPicture.Wrong(_picture, TestPicture.Size * 4);
    }
#if DEMO
    byte _picture2;
#endif
    readonly byte[] _picture = new byte[TestPicture.Size * TestPicture.Size * 4];

    /// <summary>Finishes the drawing, waits for it, and copies the picture to where the processor can read it.</summary>
    void CopyOut(CommandEncoder* enc, Texture* picture, Buffer* by, int side, int pitch, Span<byte> to, int row)
    {
        var from = new ImageCopyTexture { Texture = picture, Aspect = TextureAspect.All };
        var into = new ImageCopyBuffer { Buffer = by, Layout = new() { BytesPerRow = (uint)pitch, RowsPerImage = (uint)side } };
        var size = new Extent3D((uint)side, (uint)side, 1);
        _gpu.CommandEncoderCopyTextureToBuffer(enc, in from, in into, in size);
        ulong number = Submit(enc);
        _mapped = false;
        int all = pitch * side;
        _gpu.BufferMapAsync(by, MapMode.Read, 0, (nuint)all, Mapped, null);
        Wait(number);
        for (int i = 0; i < 100 && !_mapped; i++) { _native.DevicePoll(_dev, true, null); Check(); }
        if (!_mapped) throw new InvalidOperationException("the picture could not be read back");
        var rows = new ReadOnlySpan<byte>(_gpu.BufferGetConstMappedRange(by, 0, (nuint)all), all);
        for (int y = 0; y < side; y++) rows.Slice(y * pitch, row).CopyTo(to[(y * row)..]);
        _gpu.BufferUnmap(by);
    }
}
