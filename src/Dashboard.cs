using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Runtime.InteropServices;

namespace PCLoadMonitor;

public static class Ui
{
    static Stream Resource(string name) => typeof(Ui).Assembly.GetManifestResourceStream(name)!;
    public static readonly Icon AppIcon = new(Resource("Printer.ico"));
    static readonly Image Printer = Image.FromStream(Resource("Printer.png")), BlackPrinter = Image.FromStream(Resource("PrinterBlack.png")), NeuralPrinter = Image.FromStream(Resource("PrinterNeural.png"));
    /// <summary>The picture beside the app's name: the printer, or the raccoon or Louie in their skins.</summary>
    public static Image Mascot => Theme.Chosen.Mascot is { } own ? Skin.Pic(own) : Theme.Chosen.Louie ? Dobermans.InTuxedo : Theme.Chosen.Raccoon ? Critters.InTheCan : Theme.Chosen.Neural ? NeuralPrinter : Theme.Chosen.Black ? BlackPrinter : Printer;

    [DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(nint hwnd, int attr, ref int value, int size);

    [DllImport("uxtheme.dll", CharSet = CharSet.Unicode)] static extern int SetWindowTheme(nint hwnd, string app, string? ids);
    /// <summary>Scroll bar and title bar in dark or light, to match the skin; call again when it changes.</summary>
    public static void ScrollBar(Control c) { _ = SetWindowTheme(c.Handle, Theme.Now.Dark ? "DarkMode_Explorer" : "Explorer", null); }
    public static void TitleBar(Form f)
    {
        int dark = Theme.Now.Dark ? 1 : 0;
        try { _ = DwmSetWindowAttribute(f.Handle, 20, ref dark, sizeof(int)); } catch (DllNotFoundException) { }
    }


    public static GraphicsPath Rounded(RectangleF r, float radius)
    {
        var p = new GraphicsPath();
        float d = Theme.Now.Retro ? 0 : Math.Min(radius * 2, Math.Min(r.Width, r.Height));
        if (d <= 0) { p.AddRectangle(r); return p; }
        p.AddArc(r.X, r.Y, d, d, 180, 90);
        p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
        p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
        p.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
        p.CloseFigure();
        return p;
    }
}

/// <summary>The app's main window, in the style of the agentglass dashboard. Everything is drawn from live data.</summary>
public sealed class Dashboard : Form
{
    const int MinW = 1360, MinH = 925; // design size; larger windows give the panels more room, smaller ones scale down
    const float Gap = 12, Pad = 15;

    static Color Ink => Theme.Ink;
    static Color Muted => Theme.Muted;
    static Color Faint => Theme.Faint;
    static Color Mint => Theme.Mint;
    static Color Amber => Theme.Amber;
    static Color Hot => Theme.Hot;
    static Color Info => Theme.Info;
    static Color Accent => Theme.Accent;

    readonly MainForm _main;
    readonly List<(RectangleF Area, string Id, Action Click)> _zones = [];
    readonly List<(DateTime Time, string Text)> _log = [];
    readonly System.Windows.Forms.Timer _sweep = new() { Interval = 66 };
    readonly Dictionary<(string, float, FontStyle), Font> _fonts = [];
    Bitmap? _layer; // everything but the radar sweep, redrawn once a second
    bool _stale = true;
    Sample? _s;
    AgentStatus? _agents;
    bool _fahrenheit, _sliding, _choosing;
    string _hover = "", _filter = "All";
    int _logBack, _workerTop; // scroll positions
    RectangleF _logArea, _workerArea, _radar, _language;
    RectangleF[] _lanes = []; // along the top of the two lowest rows of cards, where a skin may run something; with a Ticker, that line first and then every row, from the lowest up
    float _angle;

    static float Perch => Theme.Now.Ticker > 0 ? 18 : 0; // more air above the two lowest rows, for those who stand there
    float K => Math.Min(ClientSize.Width / (float)MinW, ClientSize.Height / (MinH + Theme.Now.Ticker + 2 * Perch));

    public Dashboard(MainForm main)
    {
        _main = main;
        Text = "PC Load Letter";
        Icon = Ui.AppIcon;
        AutoScaleMode = AutoScaleMode.None;
        DoubleBuffered = ResizeRedraw = true;
        BackColor = Theme.Page;
        TopMost = true;
        MinimumSize = new Size(900, 560);
        StartPosition = FormStartPosition.Manual;
        HandleCreated += (_, _) => Ui.TitleBar(this);
        Load += (_, _) =>
        {
            // As large as fits while leaving room on the right for an open drawer
            var a = Screen.PrimaryScreen!.WorkingArea;
            float d = DeviceDpi / 96f;
            int w = (int)Math.Min(1440 * d, a.Width - 8), h = (int)Math.Min(990 * d, a.Height - 8);
            if (a.Width - 466 * d >= 1200 * d) w = (int)Math.Min(w, a.Width - 466 * d);
            // Centered with its tabs, but far enough left that an open drawer fits beside it. It never moves by itself.
            int x = Math.Min(a.Left + (a.Width - w - (int)(30 * d)) / 2, a.Right - w - (int)(458 * d));
            if (x < a.Left) x = a.Left + (a.Width - w) / 2; // no room for that: drawers open on top
            Bounds = new Rectangle(x, a.Top + (a.Height - h) / 2, w, h);
        };
        _sweep.Tick += (_, _) =>
        {
            if (!Visible || WindowState == FormWindowState.Minimized) return;
            if (Theme.Now.Chase != null) foreach (var lane in _lanes) Invalidate(Rectangle.Ceiling(Scaled(lane)));
            if (!_main.Running) return;
            _angle = (_angle + 2.4f) % 360;
            Invalidate(Rectangle.Ceiling(Scaled(_radar)));
        };
        _sweep.Start();
    }

    public void Show(Sample s, AgentStatus? agents) { (_s, _agents) = (s, agents); Redraw(); }

    public void AddLog(DateTime time, string text)
    {
        _log.Add((time, text));
        if (_log.Count > 5000) _log.RemoveRange(0, 1000);
        if (_logBack > 0 && Matches(text)) _logBack++; // keep the view still while reading back
    }

    public void Refreshed() => Redraw();
    public void SkinChanged() { BackColor = Theme.Page; Ui.TitleBar(this); Redraw(); }
    void Redraw() { _stale = true; Invalidate(); }
    RectangleF Scaled(RectangleF r) => new(r.X * K, r.Y * K, r.Width * K, r.Height * K);

    // ---- input ----

    (RectangleF Area, string Id, Action Click) Hit(Point p) => _zones.LastOrDefault(z => z.Area.Contains(p));

    protected override void OnMouseDown(MouseEventArgs e)
    {
        if (e.Button == MouseButtons.Left && Hit(e.Location).Id == "opacity") { _sliding = true; Slide(e.X); }
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        if (_sliding) { Slide(e.X); return; }
        var id = Hit(e.Location).Id ?? "";
        if (id == _hover) return;
        _hover = id;
        Cursor = id == "" ? Cursors.Default : Cursors.Hand;
        Redraw();
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        if (_sliding) { _sliding = false; return; }
        if (e.Button == MouseButtons.Left && Hit(e.Location) is { Id: not null } z) { z.Click(); Redraw(); }
    }

    protected override void OnMouseLeave(EventArgs e) { if (_hover != "") { _hover = ""; Redraw(); } }

    protected override void OnMouseWheel(MouseEventArgs e)
    {
        int step = e.Delta > 0 ? 1 : -1;
        if (Scaled(_logArea).Contains(e.Location)) _logBack = Math.Max(0, _logBack + step * 3);
        else if (Scaled(_workerArea).Contains(e.Location)) _workerTop = Math.Max(0, _workerTop - step);
        else return;
        Redraw();
    }

    void Slide(int x)
    {
        var r = _zones.First(z => z.Id == "opacity").Area;
        Opacity = 0.4 + 0.6 * Math.Clamp((x - r.X) / r.Width, 0, 1);
        Redraw();
    }

    // ---- drawing helpers ----

    Font F(string family, float px, FontStyle style = FontStyle.Regular)
    {
        if (!_fonts.TryGetValue((family, px, style), out var f)) _fonts[(family, px, style)] = f = new Font(family, px, style, GraphicsUnit.Pixel);
        return f;
    }
    /// <summary>Small text is drawn a good fifth larger than its number says.</summary>
    static float Up(float px) => px <= 12.5f ? px * 1.22f : px <= 13 ? 15 : px;
    Font Mono(float px, bool bold = false) => F(Theme.Mono, Up(px), bold || Theme.Now.Bold ? FontStyle.Bold : FontStyle.Regular);
    Font Head(float px) => Theme.Now.Font is { } own ? F(own, px, FontStyle.Bold) : F("Segoe UI Semibold", px);
    static void Bevel(Graphics g, RectangleF r, bool sunk = false)
    {
        using var light = new Pen(Color.White, 2); using var dark = new Pen(Color.FromArgb(64, 64, 64), 2);
        g.DrawLines(sunk ? dark : light, new PointF[] { new(r.X + 1, r.Bottom), new(r.X + 1, r.Y + 1), new(r.Right, r.Y + 1) });
        g.DrawLines(sunk ? light : dark, new PointF[] { new(r.X, r.Bottom - 1), new(r.Right - 1, r.Bottom - 1), new(r.Right - 1, r.Y) });
    }

    static void Say(Graphics g, string s, Font f, Color c, float x, float y, float room = 0)
    {
        using var b = new SolidBrush(c);
        Lang.Put(g, s, f, b, x, y, StringFormat.GenericTypographic, room);
    }

    static float Wide(Graphics g, string s, Font f) => Lang.Size(g, s, f, 4000, Measure).Width;
    static readonly StringFormat Measure = new(StringFormat.GenericTypographic) { FormatFlags = StringFormatFlags.MeasureTrailingSpaces | StringFormatFlags.NoWrap };
    static void TextRight(Graphics g, string s, Font f, Color c, float right, float y) => Say(g, s, f, c, right - Wide(g, s, f), y);

