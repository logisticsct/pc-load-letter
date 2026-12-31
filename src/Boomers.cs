using System.Drawing.Drawing2D;

namespace PCLoadMonitor;

/// <summary>Everything the Boomer skin draws itself: the desktop, the flag on START, the line of news and who looks over the cards.</summary>
static class Boomers
{
    static readonly string[] Says = ["BACK IN MY DAY PRINTERS JUST SAID PC LOAD LETTER. AND WE LIKED IT.", "WHO TOUCHED THE THERMOSTAT???", "PLEASE PRINT THIS EMAIL", "HOW DO I TURN OFF THE CAPS LOCK",
        "IT WAS WORKING BEFORE MY GRANDSON TOUCHED IT", "640K WAS PLENTY", "NOBODY WANTS TO WORK ANYMORE. EXCEPT THIS CPU", "I BOUGHT MY HOUSE FOR A FIRM HANDSHAKE", "IS THE WI-FI IN THE CLOUD?",
        "THE PASSWORD IS ON THE STICKY NOTE", "95 DEGREES? THAT'S GRILLING WEATHER", "BEST VIEWED AT 800 x 600", "LOVE, DAD", "SENT FROM MY iPAD"];
    static readonly Font NewsFont = new("Comic Sans MS", 14, FontStyle.Bold, GraphicsUnit.Pixel);
    static (int Language, float[] Wide, float Head)? _news; // how wide each text is, in the language it was measured in
    static float _w, _h; // the size of the page, which says which row a card is in

    static Color Hex(int rgb) => Color.FromArgb(255, Color.FromArgb(rgb));

    /// <summary>The teal desktop, with the grey bar of a window over it.</summary>
    public static void Desk(Graphics g, float w, float h)
    {
        (_w, _h) = (w, h);
        using (var teal = new SolidBrush(Hex(0x008080))) g.FillRectangle(teal, 0, 0, w, h); // the drawers and windows stay grey
        using var bar = new SolidBrush(Hex(0xcfccc2)); g.FillRectangle(bar, 0, 0, w, 78);
        using var dark = new SolidBrush(Hex(0x404040)); g.FillRectangle(dark, 0, 76, w, 2); g.FillRectangle(Brushes.White, 0, 34, w, 1);
    }

    public static void Flag(Graphics g, RectangleF r)
    {
        var was = g.Save(); g.SetClip(r); g.SmoothingMode = SmoothingMode.None;
        using (var red = new SolidBrush(Hex(0xb22234))) for (int i = 0; i < 7; i++) g.FillRectangle(i % 2 == 0 ? red : Brushes.White, r.X, r.Y + r.Height * i / 7, r.Width, r.Height / 7 + 1);
        float top = r.Height * 4 / 7;
        using (var blue = new SolidBrush(Hex(0x3c3b6e))) g.FillRectangle(blue, r.X, r.Y, 102, top);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        for (int row = 0; row < 3; row++) for (int i = 0; i < 4 - row % 2; i++) Star(g, r.X + 17 + 22 * i + row % 2 * 11, r.Y + 13 + 18 * row, 6);
        g.Restore(was);
        using var light = new Pen(Hex(0xffd700), 4); using var shade = new Pen(Hex(0xa68c00), 4);
        g.DrawLines(light, new PointF[] { new(r.X + 2, r.Bottom), new(r.X + 2, r.Y + 2), new(r.Right, r.Y + 2) });
        g.DrawLines(shade, new PointF[] { new(r.X + 2, r.Bottom - 2), new(r.Right - 2, r.Bottom - 2), new(r.Right - 2, r.Y + 2) });
    }

    static void Star(Graphics g, float x, float y, float size, Brush? b = null)
    {
        var p = new PointF[10];
        for (int i = 0; i < 10; i++) { double a = Math.PI * (i / 5.0 - 0.5); float s = i % 2 == 0 ? size : size * 0.4f; p[i] = new(x + s * (float)Math.Cos(a), y + s * (float)Math.Sin(a)); }
        g.FillPolygon(b ?? Brushes.White, p);
    }

    /// <summary>One or two of them stand on top of a card, where nothing of the card above is in the way.</summary>
    public static void Peek(Graphics g, RectangleF r)
    {
        (string Who, float At, float Tall)[] all =
            r.Y < 150 ? r.X < 360 ? [("Stand", 0.84f, 46)] : r.X < _w * 0.65f ? [("Stand", 0.17f, 46)] : []
            : r.Y > _h - 200 ? r.X < 100 ? [("Eagle", 0.10f, 40), ("Stand", 0.29f, 46), ("Grill", 0.42f, 40), ("Eagle", 0.785f, 40)] : [("Grill", 0.50f, 40), ("Stand", 0.80f, 66)]
            : r.Y > 450 ? r.X < 100 ? [("Grill", 0.14f, 40), ("Eagle", 0.52f, 40)] : r.X < _w * 0.5f ? [("Stand", 0.36f, 70), ("Grill", 0.64f, 40)] : [("Eagle", 0.10f, 40), ("Stand", 0.60f, 70)]
            : [];
        foreach (var (who, at, tall) in all) Skin.Put(g, $"Boom{who}.png", r.X + r.Width * at, r.Y + 2, tall, false);
    }

