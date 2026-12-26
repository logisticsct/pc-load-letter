using System.Drawing.Drawing2D;

namespace PCLoadMonitor;

public sealed record Series(string Name, Func<Color> Paint, Func<Sample, double?> Get) { public Color Color => Paint(); }

/// <summary>One panel: title, current value, and a rolling line chart with a hover readout.</summary>
public sealed class Graph : Control
{
    readonly string _title, _unit;
    readonly Series[] _series;
    readonly List<Sample> _data;
    readonly int _window;
    int? _hoverX;
    public string Detail = "";

    public Graph(string title, string unit, List<Sample> data, int window, params Series[] series)
    {
        (_title, _unit, _data, _window, _series) = (title, unit, data, window, series);
        DoubleBuffered = ResizeRedraw = true;
        BackColor = Theme.Surface;
        Dock = DockStyle.Fill;
        Margin = new Padding(0, 0, 0, 8);
    }

    protected override void OnMouseMove(MouseEventArgs e) { _hoverX = e.X; Invalidate(); }
    protected override void OnMouseLeave(EventArgs e) { _hoverX = null; Invalidate(); }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        float k = DeviceDpi / 96f;
        using var ink = new SolidBrush(Theme.Ink);
        using var muted = new SolidBrush(Theme.Muted);
        using var small = new Font("Segoe UI", 8.5f);
        using var big = new Font("Segoe UI Semibold", 20f);
        using var titleFont = new Font("Segoe UI Semibold", 10f);

        float left = 190 * k;
        g.DrawString(_title, titleFont, muted, 12 * k, 10 * k);
        float y = 32 * k;
        var now = _data.Count > 0 ? _data[^1] : null;
        foreach (var s in _series)
        {
            var v = now is null ? null : s.Get(now);
            float x = 12 * k;
            if (_series.Length > 1)
            {
                using var key = new SolidBrush(s.Color);
                g.FillRectangle(key, x + 2 * k, y + 17 * k, 14 * k, 3 * k);
                g.DrawString(s.Name, small, muted, x + 20 * k, y + 10 * k);
                x += 56 * k;
            }
            g.DrawString(v is null ? "--" : $"{v:0}{_unit}", big, ink, x, y - 2 * k);
            y += 38 * k;
        }
        if (Detail != "") g.DrawString(Detail, small, muted, new RectangleF(12 * k, y + 2 * k, left - 24 * k, Math.Max(1, Height - y)));

        var plot = new RectangleF(left + 34 * k, 14 * k, Width - left - 50 * k, Height - 28 * k);
        if (plot.Width < 20 || plot.Height < 20) return;
        using var grid = new Pen(Theme.Grid);
        using var right = new StringFormat { Alignment = StringAlignment.Far, LineAlignment = StringAlignment.Center };
        float Y(double v) => plot.Bottom - (float)(Math.Clamp(v, 0, 100) / 100) * plot.Height;
        foreach (var t in new[] { 0, 50, 100 })
        {
            g.DrawLine(grid, plot.Left, Y(t), plot.Right, Y(t));
            g.DrawString($"{t}{_unit}", small, muted, new RectangleF(left - 20 * k, Y(t) - 10 * k, 50 * k, 20 * k), right);
        }

        int count = Math.Min(_data.Count, _window), first = _data.Count - count;
        float step = plot.Width / (_window - 1);
        float X(int i) => plot.Right - (_data.Count - 1 - i) * step;
        foreach (var s in _series)
        {
            using var pen = new Pen(s.Color, 2 * k) { LineJoin = LineJoin.Round };
            var run = new List<PointF>();
            void Flush() { if (run.Count > 1) g.DrawLines(pen, run.ToArray()); run.Clear(); }
            for (int i = first; i < _data.Count; i++)
                if (s.Get(_data[i]) is { } v) run.Add(new(X(i), Y(v))); else Flush(); // gaps stay gaps
            Flush();
        }

        if (_hoverX is { } hx && hx >= plot.Left && count > 0)
        {
            int i = Math.Clamp(_data.Count - 1 - (int)Math.Round((plot.Right - hx) / step), first, _data.Count - 1);
            using var cross = new Pen(Theme.Muted);
            g.DrawLine(cross, X(i), plot.Top, X(i), plot.Bottom);
            var parts = _series.Select(s => $"{(_series.Length > 1 ? s.Name + " " : "")}{(s.Get(_data[i]) is { } v ? $"{v:0.0}{_unit}" : "--")}");
            var text = $"{_data[i].Time:HH:mm:ss}   {string.Join("   ", parts)}";
            var size = g.MeasureString(text, small);
            float tx = X(i) + 8 * k + size.Width > plot.Right ? X(i) - 8 * k - size.Width : X(i) + 8 * k;
            using var bg = new SolidBrush(Theme.Grid);
            g.FillRectangle(bg, tx, plot.Top, size.Width, size.Height + 2 * k);
            g.DrawString(text, small, ink, tx, plot.Top + k);
        }
    }
}
