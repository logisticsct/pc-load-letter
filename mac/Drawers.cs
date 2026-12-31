using System.Drawing.Drawing2D;
using System.Drawing.Text;

namespace PCLoadMonitor;

/// <summary>One drawer: its tab on the dashboard's right edge, and what comes out. Sizes are at the dashboard's design scale.</summary>
public sealed class Drawer(string label, Control content, int width, int height, bool low = false)
{
    public string Label => label;
    public Control Content => content;
    public int Width => width;
    public int Height => height;
    /// <summary>Lines up with the bottom of the dashboard instead of the top.</summary>
    public bool Low => low;
    public bool IsOpen;
    public Tab Tab = null!;
}

/// <summary>The upright label that opens and closes a drawer. It is always there and never moves.</summary>
public sealed class Tab : Control
{
    readonly Drawer _drawer;
    readonly Action _click;
    bool _over;

    public Tab(Drawer drawer, Action click) { (_drawer, _click) = (drawer, click); Cursor = Cursors.Hand; }

    protected override void OnMouseEnter(EventArgs e) { _over = true; Invalidate(); }
    protected override void OnMouseLeave(EventArgs e) { _over = false; Invalidate(); }
    protected override void OnMouseDown(MouseEventArgs e) => _click();

    protected override void OnPaint(PaintEventArgs e) => Theme.With(Theme.Chosen, () => Draw(e));
    void Draw(PaintEventArgs e)
    {
        var g = e.Graphics;
        float k = Width / 30f;
        g.Clear(_over || _drawer.IsOpen ? Theme.Track : Theme.Raised);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.TextRenderingHint = TextRenderingHint.AntiAlias;
        using (var edge = new Pen(Theme.Edge, k)) g.DrawRectangle(edge, 0, 0, Width - 1, Height - 1);
        using (var line = new SolidBrush(Theme.Accent)) g.FillRectangle(line, 0, 0, 3 * k, Height);
        using var ink = new SolidBrush(Theme.Ink);
        using var arrow = new Pen(Theme.Accent, 2 * k);
        float x = Width / 2f + k, way = _drawer.IsOpen ? 3.5f * k : -3.5f * k;
        g.DrawLines(arrow, [new(x + way, 15 * k), new(x - way, 21 * k), new(x + way, 27 * k)]);
        using var font = new Font(Theme.Mono, 12 * k, FontStyle.Bold, GraphicsUnit.Pixel);
        using var mid = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center };
        g.TranslateTransform(x, Height / 2f);
        g.RotateTransform(90);
        Lang.Put(g, Lang.Apart(_drawer.Label), font, ink, 0, 0, mid);
    }
}

/// <summary>What the 3D drawer shows: the running test, or, before one, the choice of level.</summary>
public sealed class GpuMenu : Control
{
    public const int ViewSize = 420, HudSize = 64;
    readonly MainForm _main;
    readonly System.Windows.Forms.Timer _show = new() { Interval = 33 };
    int _over = -1, _number;

    public GpuMenu(MainForm main)
    {
        _main = main;
        _show.Tick += (_, _) =>
        {
            if (!Visible || _main.Hidden || _main.Gpu?.View.Number is not { } n || n == _number) return;
            _number = n;
            Invalidate();
        };
        _show.Start();
    }

    float K => Width / (float)ViewSize;
    static RectangleF Row(int i) => new(20, 222 + i * 52, 380, 44);
    int At(Point p) { for (int i = 0; i < 4; i++) if (Row(i).Contains(p.X / K, p.Y / K)) return i; return -1; }
    bool Idle => !_main.Running;

    protected override void OnMouseMove(MouseEventArgs e)
    {
        int at = Idle ? At(e.Location) : -1;
        if (at == _over) return;
        _over = at;
        Cursor = at < 0 ? Cursors.Default : Cursors.Hand;
        Invalidate();
    }
    protected override void OnMouseLeave(EventArgs e) { _over = -1; Invalidate(); }
    protected override void OnMouseUp(MouseEventArgs e) { if (Idle && At(e.Location) is >= 0 and var i) { _main.GpuChoice = i; Invalidate(); _main.Dash.Refreshed(); } }