    static void TextFit(Graphics g, string s, Font f, Color c, RectangleF r)
    {
        using var b = new SolidBrush(c);
        using var fmt = new StringFormat(StringFormat.GenericTypographic) { Trimming = StringTrimming.EllipsisCharacter, FormatFlags = StringFormatFlags.NoWrap };
        Lang.Put(g, s, f, b, r, fmt);
    }

    static void TextMid(Graphics g, string s, Font f, Color c, RectangleF r)
    {
        using var b = new SolidBrush(c);
        using var fmt = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center, FormatFlags = StringFormatFlags.NoWrap };
        Lang.Put(g, s, f, b, r, fmt);
    }

    static void Fill(Graphics g, RectangleF r, float radius, Color c)
    {
        if (r.Width <= 0 || r.Height <= 0) return;
        using var b = new SolidBrush(c);
        using var p = Ui.Rounded(r, radius);
        g.FillPath(b, p);
    }

    static void Dot(Graphics g, float x, float y, float size, Color c)
    {
        using var halo = new SolidBrush(Color.FromArgb(50, c));
        using var b = new SolidBrush(c);
        g.FillEllipse(halo, x - size, y - size, size * 2, size * 2);
        g.FillEllipse(b, x - size / 2, y - size / 2, size, size);
    }

    static void Card(Graphics g, RectangleF r, Color? tint = null)
    {
        using var p = Ui.Rounded(r, Theme.Now.Corner);
        using var b = new LinearGradientBrush(new RectangleF(r.X, r.Y - 1, r.Width, r.Height + 2), Color.FromArgb(Theme.Now.Solid, Theme.Now.CardTop), Color.FromArgb(Theme.Now.Solid, Theme.Surface), 90f);
        using var edge = new Pen(tint ?? Theme.Edge, Theme.Now.Line * (Theme.Now.Line > 1 ? 1.5f : 1));
        g.FillPath(b, p);
        if (Theme.Now is { Trim: { } trim, Outside: false })
        {
            var clip = g.Save();
            g.SetClip(p, CombineMode.Intersect);
            trim(g, r);
            g.Restore(clip);
        }
        if (Theme.Now.Retro) { g.FillRectangle(Brushes.Black, r.Right, r.Y + 2, 1.5f, r.Height); g.FillRectangle(Brushes.Black, r.X + 2, r.Bottom, r.Width - 0.5f, 1.5f); Bevel(g, r); } else g.DrawPath(edge, p);
        if (Theme.Now is { Trim: { } snow, Outside: true }) snow(g, r); // goes over the edge of the card
    }

    void Spaced(Graphics g, string caps, float x, float y)
    {
        caps = Lang.T(caps);
        if (Theme.Now.Retro) { Heading(g, caps, x, y); return; }
        if (Lang.Arabic(caps)) { Say(g, caps, Mono(10.5f), Ink, x, y); return; } // its letters join
        foreach (var c in caps)
        {
            Say(g, c.ToString(), Mono(10.5f), Ink, x, y);
            x += Wide(g, c.ToString(), Mono(10.5f)) + 1.5f;
        }
    }

    /// <summary>A heading on a blue bar, as Retro has it.</summary>
    void Heading(Graphics g, string caps, float x, float y, float room = 0)
    {
        var f = Mono(10, true); float w = Wide(g, caps, f) + 12;
        if (room > 0) w = Math.Min(w, room);
        var r = new RectangleF(x, y - 3, w, 17);
        using (var b = new LinearGradientBrush(new RectangleF(r.X - 1, r.Y, r.Width + 2, r.Height), Color.FromArgb(0, 0, 128), Color.FromArgb(10, 95, 174), 0f)) g.FillRectangle(b, r);
        Say(g, caps, f, Color.FromArgb(255, 255, 107), x + 6, y - 2.5f, room > 0 ? room - 8 : 0);
    }

    void Caption(Graphics g, RectangleF r, string caps, string title, string right = "", float room = 0)
    {
        Spaced(g, caps, r.X + Pad, r.Y + 12);
        Say(g, title, Head(17), Ink, r.X + Pad, r.Y + 27, room);
        if (right != "") TextRight(g, right, Mono(10.5f), Muted, r.Right - Pad, r.Y + 14);
    }

    void Zone(RectangleF r, string id, Action click) => _zones.Add((Scaled(r), id, click));

    float _small = 11, _air = 18; // the toolbar's text and the space around it; less where a language needs longer words

    static readonly Color Navy = Color.FromArgb(0, 0, 128);
    float Pill(Graphics g, float x, float y, string id, string text, bool on, Action click, bool enabled = true, Color? color = null)
    {
        var f = Mono(_small);
        var r = new RectangleF(x, y, Wide(g, text, f) + _air, 24);
        bool hot = _hover == id && enabled;
        if (Theme.Now.Retro)
        {
            Fill(g, r, 0, on ? color is { } c && c != Accent ? c : Navy : hot ? Color.White : Color.FromArgb(212, 208, 200)); Bevel(g, r);
            TextMid(g, text, f, on ? Color.White : enabled ? Accent : Faint, r);
            if (enabled) Zone(r, id, click);
            return r.Right + 2;
        }
        if (on || hot) Fill(g, r, 7, on ? Theme.Track : Theme.Raised);
        TextMid(g, text, f, on ? color ?? Ink : enabled ? Muted : Faint, r);
        if (enabled) Zone(r, id, click);
        return r.Right + 2;
    }

    /// <summary>A labelled group of pills inside one outline, like the time-range picker in agentglass.</summary>
    float Group(Graphics g, float x, float y, string label, bool enabled, params (string Text, bool On, Action Click)[] pills)
    {
        Say(g, label, Mono(_small), Muted, x, y + 6);
        x += Wide(g, label, Mono(_small)) + 8;
        float w = pills.Sum(p => Wide(g, p.Text, Mono(_small)) + _air + 2) + 4;
        using (var p = Ui.Rounded(new RectangleF(x, y, w, 28), 8))
        using (var edge = new Pen(Theme.Edge)) g.DrawPath(edge, p);
        float at = x + 3;
        foreach (var p in pills) at = Pill(g, at, y + 2, label + p.Text, p.Text, p.On, p.Click, enabled, Accent);
        return x + w + _air;
    }

    string Temp(double? c) => c is { } v ? _fahrenheit ? $"{v * 9 / 5 + 32:0}°F" : $"{v:0}°C" : "--";
    /// <summary>A text with temperatures in it, in the chosen unit.</summary>
    string Units(string s) => _fahrenheit ? System.Text.RegularExpressions.Regex.Replace(s, @"(\d+)°C", m => Temp(double.Parse(m.Groups[1].Value))) : s;
    string Show(Stat s, double? v) => v is not { } d || s.Count == 0 ? "--" : s.Unit == "°C" ? Temp(d) : s.Format(d);

    // ---- the page ----

    protected override void OnPaint(PaintEventArgs e)
    {
        if (ClientSize.Width < 10 || ClientSize.Height < 10) return;
        if (_layer?.Size != ClientSize) { _layer?.Dispose(); _layer = new Bitmap(ClientSize.Width, ClientSize.Height, System.Drawing.Imaging.PixelFormat.Format32bppPArgb); _stale = true; }
        if (_stale)
        {
            _stale = false;
            using var lg = Graphics.FromImage(_layer);
            Setup(lg);
            Page(lg, ClientSize.Width / K, ClientSize.Height / K);
        }
        e.Graphics.CompositingMode = CompositingMode.SourceCopy;
        e.Graphics.DrawImage(_layer, e.ClipRectangle, e.ClipRectangle, GraphicsUnit.Pixel);
        e.Graphics.CompositingMode = CompositingMode.SourceOver;
        if (_main.Running) { Setup(e.Graphics); Sweep(e.Graphics); }
        if (Theme.Now.Chase is { } chase)
        {
            Setup(e.Graphics);
            int lanes = _choosing && Theme.Now.Ticker > 0 ? 1 : _lanes.Length; // nothing drives over the open list of languages
            for (int i = 0; i < lanes; i++) if (Scaled(_lanes[i]).IntersectsWith(e.ClipRectangle)) chase(e.Graphics, _lanes[i], i);
        }
    }

    void Setup(Graphics g)
    {
        g.ResetTransform();
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
        g.ScaleTransform(K, K);
    }

    void Page(Graphics g, float w, float h)
    {
        _zones.Clear();
        g.Clear(Theme.Page);
        Theme.Now.Backdrop?.Invoke(g, w, h);
        h -= Theme.Now.Ticker;
        if (Theme.Now.Backdrop is null) using (var line = new Pen(Color.FromArgb(9, 255, 255, 255)))
        {
            for (float x = 0; x < w; x += 24) g.DrawLine(line, x, 0, x, h);
            for (float y = 0; y < h; y += 24) g.DrawLine(line, 0, y, w, y);
        }
        Theme.With(Theme.Now.Bar, () => TopBar(g, w));
        Toolbar(g, w, 44);

        float full = w - Gap * 2, y1 = 80, h1 = 108, h4 = 134, chip = 170 + Foot;
        // Extra height goes half to the live log's row, half to the workers and memory
        float y4 = h - Gap - h4, y2 = y1 + h1 + Gap, h3 = 180 + Math.Max(0, h - MinH - 2 * Perch) / 2, y3 = y4 - Gap - Perch - h3, h2 = y3 - Gap - Perch - y2;
        _lanes = [new(0, y3 - 25, w, 26), new(0, y4 - 35, w, 36)];
        if (Theme.Now.Ticker > 0) _lanes = [new(0, h, w, Theme.Now.Ticker), new(0, y4 - 57, w, 61), new(0, y3 - 57, w, 61), new(0, y2 - 57, w, 61), new(0, y1 - 57, w, 61)];
        Headline(g, new RectangleF(Gap, y1, full, h1));

        float side = 330, mid = full - side * 2 - Gap * 2;
        Workers(g, new RectangleF(Gap, y2, side, h2));
        float cx = Gap + side + Gap, half = (mid - Gap) / 2;
        Chip(g, new RectangleF(cx, y2, half, chip), "CPU", "Processor", _s?.CpuGhz is { } ghz ? $"{ghz:0.00} GHz" : "-- GHz", _s?.CpuTemp, _s?.Cpu);
        Chip(g, new RectangleF(cx + half + Gap, y2, half, chip), "GPU", "Graphics card", _s?.GpuMhz is { } mhz ? $"{mhz:0} MHz" : "-- MHz", _s?.GpuTemp, _s?.GpuLoad);
        float wide = (w - Gap - cx - Gap) / 2;
        MemoryCard(g, new RectangleF(cx, y2 + chip + Gap, wide, h2 - chip - Gap));
        VramCard(g, new RectangleF(cx + wide + Gap, y2 + chip + Gap, wide, h2 - chip - Gap));
        float rx = cx + mid + Gap;
        Storage(g, new RectangleF(rx, y2, side, chip));

        float log = (full - Gap * 2) * 0.38f, temps = (full - Gap * 2) * 0.225f;
        Live(g, new RectangleF(Gap, y3, log, h3));
        Temps(g, new RectangleF(Gap + log + Gap, y3, temps, h3));
        float sx = Gap + log + Gap + temps + Gap;
        Results(g, new RectangleF(sx, y3, w - Gap - sx, h3));
        Activity(g, new RectangleF(Gap, y4, full - side - Gap, h4));
        Radar(g, new RectangleF(rx, y4, side, h4));
        Theme.Now.Finish?.Invoke(g, w, h);
        Languages(g, w, h);
    }

