using System.Diagnostics;
using System.Globalization;
using System.Runtime.InteropServices;
using Vortice.Direct3D;
using Vortice.Direct3D11;
using Vortice.DXGI;
using Vortice.Mathematics;
using Color = System.Drawing.Color;
using Size = System.Drawing.Size;

namespace PCLoadMonitor;

/// <summary>How hard the 3D test pushes: render size, rays per pixel, texture size, share of free video memory to fill.</summary>
public sealed record GpuLevel(string Name, int Resolution, int Passes, int TextureSize, double MemoryShare, int MaxTextures)
{
    public static readonly GpuLevel[] All =
    [
        new("Moderate", 1536, 2, 4096, 0.10, 4),
        new("High", 2560, 4, 8192, 0.40, 32),
        new("Max (RTX 5090)", 3840, 8, 16384, 0.75, 20),
    ];
}

/// <summary>
/// The 3D printer (or, in their skins, the raccoons or Louie), shown in the dashboard's 3D drawer. Runs in its own process ("--printer"), so a graphics driver crash cannot take
/// the monitor down. Readings arrive on stdin; FPS and messages go back on stdout.
/// </summary>
public sealed class PrinterWindow : Form
{
    readonly GpuLevel _level;
    public const int ViewSize = 420, HudSize = 64; // before display scaling
    readonly Panel _view = new() { BackColor = Color.Black };
    readonly Hud _hud = new();
    volatile bool _quit;
    Thread? _thread;

    public static void Run(string level)
    {
        // "size,passes,texture,memoryShare,maxTextures" is accepted too, for custom loads.
        var p = level.Split(',');
        var l = int.TryParse(p[0], out var i) && p.Length == 1 ? GpuLevel.All[Math.Clamp(i, 0, GpuLevel.All.Length - 1)]
            : new GpuLevel("Custom", int.Parse(p[0]), int.Parse(p[1]), int.Parse(p[2]), double.Parse(p[3], CultureInfo.InvariantCulture), int.Parse(p[4]));
        Application.Run(new PrinterWindow(l));
    }

    PrinterWindow(GpuLevel level)
    {
        _level = level;
        Text = "PC Load Letter: GPU test";
        Icon = Ui.AppIcon;
        BackColor = Theme.Page;
        FormBorderStyle = FormBorderStyle.None;
        ShowInTaskbar = false;
        StartPosition = FormStartPosition.Manual;
        Bounds = new Rectangle(-32000, -32000, ViewSize, ViewSize + HudSize); // out of sight until the dashboard says where
        Controls.Add(_view);
        Controls.Add(_hud);
        Shown += (_, _) => { new Thread(ReadInput) { IsBackground = true }.Start(); Send("READY;"); };
        // Only the dashboard ends it: a stray Alt+F4 would look like a crash
        FormClosing += (_, e) => { if (!_quit && e.CloseReason == CloseReason.UserClosing) e.Cancel = true; else { _quit = true; _thread?.Join(5000); } };
    }

    void End() { _quit = true; Close(); }
    void Post(Action a) { try { BeginInvoke(a); } catch (InvalidOperationException) { } }
    static void Send(string s) { try { Console.Out.WriteLine(s); Console.Out.Flush(); } catch (IOException) { } }

    protected override bool ShowWithoutActivation => true;

    [DllImport("user32.dll")] static extern bool SetWindowPos(IntPtr window, IntPtr after, int x, int y, int w, int h, uint flags);