    protected override void OnPaint(PaintEventArgs e) => Theme.With(Theme.Chosen, () => { if (_main.Gpu is { View.Number: > 0 } test) Show(e.Graphics, test); else Menu(e.Graphics); });

    void Show(Graphics g, GpuTest test)
    {
        g.Clear(Theme.Surface);
        g.ScaleTransform(K, K);
        g.TextRenderingHint = TextRenderingHint.AntiAlias;
        using var big = new Font("Segoe UI Semibold", 20, GraphicsUnit.Pixel);
        using var small = new Font(Theme.Mono, 10.7f, GraphicsUnit.Pixel);
        using var ink = new SolidBrush(Theme.Ink);
        using var muted = new SolidBrush(Theme.Muted);
        using (var edge = new Pen(Theme.Accent)) g.DrawLine(edge, 0, HudSize - 0.5f, ViewSize, HudSize - 0.5f);
        var s = _main.Last;
        (string, string)[] cells =
        [
            ("FPS", test.Fps is { } f ? f.ToString(f < 10 ? "0.0" : "0") : "--"), ("GPU TEMP", s?.GpuTemp is { } t ? $"{t:0}°C" : "--"),
            ("GPU LOAD", s?.GpuLoad is { } l ? $"{l:0}%" : "--"), ("POWER", s?.GpuWatts is { } w ? $"{w:0.#} W" : "--"),
        ];
        const float cw = (ViewSize - 16) / 4f;
        for (int i = 0; i < 4; i++)
        {
            Lang.Put(g, cells[i].Item1, small, muted, 10 + i * cw, 3);
            Lang.Put(g, cells[i].Item2, big, ink, 8 + i * cw, 15);
        }
        Lang.Put(g, test.Note, small, muted, 10, 45);
        g.DrawPixels(test.View.Latest, SharedView.Size, new RectangleF(0, HudSize, ViewSize, ViewSize));
    }

    void Menu(Graphics g)
    {
        g.Clear(Theme.Page);
        g.ScaleTransform(K, K);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
        g.InterpolationMode = InterpolationMode.HighQualityBicubic;
        g.DrawImage(Ui.Mascot, new RectangleF(150, 14, 120, 120));
        using var title = new Font("Segoe UI Semibold", 19, GraphicsUnit.Pixel);
        using var text = new Font(Theme.Mono, 11, GraphicsUnit.Pixel);
        using var name = new Font(Theme.Mono, 13, FontStyle.Bold, GraphicsUnit.Pixel);
        using var ink = new SolidBrush(Theme.Ink);
        using var muted = new SolidBrush(Theme.Muted);
        using var accent = new SolidBrush(Theme.Accent);
        using var mid = new StringFormat { Alignment = StringAlignment.Center };
        Lang.Put(g, "3D GPU test", title, ink, new RectangleF(0, 142, 420, 28), mid);
        string say = Idle ? _main.GpuChoice > 0 ? Theme.Now.Pepe ? "Pick a level, then press START. Pepe has his temple here." : Theme.Now.Soyjak ? "Pick a level, then press START. The Soyjaks run here." : Theme.Now.Louie ? "Pick a level, then press START. Louie guards the pyramid here." : Theme.Now.Raccoon ? "Pick a level, then press START. The raccoons eat here." : "Pick a level, then press START. The printer runs here." : "The 3D test is off. Pick a level to turn it on."
            : _main.GpuChoice > 0 ? _main.GpuStopped ? "The 3D test is not running. See the live log." : _main.Gpu?.Note is { } n && n != "Starting" ? n : "Starting the 3D test..." : "The 3D test is off for this run.";
        Lang.Put(g, say, text, muted, new RectangleF(0, 178, 420, 34), mid);
        for (int i = 0; i < 4; i++)
        {
            var r = Row(i);
            bool on = _main.GpuChoice == i;
            using (var p = Ui.Rounded(r, 8))
            using (var fill = new SolidBrush(on ? Theme.Track : _over == i ? Theme.Raised : Theme.Surface))
            using (var edge = new Pen(on ? Theme.Accent : Theme.Edge)) { g.FillPath(fill, p); g.DrawPath(edge, p); }
            var l = i > 0 ? GpuLevel.All[i - 1] : null;
            Lang.Put(g, l?.Name ?? "Off", name, on ? accent : ink, r.X + 12, r.Y + 5);
            Lang.Put(g, l is null ? "No load on the graphics" : $"{l.Resolution}×{l.Resolution}, {l.Passes} rays/pixel, up to {l.TextureSize / 1024}K textures, {l.MemoryShare:0%} of memory", text, muted, r.X + 12, r.Y + 24, room: r.Width - 22);
        }
    }
}

