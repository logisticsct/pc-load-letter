using System.Drawing.Drawing2D;

namespace PCLoadMonitor;

/// <summary>Everything the Raccoon skin draws itself: the forest behind the glass, and the raccoons in it.</summary>
static class Critters
{
    static Color Hex(int rgb, int alpha = 255) => Color.FromArgb(alpha, Color.FromArgb(rgb));
    static readonly Color Fur = Hex(0x8b8f8e), Shade = Hex(0x646968), Dark = Hex(0x1b1d1f), White = Hex(0xf1efe6);

    static void Oval(Graphics g, Color c, float x, float y, float rx, float ry, float turn = 0)
    {
        using var b = new SolidBrush(c);
        var was = g.Save();
        g.TranslateTransform(x, y);
        g.RotateTransform(turn);
        g.FillEllipse(b, -rx, -ry, rx * 2, ry * 2);
        g.Restore(was);
    }

    static void Blob(Graphics g, Color c, bool mirror, params float[] xy)
    {
        var right = Enumerable.Range(0, xy.Length / 2).Select(i => new PointF(xy[i * 2], xy[i * 2 + 1])).ToArray();
        var all = mirror ? [.. right, .. right.Where(p => p.X != 0).Reverse().Select(p => new PointF(-p.X, p.Y))] : right;
        using var b = new SolidBrush(c);
        using var path = new GraphicsPath();
        path.AddClosedCurve(all, 0.45f);
        g.FillPath(b, path);
    }

    /// <summary>A raccoon's face, 2 × size wide, around x, y.</summary>
    public static void Face(Graphics g, float x, float y, float size, bool blink = false, float turn = 0)
    {
        var was = g.Save();
        g.TranslateTransform(x, y);
        g.RotateTransform(turn);
        g.ScaleTransform(size, size);
        foreach (int s in (int[])[-1, 1])
        {
            Oval(g, White, s * 0.60f, -0.62f, 0.27f, 0.33f, s * 24);
            Oval(g, Dark, s * 0.60f, -0.57f, 0.17f, 0.23f, s * 24);
        }
        Blob(g, Shade, true, 0, -0.76f, 0.48f, -0.72f, 0.84f, -0.32f, 1.05f, 0.16f, 0.82f, 0.28f, 0.74f, 0.48f, 0.40f, 0.68f, 0, 0.76f);
        Blob(g, Fur, true, 0, -0.76f, 0.46f, -0.72f, 0.80f, -0.34f, 0.96f, 0.10f, 0.72f, 0.34f, 0.36f, 0.62f, 0, 0.70f);
        foreach (int s in (int[])[-1, 1])
        {
            Oval(g, White, s * 0.47f, -0.20f, 0.42f, 0.24f, s * 20);
            Oval(g, White, s * 0.52f, 0.30f, 0.38f, 0.18f, s * 14);
        }
        Oval(g, White, 0, 0.38f, 0.38f, 0.30f);
        foreach (int s in (int[])[-1, 1]) Blob(g, Dark, false, s * 0.09f, 0.10f, s * 0.24f, -0.17f, s * 0.54f, -0.17f, s * 0.90f, 0.20f, s * 0.60f, 0.29f, s * 0.28f, 0.27f);
        Blob(g, Dark, true, 0, -0.62f, 0.07f, -0.30f, 0.10f, 0.10f, 0, 0.20f);
        foreach (int s in (int[])[-1, 1])
        {
            if (blink) { using var lid = new Pen(Hex(0xb9b9b2), 0.06f); g.DrawArc(lid, s * 0.40f - 0.15f, -0.06f, 0.30f, 0.20f, 20, 140); continue; }
            Oval(g, Hex(0x5a3a1c), s * 0.40f, 0.05f, 0.165f, 0.175f);
            Oval(g, Color.Black, s * 0.40f, 0.05f, 0.125f, 0.140f);
            Oval(g, Color.White, s * 0.40f - 0.05f, -0.015f, 0.055f, 0.055f);
            Oval(g, Hex(0xffffff, 150), s * 0.40f + 0.05f, 0.10f, 0.028f, 0.028f);
        }
        Oval(g, Dark, 0, 0.31f, 0.135f, 0.095f);
        Oval(g, Hex(0xffffff, 170), -0.04f, 0.275f, 0.04f, 0.02f);
        using var mouth = new Pen(Dark, 0.04f);
        g.DrawArc(mouth, -0.18f, 0.36f, 0.18f, 0.16f, 10, 140);
        g.DrawArc(mouth, 0, 0.36f, 0.18f, 0.16f, 30, 140);
        g.Restore(was);
    }