    /// <summary>Follows the drawer. While it slides, the window is narrower than its contents, which keep their size.</summary>
    void Place(Rectangle r, int full, bool visible, bool onTop)
    {
        const uint noActivate = 0x10, show = 0x40, hide = 0x80, stay = 0x3; // stay: keep size and position
        if (!visible) { SetWindowPos(Handle, 0, 0, 0, 0, 0, noActivate | hide | stay | 0x4); return; } // it goes on drawing, so the load stays the same
        int hud = r.Height * HudSize / (ViewSize + HudSize);
        _hud.Bounds = new Rectangle(0, 0, full, hud);
        _view.Bounds = new Rectangle(0, hud, full, r.Height - hud);
        if (!onTop) SetWindowPos(Handle, -2, 0, 0, 0, 0, noActivate | stay);
        SetWindowPos(Handle, onTop ? -1 : 0, r.X, r.Y, r.Width, r.Height, noActivate | show);
        if (_thread is null)
        {
            var (h, size) = (_view.Handle, _view.ClientSize);
            _thread = new Thread(() => RenderThread(h, size)) { IsBackground = true };
            _thread.Start();
        }
    }

    readonly ManualResetEventSlim _go = new(true);

    void ReadInput()
    {
        while (Console.In.ReadLine() is { } line)
        {
            if (line.StartsWith("PLACE;")) { var n = line.Split(';').Skip(1).Select(int.Parse).ToArray(); Post(() => Place(new(n[0], n[1], n[2], n[3]), n[4], n[5] == 1, n[6] == 1)); continue; }
            if (line.StartsWith("HOLD;")) { if (line.EndsWith('1')) _go.Reset(); else _go.Set(); continue; }
            if (line.StartsWith("LANG;")) { Post(() => { Lang.Load(); _hud.Invalidate(); }); continue; }
            var v = line.Split(';').Select(Sensors.Parse).ToArray();
            if (v.Length >= 4) Post(() => { (_hud.Temp, _hud.Load, _hud.Mhz, _hud.Watts) = (v[0], v[1], v[2], v[3]); _hud.Invalidate(); });
        }
        Post(End); // the monitor asked us to stop, or is gone
    }

    void RenderThread(IntPtr hwnd, Size size)
    {
        try
        {
            using var r = new PrinterRenderer(hwnd, size.Width, size.Height, _level);
            Send($"INFO;{r.AdapterName}");
            _ = TestPicture.Right;
            r.LoadTextures(() => _quit, (n, gb) => Post(() => { _hud.Note = $"Loading textures: {gb:0.0} GB"; _hud.Invalidate(); }));
            var note = $"{_level.Resolution}×{_level.Resolution}, {_level.Passes} rays/pixel, {r.TextureCount} × {r.TextureSize / 1024}K textures, {r.TextureGb:0.0} GB";
            Send("INFO;" + note);
            Post(() => { _hud.Note = note; _hud.Invalidate(); });
            var clock = Stopwatch.StartNew();
            double mark = 0, checkedAt = -1;
            int frames = 0;
            while (!_quit)
            {
                if (!_go.IsSet) { _go.Wait(200); (mark, frames) = (clock.Elapsed.TotalSeconds, 0); continue; } // the power swing test wants quiet
                r.Frame((float)clock.Elapsed.TotalSeconds);
                frames++;
                double now = clock.Elapsed.TotalSeconds;
                if (now - checkedAt > 0.25) { if (r.Check() is { } wrong) Send($"CHECK;{wrong}"); checkedAt = now; }
                if (now - mark < 1) continue;
                double fps = frames / (now - mark);
                (mark, frames) = (now, 0);
                Send(string.Create(CultureInfo.InvariantCulture, $"FPS;{fps:0.0}"));
                Post(() => { _hud.Fps = fps; _hud.Invalidate(); });
            }
        }
        catch (Exception e)
        {
            Send("ERR;" + e.Message.ReplaceLineEndings(" "));
            Post(End);
        }
    }

    sealed class Hud : Control
    {
        public double? Fps, Temp, Load, Mhz, Watts;
        public string Note = "Starting";

