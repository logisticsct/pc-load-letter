using System.Drawing.Drawing2D;

namespace PCLoadMonitor;

/// <summary>
/// One look for the whole app: the dashboard, the settings window and the 3D test. To add a skin, add an entry to All.
/// Good, Amber and Hot carry meaning (fine, warning, error), so every skin keeps them green, amber and red.
/// </summary>
public sealed record Skin(string Name, bool Dark)
{
    public required Color Page { get; init; }
    public required Color Surface { get; init; }
    public required Color CardTop { get; init; }
    public required Color Raised { get; init; }
    public required Color Track { get; init; }
    public required Color Grid { get; init; }
    public required Color Edge { get; init; }
    public required Color Ink { get; init; }
    public required Color Muted { get; init; }
    public required Color Faint { get; init; }
    /// <summary>Selected choices, the clock and other highlights.</summary>
    public required Color Accent { get; init; }
    public required Color Button { get; init; }
    public required Color Good { get; init; }
    public required Color Amber { get; init; }
    public required Color Hot { get; init; }
    public required Color Info { get; init; }
    public required Color Tag { get; init; }
    public required Color Meter { get; init; }
    public required Color LineA { get; init; }
    public required Color LineB { get; init; }
    /// <summary>Colour of the glowing floor in the 3D test.</summary>
    public required Color Glow { get; init; }
    public float Corner { get; init; } = 14;
    public bool Festive { get; init; }
    /// <summary>The 3D printer turns black and prints in glowing green.</summary>
    public bool Hacker { get; init; }
    public bool Neural { get; init; }
    /// <summary>The language this skin comes with, by its place in Lang.Names. Most have none and leave the words alone.</summary>
    public int? Words { get; init; }
    /// <summary>The printer turns black, with ink that glows in the colour of Glow.</summary>
    public bool Black { get; init; }
    /// <summary>Raccoons take the printer's place, in 3D and in the pictures.</summary>
    public bool Raccoon { get; init; }
    /// <summary>Louie the Doberman takes the printer's place, in 3D and in the pictures.</summary>
    public bool Louie { get; init; }
    /// <summary>Pepe at the pyramids takes the printer's place in 3D.</summary>
    public bool Pepe { get; init; }
    /// <summary>The Soyjak with the pacifier takes the printer's place in 3D.</summary>
    public bool Soyjak { get; init; }
    /// <summary>Looks like a program from 1998: square, raised edges, sunken boxes, and headings on a blue bar.</summary>
    public bool Retro { get; init; }
    /// <summary>The font of the dashboard, when it is not the usual one.</summary>
    public string? Font { get; init; }
    /// <summary>Room kept free along the bottom of the dashboard, for a line of news.</summary>
    public float Ticker { get; init; }
    /// <summary>Drawn on the START button, in place of its plain colour.</summary>
    public Action<Graphics, RectangleF>? Go { get; init; }
    /// <summary>Every word in bold.</summary>
    public bool Bold { get; init; }
    /// <summary>How thick the outlines are.</summary>
    public float Line { get; init; } = 1;
    /// <summary>The picture that stands for the app in this skin, instead of the printer.</summary>
    public string? Mascot { get; init; }
    /// <summary>Draws Trim over the card's edge instead of inside it.</summary>
    public bool Outside { get; init; }
    /// <summary>How solid the cards are, 0 to 255; less lets the backdrop show through.</summary>
    public int Solid { get; init; } = 255;
    /// <summary>What the status pill says before the first test.</summary>
    public string Greeting { get; init; } = "Ready. Nothing is running";
    /// <summary>Colours for the top bar, when it differs from the rest.</summary>
    public Skin? Bar { get; init; }
    /// <summary>Drawn on the empty page, under the cards.</summary>
    public Action<Graphics, float, float>? Backdrop { get; init; }
    /// <summary>Drawn on every card, before its contents.</summary>
    public Action<Graphics, RectangleF>? Trim { get; init; }
    /// <summary>Drawn last, over everything.</summary>
    public Action<Graphics, float, float>? Finish { get; init; }

    /// <summary>Drawn about 15 times a second in each narrow lane above the lower cards: the lane and its number.</summary>
    public Action<Graphics, RectangleF, int>? Chase { get; init; }

    static Color Hex(int rgb) => Color.FromArgb(255, Color.FromArgb(rgb));