    static void Paw(Graphics g, float x, float y, float size)
    {
        Oval(g, Dark, x, y, size, size * 0.8f);
        for (int i = -1; i <= 1; i++) Oval(g, Dark, x + i * size * 0.62f, y + size * 0.62f, size * 0.30f, size * 0.55f);
    }

    /// <summary>Overlapping ovals along a curve, with dark rings.</summary>
    static void Tail(Graphics g, float thick, PointF a, PointF b, PointF c, PointF d)
    {
        for (int i = 0; i <= 48; i++)
        {
            float t = i / 48f, u = 1 - t, size = thick / 2 * (0.75f + 0.5f * MathF.Sin(t * 2.6f));
            float x = u * u * u * a.X + 3 * u * u * t * b.X + 3 * u * t * t * c.X + t * t * t * d.X, y = u * u * u * a.Y + 3 * u * u * t * b.Y + 3 * u * t * t * c.Y + t * t * t * d.Y;
            Oval(g, i % 12 > 6 || i > 44 ? Dark : Fur, x, y, size, size);
        }
    }

    /// <summary>A whole raccoon sitting on y, height tall, with something to eat.</summary>
    static void Sitting(Graphics g, float x, float y, float tall, bool left)
    {
        var was = g.Save();
        g.TranslateTransform(x, y);
        g.ScaleTransform(left ? -tall : tall, tall);
        Tail(g, 0.15f, new(0.12f, -0.08f), new(0.50f, -0.04f), new(0.58f, -0.26f), new(0.44f, -0.56f));
        Oval(g, Shade, 0, -0.27f, 0.25f, 0.28f);
        Oval(g, Hex(0xb7b3a6), 0, -0.24f, 0.15f, 0.20f);
        Oval(g, Dark, -0.17f, -0.03f, 0.09f, 0.04f);
        Oval(g, Dark, 0.17f, -0.03f, 0.09f, 0.04f);
        Face(g, 0, -0.68f, 0.29f);
        Oval(g, Hex(0xd8475f), 0, -0.36f, 0.075f, 0.075f); // an apple
        Oval(g, Shade, -0.16f, -0.36f, 0.10f, 0.05f, 12);
        Oval(g, Shade, 0.16f, -0.36f, 0.10f, 0.05f, -12);
        Paw(g, -0.075f, -0.37f, 0.035f);
        Paw(g, 0.075f, -0.37f, 0.035f);
        g.Restore(was);
    }

    static Image? _inTheCan;
    /// <summary>The raccoon that stands in for the printer picture: up to its belly in a trash can, with a slice of pizza.</summary>
    public static Image InTheCan => _inTheCan ??= Picture();
    static Bitmap Picture()
    {
        var b = new Bitmap(256, 256);
        using var g = Graphics.FromImage(b);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        Tail(g, 30, new(172, 152), new(214, 92), new(250, 150), new(224, 226));
        Oval(g, Shade, 124, 160, 62, 50);
        using (var steel = new LinearGradientBrush(new RectangleF(55, 0, 142, 10), Hex(0xd3dadf), Hex(0x707b84), 0f))
        using (var can = new GraphicsPath())
        {
            can.AddPolygon(new PointF[] { new(58, 160), new(192, 160), new(180, 250), new(70, 250) });
            g.FillPath(steel, can);
            using var rib = new Pen(Hex(0x59646d), 4);
            for (int i = 1; i < 6; i++) g.DrawLine(rib, 58 + i * 22.3f, 176, 70 + i * 18.3f, 244);
            using var rim = new Pen(steel, 13) { StartCap = LineCap.Round, EndCap = LineCap.Round };
            g.DrawLine(rim, 56, 162, 194, 162);
        }
        Face(g, 125, 80, 78);
        using (var cheese = new SolidBrush(Hex(0xffc83d))) g.FillPolygon(cheese, new PointF[] { new(125, 126), new(92, 190), new(158, 190) });
        using (var crust = new Pen(Hex(0xb9702a), 12) { StartCap = LineCap.Round, EndCap = LineCap.Round }) g.DrawLine(crust, 92, 191, 158, 191);
        Oval(g, Hex(0xd03a2b), 124, 158, 8, 8);
        Oval(g, Hex(0xd03a2b), 110, 178, 8, 7);
        Oval(g, Hex(0xd03a2b), 140, 177, 8, 7);
        Paw(g, 88, 168, 13);
        Paw(g, 162, 168, 13);
        return b;
    }