    (int Cpu, int Memory, int Gpu, int Ssd) Crew => _main.Test is { } t
        ? (t.CpuWorkers, t.MemoryWorkers, _main.GpuRunning ? 1 : 0, _main.DriveTest?.Workers ?? 0) : default;

    void TopBar(Graphics g, float w)
    {
        bool bad = _main.Errors > 0, run = _main.Running;
        var tone = bad ? Hot : run ? Mint : Muted;
        using (var strip = new LinearGradientBrush(new RectangleF(0, 0, w, 32), Color.FromArgb(run || bad ? 50 : 18, tone), Color.FromArgb(run || bad ? 28 : 8, tone), 90f)) g.FillRectangle(strip, 0, 0, w, 32);
        using (var edge = new Pen(Color.FromArgb(120, tone))) g.DrawLine(edge, 0, 32, w, 32);

        if (Theme.Now.Hacker || Theme.Now.Raccoon || Theme.Now.Louie || Theme.Now.Neural || Theme.Now.Pepe || Theme.Now.Soyjak) // keep the picture behind the toolbar from fighting with its text
            using (var shade = new SolidBrush(Color.FromArgb(205, Theme.Page))) g.FillRectangle(shade, 0, 0, w, 80);
        string clock = DateTime.Now.ToString(Lang.Now == 0 ? "MMM d, yyyy  h:mm tt" : "yyyy-MM-dd  h:mm tt", System.Globalization.CultureInfo.InvariantCulture); // always AM or PM
        string build = "v" + Application.ProductVersion;
        TextRight(g, build, Mono(11), Muted, w - 14, 10);
        float clockEnd = w - 14 - Wide(g, build, Mono(11)) - 14;
        TextRight(g, clock, Mono(13, true), Accent, clockEnd, 8);
        // Refresh, left of the date
        bool busy = _main.Reloading, over = _hover == "refresh" && !busy;
        string again = busy ? "Refreshing" : "Refresh";
        float rw = Wide(g, "Refreshing", Mono(11)) + 20;
        var refresh = new RectangleF(clockEnd - Wide(g, clock, Mono(13, true)) - 14 - rw, 5, rw, 22);
        using (var p = Ui.Rounded(refresh, 7))
        using (var b = new SolidBrush(Color.FromArgb(over ? 90 : 40, Accent)))
        using (var line = new Pen(busy ? Theme.Edge : Accent)) { g.FillPath(b, p); g.DrawPath(line, p); }
        TextMid(g, again, Mono(11), busy ? Muted : Ink, refresh);
        if (!busy) Zone(refresh, "refresh", _main.ReloadSensors);
        // Language, left of that; the list opens under it
        float lw = Lang.Names.Max(n => Wide(g, n, Mono(11))) + 34;
        _language = new RectangleF(refresh.X - 8 - lw, 5, lw, 22);
        using (var p = Ui.Rounded(_language, 7))
        using (var b = new SolidBrush(Color.FromArgb(_hover == "language" || _choosing ? 90 : 40, Accent)))
        using (var line = new Pen(Accent)) { g.FillPath(b, p); g.DrawPath(line, p); }
        TextMid(g, Lang.Names[Lang.Now], Mono(11), Ink, new RectangleF(_language.X, _language.Y, lw - 16, 22));
        using (var arrow = new Pen(Accent, 1.6f)) g.DrawLines(arrow, new PointF[] { new(_language.Right - 17, 14), new(_language.Right - 13, 18), new(_language.Right - 9, 14) });
        Zone(_language, "language", () => _choosing = !_choosing);
        float x = 7;
        var smooth = g.InterpolationMode;
        g.InterpolationMode = InterpolationMode.HighQualityBicubic;
        g.DrawImage(Ui.Mascot, new RectangleF(x, 3, 26, 26));
        g.InterpolationMode = smooth;
        if (Theme.Now.Festive)
        {
            using var red = new SolidBrush(Color.FromArgb(0xe0, 0x2b, 0x2b));
            float h = x - 7; // the hat sits on the printer
            g.FillPolygon(red, new PointF[] { new(h + 9, 9), new(h + 20, 9), new(h + 9, 0) });
            Fill(g, new RectangleF(h + 7.5f, 7.5f, 14, 3.5f), 1.7f, Color.White);
            g.FillEllipse(Brushes.White, h + 6.5f, -0.5f, 4.5f, 4.5f);
        }
        Say(g, "PC LOAD LETTER", Mono(13, true), Ink, x + 29, 8);
        x += 29 + Wide(g, "PC LOAD LETTER", Mono(13, true)) + 22;

        // Agents: every worker thread this test has running
        var c = Crew;
        int total = c.Cpu + c.Memory + c.Gpu + c.Ssd;
        Dot(g, x, 16, 7, total > 0 ? Mint : Faint);
        x += 11;
        void Part(string value, string name, Color color)
        {
            Say(g, value, Mono(12.5f, true), color, x, 8.5f);
            x += Wide(g, value, Mono(12.5f, true)) + 6;
            Say(g, name, Mono(11), Muted, x, 10);
            x += Wide(g, name, Mono(11)) + 14;
        }
        Part($"{total}", total == 1 ? "agent" : "agents", total > 0 ? Mint : Ink);
        Part($"{c.Cpu}/{Environment.ProcessorCount}", "CPU", c.Cpu > 0 ? Mint : Muted);
        Part($"{c.Memory}", "memory", c.Memory > 0 ? Mint : Muted);
        Part($"{c.Gpu}", "GPU", c.Gpu > 0 ? Mint : Muted);
        Part($"{c.Ssd}", "SSD", c.Ssd > 0 ? Mint : Muted);

        string say = !run && _main.Verdict != "" ? Units(_main.Verdict) : !run ? Theme.Now.Greeting : !_main.CanToggle ? "Stopping"
            : bad ? $"{_main.Errors} error{(_main.Errors == 1 ? "" : "s")} found, see the log" : _main.Heat.Red || _main.Heat.Amber ? Units(_main.Heat.Line) : "Stress test running, no errors";
        var sayTone = !run && _main.Verdict.StartsWith("STABLE") ? Mint : !run && _main.Verdict.StartsWith("HEAT") ? Hot : run && !bad && _main.Heat.At(0) | _main.Heat.At(2) ? Amber : tone;
        float sayPx = 11.5f;
        while (sayPx > 8 && Wide(g, say, Mono(sayPx)) + 40 > _language.X - 18 - x) sayPx -= 0.5f;
        float sw = Wide(g, say, Mono(sayPx)) + 40;
        var pill = new RectangleF(Math.Max(x + 6, Math.Min(w / 2 - sw / 2, _language.X - 12 - sw)), 5, sw, 22);
        using (var p = Ui.Rounded(pill, 11))
        using (var edge = new Pen(sayTone))
        using (var b = new SolidBrush(Color.FromArgb(40, sayTone))) { g.FillPath(b, p); g.DrawPath(edge, p); }
        Dot(g, pill.X + 14, 16, 6, sayTone);
        Say(g, say, Mono(sayPx), sayTone == Muted ? Ink : sayTone, pill.X + 25, 7.8f);

        if (_agents is { } a)
        {
            string glass = $"agentglass: {a.Working} working, {a.NeedsYou} need you, ${a.CostToday:0.00}/24h";
            float end = _language.X - 12;
            if (end - Wide(g, glass, Mono(10.5f)) > pill.Right + 8) TextRight(g, glass, Mono(10.5f), a.NeedsYou > 0 ? Amber : Muted, end, 11); // only where it fits
        }
    }

    /// <summary>The open list of languages, over everything else. A click beside it closes it.</summary>
    void Languages(Graphics g, float w, float h)
    {
        if (!_choosing) return;
        const float row = 25;
        var r = new RectangleF(_language.X, _language.Bottom + 4, _language.Width, Lang.Names.Length * row + 8);
        Zone(new RectangleF(0, 0, w, h), "elsewhere", () => _choosing = false);
        Fill(g, r, 9, Theme.Surface);
        using (var p = Ui.Rounded(r, 9))
        using (var edge = new Pen(Accent)) g.DrawPath(edge, p);
        for (int i = 0; i < Lang.Names.Length; i++)
        {
            int n = i;
            var at = new RectangleF(r.X + 4, r.Y + 4 + i * row, r.Width - 8, row);
            bool on = Lang.Now == i;
            if (on || _hover == "language" + i) Fill(g, at, 6, on ? Theme.Track : Theme.Raised);
            TextMid(g, Lang.Names[i], Mono(11), on ? Accent : Ink, at);
            Zone(at, "language" + i, () => { _choosing = false; Lang.Use(n); });
        }
    }

