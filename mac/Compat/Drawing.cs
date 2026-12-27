// The part of System.Drawing this app uses, drawn by Skia. The dashboard and its skins were written for Windows' GDI+;
// with this they run unchanged, and look the same, on a Mac.
using SkiaSharp;

namespace System.Drawing
{
    using System.Drawing.Drawing2D;
    using System.Drawing.Text;

    public enum GraphicsUnit { Point, Pixel }
    [Flags] public enum FontStyle { Regular = 0, Bold = 1 }
    public enum StringAlignment { Near, Center, Far }
    public enum StringTrimming { None, EllipsisCharacter }
    [Flags] public enum StringFormatFlags { None = 0, NoWrap = 1, MeasureTrailingSpaces = 2, DirectionRightToLeft = 4 }

    static class Skia
    {
        public static SKColor Of(Color c) => new(c.R, c.G, c.B, c.A);
        public static SKRect Of(RectangleF r) => new(r.X, r.Y, r.Right, r.Bottom);
        public static SKPoint Of(PointF p) => new(p.X, p.Y);
    }

    public abstract class Brush : IDisposable
    {
        internal abstract void Set(SKPaint p);
        public virtual void Dispose() => GC.SuppressFinalize(this);
    }
    public sealed class SolidBrush(Color c) : Brush
    {
        public Color Color { get; set; } = c;
        internal override void Set(SKPaint p) => p.Color = Skia.Of(Color);
    }
    public static class Brushes { public static readonly Brush White = new SolidBrush(Color.White); }

    public sealed class Pen : IDisposable
    {
        readonly Brush _brush;
        public Pen(Color c, float width = 1) => (_brush, Width) = (new SolidBrush(c), width);
        public Pen(Brush b, float width = 1) => (_brush, Width) = (b, width);
        public float Width { get; set; }
        public LineCap StartCap { get; set; }
        public LineCap EndCap { get; set; }
        public LineJoin LineJoin { get; set; }
        public DashStyle DashStyle { get; set; }
        internal void Set(SKPaint p, float scale)
        {
            p.Style = SKPaintStyle.Stroke;
            p.StrokeWidth = Math.Max(Width, 1 / Math.Max(scale, 0.001f)); // GDI+ never draws a line thinner than a pixel
            p.StrokeCap = StartCap == LineCap.Round ? SKStrokeCap.Round : SKStrokeCap.Butt;
            p.StrokeJoin = LineJoin == LineJoin.Round ? SKStrokeJoin.Round : SKStrokeJoin.Miter;
            p.StrokeMiter = 10;
            if (DashStyle == DashStyle.Dash) p.PathEffect = SKPathEffect.CreateDash([p.StrokeWidth * 3, p.StrokeWidth], 0);
            _brush.Set(p);
        }
        public void Dispose() { }
    }

    /// <summary>Selawik stands in for Segoe UI, whose letters are exactly as wide. Both fonts are inside the app.</summary>
    public sealed class FontFamily(string name)
    {
        public string Name => name;
        static SKTypeface Load(string file) { using var s = typeof(FontFamily).Assembly.GetManifestResourceStream(file)!; return SKTypeface.FromStream(s); }
        static readonly SKTypeface Mono = Load("CascadiaMono-Regular.ttf"), MonoBold = Load("CascadiaMono-Bold.ttf"), Sans = Load("selawk.ttf"), SansBold = Load("selawkb.ttf"), SansSemi = Load("selawksb.ttf"), Dots = Load("Dots.ttf"), DotsBold = Load("DotsBold.ttf");
        static readonly SKTypeface? Japanese = SKFontManager.Default.MatchCharacter('ア');
        public static readonly FontFamily[] Families = [new("Cascadia Mono"), .. Japanese is null ? Array.Empty<FontFamily>() : [new("MS Gothic")]];
        internal static SKTypeface Get(string name, bool bold) => name switch
        {
            "Cascadia Mono" => bold ? MonoBold : Mono, "Segoe UI Semibold" => SansSemi, "MS Gothic" when Japanese != null => Japanese, _ => bold ? SansBold : Sans,
        };
        static readonly Dictionary<(int, bool, bool), SKTypeface?> Spare = [];
        /// <summary>A font of the system's for a character the app's own do not have.</summary>
        internal static SKTypeface? For(int character, bool bold, bool japanese)
        {
            if (character is >= 0x2190 and <= 0x22ff or >= 0x2800 and <= 0x28ff or 0x25c7) return bold ? DotsBold : Dots;
            lock (Spare)
                return Spare.TryGetValue((character, bold, japanese), out var t) ? t : Spare[(character, bold, japanese)] = SKFontManager.Default.MatchCharacter(null,
                    bold ? SKFontStyle.Bold : SKFontStyle.Normal, [character is >= 0x600 and <= 0x8ff ? "ar" : japanese ? "ja" : "zh-Hans"], character);
        }
    }