/// <summary>The SETTINGS drawer: one line for each choice, with arrows either side of it.</summary>
public sealed class SettingsMenu : Control
{
    public const int W = 320, H = 468;
    const float Top = 42, Line = 30;
    static readonly int[] Lengths = [1, 2, 3, 5, 10, 15, 20, 30, 45, 60, 90, 120, 180, 240, 360, 480, 720, 1080, 1440];
    readonly MainForm _main;
    readonly (string Name, Func<string> Value, Func<int, bool> Step, bool Test)[] _rows;
    readonly (string Name, Action Click)[] _links;
    readonly System.Windows.Forms.Timer _again = new() { Interval = 90 }; // holding an arrow down keeps going
    readonly List<(RectangleF Area, string Id, Action Click)> _zones = [];
    string _over = "";
    Action? _held;
    int _heldFor;

    public SettingsMenu(MainForm main)
    {
        _main = main;
        static bool Move(int now, int by, int count, Action<int> set) { int to = now + by; if (to < 0 || to >= count) return false; set(to); return true; }
        string[] levels = ["Off", "Moderate", "High", "Max"];
        _rows =
        [
            ("Skin", () => Theme.Chosen.Name, by => { int n = Skin.All.Length, at = Array.IndexOf(Skin.All, Theme.Chosen); main.UseSkin(Skin.All[(at + by + n) % n]); return true; }, false),
            ("3D GPU test", () => levels[main.GpuChoice], by => Move(main.GpuChoice, by, 4, i => main.GpuChoice = i), true),
            ("CPU test", () => levels[main.CpuChoice], by => Move(main.CpuChoice, by, 4, i => main.CpuChoice = i), true),
            ($"SSD test ({Mac.Pc} drive)", () => levels[main.SsdChoice], by => Move(main.SsdChoice, by, 4, i => main.SsdChoice = i), true),
            ("Memory test", () => main.MemoryOn ? "On" : "Off", by => { main.MemoryOn = !main.MemoryOn; return true; }, true),
            ("Video memory test", () => main.VramOn ? "On" : "Off", by => { main.VramOn = !main.VramOn; return true; }, true),
            ("Memory (% of free)", () => $"{main.MemoryShare}%", by => { main.MemoryShare = Math.Clamp(main.MemoryShare + by * 5, 5, 90); return true; }, true),
            ("Run for", () => main.Minutes >= 60 ? main.Minutes % 60 == 0 ? $"{main.Minutes / 60} h" : $"{main.Minutes / 60} h {main.Minutes % 60}" : $"{main.Minutes} min", by => { main.Minutes = by > 0 ? Lengths.FirstOrDefault(l => l > main.Minutes, 1440) : Lengths.LastOrDefault(l => l < main.Minutes, 1); return true; }, true),
            ("Stop if CPU hits", () => $"{main.CpuLimit:0}°C", by => { main.CpuLimit = Math.Clamp(main.CpuLimit + by, 60, 115); return true; }, false),
            ("Stop if GPU hits", () => $"{main.GpuLimit:0}°C", by => { main.GpuLimit = Math.Clamp(main.GpuLimit + by, 60, 115); return true; }, false),
        ];
        _links = [("History charts", main.ShowHistory), ("Export Specs", main.ExportSpecs), ("Credits", main.ShowCredits), ("Logs", main.OpenLogs)];
        _again.Tick += (_, _) => { if (_held != null && ++_heldFor > 4) { _held(); Invalidate(); _main.Dash.Refreshed(); } };
        _again.Start();
    }