        public Hud() { DoubleBuffered = true; BackColor = Theme.Surface; }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;
            float k = DeviceDpi / 96f;
            using var big = new Font("Segoe UI Semibold", 15f);
            using var small = new Font(Theme.Mono, 9.5f);
            using var ink = new SolidBrush(Theme.Ink);
            using var edge = new Pen(Theme.Accent);
            g.DrawLine(edge, 0, Height - 1, Width, Height - 1);
            using var muted = new SolidBrush(Theme.Muted);
            (string, string)[] cells =
            [
                ("FPS", Fps is { } f ? f.ToString(f < 10 ? "0.0" : "0") : "--"), ("GPU TEMP", Temp is { } t ? $"{t:0}°C" : "--"),
                ("GPU LOAD", Load is { } l ? $"{l:0}%" : "--"), ("POWER", Watts is { } w ? $"{w:0} W" : "--"),
            ];
            float cw = (Width - 16 * k) / cells.Length;
            for (int i = 0; i < cells.Length; i++)
            {
                Lang.Put(g, cells[i].Item1, small, muted, 10 * k + i * cw, 2 * k, null, cw - 6 * k);
                Lang.Put(g, cells[i].Item2, big, ink, 8 * k + i * cw, 15 * k);
            }
            Lang.Put(g, Note, small, muted, 10 * k, 44 * k, null, Width - 20 * k);
        }
    }
}

sealed class PrinterRenderer : IDisposable
{
    [StructLayout(LayoutKind.Sequential)]
    struct FrameData { public float Time; public uint Pass, FrameNo; public float TexSize, Weight, Res, Seed, Pad, GlowR, GlowG, GlowB, Style; }

    const Format TextureFormat = Format.R8G8B8A8_UNorm;
    readonly ID3D11Device _dev;
    readonly ID3D11DeviceContext _ctx;
    readonly IDXGISwapChain1 _swap;
    readonly IDXGIAdapter1 _adapter;
    readonly ID3D11VertexShader _vs;
    readonly ID3D11PixelShader _gen, _scene, _present, _check;
    readonly ID3D11Buffer _cb;
    readonly ID3D11SamplerState _wrap;
    readonly ID3D11BlendState _add;
    readonly ID3D11RasterizerState _raster;
    readonly ID3D11Texture2D _hdr;
    readonly ID3D11RenderTargetView _hdrRtv;
    readonly ID3D11ShaderResourceView _hdrSrv;
    // The test picture: its pattern in video memory, where it is drawn, and a copy the processor can read
    readonly ID3D11Texture2D _known, _drawn, _copy;
    readonly ID3D11ShaderResourceView _knownSrv;
    readonly ID3D11RenderTargetView _drawnRtv;
    bool _waiting;
    readonly List<(ID3D11Texture2D Tex, ID3D11ShaderResourceView Srv)> _textures = [];
    readonly GpuLevel _level;
    readonly int _w, _h;
    readonly bool _tearing;
    uint _frame;
    readonly ID3D11ShaderResourceView? _pics;
    int _next;

    public string AdapterName { get; }
    public int TextureSize { get; private set; }
    public int TextureCount => _textures.Count;
    public double TextureGb => _textures.Count * Bytes(TextureSize) / (1024.0 * 1024 * 1024);
    static double Bytes(int size) => 4.0 * size * size * 4 / 3; // RGBA8 plus mip levels