    public sealed class Font : IDisposable
    {
        readonly GraphicsUnit _unit;
        readonly SKTypeface _face;
        public float Size { get; }
        public string Name { get; }
        public FontStyle Style { get; }
        public GraphicsUnit Unit => _unit;
        public Font(string name, float size, FontStyle style = FontStyle.Regular, GraphicsUnit unit = GraphicsUnit.Point) => (_face, Size, _unit, Name, Style) = (FontFamily.Get(name, style.HasFlag(FontStyle.Bold)), size, unit, name, style);
        public Font(string name, float size, GraphicsUnit unit) : this(name, size, FontStyle.Regular, unit) { }

        internal SKFont Skia(float dpi) => Make(_face, dpi);
        SKFont Make(SKTypeface face, float dpi) => new(face, Pixels(dpi)) { Subpixel = true, Edging = SKFontEdging.Antialias, Hinting = SKFontHinting.None };
        internal float Pixels(float dpi) => _unit == GraphicsUnit.Pixel ? Size : Size * dpi / 72;

        /// <summary>The text cut into pieces that each have a font with their letters.</summary>
        internal IEnumerable<(string Text, SKFont Font)> Runs(string s, float dpi)
        {
            int from = 0;
            var now = _face;
            bool bold = Style.HasFlag(FontStyle.Bold) || Name.EndsWith("Semibold"), japanese = PCLoadMonitor.Lang.Now == 7 && s != "中文" || s.Any(c => c is >= '\u3040' and <= '\u30ff');
            for (int i = 0; i < s.Length;)
            {
                int c = char.IsSurrogatePair(s, i) ? char.ConvertToUtf32(s, i) : s[i], step = c > 0xffff ? 2 : 1;
                var face = c < 0x7f || c is not (>= 0x600 and <= 0x8ff) && _face.ContainsGlyph(c) ? _face : FontFamily.For(c, bold, japanese) ?? _face;
                if (face != now)
                {
                    if (i > from) yield return (s[from..i], Make(now, dpi));
                    (from, now) = (i, face);
                }
                i += step;
            }
            if (from < s.Length) yield return (s[from..], Make(now, dpi));
        }
        public void Dispose() { }
    }

    public sealed class StringFormat : IDisposable
    {
        public static readonly StringFormat GenericDefault = new();
        public static readonly StringFormat GenericTypographic = new() { Tight = true };
        public StringFormat(StringFormatFlags flags = 0) => FormatFlags = flags;
        public StringFormat(StringFormat from) => (Tight, FormatFlags, Alignment, LineAlignment, Trimming) = (from.Tight, from.FormatFlags, from.Alignment, from.LineAlignment, from.Trimming);
        internal bool Tight { get; init; } // without the sixth of an em GDI+ otherwise leaves at either end
        public StringFormatFlags FormatFlags { get; set; }
        public StringAlignment Alignment { get; set; }
        public StringAlignment LineAlignment { get; set; }
        public StringTrimming Trimming { get; set; }
        public void Dispose() { }
    }

    public abstract class Image : IDisposable
    {
        internal SKBitmap Pixels = null!;
        SKImage? _shot;
        internal SKImage Shot => _shot ??= SKImage.FromBitmap(Pixels);
        internal void Changed() { _shot?.Dispose(); _shot = null; }
        public int Width => Pixels.Width;
        public int Height => Pixels.Height;
        public Size Size => new(Width, Height);
        public static Image FromStream(Stream s) => new Bitmap(SKBitmap.Decode(s));
        public void Dispose() { Changed(); Pixels.Dispose(); }
    }
    public sealed class Bitmap : Image
    {
        public Bitmap(int w, int h) => Pixels = new SKBitmap(new SKImageInfo(w, h, SKImageInfo.PlatformColorType, SKAlphaType.Premul));
        public Bitmap(int w, int h, Imaging.PixelFormat _) : this(w, h) { }
        internal Bitmap(SKBitmap from) => Pixels = from;
    }