    static Bitmap? _forest;
    static (int, int, float) _forestFor;
    /// <summary>Drawn once for each window size and kept, so it costs a running test nothing.</summary>
    public static void Forest(Graphics g, float w, float h)
    {
        float k = g.Transform.Elements[0];
        var want = (Math.Max(1, (int)MathF.Ceiling(w * k)), Math.Max(1, (int)MathF.Ceiling(h * k)), k);
        if (_forest is null || want != _forestFor)
        {
            _forest?.Dispose();
            _forest = new Bitmap(want.Item1, want.Item2, System.Drawing.Imaging.PixelFormat.Format32bppPArgb);
            _forestFor = want;
            using var f = Graphics.FromImage(_forest);
            f.SmoothingMode = SmoothingMode.AntiAlias;
            f.ScaleTransform(k, k);
            Plant(f, w, h);
        }
        g.DrawImage(_forest, new RectangleF(0, 0, want.Item1 / k, want.Item2 / k));
    }

    static void Plant(Graphics g, float w, float h)
    {
        using (var sky = new LinearGradientBrush(new RectangleF(0, -1, w, h + 2), Hex(0x0a1c2c), Hex(0x1f5a50), 90f)) g.FillRectangle(sky, 0, 0, w, h);
        float mx = w * 0.80f, my = h * 0.52f;
        for (int i = 9; i > 0; i--) Oval(g, Hex(0xcfeee6, 9), mx, my, 60 + i * i * 4.5f, 60 + i * i * 4.5f);
        Oval(g, Hex(0xb9c9b8), mx, my, 62, 62);
        Oval(g, Hex(0xa3b4a4), mx - 20, my - 14, 13, 11);
        Oval(g, Hex(0xa3b4a4), mx + 18, my + 16, 17, 14);
        Oval(g, Hex(0xa3b4a4), mx + 12, my - 28, 8, 7);
        var dice = new Random(7);
        Color[] rows = [Hex(0x2a6a5c), Hex(0x1b4c43), Hex(0x10332e), Hex(0x081e1b)];
        for (int row = 0; row < rows.Length; row++)
        {
            float step = 62 + row * 34, wide = 9 + row * 9, ground = h * (0.80f + row * 0.055f);
            using var bark = new SolidBrush(rows[row]);
            for (float x = -20 + dice.NextSingle() * step; x < w + 40; x += step * (0.6f + dice.NextSingle() * 0.9f))
            {
                if (Math.Abs(x - mx) < 78 + wide * 0.9f) continue; // a clearing in front of the moon
                float t = wide * (0.7f + dice.NextSingle() * 0.6f), lean = (dice.NextSingle() - 0.5f) * 30;
                bool pine = dice.NextDouble() < 0.45;
                if (pine)
                {
                    float top = h * (0.05f + dice.NextSingle() * 0.35f), reach = t * 4.2f;
                    g.FillRectangle(bark, x - t * 0.3f, top + 20, t * 0.6f, h);
                    for (int i = 0; i < 7; i++)
                    {
                        float y0 = top + (ground - top) * i / 7.6f, y1 = top + (ground - top) * (i + 1.9f) / 7.6f, r = reach * (i + 1.6f) / 7;
                        g.FillPolygon(bark, new PointF[] { new(x, y0), new(x + r, y1), new(x + r * 0.45f, y1 - 8), new(x, y1 + 5), new(x - r * 0.45f, y1 - 8), new(x - r, y1) });
                    }
                    continue;
                }
                g.FillPolygon(bark, new PointF[] { new(x + lean - t * 0.36f, 0), new(x + lean + t * 0.36f, 0), new(x + t * 0.5f, ground), new(x + t, h), new(x - t, h), new(x - t * 0.5f, ground) });
                float by = h * (0.18f + dice.NextSingle() * 0.4f), way = dice.Next(2) * 2 - 1;
                using (var branch = new Pen(rows[row], t * 0.30f) { StartCap = LineCap.Round, EndCap = LineCap.Round })
                    g.DrawBezier(branch, x + lean * 0.6f, by, x + way * t * 1.6f, by - t * 0.4f, x + way * t * 2.6f, by - t, x + way * t * 3.6f, by - t * 2.2f);
                for (int i = 0; i < 9; i++) Oval(g, rows[row], x + lean + (dice.NextSingle() - 0.5f) * t * 9, dice.NextSingle() * h * 0.10f, t * (1.2f + dice.NextSingle()), t * (0.8f + dice.NextSingle() * 0.6f));
                if (row == 3) // somebody behind the tree
                {
                    float size = 27 + dice.NextSingle() * 8, py = h * (0.47f + dice.NextSingle() * 0.15f);
                    Face(g, x + lean * (1 - py / h) + way * t * 0.55f, py, size, false, way * 14);
                    g.FillPolygon(bark, new PointF[] { new(x + lean - t * 0.36f, py - 70), new(x + lean + t * 0.20f, py - 70), new(x + t * 0.20f, py + 70), new(x - t * 0.5f, py + 70) });
                }
            }
            using var mist = new LinearGradientBrush(new RectangleF(0, h * 0.35f, w, h * 0.65f + 1), Hex(0x8fd0bd, 0), Hex(0x8fd0bd, row < 3 ? 30 : 0), 90f);
            g.FillRectangle(mist, 0, h * 0.35f + 1, w, h);
            using var hill = new SolidBrush(rows[row]);
            var line = new List<PointF> { new(-60, h + 60) };
            for (float x = -60; x <= w + 120; x += 90) line.Add(new(x, ground + 22 * MathF.Sin(x * 0.006f + row * 2) + dice.NextSingle() * 10));
            line.Add(new(w + 120, h + 60));
            g.FillPolygon(hill, line.ToArray());
        }
        for (float x = w * 0.13f; x < w * 0.7f; x += w * 0.225f) Sitting(g, x, h - 6 - dice.NextSingle() * 8, 104 + dice.NextSingle() * 30, dice.Next(2) == 0);
        using var grass = new Pen(Hex(0x04110f), 2.2f);
        for (float x = 0; x < w; x += 5) g.DrawLine(grass, x, h, x + (dice.NextSingle() - 0.5f) * 14, h - 8 - dice.NextSingle() * 16);
    }