    /// <summary>The line of news, and the mowers: they drive along the top of every row of cards, one row to the right and the next to the left.</summary>
    public static void Move(Graphics g, RectangleF r, int n)
    {
        if (n == 0) { News(g, r); return; }
        bool back = n % 2 == 0; int many = n == 4 ? 1 : 2; double now = DateTime.Now.TimeOfDay.TotalSeconds; float tall = n == 4 ? 44 : 52;
        for (int i = 0; i < many; i++)
        {
            float go = (float)((now * (0.040 + n * 0.004) + i / (double)many + n * 0.29) % 1); if (back) go = 1 - go;
            float x = r.X - 40 + (r.Width + 80) * go, foot = r.Bottom - 3 - MathF.Abs(MathF.Sin((float)now * 13 + i)) * 1.2f, tail = x - (back ? -1 : 1) * tall * 0.55f;
            using (var cut = new SolidBrush(Hex(0x3fae3a)))
                for (int k = 0; k < 6; k++) // the grass it throws out behind
                {
                    float f = (float)((now * 1.9 + k / 6.0) % 1);
                    g.FillRectangle(cut, tail - (back ? -1 : 1) * f * 20, foot - 4 - 14 * f * (1 - f) * 2 - k % 3 * 2, 2.4f, 2.4f);
                }
            Stamp(g, "BoomMower.png", x, foot, tall, back);
        }
    }

    static readonly Dictionary<(string, int, bool), Bitmap> Ready = [];
    /// <summary>Like Skin.Put, for what moves: the picture is made in the right size once, so that drawing it takes next to nothing from the test.</summary>
    static void Stamp(Graphics g, string name, float x, float foot, float tall, bool flip)
    {
        float k = g.Transform.Elements[0]; int high = Math.Max(1, (int)MathF.Round(tall * k));
        if (!Ready.TryGetValue((name, high, flip), out var pic))
        {
            if (Ready.Count > 12) { foreach (var old in Ready.Values) old.Dispose(); Ready.Clear(); } // the window is being resized
            var from = Skin.Pic(name);
            Ready[(name, high, flip)] = pic = new Bitmap(Math.Max(1, high * from.Width / from.Height), high, System.Drawing.Imaging.PixelFormat.Format32bppPArgb);
            using var on = Graphics.FromImage(pic);
            Skin.Put(on, name, pic.Width / 2f, high, high, flip);
        }
        var was = g.Save();
        g.ResetTransform();
        g.DrawImage(pic, new Rectangle((int)MathF.Round(x * k - pic.Width / 2f), (int)MathF.Round(foot * k) - high, pic.Width, high));
        g.Restore(was);
    }

    static void News(Graphics g, RectangleF r)
    {
        g.FillRectangle(Brushes.Black, r);
        using var top = new SolidBrush(Hex(0x808080)); g.FillRectangle(top, r.X, r.Y, r.Width, 2);
        using var green = new SolidBrush(Hex(0x3dff3d)); using var red = new SolidBrush(Hex(0xc8102e));
        float Wide(string s) => Lang.Size(g, s, NewsFont, 20000, StringFormat.GenericTypographic).Width;
        if (_news is not { } news || news.Language != Lang.Now) _news = news = (Lang.Now, [.. Says.Select(Wide)], Wide("BREAKING NEWS") + 22);
        float x = r.X + news.Head - (float)(DateTime.Now.TimeOfDay.TotalSeconds * 55 % (news.Wide.Sum() + 48 * Says.Length));
        for (int i = 0; x < r.Right; i++)
        {
            float own = news.Wide[i % Says.Length];
            if (x + own + 40 > r.X) { Lang.Put(g, Says[i % Says.Length], NewsFont, green, x, r.Y + 6, StringFormat.GenericTypographic); Star(g, x + own + 24, r.Y + 15, 6, green); }
            x += own + 48;
        }
        g.FillRectangle(red, r.X, r.Y + 2, news.Head, r.Height - 2);
        Lang.Put(g, "BREAKING NEWS", NewsFont, Brushes.White, r.X + 10, r.Y + 6, StringFormat.GenericTypographic);
    }
}