    public sealed class GraphicsState(int depth) { internal int Depth => depth; }

    public sealed class Graphics : IDisposable
    {
        readonly SKCanvas _c;
        readonly bool _own;
        /// <summary>Pixels to the inch, for fonts sized in points.</summary>
        public float Dpi { get; init; } = 96;
        internal Graphics(SKCanvas c, bool own = false) => (_c, _own) = (c, own);
        public static Graphics FromImage(Image i) { i.Changed(); return new(new SKCanvas(i.Pixels), true); }
        public void Dispose() { if (_own) { _c.Flush(); _c.Dispose(); } }

        public SmoothingMode SmoothingMode { get; set; }
        public TextRenderingHint TextRenderingHint { get; set; }
        public InterpolationMode InterpolationMode { get; set; }
        public CompositingMode CompositingMode { get; set; }

        float Scale { get { var m = _c.TotalMatrix; return MathF.Sqrt(m.ScaleX * m.ScaleX + m.SkewY * m.SkewY); } }
        SKPaint Paint(Brush b) { var p = new SKPaint { IsAntialias = SmoothingMode == SmoothingMode.AntiAlias, Style = SKPaintStyle.Fill }; b.Set(p); return p; }
        SKPaint Paint(Pen b) { var p = new SKPaint { IsAntialias = SmoothingMode == SmoothingMode.AntiAlias }; b.Set(p, Scale); return p; }

        // ---- where ----
        public Matrix Transform { get => new(_c.TotalMatrix); set => _c.SetMatrix(value.M); }
        public void ResetTransform() => _c.ResetMatrix();
        public void TranslateTransform(float x, float y) => _c.Translate(x, y);
        public void ScaleTransform(float x, float y) => _c.Scale(x, y);
        public void RotateTransform(float degrees) => _c.RotateDegrees(degrees);
        public GraphicsState Save() => new(_c.Save());
        public void Restore(GraphicsState s) => _c.RestoreToCount(s.Depth);
        public void SetClip(GraphicsPath p, CombineMode _) => _c.ClipPath(p.P, SKClipOperation.Intersect, true);
        public void SetClip(RectangleF r, CombineMode _ = CombineMode.Intersect) => _c.ClipRect(Skia.Of(r), SKClipOperation.Intersect, true);

        // ---- shapes ----
        public void Clear(Color c) => _c.Clear(Skia.Of(c));
        public void FillRectangle(Brush b, RectangleF r) => FillRectangle(b, r.X, r.Y, r.Width, r.Height);
        public void FillRectangle(Brush b, float x, float y, float w, float h) { using var p = Paint(b); _c.DrawRect(x, y, w, h, p); }
        public void DrawRectangle(Pen pen, float x, float y, float w, float h) { using var p = Paint(pen); _c.DrawRect(x, y, w, h, p); }
        public void FillEllipse(Brush b, RectangleF r) => FillEllipse(b, r.X, r.Y, r.Width, r.Height);
        public void FillEllipse(Brush b, float x, float y, float w, float h) { using var p = Paint(b); _c.DrawOval(SKRect.Create(x, y, w, h), p); }
        public void DrawEllipse(Pen pen, RectangleF r) => DrawEllipse(pen, r.X, r.Y, r.Width, r.Height);
        public void DrawEllipse(Pen pen, float x, float y, float w, float h) { using var p = Paint(pen); _c.DrawOval(SKRect.Create(x, y, w, h), p); }
        public void DrawArc(Pen pen, RectangleF r, float from, float sweep) => DrawArc(pen, r.X, r.Y, r.Width, r.Height, from, sweep);
        public void DrawArc(Pen pen, float x, float y, float w, float h, float from, float sweep) { using var p = Paint(pen); _c.DrawArc(SKRect.Create(x, y, w, h), from, sweep, false, p); }
        public void FillPie(Brush b, float x, float y, float w, float h, float from, float sweep) { using var p = Paint(b); _c.DrawArc(SKRect.Create(x, y, w, h), from, sweep, true, p); }
        public void DrawLine(Pen pen, PointF a, PointF b) => DrawLine(pen, a.X, a.Y, b.X, b.Y);
        public void DrawLine(Pen pen, float x1, float y1, float x2, float y2) { using var p = Paint(pen); _c.DrawLine(x1, y1, x2, y2, p); }
        public void DrawLines(Pen pen, PointF[] all) { using var path = new GraphicsPath(); path.AddLines(all); DrawPath(pen, path); }
        public void FillPolygon(Brush b, PointF[] all) { using var path = new GraphicsPath(); path.AddPolygon(all); FillPath(b, path); }
        public void DrawPolygon(Pen pen, PointF[] all) { using var path = new GraphicsPath(); path.AddPolygon(all); DrawPath(pen, path); }
        public void DrawCurve(Pen pen, PointF[] all, float tension = 0.5f) { using var path = new GraphicsPath(); path.AddCurve(all, tension); DrawPath(pen, path); }
        public void DrawBezier(Pen pen, float x1, float y1, float x2, float y2, float x3, float y3, float x4, float y4) => DrawBezier(pen, new(x1, y1), new(x2, y2), new(x3, y3), new(x4, y4));
        public void DrawBezier(Pen pen, PointF a, PointF b, PointF c, PointF d) { using var path = new GraphicsPath(); path.AddBezier(a, b, c, d); DrawPath(pen, path); }
        public void FillPath(Brush b, GraphicsPath path) { using var p = Paint(b); _c.DrawPath(path.P, p); }
        public void DrawPath(Pen pen, GraphicsPath path) { using var p = Paint(pen); _c.DrawPath(path.P, p); }