    void Toolbar(Graphics g, float w, float y)
    {
        string[] right = ["°C", "Pin", "3D", "Fans", "Power", "Settings", "Logs"];
        float Right() => Wide(g, "Opacity", Mono(_small)) + 58 + right.Sum(n => Wide(g, n, Mono(_small)) + _air + 2);
        (_small, _air) = (11, 18);
        float x = Gap + 2;
        // How long to run. A length from the settings that is not one of these gets a place of its own at the end
        var lengths = new List<(string Name, int Minutes)> { ("1m", 1), ("5m", 5), ("10m", 10), ("30m", 30), ("1h", 60), ("4h", 240), ("24h", 1440) };
        if (lengths.All(l => l.Minutes != _main.Minutes)) lengths.Add((Length(_main.Minutes), _main.Minutes));
        float room = Math.Min(75 + lengths.Count * 62, w - Gap * 3 - Right());
        Row(g, new RectangleF(x, y, room, 28), "Run for", lengths.FindIndex(l => l.Minutes == _main.Minutes), [.. lengths.Select(l => l.Name)], n => _main.Minutes = lengths[n].Minutes);

        x = w - Gap - Right();
        Say(g, "Opacity", Mono(_small), Muted, x, y + 5);
        var slider = new RectangleF(x + Wide(g, "Opacity", Mono(_small)) + 12, y + 2, 30, 24);
        float at = (float)((Opacity - 0.4) / 0.6);
        Fill(g, new RectangleF(slider.X, y + 12, slider.Width, 4), 2, Theme.Track);
        Fill(g, new RectangleF(slider.X, y + 12, slider.Width * at, 4), 2, Accent);
        using (var knob = new SolidBrush(Ink)) g.FillEllipse(knob, slider.X + slider.Width * at - 6, y + 8, 12, 12);
        Zone(new RectangleF(slider.X - 6, slider.Y, slider.Width + 12, slider.Height), "opacity", () => { });
        x = Pill(g, slider.Right + 8, y + 2, "unit", _fahrenheit ? "°F" : "°C", false, () => _fahrenheit = !_fahrenheit);
        x = Pill(g, x, y + 2, "pin", "Pin", TopMost, () => _main.Pin(!TopMost), true, Accent);
        x = Pill(g, x, y + 2, "3d", "3D", _main.GpuOpen, _main.ToggleGpu, true, Accent);
        x = Pill(g, x, y + 2, "fans", "Fans", _main.FansOpen, _main.ToggleFans, true, Accent);
        x = Pill(g, x, y + 2, "power", "Power", _main.PowerOpen, _main.TogglePower, true, Accent);
        x = Pill(g, x, y + 2, "settings", "Settings", _main.SettingsOpen, _main.ToggleSettings, true, Accent);
        Pill(g, x, y + 2, "logs", "Logs", false, _main.OpenLogs);
        (_small, _air) = (11, 18);
    }

    /// <summary>START on a skin's own picture.</summary>
    void GoFlag(Graphics g, RectangleF go, Action<Graphics, RectangleF> flag, bool can, bool run, bool over)
    {
        flag(g, go);
        var box = new RectangleF(go.X + 112, go.Y + 24, go.Width - 124, go.Height - 48);
        using (var b = new SolidBrush(!can ? Color.FromArgb(60, 59, 110) : run ? over ? Color.FromArgb(205, 0, 0) : Color.FromArgb(168, 0, 0) : over ? Color.FromArgb(0, 0, 160) : Color.FromArgb(60, 59, 110))) g.FillRectangle(b, box);
        string word = !can ? "STOPPING" : run ? "STOP" : "START", under = !can ? "Finishing up" : run ? "End the test" : "Run the stress test";
        var big = F(Theme.Mono, can ? 34 : 28, FontStyle.Bold | FontStyle.Italic); var up = new RectangleF(box.X, box.Y - 1, box.Width, 40);
        TextMid(g, word, big, Color.Black, up with { X = up.X + 2, Y = up.Y + 2 }); TextMid(g, word, big, Color.FromArgb(255, 215, 0), up);
        TextMid(g, under, Mono(11, true), Color.White, new RectangleF(box.X, box.Y + 36, box.Width, 20));
    }

    void Headline(Graphics g, RectangleF r)
    {
        // Start
        bool can = _main.CanToggle, run = _main.Running, over = _hover == "go";
        var go = new RectangleF(r.X, r.Y, 330, r.Height);
        var color = !can ? Theme.Track : run ? Hot : Theme.Button;
        using (var p = Ui.Rounded(go, Theme.Now.Corner))
        using (var b = new LinearGradientBrush(go, color, Shade(color, over ? 0.95f : 0.8f), 90f))
        using (var edge = new Pen(over && can ? Ink : color, 2)) { g.FillPath(b, p); g.DrawPath(edge, p); }
        if (Theme.Now.Go is { } flag) GoFlag(g, go, flag, can, run, over);
        else
        {
            TextMid(g, !can ? "STOPPING" : run ? "STOP" : "START", Mono(38, true), can ? Theme.On(color) : Muted, new RectangleF(go.X, go.Y + 4, go.Width, 66));
            TextMid(g, !can ? "Finishing up" : run ? "End the test and release everything" : "Run the stress test", Mono(11.5f), can ? Theme.On(color) : Muted, new RectangleF(go.X, go.Y + 66, go.Width, 24));
        }
        if (Theme.Now is { Festive: true, Trim: { } snow }) snow(g, go);
        if (can) Zone(go, "go", _main.Toggle);

        float rest = r.Width - 330 - Gap * 3, x = go.Right + Gap;
        // Time run
        var a = new RectangleF(x, r.Y, rest * 0.37f, r.Height);
        Card(g, a);
        Spaced(g, "TIME RUN", a.X + Pad, a.Y + 13);
        Say(g, $"{(int)_main.Elapsed.TotalHours:00}:{_main.Elapsed:mm\\:ss}", Mono(32, true), Accent, a.X + Pad - 1, a.Y + 29);
        string left = !run ? $"set for {(_main.Minutes < 60 ? _main.Minutes + " min" : _main.Minutes % 60 == 0 ? _main.Minutes / 60 + " h" : Length(_main.Minutes))}" : _main.Swing is { } swing ? swing.Now : $"{(int)_main.Remaining.TotalHours}:{_main.Remaining:mm\\:ss} left";
        Say(g, left, Mono(11), Muted, a.X + Pad, a.Y + 81, a.Right - 124 - a.X - Pad);
        float ring = a.Right - 72;
        var hist = _main.History.Skip(Math.Max(0, _main.History.Count - 60)).Select(s => (float?)s.Cpu).ToList();
        if (ring - 26 - (a.X + 176) > 60) Spark(g, new RectangleF(a.X + 176, a.Y + 34, ring - 26 - (a.X + 176), 42), hist, 60, Accent);
        double worst = Math.Max(_s?.CpuTemp ?? 0, _s?.GpuTemp ?? 0);
        float used = (float)Math.Clamp(Math.Max((_s?.CpuTemp ?? 0) / _main.CpuLimit, (_s?.GpuTemp ?? 0) / _main.GpuLimit), 0, 1);
        bool warm = _s?.CpuTemp >= _main.CpuAmber || _s?.GpuTemp >= _main.GpuAmber;
        var heat = used >= 1 ? Hot : warm ? Amber : Mint;
        using (var back = new Pen(Theme.Track, 4)) g.DrawEllipse(back, ring - 4, a.Y + 22, 46, 46);
        if (used > 0) using (var arc = new Pen(heat, 4)) g.DrawArc(arc, ring - 4, a.Y + 22, 46, 46, -90, 360 * used);
        TextMid(g, worst > 0 ? $"{100 * used:0}%" : "--", Mono(12, true), Ink, new RectangleF(ring - 4, a.Y + 22, 46, 46));
        TextMid(g, "of heat limit", Mono(9.5f), Muted, new RectangleF(ring - 41, a.Y + 76, 120, 18));

        // Counters
        var c = new RectangleF(a.Right + Gap, r.Y, rest * 0.345f, r.Height);
        Card(g, c);
        int live = _main.Workers.Count(k => k.Live);
        long rate = _main.Workers.Sum(k => (long)k.Rate);
        (string, string, string, Color)[] cells =
        [
            ("WORKING", live.ToString(), "CPU workers", live > 0 ? Mint : Ink),
            ("CHECKS / SEC", Short(rate), _main.Workers.Any(k => k.Errors > 0) ? "Wrong results" : "All verified", Info),
            ("RAM TRAFFIC", _main.Test is { } t ? Gb(t.MemoryTestedGb) : "0 GB", _main.Test is { } u ? $"{u.Passes} full pass{(u.Passes == 1 ? "" : "es")}" : "Idle", Ink),
        ];
        for (int i = 0; i < 3; i++)
        {
            float cx = c.X + i * c.Width / 3;
            if (i > 0) using (var line = new Pen(Theme.Edge)) g.DrawLine(line, cx, c.Y + 1, cx, c.Bottom - 1);
            if (Theme.Now.Retro) Heading(g, Lang.T(cells[i].Item1), cx + 12, c.Y + 14, c.Width / 3 - 16); else Say(g, cells[i].Item1, Mono(10), Ink, cx + 13, c.Y + 13, c.Width / 3 - 18);
            Say(g, cells[i].Item2, Mono(21, true), cells[i].Item4, cx + 13, c.Y + 34);
            Say(g, cells[i].Item3, Mono(10), Muted, cx + 13, c.Y + 78, c.Width / 3 - 18);
        }

        // Errors and hottest
        var d = new RectangleF(c.Right + Gap, r.Y, r.Right - c.Right - Gap, r.Height);
        Card(g, d);
        var clip = g.Save();
        using (var p = Ui.Rounded(d, Theme.Now.Corner)) g.SetClip(p, CombineMode.Intersect);
        bool bad = _main.Errors > 0, hot = warm;
        using (var red = new SolidBrush(Color.FromArgb(bad ? 95 : 22, Hot))) g.FillRectangle(red, d.X, d.Y + 4, d.Width / 2, 74);
        using (var amber = new SolidBrush(Color.FromArgb(hot ? 80 : 18, Amber))) g.FillRectangle(amber, d.X + d.Width / 2, d.Y + 4, d.Width / 2, 74);
        g.Restore(clip);
        void Alarm(float ax, string caps, string value, bool on, Color tone)
        {
            Dot(g, ax + 17, d.Y + 40, 8, on ? tone : Faint);
            if (Theme.Now.Retro) Heading(g, Lang.T(caps), ax + 32, d.Y + 15, d.Width / 2 - 36); else Say(g, caps, Mono(10.5f), Ink, ax + 32, d.Y + 14, d.Width / 2 - 36);
            Say(g, value, Mono(21, true), on ? tone : Ink, ax + 32, d.Y + 32);
        }
        Alarm(d.X, "ERRORS", $"{_main.Errors}", bad, Hot);
        Alarm(d.X + d.Width / 2, "HOTTEST", worst > 0 ? Temp(worst) : "--", hot, used >= 1 ? Hot : Amber);
        float halt = Pill(g, d.X + 10, d.Y + 81, "halt", _main.HaltOnError ? "On error: stop" : "On error: go on", true, () => _main.HaltOnError = !_main.HaltOnError, !run, _main.HaltOnError ? Mint : Amber);
        string stops = $"Stops at {Temp(_main.CpuLimit)[..^2]}/{Temp(_main.GpuLimit)}"; // CPU, then GPU
        float tight = 10.5f;
        while (tight > 7 && Wide(g, stops, Mono(tight)) > d.Right - 10 - halt) tight -= 0.5f;
        TextRight(g, stops, Mono(tight), Muted, d.Right - 10, d.Y + 84.5f);
    }