    public PrinterRenderer(IntPtr hwnd, int w, int h, GpuLevel level)
    {
        (_w, _h, _level) = (w, h, level);
        using var factory = DXGI.CreateDXGIFactory1<IDXGIFactory2>();
        _adapter = PickAdapter(factory);
        AdapterName = _adapter.Description1.Description.TrimEnd('\0');
        D3D11.D3D11CreateDevice(_adapter, DriverType.Unknown, DeviceCreationFlags.BgraSupport, [FeatureLevel.Level_11_0], out _dev!, out _ctx!).CheckError();

        using (var f5 = factory.QueryInterfaceOrNull<IDXGIFactory5>()) _tearing = f5?.PresentAllowTearing ?? false;
        _swap = factory.CreateSwapChainForHwnd(_dev, hwnd, new SwapChainDescription1
        {
            Width = (uint)w, Height = (uint)h, Format = Format.R8G8B8A8_UNorm, BufferCount = 2, SampleDescription = new SampleDescription(1, 0),
            BufferUsage = Usage.RenderTargetOutput, SwapEffect = SwapEffect.FlipDiscard, Scaling = Scaling.Stretch,
            Flags = _tearing ? SwapChainFlags.AllowTearing : SwapChainFlags.None,
        });
        // One frame queued at a time keeps the FPS honest and the desktop responsive.
        using (var d1 = _dev.QueryInterfaceOrNull<IDXGIDevice1>()) if (d1 != null) d1.MaximumFrameLatency = 1;

        _vs = _dev.CreateVertexShader(Shader("FullscreenVS"));
        _gen = _dev.CreatePixelShader(Shader("TextureGenPS"));
        _scene = _dev.CreatePixelShader(Shader(Cutouts.SceneOf(Theme.Now)));
        _present = _dev.CreatePixelShader(Shader("PresentPS"));
        _check = _dev.CreatePixelShader(Shader("CheckPS"));
        _known = _dev.CreateTexture2D(new Texture2DDescription(TextureFormat, TestPicture.TextureSize, TestPicture.TextureSize, 1, 1, BindFlags.ShaderResource));
        _knownSrv = _dev.CreateShaderResourceView(_known);
        _drawn = _dev.CreateTexture2D(new Texture2DDescription(TextureFormat, TestPicture.Size, TestPicture.Size, 1, 1, BindFlags.RenderTarget));
        _drawnRtv = _dev.CreateRenderTargetView(_drawn);
        _copy = _dev.CreateTexture2D(new Texture2DDescription(TextureFormat, TestPicture.Size, TestPicture.Size, 1, 1, BindFlags.None, ResourceUsage.Staging, CpuAccessFlags.Read));
        _cb = _dev.CreateBuffer(new BufferDescription((uint)Marshal.SizeOf<FrameData>(), BindFlags.ConstantBuffer));
        _wrap = _dev.CreateSamplerState(new SamplerDescription(Filter.MinMagMipLinear, TextureAddressMode.Wrap, TextureAddressMode.Wrap, TextureAddressMode.Wrap, 0, 1, ComparisonFunction.Never, 0, float.MaxValue));
        _add = _dev.CreateBlendState(new BlendDescription(Blend.One, Blend.One));
        _raster = _dev.CreateRasterizerState(new RasterizerDescription(CullMode.None, FillMode.Solid) { ScissorEnable = true });
        (_hdr, _hdrRtv, _hdrSrv) = Target(level.Resolution, Format.R16G16B16A16_Float);

        _ctx.IASetPrimitiveTopology(PrimitiveTopology.TriangleList);
        _ctx.VSSetShader(_vs);
        _ctx.PSSetConstantBuffer(0, _cb);
        _ctx.PSSetSampler(0, _wrap);
        _ctx.RSSetState(_raster);
        _ctx.UpdateSubresource(TestPicture.Texture, _known, 0, TestPicture.TextureSize * 4);
        // The pictures cut out for this skin's scene
        if (Cutouts.FileOf(Theme.Now) is { } file)
        {
            var (wide, high, points) = Cutouts.Load(file);
            var pics = _dev.CreateTexture2D(new Texture2DDescription(TextureFormat, (uint)wide, (uint)high, 1, 1, BindFlags.ShaderResource));
            _ctx.UpdateSubresource(points, pics, 0, (uint)wide * 4);
            _pics = _dev.CreateShaderResourceView(pics);
        }
    }