        SKPaint ForImage() => new()
        {
            FilterQuality = InterpolationMode == InterpolationMode.HighQualityBicubic ? SKFilterQuality.High : SKFilterQuality.Medium,
            BlendMode = CompositingMode == CompositingMode.SourceCopy ? SKBlendMode.Src : SKBlendMode.SrcOver, IsAntialias = true,
        };
        public void DrawImage(Image i, RectangleF to) { using var p = ForImage(); _c.DrawImage(i.Shot, Skia.Of(to), p); }
        public void DrawImage(Image i, Rectangle to, Rectangle from, GraphicsUnit _) { using var p = ForImage(); _c.DrawImage(i.Shot, Skia.Of(from), Skia.Of(to), p); }

        /// <summary>A finished picture straight from memory: rows of red, green, blue and alpha, one byte each.</summary>
        public unsafe void DrawPixels(ReadOnlySpan<byte> rgba, int size, RectangleF to)
        {
            using var i = SKImage.FromPixelCopy(new SKImageInfo(size, size, SKColorType.Rgba8888, SKAlphaType.Opaque), rgba);
            using var p = new SKPaint { FilterQuality = SKFilterQuality.Medium };
            _c.DrawImage(i, Skia.Of(to), p);
        }

        // ---- text ----
        static float Long(SKFont font, string s) { var glyphs = new ushort[font.CountGlyphs(s)]; font.GetGlyphs(s, glyphs); return font.MeasureText(glyphs); }
        float Across(string s, Font f) { if (PCLoadMonitor.Lang.Arabic(s)) return Joined.Lay(null, s, f, Dpi, 0, 0, null); float w = 0; foreach (var (text, font) in f.Runs(s, Dpi)) using (font) w += Long(font, text); return w; }
        (float Up, float Tall) Line(Font f) { using var font = f.Skia(Dpi); font.GetFontMetrics(out var m); return (-m.Ascent, -m.Ascent + m.Descent + m.Leading); }

        void Put(string s, Font f, SKPaint p, float x, float baseline)
        {
            if (PCLoadMonitor.Lang.Arabic(s)) { Joined.Lay(_c, s, f, Dpi, x, baseline, p); return; }
            foreach (var (text, font) in f.Runs(s, Dpi)) using (font) { _c.DrawText(text, x, baseline, font, p); x += Long(font, text); }
        }

        public void DrawString(string s, Font f, Brush b, float x, float y, StringFormat? how = null)
        {
            if (how is { } h && (h.Alignment != 0 || h.LineAlignment != 0)) { DrawString(s, f, b, new RectangleF(x, y, 0, 0), h); return; }
            using var p = Paint(b);
            p.IsAntialias = true;
            var (up, tall) = Line(f);
            if (how?.Tight != true) x += f.Pixels(Dpi) / 6;
            foreach (var line in s.Split('\n')) { Put(line.TrimEnd('\r'), f, p, x, y + up); y += tall; }
        }
        public void DrawString(string s, Font f, Brush b, PointF at, StringFormat? how = null) => DrawString(s, f, b, at.X, at.Y, how);

