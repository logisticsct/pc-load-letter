using System.Drawing.Drawing2D;
using System.Drawing.Text;

namespace PCLoadMonitor;

/// <summary>One voltage, current, power or fan speed sensor, with its lowest and highest so far.</summary>
public sealed record PowerReading(string Group, Stat Stat);

/// <summary>What the POWER drawer shows: watts, the three main rails, and every power sensor that was found.</summary>
public sealed class PowerMenu : Control
{
    const int W = 320, H = 468, ListTop = 298, Line = 17;
    readonly MainForm _main;
    int _top; // first line of the list on show

    public PowerMenu(MainForm main)
    {
        _main = main;
        DoubleBuffered = true;
        SetStyle(ControlStyles.Selectable, true);
        Size = new Size(W * 6 / 5, H * 6 / 5); // drawn a fifth larger than the numbers below say
    }

    float K => Width / (float)W;
    static int Fits => (H - 26 - ListTop) / Line;

    protected override void OnMouseEnter(EventArgs e) { if (Form.ActiveForm == FindForm()) Focus(); base.OnMouseEnter(e); } // so the wheel works
    RectangleF _switch;
    protected override void OnMouseMove(MouseEventArgs e) { Cursor = !_main.Running && _switch.Contains(e.X / K, e.Y / K) ? Cursors.Hand : Cursors.Default; base.OnMouseMove(e); }
    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        if (!_main.Running && _switch.Contains(e.X / K, e.Y / K)) _main.PowerOn = !_main.PowerOn;
    }

    protected override void OnMouseWheel(MouseEventArgs e) { _top -= Math.Sign(e.Delta) * 3; Invalidate(); }

    /// <summary>The list: a heading for each piece of hardware, then its sensors.</summary>
    List<(string? Heading, Stat? Stat)> Lines()
    {
        // The sensor thread finds them in any order; show the ones people look for first
        string[] order = ["Power supply", "Motherboard", "Processor"], last = ["Memory", "Battery", "CPU cores"];
        int Place(string g) => Array.IndexOf(order, g) is >= 0 and var a ? a : Array.IndexOf(last, g) is >= 0 and var b ? 20 + b : 10;
        var lines = new List<(string?, Stat?)>();
        foreach (var g in _main.Powers.Where(p => p.Stat.Unit != "RPM").GroupBy(p => p.Group).OrderBy(g => Place(g.Key)))
        {
            lines.Add((g.Key, null));
            lines.AddRange(g.OrderBy(p => p.Stat.Unit switch { "W" => 0, "V" => 1, _ => 2 }).Select(p => ((string?)null, (Stat?)p.Stat)));
        }
        return lines;
    }

    protected override void OnPaint(PaintEventArgs e) => Theme.With(Theme.Chosen, () => Draw(e));
    void Draw(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.Clear(Theme.Page);
        g.ScaleTransform(K, K);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
        using var title = new Font("Segoe UI Semibold", 17, GraphicsUnit.Pixel);
        using var small = new Font(Theme.Mono, 10, GraphicsUnit.Pixel);
        using var text = new Font(Theme.Mono, 11, GraphicsUnit.Pixel);
        using var bold = new Font(Theme.Mono, 11, FontStyle.Bold, GraphicsUnit.Pixel);
        using var value = new Font(Theme.Mono, 17, FontStyle.Bold, GraphicsUnit.Pixel);
        using var big = new Font(Theme.Mono, 26, FontStyle.Bold, GraphicsUnit.Pixel);
        using var fit = new StringFormat(StringFormatFlags.NoWrap) { Trimming = StringTrimming.EllipsisCharacter };
        void Say(string s, Font f, Color c, float x, float y, float room = 0) { using var b = new SolidBrush(c); Lang.Put(g, s, f, b, x, y, StringFormat.GenericTypographic, room); }
        void Right(string s, Font f, Color c, float x, float y) => Say(s, f, c, x - Lang.Size(g, s, f, 1000, StringFormat.GenericTypographic).Width, y);
        void Box(RectangleF r)
        {
            using var p = Ui.Rounded(r, 8);
            using var fill = new SolidBrush(Theme.Raised);
            using var edge = new Pen(Theme.Edge);
            g.FillPath(fill, p);
            g.DrawPath(edge, p);
        }

        Say("Power", title, Theme.Ink, 14, 10);
        Right(_main.ReadingSpan, small, Theme.Muted, W - 14, 16);

        // Watts
        Box(new RectangleF(12, 40, W - 24, 78));
        var whole = _main.WholePc;
        double? parts = (_main.Last?.CpuWatts ?? 0) + (_main.Last?.GpuWatts ?? 0) is > 0 and var sum ? sum : null;
        bool both = _main.Last is { CpuWatts: not null, GpuWatts: not null };
        Say(whole != null ? "WHOLE PC" : both || parts is null ? "CPU + GRAPHICS CARD" : _main.Last?.CpuWatts is null ? "GRAPHICS CARD ONLY" : "CPU ONLY", small, Theme.Ink, 24, 50);
        Say(whole is { Stat.Now: { } w } ? $"{w:0} W" : parts is { } p2 ? $"{p2:0} W" : "-- W", big, whole != null || parts != null ? Theme.Accent : Theme.Muted, 23, 63);
        Say(whole != null ? whole.Group == "Battery" ? "Drawn from the battery" : "Measured by the power supply" : "Not the whole PC: no sensor for that found", small, Theme.Muted, 24, 99);

        // The power swing test
        var swing = new RectangleF(12, 126, W - 24, 76);
        Box(swing);
        Say("POWER SWING TEST", bold, Theme.Ink, 24, 137, 176);
        _switch = new(212, 132, 86, 24);
        bool on = _main.PowerOn, can = !_main.Running;
        using (var p = Ui.Rounded(_switch, 7)) using (var back = new SolidBrush(Theme.Page)) using (var edge = new Pen(Theme.Edge)) { g.FillPath(back, p); g.DrawPath(edge, p); }
        var chosen = new RectangleF(on ? 256 : 215, 135, 39, 18);
        using (var p = Ui.Rounded(chosen, 5)) using (var fill = new SolidBrush(on ? can ? Theme.Accent : Theme.Muted : Theme.Track)) g.FillPath(fill, p);
        using (var mid = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center, FormatFlags = StringFormatFlags.NoWrap })
        {
            using var off = new SolidBrush(on ? Theme.Muted : Theme.Ink);
            using var yes = new SolidBrush(on ? Theme.On(can ? Theme.Accent : Theme.Muted) : Theme.Muted);
            Lang.Put(g, "Off", on ? text : bold, off, new RectangleF(215, 135, 39, 18), mid);
            Lang.Put(g, "On", on ? bold : text, yes, new RectangleF(256, 135, 39, 18), mid);
        }
        Say("Jumps between idle and full load.", small, Theme.Muted, 24, 165, W - 48);
        Say("Can shut a weak PC off: save your work first.", small, Theme.Muted, 24, 181, W - 48);

        // Rails
        var cells = new RectangleF(12, 210, W - 24, 70);
        Box(cells);
        (string Name, double Volts)[] rails = [("12V", 12), ("5V", 5), ("3.3V", 3.3)];
        bool estimated = false;
        for (int i = 0; i < 3; i++)
        {
            float x = cells.X + i * cells.Width / 3;
            if (i > 0) using (var line = new Pen(Theme.Edge)) g.DrawLine(line, x, cells.Y, x, cells.Bottom);
            var stat = _main.Rail(rails[i].Volts)?.Stat;
            var now = stat?.Now;
            bool guess = stat?.Name.EndsWith("(est.)") == true;
            estimated |= guess;
            var (state, tone) = State(now, rails[i].Volts);
            Say(rails[i].Name, small, Theme.Ink, x + 10, cells.Y + 9);
            Say(now is { } v ? $"{v:0.00} V" : "--", value, now is null ? Theme.Muted : tone, x + 9, cells.Y + 23);
            Say(guess ? state + " (est.)" : state, small, tone, x + 10, cells.Y + 49);
        }

        // Everything
        var lines = Lines();
        Right("now", small, Theme.Faint, 206, 284);
        Right("low", small, Theme.Faint, 256, 284);
        Right("high", small, Theme.Faint, 306, 284);
        if (lines.Count == 0)
        {
            using var b = new SolidBrush(Theme.Muted);
            Lang.Put(g, "No power sensors found yet. " + (_main.SensorStatus == "OK" ? "This PC may not have any that can be read." : _main.SensorStatus), text, b, new RectangleF(12, ListTop + 6, W - 24, 80));
        }
        _top = Math.Clamp(_top, 0, Math.Max(0, lines.Count - Fits));
        float y = ListTop;
        foreach (var (heading, stat) in lines.Skip(_top).Take(Fits))
        {
            using var ink = new SolidBrush(heading != null ? Theme.Accent : Theme.Ink);
            if (stat is null) Lang.Put(g, heading!, bold, ink, new RectangleF(11, y, W - 24, Line), fit);
            else
            {
                Lang.Put(g, stat.Name, text, ink, new RectangleF(17, y, 140, Line), fit);
                Right(stat.Now is { } v ? Short(stat, v) + stat.Unit : "--", bold, Theme.Ink, 206, y + 1);
                Right(stat.Count > 0 ? Short(stat, stat.Min) : "--", text, Theme.Muted, 256, y + 1);
                Right(stat.Count > 0 ? Short(stat, stat.Max) : "--", text, Theme.Muted, 306, y + 1);
            }
            y += Line;
        }
        if (lines.Count > Fits)
        {
            float all = Fits * Line, bar = Math.Max(20, all * Fits / lines.Count);
            using var back = new SolidBrush(Theme.Track);
            g.FillRectangle(back, W - 6, ListTop + (all - bar) * _top / (lines.Count - Fits), 3, bar);
        }
        Say(estimated ? "(est.): from this maker's usual board wiring" : lines.Count > Fits ? "Scroll for more. Board readings can be a bit off." : "Board readings can be a bit off.", small, Theme.Faint, 14, H - 18);
    }

    static string Short(Stat s, double v) => s.Format(v)[..^(s.Unit.Length + 1)];

    /// <summary>The ATX rule is 5% either way. A reading that is miles out is a wrong reading: the PC would not be on.</summary>
    static (string, Color) State(double? now, double volts) => now is not { } v ? ("no sensor", Theme.Faint) : Math.Abs(v / volts - 1) switch
    {
        <= 0.05 => ("OK", Theme.Mint), > 0.2 => ("bad reading", Theme.Muted), _ => (v < volts ? "LOW" : "HIGH", Theme.Amber),
    };
}