    float K => Width / (float)W;
    (RectangleF Area, string Id, Action Click) Hit(Point p) => _zones.LastOrDefault(z => z.Area.Contains(p.X / K, p.Y / K));

    protected override void OnMouseMove(MouseEventArgs e)
    {
        var id = Hit(e.Location).Id ?? "";
        if (id == _over) return;
        _over = id;
        _held = null;
        Cursor = id == "" ? Cursors.Default : Cursors.Hand;
        Invalidate();
    }
    protected override void OnMouseLeave(EventArgs e) { (_over, _held) = ("", null); Invalidate(); }
    protected override void OnMouseDown(MouseEventArgs e)
    {
        if (Hit(e.Location) is not { Id: { } id } z) return;
        z.Click();
        if (id is ['<' or '>', .. "Memory (% of free)" or "Run for" or "Stop if CPU hits" or "Stop if GPU hits"]) (_held, _heldFor) = (z.Click, 0);
        Invalidate();
        _main.Dash.Refreshed();
    }
    protected override void OnMouseUp(MouseEventArgs e) => _held = null;

    protected override void OnPaint(PaintEventArgs e) => Theme.With(Theme.Chosen, () => Draw(e.Graphics));
    void Draw(Graphics g)
    {
        _zones.Clear();
        g.Clear(Theme.Page);
        g.ScaleTransform(K, K);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.TextRenderingHint = TextRenderingHint.AntiAlias;
        using var title = new Font("Segoe UI Semibold", 17, GraphicsUnit.Pixel);
        using var text = new Font("Segoe UI", 13, GraphicsUnit.Pixel);
        using var bold = new Font("Segoe UI Semibold", 13, GraphicsUnit.Pixel);
        using var sign = new Font(Theme.Mono, 15, FontStyle.Bold, GraphicsUnit.Pixel);
        using var small = new Font(Theme.Mono, 10, GraphicsUnit.Pixel);
        using var mid = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center, FormatFlags = StringFormatFlags.NoWrap };
        void Say(string s, Font f, Color c, float x, float y, float room = 0) { using var b = new SolidBrush(c); Lang.Put(g, s, f, b, x, y, StringFormat.GenericTypographic, room); }
        void Mid(string s, Font f, Color c, RectangleF r) { using var b = new SolidBrush(c); Lang.Put(g, s, f, b, r, mid); }