    static Color Shade(Color c, float k) => Color.FromArgb((int)(c.R * k), (int)(c.G * k), (int)(c.B * k));
    static string Length(int minutes) => minutes >= 60 && minutes % 60 == 0 ? $"{minutes / 60} h" : $"{minutes} min";
    static string Short(long n) => n >= 1_000_000 ? $"{n / 1e6:0.0}M" : n >= 10_000 ? $"{n / 1e3:0.0}k" : $"{n:N0}";
    static string Gb(double gb) => gb >= 1000 ? $"{gb / 1024:0.0} TB" : $"{gb:0} GB";

    void Workers(Graphics g, RectangleF r)
    {
        Card(g, r);
        var all = _main.Workers;
        int live = all.Count(w => w.Live);
        Caption(g, r, "WORKERS", "Every CPU worker", $"{live} live of {all.Length}");
        _workerArea = r;
        const float row = 58, step = 64;
        float top = r.Y + 56;
        int fit = Math.Max(1, (int)((r.Bottom - 10 - top + 6) / step));
        _workerTop = Math.Clamp(_workerTop, 0, Math.Max(0, all.Length - fit));
        int best = Math.Max(1, all.Max(w => w.Pulse.Max()));
        for (int i = 0; i < fit && _workerTop + i < all.Length; i++)
        {
            var w = all[_workerTop + i];
            var tone = w.Errors > 0 ? Hot : w.Live ? Mint : Faint;
            var b = new RectangleF(r.X + 12, top + i * step, r.Width - 30, row);
            using (var p = Ui.Rounded(b, 9))
            using (var fill = new SolidBrush(Theme.Now.Retro ? Theme.Raised : Color.FromArgb(70, Theme.Page)))
            using (var edge = new Pen(w.Errors > 0 ? Color.FromArgb(150, Hot) : Theme.Edge, Theme.Now.Line)) { g.FillPath(fill, p); g.DrawPath(edge, p); }
            Fill(g, new RectangleF(b.X + 3, b.Y + 6, 3, row - 12), 1.5f, tone);
            Dot(g, b.X + 17, b.Y + 16.5f, 8, tone);
            Say(g, $"cpu-worker-{w.Id:00}", Mono(12.5f), Ink, b.X + 28, b.Y + 7);
            Say(g, w.Errors > 0 ? $"{w.Errors} wrong result{(w.Errors == 1 ? "" : "s")}" : w.Live ? $"checking math, {w.Rate:N0}/s" : "idle", Mono(10.5f), w.Errors > 0 ? Hot : Muted, b.X + 13, b.Y + 25);
            Say(g, $"{w.Checks:N0} checks", Mono(10), Faint, b.X + 13, b.Y + 40);
            TextRight(g, $"thread {w.Id}", Mono(10), Muted, b.Right - 10, b.Y + 8);
            for (int k = 0; k < w.Pulse.Length; k++)
            {
                float h = w.Pulse[k] <= 0 ? 1 : 2 + 22f * w.Pulse[k] / best;
                Fill(g, new RectangleF(b.Right - 10 - (w.Pulse.Length - k) * 4, b.Bottom - 8 - h, 2.5f, h), 1, w.Pulse[k] <= 0 ? Theme.Track : tone);
            }
        }
        if (all.Length > fit)
        {
            float track = fit * step - 6, len = Math.Max(24, track * fit / all.Length);
            Fill(g, new RectangleF(r.Right - 12, top, 4, track), 2, Theme.Raised);
            Fill(g, new RectangleF(r.Right - 12, top + (track - len) * _workerTop / (all.Length - fit), 4, len), 2, Theme.Track);
        }
    }

    const float Foot = 32; // the row of choices under a card
    static readonly string[] LevelNames = ["Off", "Moderate", "High", "Max"], OffOn = ["Off", "On"];

    /// <summary>A labelled row of choices, filling the width it is given.</summary>
    void Row(Graphics g, RectangleF r, string label, int chosen, string[] names, Action<int> pick)
    {
        bool idle = !_main.Running;
        float at = Math.Min(Wide(g, label, Mono(11)), r.Width * 0.36f) + 12;
        Say(g, label, Mono(11), Muted, r.X, r.Y + 4.5f, at - 10);
        var box = new RectangleF(r.X + at, r.Y, r.Width - at, r.Height - 2);
        float each = (box.Width - 4) / names.Length, size = 11, at2 = box.X + 2;
        while (size > 8 && names.Sum(n => Wide(g, n, Mono(size, true)) + 8) > box.Width - 4) size -= 0.5f;
        bool even = names.All(n => Wide(g, n, Mono(size, true)) <= each - 8);
        float spare = (box.Width - 4 - names.Sum(n => Wide(g, n, Mono(size, true)))) / names.Length;
        Fill(g, box, 8, Theme.Now.Retro ? Color.White : Theme.Raised);
        if (Theme.Now.Retro) Bevel(g, box, true); else
        using (var p = Ui.Rounded(box, 8)) using (var edge = new Pen(Theme.Edge, Theme.Now.Line)) g.DrawPath(edge, p);
        for (int i = 0; i < names.Length; i++)
        {
            int n = i;
            float own = even ? each : Wide(g, names[i], Mono(size, true)) + spare;
            var cell = new RectangleF(at2, box.Y + 2, own, box.Height - 4); at2 += own;
            string id = label + names[i];
            if (i == chosen) Fill(g, cell, 6, Theme.Now.Retro ? Navy : Theme.Track);
            else if (idle && _hover == id) Fill(g, cell, 6, Theme.Surface);
            TextMid(g, names[i], Mono(size, i == chosen), i == chosen ? Theme.Now.Retro ? Color.White : Accent : idle ? Muted : Faint, cell);
            if (idle) Zone(cell, id, () => pick(n));
        }
    }

    /// <summary>The place for a row at the foot of a card. What is above it gets the rest of the card.</summary>
    static RectangleF Under(ref RectangleF r)
    {
        var row = new RectangleF(r.X + Pad, r.Bottom - Foot - 3, r.Width - Pad * 2, 28);
        r = r with { Height = r.Height - Foot };
        return row;
    }

    void Chip(Graphics g, RectangleF r, string part, string title, string speed, double? temp, double? load)
    {
        Card(g, r);
        var under = Under(ref r);
        if (part == "CPU") Row(g, under, "CPU test", _main.CpuChoice, LevelNames, n => _main.CpuChoice = n);
        else Row(g, under, "3D test", _main.GpuChoice, LevelNames, n => _main.GpuChoice = n);
        Caption(g, r, part, title, "", r.Width - Pad * 2 - Wide(g, "000°C", Mono(17, true)) - 24 - Wide(g, speed, Mono(17, true)));
        Say(g, _main.ReadingSpan, Mono(9.5f), Faint, r.X + Pad, r.Y + 53, 90);
        var (amber, red) = part == "CPU" ? (_main.CpuAmber, _main.CpuLimit) : (_main.GpuAmber, _main.GpuLimit);
        var big = Mono(17, true);
        TextRight(g, Temp(temp), big, temp >= red ? Hot : temp >= amber ? Amber : temp is null ? Muted : Mint, r.Right - Pad, r.Y + 17);
        TextRight(g, speed, big, Ink, r.Right - Pad - Wide(g, "000°C", big) - 14, r.Y + 17);
        Spread(g, r, r.Y + 53, (part + " temp", "Temp"), (part + " speed", "Speed"), (part + " power", "Power "), (part + " load", "Load"));
        Meter(g, new RectangleF(r.X + Pad, r.Bottom - 18, r.Width - Pad * 2, 7), (load ?? 0) / 100);
    }

    /// <summary>Rows of now, average, lowest and highest.</summary>
    void Spread(Graphics g, RectangleF r, float y, params (string Stat, string Label)[] rows) =>
        Spread(g, r, y, rows.Select(x => (_main.Reading(x.Stat), x.Label, _s is { } now ? _main.Reading(x.Stat).Get(now) : null)).ToArray());

    void Spread(Graphics g, RectangleF r, float y, (Stat Stat, string Label, double? Now)[] rows)
    {
        float right = r.Right - Pad, col = (r.Width - Pad * 2 - 78) / 4;
        string[] heads = ["now", "avg", "low", "high"];
        for (int i = 0; i < 4; i++) TextRight(g, heads[i], Mono(10), Faint, right - (3 - i) * col, y);
        y += 17;
        foreach (var (s, label, value) in rows)
        {
            string Bare(double v) => s.Unit == "°C" ? $"{(_fahrenheit ? v * 9 / 5 + 32 : v):0}" : s.Format(v).Replace(s.Unit, "").Trim();
            string Of(double v) => s.Count == 0 ? "--" : Bare(v);
            Say(g, label, Mono(11), Ink, r.X + Pad, y, 47);
            Say(g, s.Unit == "°C" && _fahrenheit ? "°F" : s.Unit, Mono(10), Faint, r.X + Pad + 49, y + 1);
            TextRight(g, value is { } v ? Bare(v) : "--", Mono(11, true), Ink, right - 3 * col, y);
            TextRight(g, Of(s.Average), Mono(11), Info, right - 2 * col, y);
            TextRight(g, Of(s.Min), Mono(11), Mint, right - col, y);
            TextRight(g, Of(s.Max), Mono(11), Amber, right, y);
            y += 18;
        }
    }

