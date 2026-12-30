using System.Runtime.InteropServices;
using Vortice.Direct3D;
using Vortice.Direct3D11;
using Vortice.DXGI;

namespace PCLoadMonitor;

/// <summary>The video memory test on Windows, through Direct3D 11 compute shaders.</summary>
public sealed class VramWorkerD3D : VramWorker
{
    [StructLayout(LayoutKind.Sequential)] struct Job { public uint Pattern, Pass, Block, None; }

    readonly IDXGIAdapter1 _adapter;
    readonly ID3D11Device _dev;
    readonly ID3D11DeviceContext _ctx;
    readonly ID3D11ComputeShader _fill, _check;
    readonly ID3D11Buffer _job, _found;
    readonly ID3D11UnorderedAccessView _foundView;
    readonly List<(ID3D11Buffer Buffer, ID3D11UnorderedAccessView View)> _blocks = [];
    // Answers are looked at two blocks later, so the card always has the next block waiting
    readonly ID3D11Buffer[] _back = new ID3D11Buffer[3];
    readonly (int Block, int Pattern, int Pass)?[] _asked = new (int, int, int)?[3];
    int _turn;

    public static void Start() => Run(() =>
    {
        using var factory = DXGI.CreateDXGIFactory1<IDXGIFactory2>();
        var adapter = PrinterRenderer.PickAdapter(factory);
        D3D11.D3D11CreateDevice(adapter, DriverType.Unknown, DeviceCreationFlags.None, [FeatureLevel.Level_11_0], out ID3D11Device? dev, out ID3D11DeviceContext? ctx).CheckError();
        Send($"INFO;{adapter.Description1.Description.TrimEnd('\0')}");
        // Graphics built into the processor have no memory of their own; the RAM test covers what they use
        if (Shared(dev!) && !Pretend) { Send($"SKIP;these graphics use the system RAM, which the RAM test checks"); return null; }
        var w = new VramWorkerD3D(adapter, dev!, ctx!);
        return w.Reserve() ? w : null;
    });

#if DEMO
    static readonly bool Pretend = Environment.GetEnvironmentVariable("PLL_VRAM_ANY") == "1";
#else
    const bool Pretend = false;
#endif

    static bool Shared(ID3D11Device dev)
    {
        using var d3 = dev.QueryInterfaceOrNull<ID3D11Device3>();
        return d3 is not null && dev.CheckFeatureSupport<FeatureDataD3D11Options2>(Vortice.Direct3D11.Feature.D3D11Options2).UnifiedMemoryArchitecture;
    }

    VramWorkerD3D(IDXGIAdapter1 adapter, ID3D11Device dev, ID3D11DeviceContext ctx)
    {
        (_adapter, _dev, _ctx) = (adapter, dev, ctx);
        _fill = dev.CreateComputeShader(PrinterRenderer.Shader("VramFillCS"));
        _check = dev.CreateComputeShader(PrinterRenderer.Shader("VramCheckCS"));
        _job = dev.CreateBuffer(new BufferDescription(16, BindFlags.ConstantBuffer));
        (_found, _foundView) = Raw(16);
        for (int i = 0; i < _back.Length; i++) _back[i] = dev.CreateBuffer(new BufferDescription(16, BindFlags.None, ResourceUsage.Staging, CpuAccessFlags.Read));
        ctx.CSSetConstantBuffer(0, _job);
    }

    (ID3D11Buffer, ID3D11UnorderedAccessView) Raw(int bytes)
    {
        var b = _dev.CreateBuffer(new BufferDescription((uint)bytes, BindFlags.UnorderedAccess, ResourceUsage.Default, CpuAccessFlags.None, ResourceOptionFlags.BufferAllowRawViews));
        try { return (b, _dev.CreateUnorderedAccessView(b, new UnorderedAccessViewDescription(b, Format.R32_Typeless, 0, (uint)bytes / 4, BufferUnorderedAccessViewFlags.Raw))); }
        catch { b.Dispose(); throw; }
    }