        Say("Settings", title, Theme.Ink, 14, 10);
        float y = Top;
        foreach (var (name, value, step, test) in _rows)
        {
            bool can = !test || !_main.Running;
            Say(name, text, can ? Theme.Ink : Theme.Muted, 14, y + 6, 134);
            var box = new RectangleF(W - 14 - 150, y, 150, 28);
            using (var p = Ui.Rounded(box, 7))
            using (var fill = new SolidBrush(Theme.Surface))
            using (var edge = new Pen(Theme.Edge)) { g.FillPath(fill, p); g.DrawPath(edge, p); }
            Mid(value(), bold, can ? Theme.Accent : Theme.Muted, RectangleF.Inflate(box, -25, 0));
            if (can)
                foreach (var by in new[] { -1, 1 })
                {
                    var a = new RectangleF(by < 0 ? box.X + 2 : box.Right - 28, y + 2, 26, 24);
                    string id = (by < 0 ? "<" : ">") + name;
                    if (_over == id) using (var p = Ui.Rounded(a, 6)) using (var fill = new SolidBrush(Theme.Track)) g.FillPath(fill, p);
                    Mid(by < 0 ? "‹" : "›", sign, Theme.Ink, a);
                    _zones.Add((a, id, () => step(by)));
                }
            y += Line;
        }
        y += 6;
        Say(_main.Running ? "The test choices are fixed while a test runs." : "The SSD test writes to the drive, so it is off", small, Theme.Muted, 14, y, W - 28);
        if (!_main.Running) Say("unless you turn it on.", small, Theme.Muted, 14, y + 13, W - 28);
        y += 36;
        for (int i = 0; i < 4; i++)
        {
            var (name, click) = _links[i];
            var r = new RectangleF(14 + i % 2 * 149, y + i / 2 * 33, 143, 27);
            using (var p = Ui.Rounded(r, 7))
            using (var fill = new SolidBrush(_over == name ? Theme.Track : Theme.Raised))
            using (var edge = new Pen(Theme.Edge)) { g.FillPath(fill, p); g.DrawPath(edge, p); }
            Mid(name, text, Theme.Ink, r);
            _zones.Add((r, name, click));
        }
    }
}

/// <summary>Who made this, and whose work is inside it.</summary>
public sealed class Credits : Control
{
    /// <param name="Handles">Only X (Twitter) accounts listed on the author's own GitHub page.</param>
    sealed record Work(string Name, string By, string For, string License, string Url, params string[] Handles);

    static readonly Work[] All =
    [
        new("agentglass", "David Pallares (SirAllap)", "The look of the dashboard", "MIT license", "https://github.com/SirAllap/agentglass"),
#if !LINUX
        new("macmon", "vladkens", "How to read Apple silicon: temperatures, power and speeds", "MIT license", "https://github.com/vladkens/macmon"),
        new("mactop", "Carsen Klock", "Power readings on the newest macOS, by way of macmon", "MIT license", "https://github.com/metaspartan/mactop"),
        new("Stats", "Serhiy Mytrovtsiy (exelban)", "What each Mac sensor is called, and how to read it", "MIT license", "https://github.com/exelban/stats"),
        new("smartmontools", "Bruce Allen, Christian Franke, Geoffrey Keating, Alex Samorukov and others", "How to read drive health (SMART) on a Mac", "GPL-2.0 license", "https://github.com/smartmontools/smartmontools"),
#else
        new("lm-sensors", "The lm-sensors project and the Linux kernel's hwmon developers", "How to read temperatures, fans and voltages", "GPL-2.0 license", "https://github.com/lm-sensors/lm-sensors"),
        new("smartmontools", "Bruce Allen, Christian Franke, Geoffrey Keating, Alex Samorukov and others", "How to read drive health (SMART) on Linux", "GPL-2.0 license", "https://github.com/smartmontools/smartmontools"),
        new("NVML", "NVIDIA", "NVIDIA card readings; comes with the card's own driver, not with this app", "NVIDIA license", "https://developer.nvidia.com/management-library-nvml"),
#endif
        new("Avalonia", "AvaloniaUI and contributors", Mac.Pc == "Mac" ? "The Mac window" : "The Linux window", "MIT license", "https://github.com/AvaloniaUI/Avalonia"),
        new("SkiaSharp", "Microsoft and contributors", "Everything drawn on the dashboard", "MIT license", "https://github.com/mono/SkiaSharp"),
        new("Skia", "Google and contributors", "The drawing engine inside SkiaSharp", "BSD license", "https://skia.org"),
        new("HarfBuzz", "Behdad Esfahbod and contributors", "Text shaping, such as joined Arabic letters", "MIT license", "https://github.com/harfbuzz/harfbuzz"),
#if !LINUX
        new("MicroCom", "Nikita Tsukanov", "How Avalonia talks to macOS", "MIT license", "https://github.com/kekekeks/MicroCom"),
#endif
        new("Tmds.DBus", "Tom Deseyn, Alp Toker and contributors", Mac.Pc == "Mac" ? "Comes with Avalonia" : "How Avalonia talks to the desktop", "MIT license", "https://github.com/tmds/Tmds.DBus"),
        new("Silk.NET", ".NET Foundation and contributors", "The bridge to the graphics for the 3D test", "MIT license", "https://github.com/dotnet/Silk.NET", "dotnetfdn"),
        new("wgpu", "The gfx-rs developers", "Runs the 3D test on " + (Mac.Pc == "Mac" ? "Metal" : "Vulkan") + ", with wgpu-native", "MIT or Apache-2.0 license", "https://github.com/gfx-rs/wgpu"),
        new("DirectXShaderCompiler", "Microsoft and contributors", "Prepared the 3D scenes for " + (Mac.Pc == "Mac" ? "the Mac" : "Linux"), "LLVM license", "https://github.com/microsoft/DirectXShaderCompiler"),
        new("Cascadia Code", "Aaron Bell and Microsoft", "The dashboard's typeface", "SIL Open Font License", "https://github.com/microsoft/cascadia-code"),
        new("DejaVu Sans", "The DejaVu fonts team, on Bitstream's Vera", "The dots and math signs of Neuralese", "Bitstream Vera license", "https://github.com/dejavu-fonts/dejavu-fonts"),
        new("Selawik", "Aaron Bell and Microsoft", "The typeface of the titles", "SIL Open Font License", "https://github.com/microsoft/Selawik"),
#if !LINUX
        new("apple-codesign", "Gregory Szorc", "Seals the app so that macOS will run it", "MPL-2.0 license", "https://github.com/indygreg/apple-platform-rs"),
#endif
        new(".NET", "Microsoft and contributors", "What the app is built with", "MIT license", "https://github.com/dotnet/dotnet", "dotnetfdn"),
    ];