    static void Meter(Graphics g, RectangleF r, double share, Color? c = null)
    {
        Fill(g, r, r.Height / 2, Theme.Track);
        if (share > 0.004) Fill(g, r with { Width = Math.Max(r.Height, r.Width * (float)Math.Min(share, 1)) }, r.Height / 2, c ?? Theme.Now.Meter);
    }

    static bool IsError(string s) => s.StartsWith("App problem") || s.StartsWith("HALTED") || s.Contains("ERROR") || s.StartsWith("FAIL") || s.Contains("failed") || s.StartsWith("3D test error");
    bool Matches(string s) => _filter switch { "Memory" => s.StartsWith("Memory") || s.StartsWith("MEMORY"), "Errors" => IsError(s), _ => true };

    void Live(Graphics g, RectangleF r)
    {
        Card(g, r);
        _logArea = r;
        float x = r.Right - Pad - 152 - new[] { "All", "Memory", "Errors" }.Sum(n => Wide(g, n, Mono(11)) + 20);
        Caption(g, r, "LIVE", "Live log", "", x - r.X - Pad - 6);
        foreach (var f in new[] { "All", "Memory", "Errors" }) x = Pill(g, x, r.Y + 14, "filter" + f, f, _filter == f, () => (_filter, _logBack) = (f, 0));
        bool follow = _logBack == 0;
        var tag = new RectangleF(r.Right - Pad - 146, r.Y + 14, 146, 24);
        using (var p = Ui.Rounded(tag, 12))
        using (var b = new SolidBrush(Color.FromArgb(follow ? 45 : 12, follow ? Mint : Muted)))
        using (var edge = new Pen(follow ? Mint : Theme.Edge)) { g.FillPath(b, p); g.DrawPath(edge, p); }
        TextMid(g, follow ? Theme.Now.Font is null ? "● Following live" : Lang.T("● Following live").Replace('●', '•') : "Back to live", Mono(10.5f), follow ? Mint : Ink, tag);
        Zone(tag, "follow", () => _logBack = 0);

        // The address being worked on this instant
        float y = r.Y + 50;
        var now = _main.MemoryNow;
        Say(g, "RAM", Mono(11, true), now != "" ? Mint : Faint, r.X + Pad, y);
        TextFit(g, now != "" ? now : "No memory is being tested", Mono(11), now != "" ? Mint : Muted, new RectangleF(r.X + Pad + 36, y, r.Width - Pad * 2 - 36, 18));
        using (var line = new Pen(Theme.Edge)) g.DrawLine(line, r.X + Pad, y + 19, r.Right - Pad, y + 19);
        y += 25;

        var shown = _log.Where(l => Matches(l.Text)).ToList();
        const float row = 19.3f;
        int fit = Math.Max(1, (int)((r.Bottom - 8 - y) / row));
        _logBack = Math.Clamp(_logBack, 0, Math.Max(0, shown.Count - fit));
        foreach (var (time, text) in shown.Skip(Math.Max(0, shown.Count - fit - _logBack)).Take(fit))
        {
            var (tone, kind, body) = Sort(text);
            Fill(g, new RectangleF(r.X + Pad, y + 1, 2.5f, row - 5), 1, tone);
            Say(g, $"{time:HH:mm:ss}", Mono(11), Muted, r.X + Pad + 9, y);
            Dot(g, r.X + Pad + 87, y + 8.5f, 6, tone);
            float tx = r.X + Pad + 99;
            if (kind != "")
            {
                float kw = Wide(g, kind, Mono(10)) + 12;
                Fill(g, new RectangleF(tx, y - 1, kw, 18), 5, Theme.Now.Tag);
                Say(g, kind, Mono(10), Info, tx + 6, y + 1);
                tx += kw + 7;
            }
            TextFit(g, body, Mono(11), tone == Hot ? Hot : tone == Mint && kind == "" ? Mint : Ink, new RectangleF(tx, y, r.Right - Pad - tx, row));
            y += row;
        }
    }

    /// <summary>Colour, tag and text for one log line.</summary>
    static (Color, string, string) Sort(string s)
    {
        if (IsError(s)) return (Hot, "", s);
        if (s.Contains("cutoff") || s.StartsWith("HEAT") || s.Contains("not found") || s.StartsWith("Stopped") || s.StartsWith("Not started")) return (Amber, "", s);
        foreach (var k in new[] { "Memory", "CPU", "GPU", "3D", "SSD", "Sensors", "Status" })
            if (s.StartsWith(k + ": ")) return (s.Contains("in a row") ? Hot : s.Contains("possible thermal throttle") || s.Contains(": hot, ") ? Amber : Mint, k, s[(k.Length + 2)..]);
        if (s.StartsWith("  ")) return (Faint, "Result", s.Trim());
        return (Mint, "", s);
    }

    void Temps(Graphics g, RectangleF r)
    {
        Card(g, r);
        Caption(g, r, "SENSORS", "Running temps", "", r.Width - Pad * 2 - 96 - Wide(g, "now", Mono(10)) - 6);
        bool off = _main.SensorsStopped;
        if ((off || _main.NeedsCpuDriver) && !_main.Running)
        {
            bool busy = _main.InstallingDriver;
            var go = new RectangleF(r.X + Pad, r.Bottom - 38, r.Width - Pad * 2, 27);
            Fill(g, go, 8, busy ? Theme.Track : _hover == "driver" ? Ink : Mint);
            TextMid(g, busy ? "Installing..." : off ? "Turn on temps (needs admin)" : "Show CPU temps: install driver", Mono(11.5f, true), busy ? Muted : Theme.On(_hover == "driver" ? Ink : Mint), go);
            if (!busy) Zone(go, "driver", off ? _main.StartSensors : _main.InstallCpuDriver);
            r.Height -= 34;
        }
        float c3 = r.Right - Pad, c2 = c3 - 48, c1 = c2 - 48;
        TextRight(g, "now", Mono(10), Muted, c1, r.Y + 32);
        TextRight(g, "low", Mono(10), Muted, c2, r.Y + 32);
        TextRight(g, "high", Mono(10), Muted, c3, r.Y + 32);
        if (_main.Temps.Count == 0)
        {
            using var b = new SolidBrush(Muted);
            Lang.Put(g, "No sensor readings yet. " + _main.SensorStatus, Mono(11), b, new RectangleF(r.X + Pad, r.Y + 58, r.Width - Pad * 2, 80));
            return;
        }
        float y = r.Y + 53;
        foreach (var s in _main.Temps.Take((int)((r.Bottom - 4 - y) / 17.5f)))
        {
            var (amber, red) = s.Name.StartsWith("GPU") ? (_main.GpuAmber, _main.GpuLimit) : s.Name.StartsWith("SSD") ? (Heat.SsdLimit - 8, Heat.SsdLimit) : (_main.CpuAmber, _main.CpuLimit);
            bool hot = s.Now >= red;
            Dot(g, r.X + Pad + 4, y + 8.5f, 6, s.Now is null ? Faint : hot ? Hot : s.Now >= amber ? Amber : Mint);
            TextFit(g, s.Name, Mono(11), Ink, new RectangleF(r.X + Pad + 15, y, c1 - 36 - r.X - Pad - 15, 17));
            TextRight(g, Show(s, s.Now), Mono(11, true), hot ? Hot : Ink, c1, y);
            TextRight(g, Show(s, s.Min), Mono(11), Muted, c2, y);
            TextRight(g, Show(s, s.Max), Mono(11), Muted, c3, y);
            y += 17.5f;
        }
    }

    PointF Place(Worker w, float rad, int best)
    {
        // Fastest workers sit near the centre, slow ones drift to the edge
        float share = w.Live && best > 0 ? (float)w.Pulse.TakeLast(5).Average() / best : 0.35f;
        float dist = rad * Math.Clamp(1.12f - share * 0.85f, 0.14f, 0.96f), a = MathF.Tau * w.Id / _main.Workers.Length - MathF.PI / 2;
        return new(_radar.X + _radar.Width / 2 + dist * MathF.Cos(a), _radar.Y + _radar.Height / 2 + dist * MathF.Sin(a));
    }

    void Radar(Graphics g, RectangleF r)
    {
        Card(g, r);
        Caption(g, r, "RADAR", "Live radar");
        Say(g, "edge = slowest", Mono(10.5f), Muted, r.X + Pad, r.Y + 50);
        float size = r.Height - 24;
        _radar = new RectangleF(r.Right - Pad - 14 - size, r.Y + 13, size, size);
        float cx = _radar.X + size / 2, cy = _radar.Y + size / 2, rad = size / 2;
        using (var ring = new Pen(Color.FromArgb(70, Ink)))
        using (var rim = new Pen(Color.FromArgb(170, Amber)) { DashStyle = DashStyle.Dash })
        {
            foreach (var k in new[] { 0.33f, 0.66f }) g.DrawEllipse(ring, cx - rad * k, cy - rad * k, size * k, size * k);
            g.DrawLine(ring, cx - rad, cy, cx + rad, cy);
            g.DrawLine(ring, cx, cy - rad, cx, cy + rad);
            g.DrawEllipse(rim, _radar.X + 1, _radar.Y + 1, size - 2, size - 2);
        }
        int best = _main.Workers.Max(w => w.Pulse.Max());
        foreach (var w in _main.Workers)
        {
            var p = Place(w, rad, best);
            Dot(g, p.X, p.Y, 6, w.Errors > 0 ? Hot : w.Live ? Mint : Faint);
        }
        int live = _main.Workers.Count(w => w.Live), bad = _main.Workers.Count(w => w.Errors > 0);
        var small = Mono(10.5f);
        Say(g, $"working {live}", small, Muted, r.X + Pad, r.Bottom - 60);
        Say(g, $"errored {bad}", small, bad > 0 ? Hot : Muted, r.X + Pad, r.Bottom - 44);
        Say(g, $"idle    {_main.Workers.Length - live}", small, Muted, r.X + Pad, r.Bottom - 28);
    }