        public void DrawString(string s, Font f, Brush b, RectangleF r, StringFormat? how = null)
        {
            how ??= new StringFormat();
            using var p = Paint(b);
            p.IsAntialias = true;
            float pad = how.Tight ? 0 : f.Pixels(Dpi) / 6, room = r.Width - pad * 2;
            var lines = r.Width > 0 && !how.FormatFlags.HasFlag(StringFormatFlags.NoWrap) ? Wrap(s, f, room) : s.Split('\n').ToList();
            if (r.Width > 0 && how.Trimming == StringTrimming.EllipsisCharacter)
                for (int i = 0; i < lines.Count; i++) lines[i] = Trim(lines[i], f, room);
            var (up, tall) = Line(f);
            float y = how.LineAlignment switch { StringAlignment.Center => r.Y + (r.Height - tall * lines.Count) / 2, StringAlignment.Far => r.Bottom - tall * lines.Count, _ => r.Y };
            foreach (var line in lines)
            {
                if (r.Height > 0 && how.LineAlignment == 0 && y > r.Bottom) break;
                float x = how.Alignment switch { StringAlignment.Center => r.X + (r.Width - Across(line, f)) / 2, StringAlignment.Far => r.Right - pad - Across(line, f), _ => r.X + pad };
                Put(line, f, p, x, y + up);
                y += tall;
            }
        }

        string Trim(string s, Font f, float room)
        {
            if (Across(s, f) <= room) return s;
            int low = 0, high = s.Length;
            while (low < high) { int mid = (low + high + 1) / 2; if (Across(s[..mid] + "…", f) <= room) low = mid; else high = mid - 1; }
            return s[..low].TrimEnd() + "…";
        }

        List<string> Wrap(string s, Font f, float room)
        {
            var lines = new List<string>();
            foreach (var part in s.Split('\n'))
            {
                var line = "";
                foreach (var word in part.Split(' '))
                {
                    var longer = line == "" ? word : line + " " + word;
                    if (line != "" && Across(longer, f) > room) { lines.Add(line); line = word; } else line = longer;
                }
                lines.Add(line);
            }
            return lines;
        }

        public SizeF MeasureString(string s, Font f, float width = float.MaxValue, StringFormat? how = null)
        {
            float pad = how?.Tight == true ? 0 : f.Pixels(Dpi) / 6;
            bool wrap = width < 1e6f && how?.FormatFlags.HasFlag(StringFormatFlags.NoWrap) != true;
            var lines = wrap ? Wrap(s, f, width - pad * 2) : s.Split('\n').ToList();
            return new(lines.Max(l => Across(l, f)) + pad * 2, Line(f).Tall * lines.Count);
        }
    }
}

namespace System.Drawing.Imaging { public enum PixelFormat { Format32bppPArgb } }
namespace System.Drawing.Text { public enum TextRenderingHint { SystemDefault, AntiAlias, AntiAliasGridFit, ClearTypeGridFit } }

namespace System.Drawing.Drawing2D
{
    public enum SmoothingMode { None, AntiAlias }
    public enum InterpolationMode { Default, HighQualityBicubic }
    public enum CompositingMode { SourceOver, SourceCopy }
    public enum CombineMode { Replace, Intersect }
    public enum LineCap { Flat, Round }
    public enum LineJoin { Miter, Round }
    public enum DashStyle { Solid, Dash }

    public sealed class Matrix : IDisposable
    {
        internal SKMatrix M;
        public Matrix() => M = SKMatrix.Identity;
        public Matrix(float a, float b, float c, float d, float x, float y) => M = new(a, c, x, b, d, y, 0, 0, 1);
        internal Matrix(SKMatrix m) => M = m;
        public float[] Elements => [M.ScaleX, M.SkewY, M.SkewX, M.ScaleY, M.TransX, M.TransY];
        public void Dispose() { }
    }