    /// <summary>Styled like the names above, but there is no page to link to.</summary>
    static readonly (string Name, string What)[] More =
    [
        ("Billiam", "Creator of Billy 11 - the most advanced Windows 11 installer"),
        ("Office Space (1999)", "Written and directed by Mike Judge, 20th Century Fox. Where the app's name comes from"),
        ("Languages", "Translations by Claude.Ai Opus 5.6. " + (Mac.Pc == "Mac" ? "Drawn with the fonts in macOS. " : "") + "Corrections: support@logisticsct.com"),
    ];

    const float Entry = 39;
    /// <summary>Size for a number of columns, at 96 dots per inch.</summary>
    public static Size Needs(int columns) => new(columns * 560 + 40, (int)(92 + 48 + Math.Ceiling((All.Length + More.Length) / (double)columns) * Entry + 30 + 104));
    public int Columns = 1;
    int _scroll;
    string _over = "";
    readonly List<(RectangleF Area, string Url)> _zones = [];
    float K => DeviceDpi / 96;

    string At(Point p) => _zones.LastOrDefault(z => z.Area.Contains(p.X / K, p.Y / K)).Url ?? "";
    protected override void OnMouseMove(MouseEventArgs e) { var at = At(e.Location); if (at == _over) return; _over = at; Cursor = at == "" ? Cursors.Default : Cursors.Hand; Invalidate(); }
    protected override void OnMouseLeave(EventArgs e) { _over = ""; Invalidate(); }
    protected override void OnMouseUp(MouseEventArgs e) { if (At(e.Location) is { Length: > 0 } url) Mac.Open(url); }
    protected override void OnMouseWheel(MouseEventArgs e) { _scroll -= Math.Sign(e.Delta) * 30; Invalidate(); }

