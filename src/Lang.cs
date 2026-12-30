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
    /// <summary>In the order of the columns of Languages.txt, each in its own words. The last one is made up on the spot and has no column.</summary>
    public static readonly string[] Names = ["English", "Español", "Français", "Deutsch", "Português", "Русский", "中文", "日本語", "العربية", "\u28bf\u28f7\u28fb\u287e"];
    static readonly string[] Codes = ["en", "es", "fr", "de", "pt", "ru", "zh", "ja", "ar", "neuralese"];
    public const int Dotted = 9;
    static string Saved => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "PC Load Letter", "language.txt");

    public static int Now { get; private set; }
    public static string Code => Codes[Now];
    public static event Action? Changed;

    static readonly Dictionary<string, string[]> Exact = [];
    static readonly List<(Regex Fits, string Longest, string[] Texts)> Patterns = [];
    static readonly ConcurrentDictionary<string, string> Known = [];
    static readonly string[] Labels = ["CPU", "GPU", "Video memory", "Memory", "SSD", "3D", "Sensors", "Status"]; // what a line in the log is about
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
            if (texts.Length != Dotted) continue;
            if (!texts[0].Contains('{')) { Exact.TryAdd(texts[0], texts); continue; }
            var fixedParts = Regex.Split(texts[0], @"\{\d\}");
            Patterns.Add((new Regex("^" + Regex.Replace(Regex.Escape(texts[0]), @"\\\{(\d)}", "(?<a$1>.+?)") + "$", RegexOptions.CultureInvariant), fixedParts.MaxBy(p => p.Length)!, texts));
        }
        Patterns.Sort((a, b) => Regex.Replace(b.Texts[0], @"\{\d\}", "").Length - Regex.Replace(a.Texts[0], @"\{\d\}", "").Length); // the closest fit first
    }

    public static void Load()
    {
        try
        {
            var lines = File.ReadAllLines(Saved);
            if (lines.Length > 0 && Array.IndexOf(Codes, lines[0].Trim()) is >= 0 and var i) Now = i;
            _before = lines.Length > 1 ? Array.IndexOf(Codes, lines[1].Trim()) : -1;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
    }

    public static void Use(int language)
    {
        if (language < 0 || language >= Codes.Length) return;
        _before = -1; // the person's own choice stays, whatever the skin
        Set(language);
    }

    static int _before = -1; // the person's language while a skin has brought its own, or -1

    /// <summary>A skin was chosen. One that comes with its own words brings them; the next one without gives the old language back.</summary>
    public static void Follow(Skin skin)
    {
        if (skin.Words is { } own) { if (_before < 0) _before = Now; Set(own); }
        else if (_before >= 0) { int back = _before; _before = -1; Set(back); }
    }

    static void Set(int language)
    {
        bool same = language == Now;
        Now = language;
        Known.Clear();
        try { Directory.CreateDirectory(Path.GetDirectoryName(Saved)!); File.WriteAllText(Saved, _before < 0 ? Code : Code + "\n" + Codes[_before]); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { } // it still holds until the app closes
        if (!same) Changed?.Invoke();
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
        if (Now == Dotted) return Known[s] = Neural(s);
        return Known[s] = Find(s, Now, 0) ?? s;
    }

    // ---- Neuralese: what a neural network might write if it had to. Not a real language; every word always gets the same dots. ----

    static readonly Dictionary<string, string> Math1 = new()
    {
        ["stable"] = "\u2207=0", ["fail"] = "\u2207\u2192\u221e", ["heat"] = "\u2202T>0", ["hot"] = "\u2202T>0", ["throttled"] = "\u2202f<0", ["throttle"] = "\u2202f<0", ["limit"] = "lim", ["possible"] = "\u25c7",
        ["of"] = "\u2208", ["to"] = "\u2192", ["and"] = "\u2295", ["or"] = "\u2228", ["no"] = "\u00ac", ["not"] = "\u00ac", ["all"] = "\u2200", ["every"] = "\u2200", ["off"] = "\u2205", ["none"] = "\u2205", ["on"] = "\u2203", ["ok"] = "\u2261",
        ["errors"] = "\u0394", ["error"] = "\u0394", ["avg"] = "\u03bc", ["average"] = "\u03bc", ["lowest"] = "min", ["highest"] = "max", ["low"] = "min", ["high"] = "max", ["max"] = "\u221e", ["now"] = "t", ["is"] = "=", ["live"] = "\u2202t",
    };
    static string Neural(string s) => Names.Contains(s) || Skin.All.Any(k => k.Name == s) ? s : Regex.Replace(s, @"(?<![\w°.])(PC LOAD LETTER|GHz|MHz|GB|MB/s|MT/s|RPM|AM|PM|[A-Za-z]{2,})(?!\w)", m =>
    {
        var w = m.Value;
        if (w is "PC LOAD LETTER" or "GHz" or "MHz" or "GB" or "MB/s" or "MT/s" or "RPM" or "AM" or "PM") return w;
        var low = w.ToLowerInvariant();
        if (Math1.TryGetValue(low, out var known)) return known;
        uint h = 2166136261;
        foreach (var c in low) h = (h ^ c) * 16777619;
        var dots = new StringBuilder();
        for (int i = 0, n = Math.Clamp((low.Length + 1) / 2, 2, 5); i < n; i++) { h = (h ^ (h >> 13)) * 1540483477; dots.Append((char)(0x2800 + ((h >> 11 & 255) | (h >> 21 & 0x5b) | 0x12))); }
        return dots.ToString();
    });
    /// <summary>Text that needs the font with the dots and the signs of mathematics. Other languages only use an arrow now and then, which their own font has.</summary>
    static bool Dots(string s) { foreach (var c in s) if (c is >= '\u2800' and <= '\u28ff' || Now == Dotted && c is >= '\u2190' and <= '\u22ff' or '\u25c7') return true; return false; }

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
        if (Dots(s)) use = Get(DotFont, f, 0.95f);
        else if (Asian(s)) use = Get(s.Any(Kana) || Now == 7 && s != Names[6] ? "Yu Gothic UI" : "Microsoft YaHei UI", f, 0.95f);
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

#if !MAC
    const string DotFont = "PC Load Dots";
    static readonly System.Drawing.Text.PrivateFontCollection Own = Load("Dots.ttf", "DotsBold.ttf");
    static System.Drawing.Text.PrivateFontCollection Load(params string[] files)
    {
        var all = new System.Drawing.Text.PrivateFontCollection();
        foreach (var file in files)
        {
            using var s = typeof(Lang).Assembly.GetManifestResourceStream(file)!;
            var at = System.Runtime.InteropServices.Marshal.AllocHGlobal((int)s.Length); // stays: the font is read from here for as long as the app runs
            var b = new byte[s.Length];
            s.ReadExactly(b);
            System.Runtime.InteropServices.Marshal.Copy(b, 0, at, b.Length);
            all.AddMemoryFont(at, b.Length);
            uint count = 0;
            AddFontMemResourceEx(at, (uint)b.Length, 0, ref count); // Windows' own controls draw with GDI, which needs telling separately; this app only
        }
        return all;
    }

    [System.Runtime.InteropServices.DllImport("gdi32.dll")] static extern nint AddFontMemResourceEx(nint font, uint size, nint reserved, ref uint count);

    public static bool InDots => Now == Dotted;
    /// <summary>The dots, for one of Windows' own controls that otherwise has this font.</summary>
    public static Font ForControl(Font f) => Get(DotFont, f, 0.9f);
#endif

    static Font Get(string? family, Font f, float scale)
    {
        family ??= f.Name;
        lock (Fonts)
        {
            var key = (family, MathF.Round(f.Size * scale, 2), f.Style, f.Unit);
            if (!Fonts.TryGetValue(key, out var made)) Fonts[key] = made =
#if !MAC
                key.Item1 == DotFont && Own.Families is [var dots, ..] ? new Font(dots, key.Item2, key.Item3, key.Item4) :
#endif
                new Font(key.Item1, key.Item2, key.Item3, key.Item4);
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