    void Sweep(Graphics g)
    {
        float cx = _radar.X + _radar.Width / 2, cy = _radar.Y + _radar.Height / 2, rad = _radar.Width / 2 - 2;
        if (rad < 5) return;
        for (int i = 0; i < 6; i++)
            using (var fan = new SolidBrush(Color.FromArgb(9, Ink))) g.FillPie(fan, cx - rad, cy - rad, rad * 2, rad * 2, _angle - 8 * (i + 1), 8 * (i + 1));
        using var arm = new Pen(Color.FromArgb(230, Ink), 1.6f);
        float a = _angle * MathF.PI / 180;
        g.DrawLine(arm, cx, cy, cx + rad * MathF.Cos(a), cy + rad * MathF.Sin(a));
    }

    void MemoryCard(Graphics g, RectangleF r)
    {
        Card(g, r);
        var t = _main.Test;
        Caption(g, r, "MEMORY", _s is { } s ? $"{s.MemUsedGb:0.0} of {s.MemTotalGb:0} GB, {s.Mem:0}%" : "");
        var big = Mono(17, true);
        if (_s?.RamTemp is { } c) TextRight(g, Temp(c), big, c >= 85 ? Hot : Mint, r.Right - Pad, r.Y + 17); // 85°C is what most memory is rated for
        TextRight(g, $"{_main.MemorySpeed?.ToString() ?? "--"} MT/s", big, Ink, r.Right - Pad - (_s?.RamTemp is null ? 0 : Wide(g, "000°C", big) + 14), r.Y + 17);
        Meter(g, new RectangleF(r.X + Pad, r.Y + 50, r.Width - Pad * 2, 8), (_s?.Mem ?? 0) / 100);
        Say(g, t is { Step: >= 0 } ? $"pass {t.Passes + 1}" : "test patterns", Mono(10.5f), Muted, r.X + Pad, r.Y + 65);
        TextRight(g, t is { Step: >= 0 } ? $"{100 * (t.Step + t.StepDone) / 12:0}% of this pass" : _main.Running && _main.MemoryOn ? "reserving" : "idle", Mono(10.5f), Muted, r.Right - Pad, r.Y + 65);
        var names = StressTest.PatternNames.ToArray();
        float w = (r.Width - Pad * 2 - 5 * 5) / 6;
        for (int i = 0; i < 6; i++)
        {
            float x = r.X + Pad + i * (w + 5);
            double done = t is { Step: >= 0 } ? Math.Clamp((t.Step + t.StepDone - i * 2) / 2, 0, 1) : 0;
            Meter(g, new RectangleF(x, r.Y + 83, w, 8), done, Mint);
            Say(g, names[i], Mono(9.5f), done is > 0 and < 1 ? Ink : Faint, x, r.Y + 94, w);
        }
        float foot = r.Bottom - 42;
        Row(g, new RectangleF(r.X + Pad, foot, 230, 28), "RAM test", _main.MemoryOn ? 1 : 0, OffOn, n => _main.MemoryOn = n == 1);
        if (_main.Running && _main.MemoryOn) Tested(g, r, foot, t?.MemoryErrors ?? 0, t is { MemoryTestedGb: >= 1 } ? $"{t.MemoryTestedGb:N0} GB" : "");
    }

    void Tested(Graphics g, RectangleF r, float y, long errors, string size)
    {
        string say = errors > 0 ? $"{Short(errors)} error{(errors == 1 ? "" : "s")}" : size == "" ? "" : $"{size} tested, no errors";
        if (say != "") TextRight(g, say, Mono(11), errors > 0 ? Hot : Mint, r.Right - Pad, y + 6);
    }

    /// <summary>The graphics card's own memory, laid out like the card for the RAM beside it.</summary>
    void VramCard(Graphics g, RectangleF r)
    {
        Card(g, r);
        var t = _main.VramTest;
        var now = _s?.Vram;
        bool shared = _main.VramShared;
        Caption(g, r, "VIDEO MEMORY", shared ? "uses system RAM" : now is { TotalGb: { } all } ? now is { UsedGb: { } used } ? $"{used:0.0} of {all:0} GB, {now?.Percent:0}%" : $"{all:0} GB" : "");
        var big = Mono(17, true);
        double? warm = now?.Temp;
        if (warm is { } c) TextRight(g, Temp(c), big, c >= 105 ? Hot : c >= 95 ? Amber : Mint, r.Right - Pad, r.Y + 17); // most of it is rated for 105 to 110°C
        TextRight(g, now?.Kind ?? "--", big, now is null ? Muted : Ink, r.Right - Pad - (warm is null ? 0 : Wide(g, "000°C", big) + 14), r.Y + 17);
        Meter(g, new RectangleF(r.X + Pad, r.Y + 50, r.Width - Pad * 2, 8), (now?.Percent ?? 0) / 100);
        bool busy = t is { Step: >= 0 };
        Say(g, busy ? $"pass {t!.Passes + 1}" : "test patterns", Mono(10.5f), Muted, r.X + Pad, r.Y + 65);
        TextRight(g, busy ? $"{100 * (t!.Step + t.StepDone) / 12:0}% of this pass" : shared ? "covered by the RAM test" : !_main.VramOn ? "test off" : !_main.Running ? "idle" : t is null or { Failed: false } ? "reserving" : "stopped", Mono(10.5f), Muted, r.Right - Pad, r.Y + 65);
        var names = StressTest.PatternNames.ToArray();
        float w = (r.Width - Pad * 2 - 5 * 5) / 6;
        for (int i = 0; i < 6; i++)
        {
            float x = r.X + Pad + i * (w + 5);
            double done = busy ? Math.Clamp((t!.Step + t.StepDone - i * 2) / 2, 0, 1) : 0;
            Meter(g, new RectangleF(x, r.Y + 83, w, 8), done, Mint);
            Say(g, names[i], Mono(9.5f), done is > 0 and < 1 ? Ink : Faint, x, r.Y + 94, w);
        }
        float foot = r.Bottom - 42;
        Row(g, new RectangleF(r.X + Pad, foot, 230, 28), "VRAM test", _main.VramOn ? 1 : 0, OffOn, n => _main.VramOn = n == 1);
        if (t != null) Tested(g, r, foot, t.Errors, t.CheckedGb >= 0.1 ? $"{(t.CheckedGb < 10 ? t.CheckedGb.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture) : t.CheckedGb.ToString("N0", System.Globalization.CultureInfo.InvariantCulture))} GB" : "");
    }

    /// <summary>The Windows drive and its test, laid out like the CPU and GPU cards.</summary>
    /// <summary>One disk at a time: the one Windows is on, which the SSD test uses, and with the arrows every other one in the PC.</summary>
    void Storage(Graphics g, RectangleF r)
    {
        Card(g, r);
        Row(g, Under(ref r), "SSD test", _main.SsdChoice, LevelNames, n => _main.SsdChoice = n);
        var s = _s;
        var view = _main.Disk;
        bool windows = view is null || view.Now.Windows;
        var disk = view?.Now;
        double? temp = windows ? s?.DriveTemp : disk!.Temp, used = windows ? s?.DriveUsedGb : disk!.UsedGb;
        double size = windows ? s?.DriveTotalGb ?? 0 : disk!.SizeGb;
        string health = disk?.Health ?? s?.DriveHealth ?? "", title = disk?.Title ?? $"Drive {SystemStats.Drive.TrimEnd('\\')}";
        int? lasts = disk is null ? s?.DriveLife : disk.Life;

        string caps = !windows ? "DRIVE" : _main.Disks.Count > 1 ? "SSD" : "SSD TEST";
        Spaced(g, caps, r.X + Pad, r.Y + 12);
        if (_main.Disks.Count > 1)
        {
            // The counter turns amber or red when a disk that is not on screen needs attention
            var others = _main.Disks.Where(d => d != view).Select(d => d.Now.Health).ToList();
            var tone = others.Contains("BAD") ? Hot : others.Contains("CAUTION") ? Amber : Ink;
            float x = r.X + Pad + 44;
            void Arrow(string id, string sign, int step)
            {
                var a = new RectangleF(x, r.Y + 7, 17, 20);
                if (_hover == id) Fill(g, a, 5, Theme.Raised);
                TextMid(g, sign, Mono(13, true), Accent, a);
                Zone(a, id, () => _main.NextDisk(step));
                x += 17;
            }
            Arrow("disk-", "‹", -1);
            string place = $"{_main.Disks.ToList().IndexOf(view!) + 1}/{_main.Disks.Count}";
            Say(g, place, Mono(10.5f, tone != Ink), tone, x, r.Y + 12);
            x += Wide(g, place, Mono(10.5f, tone != Ink));
            Arrow("disk+", "›", 1);
        }

        var big = Mono(17, true);
        TextRight(g, Temp(temp), big, temp >= Heat.SsdLimit ? Hot : temp is null ? Muted : Mint, r.Right - Pad, r.Y + 17);
        // What the drive says about its own health, beside its temperature
        float left = r.Right - Pad - Wide(g, "000°C", big) - 12;
        var said = health switch { "GOOD" => Mint, "CAUTION" => Amber, "BAD" => Hot, _ => Muted };
        string life = health == "" ? "reading" : health == "UNKNOWN" ? "not available" : lasts is { } l ? $"{l}% life left" : "drive health";
        TextRight(g, health is "" or "UNKNOWN" ? "SMART --" : "SMART " + health, Mono(11, true), said, left, r.Y + 13);
        TextRight(g, life, Mono(10.5f), Muted, left, r.Y + 28);
        Say(g, title, Head(17), Ink, r.X + Pad, r.Y + 27, left - Wide(g, life, Mono(10.5f)) - 10 - r.X - Pad);
        float after = r.X + Pad + Wide(g, title, Head(17)) + 8;
        if (used is { } u && size > 0 && $"{u / size * 100:0}% full" is var full && after + Wide(g, full, Mono(10.5f)) < left - Wide(g, life, Mono(10.5f)) - 6)
            Say(g, full, Mono(10.5f), u / size > 0.9 ? Amber : Muted, after, r.Y + 31);

        if (windows) Spread(g, r, r.Y + 47, ("Drive temp", "Temp"), ("Drive read", "Read"), ("Drive write", "Write"), ("Drive busy", "Busy"));
        else Spread(g, r, r.Y + 47, [(view!.Temp, "Temp", disk!.Temp), (view.Read, "Read", disk.ReadMb), (view.Write, "Write", disk.WriteMb), (view.Busy, "Busy", disk.Busy)]);

        var d = windows ? _main.DriveTest : null;
        string room = d != null ? $"{d.CheckedGb:0} GB checked" : size <= 0 ? "" : used is { } full2 ? $"{full2:0} of {size:0} GB used" : $"{size:0} GB";
        TextRight(g, room, Mono(10), Muted, r.Right - Pad, r.Bottom - 32);
        string note = !windows ? disk!.Model : d != null ? d.Now == "" ? "Starting" : d.Now : _main.SsdChoice > 0 ? "Test ready" : "Test off";
        note = Lang.T(note);
        float fits = r.Width - Pad * 2 - Wide(g, room, Mono(10)) - 10;
        if (Wide(g, note, Mono(10)) > fits) { while (note.Length > 4 && Wide(g, note + "…", Mono(10)) > fits) note = note[..^1]; note = note.TrimEnd() + "…"; }
        Say(g, note, Mono(10), !windows ? Muted : d is { Errors: > 0 } ? Hot : d != null ? Mint : Faint, r.X + Pad, r.Bottom - 32);
        Meter(g, new RectangleF(r.X + Pad, r.Bottom - 15, r.Width - Pad * 2, 6), (windows ? s?.Disk ?? 0 : disk!.Busy ?? 0) / 100);
    }