    protected override void OnPaint(PaintEventArgs e) => Theme.With(Theme.Chosen, () => Draw(e.Graphics));
    void Draw(Graphics g)
    {
        _zones.Clear();
        g.Clear(Theme.Page);
        g.ScaleTransform(K, K);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        float w = Width / K, h = Height / K, foot = h - 104;
        _scroll = Math.Clamp(_scroll, 0, (int)Math.Max(0, Needs(Columns).Height - h));
        Font F(float px, bool bold = false) => new("Segoe UI", px, bold ? FontStyle.Bold : FontStyle.Regular, GraphicsUnit.Pixel);
        float Say(string s, Font f, Color c, float x, float y) { using var b = new SolidBrush(c); Lang.Put(g, s, f, b, x, y, StringFormat.GenericTypographic); return x + Lang.Size(g, s, f, 4000, StringFormat.GenericTypographic).Width; }
        float Link(string s, string url, Font f, float x, float y)
        {
            float end = Say(s, f, _over == url ? Theme.Ink : Theme.Accent, x, y);
            _zones.Add((new RectangleF(x, y, end - x, 18), url));
            return end;
        }
        using Font name = F(13.5f, true), by = F(12), title = F(24, true), app = F(27, true), end1 = F(13.5f, true), end2 = F(14.5f, true);

        float top = 92 - _scroll;
        Say("Credits", title, Theme.Ink, 20, top + 8);
        int rows = (All.Length + More.Length + Columns - 1) / Columns;
        for (int i = 0; i < All.Length + More.Length; i++)
        {
            float x = 20 + i / rows * 560, y = top + 48 + i % rows * Entry;
            if (i >= All.Length)
            {
                var (n, what) = More[i - All.Length];
                Say(n, name, Theme.Accent, x, y);
                Say(what, by, Theme.Muted, x, y + 18);
                continue;
            }
            var a = All[i];
            float at = Say("by " + a.By, by, Theme.Ink, Link(a.Name, a.Url, name, x, y) + 7, y + 1.5f) + 8;
            foreach (var handle in a.Handles) at = Link("@" + handle, "https://x.com/" + handle, by, at, y + 1.5f) + 8;
            Say($"{a.For}. {a.License}", by, Theme.Muted, x, y + 18);
        }
        Say("Not affiliated with or endorsed by " + (Mac.Pc == "Mac" ? "Apple" : "Canonical, the Linux Foundation") + ", HP or any project above.", by, Theme.Faint, 20, top + 48 + rows * Entry + 6);

        using var bar = new SolidBrush(Theme.Surface);
        g.FillRectangle(bar, 0, 0, w, 84);
        _zones.RemoveAll(z => z.Area.Bottom < 84 || z.Area.Y > foot);
        g.DrawImage(Ui.Mascot, new RectangleF(20, 12, 60, 60));
        Say("PC Load Letter", app, Theme.Ink, 92, 12);
        Say("Version " + Application.ProductVersion + " for " + (Mac.Pc == "Mac" ? "Mac" : Mac.Os), by, Theme.Muted, 93, 49);
        g.FillRectangle(bar, 0, foot, w, 104);
        void Mid(string s, Font f, float y) => Say(s, f, Theme.Ink, (w - Lang.Size(g, s, f, 4000, StringFormat.GenericTypographic).Width) / 2, y);
        Mid("Built with the work of these people. Thank you.", end1, foot + 14);
        Mid("Constructed by Claude.Ai Opus 5.6", end2, foot + 44);
        const string ben = "Ben@LogisticsCT", handle2 = "@LogisticsCT";
        float M(string s) => Lang.Size(g, s, end2, 4000, StringFormat.GenericTypographic).Width;
        float bx = (w - M(ben) - M(handle2) - 36) / 2;
        bx = Say(ben, end2, Theme.Ink, bx, foot + 68) + 11;
        bx = Say("//", end2, Theme.Muted, bx, foot + 68) + 11;
        Link(handle2, "https://x.com/LogisticsCT", end2, bx, foot + 68);
    }
}
