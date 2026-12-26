using HarfBuzzSharp;
using SkiaSharp;

namespace System.Drawing
{
    /// <summary>Arabic: letters take the shape their neighbours ask for, and lines run from right to left with numbers and Latin words left to right.</summary>
    static class Joined
    {
        static readonly Dictionary<SKTypeface, HarfBuzzSharp.Font?> Shapers = [];
        const int Units = 2048;

        static HarfBuzzSharp.Font? Shaper(SKTypeface face)
        {
            lock (Shapers)
            {
                if (Shapers.TryGetValue(face, out var made)) return made;
                HarfBuzzSharp.Font? font = null;
                try
                {
                    var of = new Face((_, tag) => face.TryGetTableData((uint)tag, out var data) ? Keep(data) : Blob.Empty) { UnitsPerEm = face.UnitsPerEm };
                    font = new HarfBuzzSharp.Font(of);
                    font.SetScale(Units, Units);
                    font.SetFunctionsOpenType();
                }
                catch (Exception e) when (e is ArgumentException or InvalidOperationException) { } // drawn unshaped then
                return Shapers[face] = font;
            }
        }

        static Blob Keep(byte[] data)
        {
            var memory = Runtime.InteropServices.Marshal.AllocCoTaskMem(data.Length); // for as long as the app runs, like the font
            Runtime.InteropServices.Marshal.Copy(data, 0, memory, data.Length);
            return new Blob(memory, data.Length, MemoryMode.ReadOnly, () => Runtime.InteropServices.Marshal.FreeCoTaskMem(memory));
        }

        static bool Right(char c) => c is >= '\u0590' and <= '\u08ff' and not (>= '\u0660' and <= '\u0669') or '\u200f';
        static bool Left(char c) => char.IsLetterOrDigit(c) && !Right(c);

        /// <summary>The pieces of a line in the order they stand, from left to right.</summary>
        internal static List<(string Text, bool Right)> Order(string s)
        {
            var right = new bool[s.Length];
            for (int i = 0; i < s.Length;)
            {
                if (Right(s[i])) { right[i++] = true; continue; }
                if (Left(s[i])) { i++; continue; }
                int end = i;
                while (end < s.Length && !Right(s[end]) && !Left(s[end])) end++;
                // Signs between numbers and Latin words stay with them; so do units and signs that touch a number
                bool inside = i > 0 && !right[i - 1] && end < s.Length && Left(s[end]);
                for (int k = i; k < end; k++) right[k] = !inside;
                if (!inside)
                {
                    for (int k = i; k < end && k > 0 && !right[k - 1] && s[k] is '%' or '°'; k++) right[k] = false;
                    for (int k = end - 1; k >= i && end < s.Length && Left(s[end]) && s[k] is '$' or '-' or '#' && (k == end - 1 || !right[k + 1]); k--) right[k] = false;
                }
                i = end;
            }
            var pieces = new List<(string, bool)>();
            for (int i = 0, from = 0; i < s.Length; i++)
                if (i + 1 == s.Length || right[i + 1] != right[from]) { pieces.Insert(0, (s[from..(i + 1)], right[from])); from = i + 1; }
            return pieces;
        }

        /// <summary>Draws a line, or only measures it without a canvas. Returns its width.</summary>
        internal static float Lay(SKCanvas? canvas, string s, Font f, float dpi, float x, float baseline, SKPaint? paint)
        {
            float start = x;
            foreach (var (piece, right) in Order(s))
            {
                var runs = f.Runs(piece, dpi).ToList();
                if (right) runs.Reverse();
                foreach (var (text, font) in runs)
                    using (font)
                    {
                        ushort[] glyphs;
                        SKPoint[] at;
                        if (Shaper(font.Typeface) is { } shaper)
                        {
                            using var buffer = new HarfBuzzSharp.Buffer();
                            buffer.AddUtf16(text);
                            buffer.GuessSegmentProperties();
                            buffer.Direction = right ? Direction.RightToLeft : Direction.LeftToRight;
                            shaper.Shape(buffer);
                            var (info, place) = (buffer.GlyphInfos, buffer.GlyphPositions);
                            float k = font.Size / Units;
                            (glyphs, at) = (new ushort[info.Length], new SKPoint[info.Length]);
                            for (int i = 0; i < info.Length; i++)
                            {
                                glyphs[i] = (ushort)info[i].Codepoint;
                                at[i] = new(x + place[i].XOffset * k, baseline - place[i].YOffset * k);
                                x += place[i].XAdvance * k;
                            }
                        }
                        else
                        {
                            glyphs = new ushort[font.CountGlyphs(text)];
                            font.GetGlyphs(text, glyphs);
                            at = new SKPoint[glyphs.Length];
                            font.GetGlyphPositions(glyphs, at, new SKPoint(x, baseline));
                            x += font.MeasureText(glyphs);
                        }
                        if (canvas is null || glyphs.Length == 0) continue;
                        using var builder = new SKTextBlobBuilder();
                        builder.AddPositionedRun(glyphs, font, at);
                        using var blob = builder.Build();
                        if (blob != null) canvas.DrawText(blob, 0, 0, paint);
                    }
            }
            return x - start;
        }
    }
}