    /// <summary>
    /// How many points of the last test picture are wrong, and draws the next one. Nothing the first time.
    /// Looking at the last one, rather than waiting for this one, keeps the chip busy all the time.
    /// </summary>
    public unsafe int? Check()
    {
        int? wrong = null;
        if (_waiting)
        {
            var m = _ctx.Map(_copy, 0, MapMode.Read);
            wrong = TestPicture.Wrong(new ReadOnlySpan<byte>((void*)m.DataPointer, (int)m.RowPitch * (TestPicture.Size - 1) + TestPicture.Size * 4), (int)m.RowPitch);
            _ctx.Unmap(_copy, 0);
        }
        _ctx.OMSetBlendState(null!);
        _ctx.PSSetShader(_check);
        _ctx.PSSetShaderResource(0, _knownSrv);
        Draw(_drawnRtv, TestPicture.Size, TestPicture.Size, 1, default);
        _ctx.CopyResource(_copy, _drawn);
        _waiting = true;
        return wrong;
    }

    public static IDXGIAdapter1 PickAdapter(IDXGIFactory2 factory)
    {
        // The card with the most memory of its own: the RTX card, not the graphics built into the CPU.
        IDXGIAdapter1? best = null;
        for (uint i = 0; factory.EnumAdapters1(i, out var a).Success; i++)
        {
            bool software = (a.Description1.Flags & AdapterFlags.Software) != 0;
            if (!software && (best is null || (ulong)a.Description1.DedicatedVideoMemory > (ulong)best.Description1.DedicatedVideoMemory)) { best?.Dispose(); best = a; }
            else a.Dispose();
        }
        return best ?? throw new InvalidOperationException("No graphics card with Direct3D 11 found.");
    }

    public static byte[] Shader(string name)
    {
        using var s = typeof(PrinterRenderer).Assembly.GetManifestResourceStream(name + ".cso")!;
        var b = new byte[s.Length];
        s.ReadExactly(b);
        return b;
    }

    (ID3D11Texture2D, ID3D11RenderTargetView, ID3D11ShaderResourceView) Target(int size, Format format)
    {
        var t = _dev.CreateTexture2D(new Texture2DDescription(format, (uint)size, (uint)size, 1, 0, BindFlags.RenderTarget | BindFlags.ShaderResource, miscFlags: ResourceOptionFlags.GenerateMips));
        try { return (t, _dev.CreateRenderTargetView(t), _dev.CreateShaderResourceView(t)); }
        catch { t.Dispose(); throw; }
    }

    double FreeVideoMemory()
    {
        try
        {
            using var a3 = _adapter.QueryInterfaceOrNull<IDXGIAdapter3>();
            if (a3 != null)
            {
                var m = a3.QueryVideoMemoryInfo(0, MemorySegmentGroup.Local);
                if (m.Budget > m.CurrentUsage) return m.Budget - m.CurrentUsage;
            }
        }
        catch (SharpGen.Runtime.SharpGenException) { }
        return Math.Max((double)(ulong)_adapter.Description1.DedicatedVideoMemory, 512.0 * 1024 * 1024) * 0.8;
    }

    public void LoadTextures(Func<bool> quit, Action<int, double> progress)
    {
        double room = FreeVideoMemory() * _level.MemoryShare;
        TextureSize = _level.TextureSize;
        while (TextureSize > 1024 && Bytes(TextureSize) * 2 > room) TextureSize /= 2; // smaller card: smaller textures
        int count = (int)Math.Clamp(room / Bytes(TextureSize), 2, _level.MaxTextures);
        for (int i = 0; i < count && !quit(); i++)
        {
            (ID3D11Texture2D Tex, ID3D11RenderTargetView Rtv, ID3D11ShaderResourceView Srv) t;
            try { t = Target(TextureSize, TextureFormat); }
            catch (SharpGen.Runtime.SharpGenException) when (i >= 1) { break; } // card is full; use what fits
            _ctx.PSSetShader(_gen);
            _ctx.OMSetBlendState(null!);
            Draw(t.Rtv, TextureSize, TextureSize, Math.Max(1, TextureSize / 2048), new FrameData { TexSize = TextureSize, Seed = i });
            _ctx.OMSetRenderTargets((ID3D11RenderTargetView?)null!);
            _ctx.GenerateMips(t.Srv);
            _ctx.Flush();
            t.Rtv.Dispose();
            _textures.Add((t.Tex, t.Srv));
            progress(i + 1, TextureGb);
        }
        _dev.DeviceRemovedReason.CheckError();
    }