    static readonly Skin Graphite = new("Graphite", true) // agentglass's Graphite theme (MIT)
    {
        Page = Hex(0x1e1e1e), Surface = Hex(0x262626), CardTop = Hex(0x313131), Raised = Hex(0x2e2e2e), Track = Hex(0x404040), Grid = Hex(0x383840), Edge = Hex(0x43434b),
        Ink = Hex(0xfafafa), Muted = Hex(0xa1a1a1), Faint = Hex(0x808080), Accent = Hex(0x86efac), Button = Hex(0x86efac),
        Good = Hex(0x86efac), Amber = Hex(0xfbbf24), Hot = Hex(0xff6568), Info = Hex(0x60a5fa), Tag = Hex(0x2b3748), Meter = Hex(0xe5e5e5),
        LineA = Hex(0x4f8fe0), LineB = Hex(0x3fa86a), Glow = Color.FromArgb(51, 217, 107),
    };

    static readonly Skin Ember = new("Dark Mode", true) // black with orange; warnings are yellow here, so that they stand apart from it
    {
        Page = Hex(0x000000), Surface = Hex(0x000000), CardTop = Hex(0x000000), Raised = Hex(0x141414), Track = Hex(0x2a2a2a), Grid = Hex(0x202020), Edge = Hex(0x343434),
        Ink = Hex(0xf7f7f7), Muted = Hex(0xadadb2), Faint = Hex(0x87878d), Accent = Hex(0xff8a1f), Button = Hex(0xff7a00),
        Good = Hex(0x4ade80), Amber = Hex(0xffe04a), Hot = Hex(0xff4d5e), Info = Hex(0xffa552), Tag = Hex(0x3a2008), Meter = Hex(0xff7a00),
        LineA = Hex(0xff8a1f), LineB = Hex(0xd4d4d8), Glow = Color.FromArgb(255, 52, 0), Corner = 10, Black = true, // the brightness of the 3D scene turns this red into orange
        Backdrop = (_, _, _) => { }, // nothing but black
        Trim = (g, r) =>
        {
            var line = new RectangleF(r.X, r.Y, r.Width * 0.45f, 2); // an ember along the top edge that fades out
            using var b = new LinearGradientBrush(new RectangleF(line.X - 1, line.Y, line.Width + 2, 2), Hex(0xff7a00), Color.FromArgb(0, 0xff, 0x7a, 0x00), 0f);
            g.FillRectangle(b, line);
        },
    };