    /// <summary>The shine on the glass, and raccoons looking over the top edge of the bigger cards.</summary>
    public static void Peek(Graphics g, RectangleF r)
    {
        using (var glass = Ui.Rounded(RectangleF.Inflate(r, -1.5f, -1.5f), Theme.Now.Corner - 1.5f))
        using (var shine = new LinearGradientBrush(new RectangleF(r.X, r.Y - 1, r.Width, r.Height + 2), Hex(0xe4fff6, 95), Hex(0xe4fff6, 10), 75f))
        using (var rim = new Pen(shine, 1.4f)) g.DrawPath(rim, glass);
        if (r.Y < 150 || r.Width < 240) return;
        var dice = new Random((int)(r.X * 13 + r.Y * 7));
        int now = (int)DateTime.Now.TimeOfDay.TotalSeconds, some = r.Width > 700 ? 3 : r.Width > 450 ? 2 : 1;
        for (int i = 0; i < some; i++)
        {
            float x = r.X + r.Width * (i + 0.25f + dice.NextSingle() * 0.4f) / some, size = 13 + dice.NextSingle() * 3;
            var was = g.Save();
            g.SetClip(new RectangleF(x - 40, r.Y - 40, 80, 40.5f), CombineMode.Intersect);
            Face(g, x, r.Y - size * 0.34f, size, (now + dice.Next(9)) % 9 == 0, dice.Next(-7, 8));
            g.Restore(was);
            Paw(g, x - size * 1.12f, r.Y - 0.5f, 3.4f);
            Paw(g, x + size * 1.12f, r.Y - 0.5f, 3.4f);
        }
    }

    /// <summary>They drift a little and glow in turn each time the dashboard redraws.</summary>
    public static void Fireflies(Graphics g, float w, float h)
    {
        var dice = new Random(31);
        double now = DateTime.Now.TimeOfDay.TotalSeconds;
        for (int i = 0; i < 26; i++)
        {
            double a = dice.NextDouble() * 6.28, pace = 0.1 + dice.NextDouble() * 0.2;
            float x = dice.NextSingle() * w + 24 * (float)Math.Sin(now * pace + a), y = 84 + dice.NextSingle() * (h - 90) + 16 * (float)Math.Cos(now * pace * 1.3 + a);
            double glow = 0.5 + 0.5 * Math.Sin(now * (0.7 + pace) + a * 3);
            if (glow < 0.35) continue;
            Oval(g, Hex(0xffe27a, (int)(26 * glow)), x, y, 7, 7);
            Oval(g, Hex(0xffe27a, (int)(60 * glow)), x, y, 3.4f, 3.4f);
            Oval(g, Hex(0xfff6c9, (int)(220 * glow)), x, y, 1.3f, 1.3f);
        }
    }
}