    /// <summary>Draws in tiles so no single command runs long enough for Windows to reset the driver.</summary>
    void Draw(ID3D11RenderTargetView target, int w, int h, int tiles, FrameData data)
    {
        _ctx.UpdateSubresource(in data, _cb);
        _ctx.OMSetRenderTargets(target);
        _ctx.RSSetViewport(0, 0, w, h);
        for (int y = 0; y < tiles; y++)
        {
            for (int x = 0; x < tiles; x++)
            {
                _ctx.RSSetScissorRect(new RectI(w * x / tiles, h * y / tiles, w * (x + 1) / tiles - w * x / tiles, h * (y + 1) / tiles - h * y / tiles));
                _ctx.Draw(3, 0);
            }
            if (tiles > 1) _ctx.Flush();
        }
    }

    public void Frame(float time)
    {
        if (_textures.Count == 0) return;
        _ctx.PSSetShaderResource(0, null!);
        _ctx.PSSetShaderResource(1, null!);
        _ctx.ClearRenderTargetView(_hdrRtv, new Color4(0, 0, 0, 0));
        _ctx.PSSetShader(_scene);
        if (_pics != null) _ctx.PSSetShaderResource(2, _pics);
        _ctx.OMSetBlendState(_add);
        for (uint p = 0; p < _level.Passes; p++)
        {
            // Walk through every texture so all of the filled video memory is really being read.
            _ctx.PSSetShaderResource(0, _textures[_next++ % _textures.Count].Srv);
            _ctx.PSSetShaderResource(1, _textures[_next++ % _textures.Count].Srv);
            _next %= _textures.Count;
            Draw(_hdrRtv, _level.Resolution, _level.Resolution, 4,
                new FrameData { Time = Cutouts.Clock(Theme.Now, time), Pass = p, FrameNo = _frame, TexSize = TextureSize, Weight = 1f / _level.Passes, Res = _level.Resolution,
                    GlowR = Theme.Now.Glow.R / 255f, GlowG = Theme.Now.Glow.G / 255f, GlowB = Theme.Now.Glow.B / 255f, Style = Theme.Now.Festive ? 1 : Theme.Now.Hacker ? 2 : Theme.Now.Black ? 3 : 0 });
        }
        _frame++;

        _ctx.OMSetRenderTargets((ID3D11RenderTargetView?)null!);
        _ctx.GenerateMips(_hdrSrv);
        _ctx.OMSetBlendState(null!);
        _ctx.PSSetShader(_present);
        _ctx.PSSetShaderResource(0, _hdrSrv);
        using (var back = _swap.GetBuffer<ID3D11Texture2D>(0))
        using (var rtv = _dev.CreateRenderTargetView(back))
            Draw(rtv, _w, _h, 1, new FrameData { Res = _w, Pad = MathF.Log2((float)_level.Resolution / _w) });
        _swap.Present(0, _tearing ? PresentFlags.AllowTearing : PresentFlags.None).CheckError();
    }

    public void Dispose()
    {
        _ctx.ClearState();
        foreach (var t in _textures) { t.Srv.Dispose(); t.Tex.Dispose(); }
        foreach (var d in new IDisposable[] { _copy, _drawnRtv, _drawn, _knownSrv, _known, _check, _hdrSrv, _hdrRtv, _hdr, _raster, _add, _wrap, _cb, _present, _scene, _gen, _vs, _swap, _ctx, _dev, _adapter }) d.Dispose();
    }
}