    static readonly Skin Neuralese = new("Neuralese", true)
    {
        Page = Hex(0x03070d), Surface = Hex(0x08121c), CardTop = Hex(0x0d1c2a), Raised = Hex(0x10222f), Track = Hex(0x1c3444), Grid = Hex(0x142834), Edge = Hex(0x23485a),
        Ink = Hex(0xeafcff), Muted = Hex(0x8fb9c6), Faint = Hex(0x6a93a2), Accent = Hex(0x4de8ff), Button = Hex(0xff4fa3),
        Good = Hex(0x3df2b4), Amber = Hex(0xffc44d), Hot = Hex(0xff5468), Info = Hex(0xff7fc0), Tag = Hex(0x3a1530), Meter = Hex(0x4de8ff),
        LineA = Hex(0x4de8ff), LineB = Hex(0xff7fc0), Glow = Color.FromArgb(0, 190, 255), Corner = 16, Black = true, Neural = true, Words = Lang.Dotted, Solid = 224,
        Backdrop = (g, w, h) =>
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            var rnd = new Random(7); int layers = 9, per = 8;
            PointF At(int l, int i) => new(w * (l + 0.5f) / layers + 26 * MathF.Sin(l * 5 + i * 3), h * (i + 0.5f) / per + 22 * MathF.Cos(l * 3 + i * 7));
            for (int l = 0; l + 1 < layers; l++) for (int i = 0; i < per; i++) for (int k = 0; k < per; k++)
            {
                double v = rnd.NextDouble(); if (v < 0.35) continue;
                using var p = new Pen(Color.FromArgb((int)(18 + 120 * Math.Pow(v, 6)), v > 0.93 ? Hex(0xff4fa3) : Hex(0x4de8ff)), v > 0.93 ? 2f : 1f);
                g.DrawLine(p, At(l, i), At(l + 1, k));
            }
            for (int l = 0; l < layers; l++) for (int i = 0; i < per; i++)
            {
                var c = At(l, i); bool hot = rnd.NextDouble() > 0.7; Halo(g, c.X, c.Y, hot ? 60 : 34, Color.FromArgb(hot ? 120 : 70, hot ? Hex(0xff4fa3) : Hex(0x4de8ff)));
                using var b = new SolidBrush(hot ? Hex(0xff9fcd) : Hex(0xa8f4ff)); g.FillEllipse(b, c.X - 4, c.Y - 4, 8, 8);
            }
        },
    };

    static readonly Skin Purple = new("Original Purple", true) // the app's first dashboard, after agentglass (MIT)
    {
        Page = Hex(0x07060d), Surface = Hex(0x110e1f), CardTop = Hex(0x1a1530), Raised = Hex(0x1d1833), Track = Hex(0x2f2850), Grid = Hex(0x262040), Edge = Hex(0x3c3363),
        Ink = Hex(0xf3f0ff), Muted = Hex(0xa39dbd), Faint = Hex(0x857ea3), Accent = Hex(0xa78bfa), Button = Hex(0x6d4bd8),
        Good = Hex(0x34d399), Amber = Hex(0xfbbf24), Hot = Hex(0xfb7185), Info = Hex(0xa78bfa), Tag = Hex(0x2a2150), Meter = Hex(0xa78bfa),
        LineA = Hex(0x9270f0), LineB = Hex(0x1fa97a), Glow = Color.FromArgb(120, 70, 255),
        Backdrop = (g, w, h) => { Halo(g, w * 0.12f, h * 0.15f, 520, Color.FromArgb(70, 0x6d, 0x4b, 0xd8)); Halo(g, w * 0.9f, h * 0.85f, 560, Color.FromArgb(55, 0x6d, 0x4b, 0xd8)); },
    };

    static readonly Color[] Inks = [Hex(0x00a3e0), Hex(0xe5007e), Hex(0xffd100), Hex(0x15191e)];

    static readonly Skin Inkjet = new("HP Inkjet", false) // white plastic, paper cards, a black control panel and the four inks
    {
        Page = Hex(0xdde1e5), Surface = Hex(0xf7f8f9), CardTop = Hex(0xffffff), Raised = Hex(0xe9edf1), Track = Hex(0xcfd6dd), Grid = Hex(0xdde2e7), Edge = Hex(0xb9c1c9),
        Ink = Hex(0x15191e), Muted = Hex(0x4a535e), Faint = Hex(0x656e79), Accent = Hex(0x00639a), Button = Hex(0x0078b8),
        Good = Hex(0x0b7a3b), Amber = Hex(0x945600), Hot = Hex(0xc8102e), Info = Hex(0x00639a), Tag = Hex(0xd9ecf7), Meter = Hex(0x0096d6),
        LineA = Hex(0x0078b8), LineB = Hex(0xc2006b), Glow = Color.FromArgb(0, 130, 235), Corner = 5,
        Bar = Graphite with { Accent = Hex(0x5cc8f5), Good = Hex(0x5cc8f5), Muted = Hex(0xb4bcc4), Page = Hex(0x14171a) },
        Backdrop = (g, w, h) =>
        {
            using var plastic = new LinearGradientBrush(new RectangleF(0, -1, w, h + 2), Hex(0xf0f2f4), Hex(0xcbd1d6), 90f);
            g.FillRectangle(plastic, 0, 0, w, h);
            using var panel = new LinearGradientBrush(new RectangleF(0, -1, w, 35), Hex(0x2b3035), Hex(0x0e1012), 90f);
            g.FillRectangle(panel, 0, 0, w, 33);
        },
        Trim = (g, r) =>
        {
            for (int i = 0; i < 4; i++) // a print-head test strip along the top of each sheet
                using (var b = new SolidBrush(Inks[i])) g.FillRectangle(b, r.X + r.Width * i / 4, r.Y, r.Width / 4 + 0.5f, 3.5f);
        },
    };

    static readonly Skin Christmas = new("Christmas", true)
    {
        Page = Hex(0x0b1d16), Surface = Hex(0x10291f), CardTop = Hex(0x173a2c), Raised = Hex(0x1c4334), Track = Hex(0x28533f), Grid = Hex(0x214535), Edge = Hex(0x2f6049),
        Ink = Hex(0xfdf8ec), Muted = Hex(0xa9c4b5), Faint = Hex(0x87a596), Accent = Hex(0xf5c84c), Button = Hex(0x2fae66),
        Good = Hex(0x6ee7a0), Amber = Hex(0xffb347), Hot = Hex(0xff5c5c), Info = Hex(0xf5c84c), Tag = Hex(0x24503d), Meter = Hex(0xfdf8ec),
        LineA = Hex(0xf5c84c), LineB = Hex(0x4cc47f), Glow = Color.FromArgb(200, 25, 25), Festive = true, Outside = true,
        Backdrop = Snowfall, Trim = SnowCap, Finish = Lights,
    };

    static readonly Skin Billiam = new("Billiam Mode", true) // black glass and green phosphor
    {
        Page = Hex(0x000300), Surface = Hex(0x020d05), CardTop = Hex(0x05170a), Raised = Hex(0x08230f), Track = Hex(0x0e3a1b), Grid = Hex(0x0b2c15), Edge = Hex(0x137a35),
        Ink = Hex(0xc8ffd4), Muted = Hex(0x4fc873), Faint = Hex(0x379957), Accent = Hex(0x00ff41), Button = Hex(0x00d936),
        Good = Hex(0x00ff41), Amber = Hex(0xffc933), Hot = Hex(0xff3b4e), Info = Hex(0x5dffb0), Tag = Hex(0x073d1a), Meter = Hex(0x00ff41),
        LineA = Hex(0x00ff41), LineB = Hex(0x5dffd8), Glow = Color.FromArgb(0, 255, 60), Corner = 2, Hacker = true, Solid = 214,
        Greeting = "Wake up, Billiam... press START", Backdrop = CodeRain, Finish = Scanlines,
    };

    static readonly Skin Coons = new("Raccoon", true) // moonlit forest behind dark glass
    {
        Page = Hex(0x06100f), Surface = Hex(0x0b1b19), CardTop = Hex(0x15302b), Raised = Hex(0x173029), Track = Hex(0x264a40), Grid = Hex(0x1c3a33), Edge = Hex(0x4a7f70),
        Ink = Hex(0xf4f7ee), Muted = Hex(0xb2c9bd), Faint = Hex(0x8fab9d), Accent = Hex(0xf6d365), Button = Hex(0xf0b63f),
        Good = Hex(0x7ee2a0), Amber = Hex(0xffb347), Hot = Hex(0xff6b61), Info = Hex(0x8fd8e8), Tag = Hex(0x1f4a42), Meter = Hex(0xc3d3cb),
        LineA = Hex(0xf6d365), LineB = Hex(0x74d0b0), Glow = Color.FromArgb(20, 60, 50), Corner = 16, Raccoon = true, Outside = true, Solid = 158,
        Greeting = "Trash night. Press START", Backdrop = Critters.Forest, Trim = Critters.Peek, Finish = Critters.Fireflies,
    };

    static readonly Skin Doberman = new("Louie Mode", true) // Louie, a real Doberman, as the pharaoh he thinks he is
    {
        Page = Hex(0x0b0908), Surface = Hex(0x15110f), CardTop = Hex(0x27201c), Raised = Hex(0x2e2520), Track = Hex(0x4a3b32), Grid = Hex(0x362b25), Edge = Hex(0x8a6a52),
        Ink = Hex(0xfbf6ef), Muted = Hex(0xcbbcaf), Faint = Hex(0xa8978a), Accent = Hex(0xf0a35e), Button = Hex(0xd9772f),
        Good = Hex(0x7ee2a0), Amber = Hex(0xffc247), Hot = Hex(0xff5f57), Info = Hex(0xf0b98a), Tag = Hex(0x4d3322), Meter = Hex(0xf1e9df),
        LineA = Hex(0xf0a35e), LineB = Hex(0xe8e2da), Glow = Color.FromArgb(120, 60, 20), Corner = 10, Louie = true, Outside = true, Solid = 172,
        Greeting = "Pharaoh Louie is watching. Press START", Backdrop = Dobermans.Yard, Trim = Dobermans.Satin, Chase = Dobermans.Chase,
    };

    static readonly Skin NeuraleseEnglish = Neuralese with { Name = "Neuralese English", Words = 0 };
    static readonly Dictionary<string, Image> Pics = [];
    /// <summary>One of a skin's own pictures, read when it is first needed.</summary>
    public static Image Pic(string name) { lock (Pics) return Pics.TryGetValue(name, out var i) ? i : Pics[name] = Image.FromStream(typeof(Skin).Assembly.GetManifestResourceStream(name)!); }
    /// <summary>A picture standing on a spot, as tall as asked, and turned to the other side if wanted.</summary>
    public static void Put(Graphics g, string name, float x, float foot, float tall, bool flip)
    {
        var i = Pic(name);
        var was = g.Save();
        g.TranslateTransform(x, foot);
        g.ScaleTransform(flip ? -1 : 1, 1);
        g.InterpolationMode = InterpolationMode.HighQualityBicubic;
        float wide = tall * i.Width / i.Height;
        g.DrawImage(i, new RectangleF(-wide / 2, -tall, wide, tall));
        g.Restore(was);
    }
    static void NeonPyramid(Graphics g, float x, float ground, float half, float tall, Color c)
    {
        PointF top = new(x, ground - tall), left = new(x - half, ground), right = new(x + half, ground), edge = new(x + half * 0.3f, ground);
        using (var b = new SolidBrush(Hex(0x10302c))) g.FillPolygon(b, new[] { left, top, edge });
        using (var b = new SolidBrush(Hex(0x081a1e))) g.FillPolygon(b, new[] { edge, top, right });
        int rows = (int)(tall / 26);
        using (var p = new Pen(Color.FromArgb(80, c), 1.2f)) for (int i = 1; i < rows; i++)
        {
            float f = i / (float)rows, y = ground - tall + tall * f; PointF m = new(x + half * 0.3f * f, y);
            g.DrawLine(p, new PointF(x - half * f, y), m); g.DrawLine(p, m, new PointF(x + half * f, y));
            for (int k = 0; k < i * 1.5f; k++) { float u = (k + (i % 2) * 0.5f) / (i * 1.5f), bx = x - half * f + half * 1.3f * f * u; g.DrawLine(p, new PointF(bx, y), new PointF(bx, y + tall / rows)); }
        }
        foreach (var (wide, a) in new[] { (14f, 34), (6f, 80), (2.6f, 245) }) { using var p = new Pen(Color.FromArgb(a, c), wide); g.DrawLine(p, left, top); g.DrawLine(p, top, right); g.DrawLine(p, top, edge); }
        Halo(g, x, ground - tall, 90, Color.FromArgb(150, c));
    }
    static readonly Skin PepeSkin = new("Pepe", true)
    {
        Page = Hex(0x030b08), Surface = Hex(0x081712), CardTop = Hex(0x0e261c), Raised = Hex(0x123024), Track = Hex(0x1f4634), Grid = Hex(0x173626), Edge = Hex(0x3a7a4c),
        Ink = Hex(0xf0fff2), Muted = Hex(0xa6cdb0), Faint = Hex(0x80a98c), Accent = Hex(0x8be85a), Button = Hex(0x2f5bff),
        Good = Hex(0x7dea5c), Amber = Hex(0xffc44d), Hot = Hex(0xff5b52), Info = Hex(0x6fa0ff), Tag = Hex(0x142c66), Meter = Hex(0x8be85a),
        LineA = Hex(0x8be85a), LineB = Hex(0x6fa0ff), Glow = Color.FromArgb(80, 255, 90), Corner = 16, Pepe = true, Mascot = "PepeC.png", Solid = 205,
        Greeting = "Feels good man. Press START",
        Backdrop = (g, w, h) =>
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            var rnd = new Random(7); int layers = 9, per = 8;
            PointF At(int l, int i) => new(w * (l + 0.5f) / layers + 26 * MathF.Sin(l * 5 + i * 3), h * (i + 0.5f) / per + 22 * MathF.Cos(l * 3 + i * 7));
            for (int l = 0; l + 1 < layers; l++) for (int i = 0; i < per; i++) for (int k = 0; k < per; k++)
            {
                double v = rnd.NextDouble(); if (v < 0.35) continue;
                using var p = new Pen(Color.FromArgb((int)(22 + 120 * Math.Pow(v, 6)), v > 0.93 ? Hex(0x5b86ff) : Hex(0x7dff6a)), v > 0.93 ? 2f : 1f);
                g.DrawLine(p, At(l, i), At(l + 1, k));
            }
            for (int l = 0; l < layers; l++) for (int i = 0; i < per; i++)
            {
                var c = At(l, i); bool hot = rnd.NextDouble() > 0.7; Halo(g, c.X, c.Y, hot ? 60 : 34, Color.FromArgb(hot ? 120 : 70, hot ? Hex(0x5b86ff) : Hex(0x7dff6a)));
                using var b = new SolidBrush(hot ? Hex(0xb4c8ff) : Hex(0xd2ffc8)); g.FillEllipse(b, c.X - 4, c.Y - 4, 8, 8);
            }
            NeonPyramid(g, w * 0.19f, h * 0.78f, w * 0.23f, h * 0.52f, Hex(0x5b86ff));
            NeonPyramid(g, w * 0.84f, h * 0.78f, w * 0.25f, h * 0.56f, Hex(0x4de8ff));
            NeonPyramid(g, w * 0.52f, h * 0.80f, w * 0.31f, h * 0.70f, Hex(0x8be85a));
            Put(g, "PepeC.png", w * 0.125f, h * 0.615f, h * 0.30f, false);
            Put(g, "PepeC.png", w * 0.37f, h * 0.43f, h * 0.23f, false);
            Put(g, "PepeC.png", w * 0.92f, h * 0.44f, h * 0.22f, true);
        },
    };
    static readonly Skin Soy = new("Soyjak", false)
    {
        Page = Hex(0xffffff), Surface = Hex(0xffffff), CardTop = Hex(0xffffff), Raised = Hex(0xffffff), Track = Hex(0xd9dbe2), Grid = Hex(0xdfe1e8), Edge = Hex(0x000000),
        Ink = Hex(0x000000), Muted = Hex(0x2e2f36), Faint = Hex(0x474954), Accent = Hex(0x1433d6), Button = Hex(0x1433d6),
        Good = Hex(0x0a7a3c), Amber = Hex(0xb04a00), Hot = Hex(0xd4001a), Info = Hex(0xc4006e), Tag = Hex(0xffe14d), Meter = Hex(0x1433d6),
        LineA = Hex(0x000000), LineB = Hex(0x1433d6), Glow = Color.FromArgb(255, 214, 0), Corner = 10, Soyjak = true, Bold = true, Line = 2, Mascot = "Jp.png", Outside = true, Solid = 205,
        Greeting = "It's stress testing! Press START",
        Backdrop = (g, w, h) =>
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            using (var ray = new SolidBrush(Hex(0xffd600))) for (int i = 0; i < 18; i++)
            {
                double a = i * Math.PI / 9 + 0.09, b = a + Math.PI / 27; float cx = w * 0.5f, cy = h * 0.5f, r = w;
                g.FillPolygon(ray, new PointF[] { new(cx, cy), new(cx + r * (float)Math.Cos(a), cy + r * (float)Math.Sin(a)), new(cx + r * (float)Math.Cos(b), cy + r * (float)Math.Sin(b)) });
            }
            Put(g, "Jb.png", w * 0.13f, h * 0.615f, h * 0.36f, false);
            Put(g, "Jh.png", w * 0.37f, h * 0.43f, h * 0.24f, false);
            Put(g, "Jc.png", w * 0.61f, h * 0.43f, h * 0.22f, false);
            Put(g, "Jg.png", w * 0.88f, h * 0.43f, h * 0.24f, true);
            Put(g, "Jf.png", w * 0.37f, h, h * 0.30f, false);
            Put(g, "Jd.png", w * 0.17f, h * 0.84f, h * 0.24f, false);
            Put(g, "Je.png", w * 0.60f, h * 0.615f, h * 0.20f, false);
            Put(g, "Ja.png", w * 0.90f, h, h * 0.25f, false);
        },
        Trim = (g, r) =>
        {
            if (r.Y < 150 || r.Width < 200 || r.Y < 300 && r.X > 500 || Math.Abs(r.Y - 412) < 3) return; // the switches of the cards above are too close there
            // who looks over which card, where, and how much of him shows
            (string Who, float At, float Show, bool Flip)[] all = r.Y < 300 ? r.X < 100 ? [("p", 0.62f, 0.42f, false)] : [("h", 0.44f, 0.50f, false)]
                : r.Y < 720 ? r.X < 100 ? [("d", 0.20f, 0.30f, false), ("a", 0.62f, 0.38f, false)] : r.X < 700 ? [("b", 0.6f, 0.42f, true)] : [("g", 0.36f, 0.40f, false), ("p", 0.80f, 0.42f, true)]
                : r.X < 100 ? [("g", 0.46f, 0.42f, false), ("c", 0.62f, 0.46f, false), ("h", 0.83f, 0.48f, true)] : [("e", 0.55f, 0.42f, false)];
            foreach (var (who, at, show, flip) in all)
            {
                float x = r.X + r.Width * at; var was = g.Save();
                g.SetClip(new RectangleF(x - 90, r.Y - 90, 180, 90.4f), CombineMode.Intersect);
                float size = 24 / (0.14f + show); Put(g, $"J{who}.png", x, r.Y + size - 24, size, flip); g.Restore(was);
            }
        },
        Chase = (g, lane, n) =>
        {
            double now = DateTime.Now.TimeOfDay.TotalSeconds; int many = n == 0 ? 5 : 7;
            for (int i = 0; i < many; i++)
            {
                float go = (float)((now * 0.045 + i * 0.043 + n * 0.4 + 0.012 * Math.Sin(i * 5)) % 1), x = lane.X - 30 + (lane.Width + 60) * go;
                Put(g, $"Jr{((int)(now * 16) + i * 5) % 14:00}.png", x, lane.Bottom + 4, 30, false);
            }
        },
    };