    void Results(Graphics g, RectangleF r)
    {
        Card(g, r);
        bool run = _main.Running, any = _main.Stats.Count > 0;
        var down = _main.Down;
        Caption(g, r, "PERFORMANCE", down != null ? "Last run" : run || !any ? "This run" : "Last run", down != null ? "ran " + MainForm.Span(down.After) : run ? "checking now" : any ? "ran " + MainForm.Span(_main.Elapsed) : "");

        // The verdict, drawn like the START button
        string word = _main.Word;
        var failed = _main.Parts.Where(n => _main.PartState(n) == "FAIL").Select(n => MainForm.PartNames[n]).ToList();
        string why = word switch
        {
            "FAIL" when down != null => "PC went down: power test",
            "FAIL" => failed.Count > 0 ? "Failed: " + string.Join(", ", failed) : "Windows logged a fault",
            "STABLE" => _main.Heat.Note != "" ? Units(_main.Heat.Note) : run ? "No errors so far" : _main.StoppedEarly ? "No errors, stopped early" : "No errors, full run",
            "HEAT" => Units(_main.Heat.Line), "TESTING" => "First checks running", "INCOMPLETE" => "Not everything ran", _ => "Press START to test",
        };
        var color = word switch { "STABLE" => Mint, "FAIL" => Hot, "HEAT" => _main.Heat.Red ? Hot : Amber, "INCOMPLETE" => Amber, _ => Theme.Track };
        bool lit = color != Theme.Track;
        var box = new RectangleF(r.X + Pad, r.Y + 52, 200, 90);
        using (var p = Ui.Rounded(box, Theme.Now.Corner))
        using (var b = new LinearGradientBrush(box, color, Shade(color, 0.8f), 90f))
        using (var edge = new Pen(color, 2)) { g.FillPath(b, p); g.DrawPath(edge, p); }
        TextMid(g, word, Mono(word.Length > 7 ? 22 : 31, true), lit ? Theme.On(color) : Muted, new RectangleF(box.X, box.Y + 8, box.Width, 46));
        TextMid(g, why, Mono(10.5f), lit ? Theme.On(color) : Muted, new RectangleF(box.X, box.Y + 57, box.Width, 20));

        // One cell per part, drawn like the counters at the top
        var c = new RectangleF(box.Right + Gap, box.Y, r.Right - Pad - box.Right - Gap, box.Height);
        using (var p = Ui.Rounded(c, Theme.Now.Corner))
        {
            using (var b = new SolidBrush(Theme.Raised)) g.FillPath(b, p);
            var clip = g.Save();
            g.SetClip(p, CombineMode.Intersect);
            var parts = _main.Parts;
            bool two = parts.Length > 5; // the power supply's makes six: two rows of three
            int across = two ? 3 : parts.Length;
            float cw = c.Width / across, ch = two ? c.Height / 2 : c.Height;
            for (int n = 0; n < parts.Length; n++)
            {
                int i = parts[n];
                string state = _main.PartState(i);
                bool red = state == "FAIL" || state == "HEAT" && _main.Heat.RedAt(i);
                var tone = state switch { "OK" => Mint, "FAIL" => Hot, "HEAT" => red ? Hot : Amber, "NOT RUN" => Amber, _ => Faint };
                float x = c.X + n % across * cw, y = c.Y + n / across * ch;
                if (red) using (var back = new SolidBrush(Color.FromArgb(70, Hot))) g.FillRectangle(back, x, y, cw, ch);
                using (var line = new Pen(Theme.Edge)) { if (n % across > 0) g.DrawLine(line, x, y, x, y + ch); if (n / across > 0) g.DrawLine(line, x, y, x + cw, y); }
                long errors = _main.PartErrors(i);
                string big = state switch { "NOT RUN" or "WAIT" => "--", _ => state };
                string small = state switch
                {
                    "OK" => i == MainForm.Psu ? "held up" : "no errors", "FAIL" => i == MainForm.Psu ? "power fault" : _main.Down != null ? "errors" : $"{Short(errors)} error{(errors == 1 ? "" : "s")}",
                    "HEAT" => _main.Down != null ? "hot" : Units(_main.Heat.Say(i)), "WAIT" => "waiting", "NOT RUN" => "not run", _ => "not tested",
                };
                Say(g, MainForm.PartNames[i], Mono(10.5f), Ink, x + 10, y + (two ? 6 : 9));
                if (two) TextRight(g, big, Mono(15, true), tone, x + cw - 8, y + 3);
                else Say(g, big, Mono(20, true), tone, x + 9, y + 26, cw - 12);
                // On two lines where one would have to be small
                small = Lang.T(small);
                float size = 9;
                int cut = two || Lang.Arabic(small) || Wide(g, small, Mono(size)) <= cw - 13 ? -1 : small.IndexOf(' ');
                string[] lines = cut > 0 ? [small[..cut], small[(cut + 1)..]] : [small];
                while (size > 6.5f && lines.Any(l => Wide(g, l, Mono(size)) > cw - 13)) size -= 0.25f;
                for (int l = 0; l < lines.Length; l++) Say(g, lines[l], Mono(size), Muted, x + 10, y + (two ? 25 : 55) + l * 14, cw - 11);
            }
            g.Restore(clip);
            using var edge = new Pen(Theme.Edge);
            g.DrawPath(edge, p);
        }
        Say(g, any || down != null ? _main.Finding : "Each part shows OK or FAIL once it has been checked.", Mono(11), Muted, r.X + Pad, r.Y + 151, r.Width - Pad * 2);
    }

    static List<PointF> Curve(RectangleF r, IReadOnlyList<float?> v, int slots)
    {
        var pts = new List<PointF>();
        for (int i = 0; i < v.Count; i++)
            if (v[i] is { } y) pts.Add(new(r.Right - (v.Count - 1 - i) * r.Width / (slots - 1), r.Bottom - Math.Clamp(y, 0, 100) / 100 * r.Height));
        return pts;
    }

    static void Spark(Graphics g, RectangleF r, IReadOnlyList<float?> v, int slots, Color c, bool area = true)
    {
        var pts = Curve(r, v, slots);
        if (pts.Count < 2) return;
        if (area)
        {
            using var b = new LinearGradientBrush(new RectangleF(r.X, r.Y - 1, r.Width, r.Height + 2), Color.FromArgb(110, c), Color.FromArgb(12, c), 90f);
            g.FillPolygon(b, pts.Append(new(pts[^1].X, r.Bottom)).Prepend(new(pts[0].X, r.Bottom)).ToArray());
        }
        using var pen = new Pen(c, 1.7f) { LineJoin = LineJoin.Round };
        g.DrawLines(pen, pts.ToArray());
    }

    void Activity(Graphics g, RectangleF r)
    {
        Card(g, r);
        Caption(g, r, "PC LOAD LETTER SESSION ACTIVITY", "Activity over time");
        int slots = Math.Clamp(_main.History.Count, 120, 600); // two minutes at first, growing to ten
        var data = _main.History.Skip(Math.Max(0, _main.History.Count - slots)).ToList();
        float lx = r.Right - Pad;
        void Key(string name, Color c)
        {
            TextRight(g, name, Mono(10.5f), Muted, lx, r.Y + 14);
            lx -= Wide(g, name, Mono(10.5f)) + 18;
            Fill(g, new RectangleF(lx, r.Y + 19, 12, 3), 1.5f, c);
            lx -= 14;
        }
        Key("errors", Hot);
        Key("GPU load", Mint);
        Key("CPU load", Ink);
        var p = new RectangleF(r.X + Pad, r.Y + 50, r.Width - Pad * 2, r.Height - 74);
        using (var line = new Pen(Theme.Edge)) g.DrawLine(line, p.X, p.Bottom, p.Right, p.Bottom);
        Spark(g, p, data.Select(s => (float?)s.Cpu).ToList(), slots, Ink);
        Spark(g, p, data.Select(s => (float?)s.GpuLoad).ToList(), slots, Mint, false);
        using (var red = new Pen(Hot, 2))
            for (int i = 0; i < data.Count; i++)
                if (data[i].NewErrors > 0) { float x = p.Right - (data.Count - 1 - i) * p.Width / (slots - 1); g.DrawLine(red, x, p.Top, x, p.Bottom); }
        for (int m = 0; m <= 10; m++)
        {
            var label = $"{DateTime.Now.AddSeconds((m - 10) * slots / 10.0):HH:mm:ss}";
            float x = p.X + p.Width * m / 10, lw = Wide(g, label, Mono(9.5f));
            Say(g, label, Mono(9.5f), Faint, Math.Clamp(x - lw / 2, p.X, p.Right - lw), p.Bottom + 5);
        }
    }
}