    public sealed class GraphicsPath : IDisposable
    {
        internal readonly SKPath P = new() { FillType = SKPathFillType.EvenOdd };
        bool _open;
        void To(PointF p) { if (_open) P.LineTo(p.X, p.Y); else { P.MoveTo(p.X, p.Y); _open = true; } }
        public void AddRectangle(RectangleF r) { P.AddRect(Skia.Of(r)); _open = false; }
        public void AddEllipse(RectangleF r) { P.AddOval(Skia.Of(r)); _open = false; }
        public void AddEllipse(float x, float y, float w, float h) => AddEllipse(new RectangleF(x, y, w, h));
        public void AddArc(float x, float y, float w, float h, float from, float sweep) { P.ArcTo(SKRect.Create(x, y, w, h), from, sweep, !_open); _open = true; }
        public void AddArc(RectangleF r, float from, float sweep) => AddArc(r.X, r.Y, r.Width, r.Height, from, sweep);
        public void AddLine(float x1, float y1, float x2, float y2) { To(new(x1, y1)); To(new(x2, y2)); }
        public void AddLine(PointF a, PointF b) { To(a); To(b); }
        public void AddLines(PointF[] all) { foreach (var p in all) To(p); }
        public void AddPolygon(PointF[] all) { P.AddPoly([.. all.Select(Skia.Of)], true); _open = false; }
        public void AddBezier(PointF a, PointF b, PointF c, PointF d) { To(a); P.CubicTo(Skia.Of(b), Skia.Of(c), Skia.Of(d)); }
        public void AddBezier(float x1, float y1, float x2, float y2, float x3, float y3, float x4, float y4) => AddBezier(new(x1, y1), new(x2, y2), new(x3, y3), new(x4, y4));
        public void AddPath(GraphicsPath p, bool connect) { P.AddPath(p.P); _open = false; }
        public void StartFigure() => _open = false;
        public void CloseFigure() { P.Close(); _open = false; }
        public void Transform(Matrix m) => P.Transform(m.M);
        public object Clone() { var c = new GraphicsPath(); c.P.AddPath(P); c.P.FillType = P.FillType; c._open = _open; return c; }

        /// <summary>A smooth line through every point (a cardinal spline, as GDI+ draws it).</summary>
        public void AddCurve(PointF[] p, float tension = 0.5f)
        {
            To(p[0]);
            for (int i = 0; i < p.Length - 1; i++) Piece(p[Math.Max(i - 1, 0)], p[i], p[i + 1], p[Math.Min(i + 2, p.Length - 1)], tension);
        }
        public void AddClosedCurve(PointF[] p, float tension = 0.5f)
        {
            int n = p.Length;
            P.MoveTo(Skia.Of(p[0]));
            for (int i = 0; i < n; i++) Piece(p[(i + n - 1) % n], p[i], p[(i + 1) % n], p[(i + 2) % n], tension);
            P.Close();
            _open = false;
        }
        void Piece(PointF a, PointF b, PointF c, PointF d, float t) =>
            P.CubicTo(b.X + t / 3 * (c.X - a.X) * 1f, b.Y + t / 3 * (c.Y - a.Y), c.X - t / 3 * (d.X - b.X), c.Y - t / 3 * (d.Y - b.Y), c.X, c.Y);
        public void Dispose() => P.Dispose();
    }

    public sealed class LinearGradientBrush(RectangleF r, Color from, Color to, float angle) : Brush
    {
        internal override void Set(SKPaint p)
        {
            // Along the angle, from the corner it reaches first to the one it reaches last
            float a = angle * MathF.PI / 180, x = MathF.Cos(a), y = MathF.Sin(a), half = (MathF.Abs(r.Width * x) + MathF.Abs(r.Height * y)) / 2;
            float cx = r.X + r.Width / 2, cy = r.Y + r.Height / 2;
            p.Color = SKColors.White;
            p.Shader = SKShader.CreateLinearGradient(new(cx - x * half, cy - y * half), new(cx + x * half, cy + y * half), [Skia.Of(from), Skia.Of(to)], SKShaderTileMode.Clamp);
        }
    }

    /// <summary>Only for round paths, which is all the skins use it for.</summary>
    public sealed class PathGradientBrush(GraphicsPath path) : Brush
    {
        readonly SKRect _r = path.P.Bounds;
        public Color CenterColor { get; set; }
        public Color[] SurroundColors { get; set; } = [];
        internal override void Set(SKPaint p)
        {
            p.Color = SKColors.White;
            p.Shader = SKShader.CreateRadialGradient(new(0, 0), 1, [Skia.Of(CenterColor), Skia.Of(SurroundColors[0])], [0, 1], SKShaderTileMode.Clamp,
                SKMatrix.CreateScale(_r.Width / 2, _r.Height / 2).PostConcat(SKMatrix.CreateTranslation(_r.MidX, _r.MidY)));
        }
    }
}