#if WINDOWS // Mac and Linux have dashboards of their own, which cannot draw this one yet
    static readonly Skin Boom = new("Boomer", false) // the computer from the den, 1998
    {
        Page = Hex(0xd4d0c8), Surface = Hex(0xece9d8), CardTop = Hex(0xece9d8), Raised = Hex(0xd8d4c8), Track = Hex(0xb0aca0), Grid = Hex(0xc2beb0), Edge = Hex(0x808080),
        Ink = Hex(0x000000), Muted = Hex(0x3a3a3a), Faint = Hex(0x4a4a4a), Accent = Hex(0x0000c8), Button = Hex(0x3c3b6e),
        Good = Hex(0x005c00), Amber = Hex(0x7a4100), Hot = Hex(0xa80000), Info = Hex(0x7a0068), Tag = Hex(0xffff9c), Meter = Hex(0x000080),
        LineA = Hex(0x000080), LineB = Hex(0xb22234), Glow = Color.FromArgb(200, 25, 25), Corner = 0, Retro = true, Font = "Comic Sans MS", Ticker = 28, Mascot = "BoomFace.png", Outside = true,
        Greeting = "Who touched the thermostat? Press START", Backdrop = Boomers.Desk, Trim = Boomers.Peek, Go = Boomers.Flag, Chase = Boomers.Move,
    };
