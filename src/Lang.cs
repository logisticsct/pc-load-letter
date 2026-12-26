using System.Collections.Concurrent;
using System.Text;
using System.Text.RegularExpressions;

namespace PCLoadMonitor;

/// <summary>
/// The language of everything on screen. The code is written in English; text is translated as it is drawn, from Languages.txt.
/// Saved logs and exported specs stay in English, so that anyone can be helped with them.
/// </summary>
public static class Lang
{
    /// <summary>In the order of the columns of Languages.txt, each in its own words.</summary>
    public static readonly string[] Names = ["English", "Español", "Français", "Deutsch", "Português", "Русский", "中文", "日本語", "العربية"];
    static readonly string[] Codes = ["en", "es", "fr", "de", "pt", "ru", "zh", "ja", "ar"];
    static string Saved => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "PC Load Letter", "language.txt");

    public static int Now { get; private set; }
    public static string Code => Codes[Now];
    public static event Action? Changed;

    static readonly Dictionary<string, string[]> Exact = [];
    static readonly List<(Regex Fits, string Longest, string[] Texts)> Patterns = [];
    static readonly ConcurrentDictionary<string, string> Known = [];
    static readonly string[] Labels = ["CPU", "Memory", "SSD", "3D", "Sensors", "Status"]; // what a line in the log is about
#if LANGCHECK
    public static readonly ConcurrentDictionary<string, bool> Missing = [];
#endif

#if LANGCHECK
    static System.Threading.Timer? Writer;