    /// <summary>What this program may still use without Windows moving some of it out to the system RAM, and what it uses now.</summary>
    (double Budget, double Used) Room()
    {
        try
        {
            using var a3 = _adapter.QueryInterfaceOrNull<IDXGIAdapter3>();
            if (a3 != null) { var m = a3.QueryVideoMemoryInfo(0, MemorySegmentGroup.Local); if (m.Budget > 0) return (m.Budget, m.CurrentUsage); }
        }
        catch (SharpGen.Runtime.SharpGenException) { }
        return ((double)(ulong)_adapter.Description1.DedicatedVideoMemory * 0.8, _blocks.Count * (double)BlockSize);
    }

    bool Reserve()
    {
        var (budget, used) = Room();
        double free = Math.Max(0, budget - used);
        int want = (int)Math.Clamp(free * VramTest.Share / BlockSize, 1, 512);
#if DEMO
        if (Environment.GetEnvironmentVariable("PLL_VRAM_BLOCKS") is { } few) want = int.Parse(few); // to try it out where there is little memory
#endif
        for (int i = 0; i < want && !Quit; i++)
        {
            try { _blocks.Add(Raw((int)BlockSize)); }
            catch (SharpGen.Runtime.SharpGenException) when (i > 0) { break; } // full; use what fits
            Blocks = _blocks.Count;
            Work(i, 0, 0, false); // the card only really hands it out once it is used
            Drain();
            if (i > 0 && Room() is var (b, u) && u > b) { Give(); break; }
        }
        Send($"SIZE;{Blocks * (double)BlockSize / (1L << 30):0.00};{free / (1L << 30):0.00}");
        return Blocks > 0;
    }

    void Give()
    {
        _ctx.CSSetUnorderedAccessView(0, null!);
        _blocks[^1].View.Dispose();
        _blocks[^1].Buffer.Dispose();
        _blocks.RemoveAt(_blocks.Count - 1);
        Blocks = _blocks.Count;
        _ctx.Flush();
    }

    protected override void Work(int block, int pattern, int pass, bool check)
    {
        _ctx.UpdateSubresource(new Job { Pattern = (uint)pattern, Pass = (uint)pass, Block = (uint)block }, _job);
        _ctx.UpdateSubresource(new Job(), _found);
        _ctx.CSSetShader(check ? _check : _fill);
        _ctx.CSSetUnorderedAccessView(0, _blocks[block].View);
        _ctx.CSSetUnorderedAccessView(1, _foundView);
        _ctx.Dispatch(256, (uint)(BlockSize / (256 * 256 * 16)), 1);
        int now = _turn++ % _back.Length;
        _ctx.CopyResource(_back[now], _found);
        _asked[now] = (block, pattern, pass);
        _ctx.Flush();
        Answer(_turn % _back.Length); // the oldest one still open
    }

    /// <summary>Another program may want video memory too. Over the budget Windows would move part of this to the system RAM, and the test with it.</summary>
    protected override void Shrink() { while (Blocks > 1 && Room() is var (b, u) && u > b) Give(); }

    protected override void Drain() { for (int i = 0; i < _back.Length; i++) Answer((_turn + i) % _back.Length); }

    void Answer(int which)
    {
        if (_asked[which] is not { } a) return;
        _asked[which] = null;
        var m = _ctx.Map(_back[which], 0, MapMode.Read); // waits for the card
        uint words = (uint)Marshal.ReadInt32(m.DataPointer), at = (uint)Marshal.ReadInt32(m.DataPointer, 4), wrote = (uint)Marshal.ReadInt32(m.DataPointer, 8), read = (uint)Marshal.ReadInt32(m.DataPointer, 12);
        _ctx.Unmap(_back[which], 0);
        _dev.DeviceRemovedReason.CheckError();
        if (words > 0) Wrong(a.Block, a.Pattern, a.Pass, words, at, wrote, read);
    }
}