#endif
    public static readonly Skin[] All = [Inkjet, Graphite, Ember, Purple, Christmas, Billiam, Coons, Doberman, PepeSkin, Soy,
#if WINDOWS
        Boom,
#endif
        Neuralese, NeuraleseEnglish];

    // ---- decorations ----

    static void Halo(Graphics g, float x, float y, float size, Color c)
    {
        using var p = new GraphicsPath();
        p.AddEllipse(x - size, y - size, size * 2, size * 2);
        using var b = new PathGradientBrush(p) { CenterColor = c, SurroundColors = [Color.FromArgb(0, c)] };
        g.FillPath(b, p);
    }

    static void Snowfall(Graphics g, float w, float h)
    {
        var dice = new Random(25);
        double drift = DateTime.Now.TimeOfDay.TotalSeconds * 7;
        for (int i = 0; i < 150; i++)
        {
            float size = 1.2f + dice.NextSingle() * 2.8f, x = dice.NextSingle() * w;
            float y = 33 + (float)((dice.NextDouble() * h + drift * (0.5 + size / 4)) % (h - 33));
            using var b = new SolidBrush(Color.FromArgb(50 + dice.Next(110), 255, 255, 255));
            g.FillEllipse(b, x, y, size, size);
        }
    }

    // The katakana need a Japanese font; Windows includes one, and without it the rain is digits and signs.
    static readonly bool Kana = FontFamily.Families.Any(f => f.Name == "MS Gothic");
    static readonly string Code = "0123456789:.=*+-<>|Z" + (Kana ? "ｱｲｳｴｵｶｷｸｹｺｻｼｽｾｿﾀﾁﾂﾃﾅﾆﾇﾈﾊﾋﾎﾏﾐﾑﾒﾓﾔﾕﾗﾘﾜ" : "ABCDEF$#%&");
    static readonly Font CodeFont = new(Kana ? "MS Gothic" : Theme.Mono, 13, FontStyle.Bold, GraphicsUnit.Pixel);

    /// <summary>Falling code. It moves a step each time the dashboard redraws, once a second, so it costs the test nothing.</summary>
    static void CodeRain(Graphics g, float w, float h)
    {
        const float col = 14, row = 15;
        int rows = (int)(h / row) + 1, now = (int)(DateTime.Now.TimeOfDay.TotalSeconds * 3);
        var fade = new SolidBrush[18];
        for (int k = 0; k < fade.Length; k++) fade[k] = new SolidBrush(k == 0 ? Color.FromArgb(230, 215, 255, 225) : Color.FromArgb(210 - k * 11, 0, 255 - k * 5, 65));
        for (int c = 0; c * col < w; c++)
        {
            var dice = new Random(c * 7919 + 11);
            int speed = 1 + dice.Next(3), cycle = rows + 18 + dice.Next(30), head = (now * speed + dice.Next(1000)) % cycle;
            for (int k = 0; k < fade.Length; k++)
            {
                int y = head - k;
                if (y < 0 || y >= rows) continue;
                char glyph = Code[(int)((uint)(c * 31 + y * 17 + (k < 3 ? now : 0)) % (uint)Code.Length)];
                g.DrawString(glyph.ToString(), CodeFont, fade[k], c * col, y * row, StringFormat.GenericTypographic);
            }
        }
        foreach (var b in fade) b.Dispose();
    }

    /// <summary>The lines of an old terminal screen.</summary>
    static void Scanlines(Graphics g, float w, float h)
    {
        using var line = new Pen(Color.FromArgb(34, 0, 0, 0));
        for (float y = 0; y < h; y += 3) g.DrawLine(line, 0, y, w, y);
    }

    /// <summary>Settled snow along the top edge of a card.</summary>
    static void SnowCap(Graphics g, RectangleF r)
    {
        var dice = new Random((int)(r.X * 31 + r.Y));
        using var snow = new SolidBrush(Color.FromArgb(235, 250, 253, 255));
        for (float x = r.X + 6; x < r.Right - 12;)
        {
            float w = Math.Min(14 + dice.NextSingle() * 24, r.Right - 4 - x), h = 5 + dice.NextSingle() * 5;
            g.FillEllipse(snow, x, r.Y - h * 0.55f, w, h);
            x += w * 0.62f;
        }
    }

    /// <summary>A string of lights under the top bar; every second it swaps which ones are lit.</summary>
    static void Lights(Graphics g, float w, float h)
    {
        Color[] bulbs = [Hex(0xff4d4d), Hex(0xffd54a), Hex(0x4ade80), Hex(0x5bb8ff)];
        int tick = DateTime.Now.Second, i = 0;
        using var wire = new Pen(Hex(0x0a120e), 1.4f);
        const float span = 96;
        for (float x = 0; x < w; x += span)
        {
            g.DrawBezier(wire, x, 32, x + span * 0.3f, 39, x + span * 0.7f, 39, x + span, 32);
            for (int k = 0; k < 4; k++, i++)
            {
                float t = (k + 0.5f) / 4, bx = x + span * t, by = 32 + 21 * t * (1 - t);
                var c = bulbs[i % 4];
                bool lit = (i + tick) % 2 == 0;
                if (lit) using (var halo = new SolidBrush(Color.FromArgb(60, c))) g.FillEllipse(halo, bx - 6, by - 3, 12, 13);
                using var b = new SolidBrush(lit ? c : Color.FromArgb(c.R / 2, c.G / 2, c.B / 2));
                g.FillEllipse(b, bx - 2.5f, by, 5, 7);
            }
        }
    }
}

