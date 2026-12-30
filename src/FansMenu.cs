using System.Drawing.Drawing2D;
using System.Drawing.Text;

namespace PCLoadMonitor;

/// <summary>What the FANS drawer shows: every fan and pump that reports its speed.</summary>
public sealed class FansMenu : Control
{
    const int W = 320, H = 468, ListTop = 40, Row = 50;
    readonly MainForm _main;
    int _top; // first fan on show

    public FansMenu(MainForm main)
    {
        _main = main;
        DoubleBuffered = true;
        SetStyle(ControlStyles.Selectable, true);
        Size = new Size(W * 6 / 5, H * 6 / 5); // drawn a fifth larger than the numbers below say
    }

    static int Fits => (H - 22 - ListTop) / Row;

    protected override void OnMouseEnter(EventArgs e) { if (Form.ActiveForm == FindForm()) Focus(); base.OnMouseEnter(e); } // so the wheel works
    protected override void OnMouseWheel(MouseEventArgs e) { _top -= Math.Sign(e.Delta); Invalidate(); }

    protected override void OnPaint(PaintEventArgs e) => Theme.With(Theme.Chosen, () => Draw(e));
    void Draw(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.Clear(Theme.Page);
        g.ScaleTransform(Width / (float)W, Width / (float)W);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
        using var title = new Font("Segoe UI Semibold", 17, GraphicsUnit.Pixel);
        using var small = new Font(Theme.Mono, 10, GraphicsUnit.Pixel);
        using var text = new Font(Theme.Mono, 11, GraphicsUnit.Pixel);
        using var name = new Font(Theme.Mono, 12, FontStyle.Bold, GraphicsUnit.Pixel);
        using var value = new Font(Theme.Mono, 17, FontStyle.Bold, GraphicsUnit.Pixel);
        using var fit = new StringFormat(StringFormatFlags.NoWrap) { Trimming = StringTrimming.EllipsisCharacter };
        void Say(string s, Font f, Color c, float x, float y, float room = 0) { using var b = new SolidBrush(c); Lang.Put(g, s, f, b, x, y, StringFormat.GenericTypographic, room); }
        void Right(string s, Font f, Color c, float x, float y) => Say(s, f, c, x - Lang.Size(g, s, f, 1000, StringFormat.GenericTypographic).Width, y);

        var fans = _main.Fans;
        Say("Fans", title, Theme.Ink, 14, 10);
        Right(_main.ReadingSpan, small, Theme.Muted, W - 14, 16);
        if (fans.Count == 0)
        {
            using var b = new SolidBrush(Theme.Muted);
            Lang.Put(g, "No fan speeds found yet. " + (_main.SensorStatus == "OK" ? "This motherboard may not be supported; see the README." : _main.SensorStatus), text, b, new RectangleF(12, 50, W - 24, 80));
        }
        _top = Math.Clamp(_top, 0, Math.Max(0, fans.Count - Fits));
        float y = ListTop;
        foreach (var fan in fans.Skip(_top).Take(Fits))
        {
            var r = new RectangleF(12, y, W - 24, Row - 6);
            var s = fan.Stat;
            // Graphics cards and some power supplies stop their fans when cool, so that is no reason for alarm
            var tone = s.Now is null ? Theme.Muted : s.Now > 0 ? Theme.Mint : fan.Group == "Motherboard" ? Theme.Amber : Theme.Muted;
            using (var p = Ui.Rounded(r, 8))
            using (var fill = new SolidBrush(Theme.Raised))
            using (var edge = new Pen(Theme.Edge)) { g.FillPath(fill, p); g.DrawPath(edge, p); }
            Blades(g, r.X + 21, r.Y + r.Height / 2, tone);
            using var ink = new SolidBrush(Theme.Ink);
            using var muted = new SolidBrush(Theme.Muted);
            Lang.Put(g, s.Name, name, ink, new RectangleF(r.X + 38, r.Y + 6, 134, 16), fit);
            Lang.Put(g, fan.Group, small, muted, new RectangleF(r.X + 38, r.Y + 25, 118, 14), fit);
            Right(s.Now is not { } v ? "--" : v > 0 ? $"{v:0} RPM" : "STOPPED", value, tone, r.Right - 12, r.Y + 4);
            if (s.Count > 0) Right($"low {s.Min:0}  high {s.Max:0}", small, Theme.Muted, r.Right - 12, r.Y + 27);
            y += Row;
        }
        if (fans.Count > Fits)
        {
            float all = Fits * Row - 6, bar = Math.Max(20, all * Fits / fans.Count);
            using var back = new SolidBrush(Theme.Track);
            g.FillRectangle(back, W - 6, ListTop + (all - bar) * _top / (fans.Count - Fits), 3, bar);
        }
        Say(fans.Count > Fits ? $"{fans.Count} fans. Scroll for more." : fans.Count > 0 ? "Fan headers with nothing on them are left out." : "", small, Theme.Faint, 14, H - 18);
    }

    static void Blades(Graphics g, float x, float y, Color c)
    {
        using var b = new SolidBrush(c);
        using var ring = new Pen(c, 1.4f);
        g.DrawEllipse(ring, x - 11, y - 11, 22, 22);
        var was = g.Transform;
        g.TranslateTransform(x, y);
        for (int i = 0; i < 4; i++) { g.FillEllipse(b, 0.5f, -7.5f, 5.5f, 8); g.RotateTransform(90); }
        g.Transform = was;
    }
}