#endif
    static Lang()
    {
#if LANGCHECK
        if (Environment.GetEnvironmentVariable("LANG_OUT") is { } to)
            Writer = new System.Threading.Timer(_ => { try { File.WriteAllLines(to, Missing.Keys.Order()); } catch (IOException) { } }, null, 1000, 1000);
#endif
        using var file = new StreamReader(typeof(Lang).Assembly.GetManifestResourceStream("Languages.txt")!, Encoding.UTF8);
        while (file.ReadLine() is { } line)
        {
            if (line == "" || line[0] == '#') continue;
            var texts = line.Split('|');
            if (texts.Length != Names.Length) continue;
            if (!texts[0].Contains('{')) { Exact.TryAdd(texts[0], texts); continue; }
            var fixedParts = Regex.Split(texts[0], @"\{\d\}");
            Patterns.Add((new Regex("^" + Regex.Replace(Regex.Escape(texts[0]), @"\\\{(\d)}", "(?<a$1>.+?)") + "$", RegexOptions.CultureInvariant), fixedParts.MaxBy(p => p.Length)!, texts));
        }
        Patterns.Sort((a, b) => Regex.Replace(b.Texts[0], @"\{\d\}", "").Length - Regex.Replace(a.Texts[0], @"\{\d\}", "").Length); // the closest fit first
    }

    public static void Load()
    {
        try { if (Array.IndexOf(Codes, File.ReadAllText(Saved).Trim()) is >= 0 and var i) Now = i; }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
    }

    public static void Use(int language)
    {
        if (language == Now || language < 0 || language >= Codes.Length) return;
        Now = language;
        Known.Clear();
        try { Directory.CreateDirectory(Path.GetDirectoryName(Saved)!); File.WriteAllText(Saved, Code); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { } // it still holds until the app closes
        Changed?.Invoke();
    }

    /// <summary>The text in the chosen language, or as it is if there is no translation for it.</summary>
    public static string T(string s)
    {
#if LANGCHECK
        if (s.Length > 1 && Find(s, 1, 0) is null && Regex.IsMatch(s, "[A-Za-z]{3}")) Missing.TryAdd(s, true);
#endif
        if (Now == 0 || s.Length < 2) return s;
        if (Known.TryGetValue(s, out var t)) return t;
        if (Known.Count > 4000) Known.Clear();
        return Known[s] = Find(s, Now, 0) ?? s;
    }

    static string? Find(string s, int to, int depth)
    {
        if (Exact.TryGetValue(s, out var texts)) return texts[to];
        if (s.Length < 2 || depth > 3) return null;
        if (s[0] == ' ' && s.TrimStart() is { Length: > 1 } rest) return Find(rest, to, depth + 1) is { } found ? s[..^rest.Length] + found : null;
        foreach (var label in Labels)
            if (s.StartsWith(label + ": ", StringComparison.Ordinal))
                return (Exact.TryGetValue(label, out var of) ? of[to] : label) + ": " + (Find(s[(label.Length + 2)..], to, depth + 1) ?? s[(label.Length + 2)..]);
        foreach (var (fits, longest, all) in Patterns)
        {
            if (!s.Contains(longest, StringComparison.Ordinal) || fits.Match(s) is not { Success: true } m) continue;
            return Regex.Replace(all[to], @"\{(\d)\}", h => { var a = m.Groups["a" + h.Groups[1].Value].Value; return Find(a, to, depth + 1) ?? a; });
        }
        return null;
    }

    public static bool Arabic(string s) { foreach (var c in s) if (c is >= '\u0590' and <= '\u08ff') return true; return false; }
    static bool Kana(char c) => c is >= '\u3040' and <= '\u30ff';
    static bool Asian(string s) { foreach (var c in s) if (c is >= '\u2e80' and <= '\u9fff' or >= '\uff00' and <= '\uffef') return true; return false; }

    /// <summary>The letters of a drawer's tab spread out, except in scripts where that would break words.</summary>
    public static string Apart(string s) { s = T(s); return Arabic(s) || Asian(s) ? s : string.Join(' ', s.ToCharArray()); }

    // ---- drawing ----

    static readonly Dictionary<(string, float, FontStyle, GraphicsUnit), Font> Fonts = [];

    /// <summary>A font that has the letters of this text, no wider than the room there is for it.</summary>
    static Font Pick(Graphics g, string s, Font f, float room)
    {
        var use = f;
#if !MAC // on a Mac the stand-in for Graphics chooses fonts by itself
        if (Asian(s)) use = Get(s.Any(Kana) || Now == 7 && s != Names[6] ? "Yu Gothic UI" : "Microsoft YaHei UI", f, 0.95f);
        else if (Arabic(s))
#if LANGCHECK
            use = Get("DejaVu Sans", f, 0.9f); // where the test runs there is no Segoe UI
#else
            use = Get("Segoe UI", f, 1.05f);
#endif
#endif
        if (room <= 0) return use;
        float w = g.MeasureString(s, use, 4000, Tight).Width;
        return w <= room ? use : Get(null, use, Math.Max(0.6f, MathF.Floor(room / w * 40) / 40));
    }

    static Font Get(string? family, Font f, float scale)
    {
        family ??= f.Name;
        lock (Fonts)
        {
            var key = (family, MathF.Round(f.Size * scale, 2), f.Style, f.Unit);
            if (!Fonts.TryGetValue(key, out var made)) Fonts[key] = made = new Font(key.Item1, key.Item2, key.Item3, key.Item4);
            return made;
        }
    }

    static readonly StringFormat Tight = new(StringFormat.GenericTypographic) { FormatFlags = StringFormatFlags.MeasureTrailingSpaces | StringFormatFlags.NoWrap };

    /// <summary>How far down to move text in one font to stand on the same line as text in the other.</summary>
    static float Drop(Font from, Font to)
    {
#if MAC
        return (from.Size - to.Size) * 0.9f;
#else
        static float Up(Font f) => f.Size * f.FontFamily.GetCellAscent(f.Style) / f.FontFamily.GetEmHeight(f.Style);
        return from.Unit == GraphicsUnit.Pixel ? Up(from) - Up(to) : 0;
#endif
    }

    /// <summary>Draws the text in the chosen language, made smaller if it is wider than the room given.</summary>
    public static void Put(Graphics g, string text, Font f, Brush b, float x, float y, StringFormat? how = null, float room = 0)
    {
        var s = T(text);
        var font = Pick(g, s, f, room);
        if (font != f) y += Drop(f, font);
#if !MAC
        if (Arabic(s))
        {
            float w = g.MeasureString(s, font, 4000, how ?? StringFormat.GenericDefault).Width;
            if (how?.Alignment == StringAlignment.Center) x -= w / 2;
            if (how?.LineAlignment == StringAlignment.Center) y -= font.GetHeight(g) / 2;
            using var rtl = new StringFormat(StringFormat.GenericTypographic) { Alignment = StringAlignment.Center, FormatFlags = StringFormatFlags.NoWrap | StringFormatFlags.DirectionRightToLeft };
            g.DrawString(s, font, b, new RectangleF(x - 40, y, w + 80, font.Size * 3), rtl);
            return;
        }
#endif
        g.DrawString(s, font, b, x, y, how ?? StringFormat.GenericDefault);
    }

    public static void Put(Graphics g, string text, Font f, Brush b, RectangleF r, StringFormat? how = null)
    {
        var s = T(text);
        bool oneLine = how?.FormatFlags.HasFlag(StringFormatFlags.NoWrap) == true;
        var font = Pick(g, s, f, oneLine && how!.Alignment == StringAlignment.Center && r.Width > 0 ? r.Width - 6 : 0);
        if (how?.LineAlignment != StringAlignment.Center && font != f) r.Offset(0, Drop(f, font));
#if !MAC
        if (Arabic(s))
        {
            using var rtl = new StringFormat(how ?? StringFormat.GenericDefault);
            rtl.FormatFlags |= StringFormatFlags.DirectionRightToLeft;
            // The cards keep their left-to-right order, so a single line starts at the left like the text around it
            float w = oneLine && rtl.Alignment == StringAlignment.Near ? g.MeasureString(s, font, 4000, Tight).Width : 0;
            if (w > 0 && w <= r.Width) { rtl.Alignment = StringAlignment.Center; r = new RectangleF(r.X - 20, r.Y, w + 40, r.Height); }
            g.DrawString(s, font, b, r, rtl);
            return;
        }
#endif
        g.DrawString(s, font, b, r, how ?? StringFormat.GenericDefault);
    }

    /// <summary>The size of the text once translated.</summary>
    public static SizeF Size(Graphics g, string text, Font f, float width, StringFormat? how = null)
    {
        var s = T(text);
        return g.MeasureString(s, Pick(g, s, f, 0), (int)width, how ?? StringFormat.GenericDefault);
    }
}