/// <summary>The colours in use right now. They change when a skin is picked, so nothing may keep a copy.</summary>
public static class Theme
{
    static readonly string SkinFile = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "PC Load Letter", "skin.txt");
    /// <summary>The skin the person picked.</summary>
    public static Skin Chosen { get; private set; } = Skin.All[0];
    [ThreadStatic] static Skin? _brief;
    /// <summary>The skin to draw with right now: the chosen one, or the one With is lending.</summary>
    public static Skin Now => _brief ?? Chosen;

    public static Color Page => Now.Page;
    public static Color Surface => Now.Surface;
    public static Color Raised => Now.Raised;
    public static Color Track => Now.Track;
    public static Color Grid => Now.Grid;
    public static Color Edge => Now.Edge;
    public static Color Ink => Now.Ink;
    public static Color Muted => Now.Muted;
    public static Color Faint => Now.Faint;
    public static Color Accent => Now.Accent;
    public static Color Button => Now.Button;
    public static Color Mint => Now.Good;
    public static Color Amber => Now.Amber;
    public static Color Hot => Now.Hot;
    public static Color Info => Now.Info;
    public static Color LineA => Now.LineA;
    public static Color LineB => Now.LineB;
    /// <summary>The font of titles.</summary>
    public static string Title => Now.Font ?? "Segoe UI Semibold";
    public static string Mono => Now.Font ?? Plain;
    static readonly string Plain = FontFamily.Families.Any(f => f.Name == "Cascadia Mono") ? "Cascadia Mono" : "Consolas";

    /// <summary>Text on a filled button: whichever of dark or light reads best.</summary>
    public static Color On(Color fill) => 0.299 * fill.R + 0.587 * fill.G + 0.114 * fill.B > 125 ? Now.Dark ? Now.Page : Now.Ink : Color.White;

    /// <summary>The skin chosen last time; anything unreadable means the first one.</summary>
    public static void Load()
    {
        try { if (Skin.All.FirstOrDefault(s => s.Name == File.ReadAllText(SkinFile).Trim()) is { } s) Chosen = s; }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
    }

    public static void Use(Skin skin)
    {
        Chosen = skin;
        Directory.CreateDirectory(Path.GetDirectoryName(SkinFile)!);
        File.WriteAllText(SkinFile, skin.Name);
    }

    /// <summary>Draws with another skin's colours for a moment.</summary>
    public static void With(Skin? skin, Action draw)
    {
        var was = _brief;
        _brief = skin ?? was;
        try { draw(); } finally { _brief = was; }
    }
}
