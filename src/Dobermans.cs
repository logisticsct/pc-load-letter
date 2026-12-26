using System.Drawing.Drawing2D;

namespace PCLoadMonitor;

/// <summary>Everything Louie Mode draws itself: Dobermans dressed as Egyptian royalty in front of the pyramids, some calm and some showing their teeth, columns of hieroglyphs, and one dog chasing a crowd of chicken drumsticks. They face right; mirror them to face left.</summary>
static class Dobermans
{
    static Color Hex(int rgb, int alpha = 255) => Color.FromArgb(alpha, Color.FromArgb(rgb));
    static readonly Color Coat = Hex(0x221e20), Shade = Hex(0x141113), Shine = Hex(0x3d3638), Rim = Hex(0xa08672), Rust = Hex(0xb8682f), Pale = Hex(0xdc9450), Tooth = Hex(0xfffaf0), Gum = Hex(0x7a1f26),
        Gold = Hex(0xe3a93c), Lapis = Hex(0x1f4f8f), Carnelian = Hex(0xa8321f), Turquoise = Hex(0x2f9c92);

    enum Part { All, Light, Body }
    [ThreadStatic] static Part _part;
    /// <summary>Draws a dog twice: first only the light around it, then the dog, so no seams show where its parts overlap.</summary>
    static void Whole(Action draw)
    {
        _part = Part.Light;
        draw();
        _part = Part.Body;
        try { draw(); } finally { _part = Part.All; }
    }

    static void Oval(Graphics g, Color c, float x, float y, float rx, float ry, float turn = 0)
    {
        if (_part == Part.Light) return;
        using var b = new SolidBrush(c);
        var was = g.Save();
        g.TranslateTransform(x, y);
        g.RotateTransform(turn);
        g.FillEllipse(b, -rx, -ry, rx * 2, ry * 2);
        g.Restore(was);
    }

    /// <summary>A smooth shape through the points; side -1 flips it, side 0 makes it symmetrical.</summary>
    static void Blob(Graphics g, Color c, int side, float rim, params float[] xy)
    {
        var half = Enumerable.Range(0, xy.Length / 2).Select(i => new PointF(xy[i * 2] * (side < 0 ? -1 : 1), xy[i * 2 + 1])).ToArray();
        var all = side == 0 ? [.. half, .. half.Where(p => p.X != 0).Reverse().Select(p => new PointF(-p.X, p.Y))] : half;
        using var path = new GraphicsPath();
        path.AddClosedCurve(all, 0.35f);
        if (rim > 0 && _part != Part.Body) Stroke(g, Rim, rim * 2, path); // light from behind, so black fur shows on a dark page
        if (_part == Part.Light) return;
        using var b = new SolidBrush(c);
        g.FillPath(b, path);
        if (rim > 0 && _part == Part.Body) Stroke(g, Hex(0x000000, 70), rim, path); // a faint crease where parts overlap
    }

    /// <summary>Outlines in screen pixels: a pen thinner than one unit is not dependable once the drawing is scaled.</summary>
    static void Stroke(Graphics g, Color c, float wide, GraphicsPath path)
    {
        using var m = g.Transform;
        using var there = (GraphicsPath)path.Clone();
        there.Transform(m);
        var e = m.Elements;
        using var pen = new Pen(c, wide * MathF.Sqrt(e[0] * e[0] + e[1] * e[1])) { LineJoin = LineJoin.Round, StartCap = LineCap.Round, EndCap = LineCap.Round };
        var was = g.Save();
        g.ResetTransform();
        g.DrawPath(pen, there);
        g.Restore(was);
    }

    static void Arc(Graphics g, Color c, float wide, float x, float y, float w, float h, float from, float sweep)
    {
        if (_part == Part.Light) return;
        using var p = new GraphicsPath();
        p.AddArc(x, y, w, h, from, sweep);
        Stroke(g, c, wide, p);
    }

    static void Line(Graphics g, Color c, float wide, float x0, float y0, float x1, float y1)
    {
        if (_part == Part.Light && c != Rim || _part == Part.Body && c == Rim) return;
        using var p = new GraphicsPath();
        p.AddLine(x0, y0, x1, y1);
        Stroke(g, c, wide, p);
    }

    static void Spike(Graphics g, float x, float y, float wide, float tall)
    {
        if (_part == Part.Light) return;
        using var b = new SolidBrush(Tooth);
        g.FillPolygon(b, new PointF[] { new(x - wide, y), new(x + wide, y), new(x, y + tall) });
    }

    static float Pixel(Graphics g) { using var m = g.Transform; return 1 / MathF.Sqrt(m.Elements[0] * m.Elements[0] + m.Elements[1] * m.Elements[1]); }

    /// <summary>Head and neck from the side, in head lengths: ear tip at -0.86, nose at 0.98, neck down to 1.15.</summary>
    static void Head(Graphics g, bool nasty, float rim, bool neck = true, float ears = 0, bool cloth = true)
    {
        void Ear(Color c, float edge, float dx, float dy) => Blob(g, c, 1, edge, -0.17f + dx, 0.00f + dy, -0.16f + dx - ears * 0.3f, -0.34f + dy, -0.04f + dx - ears, -0.86f + dy + ears * 0.5f, 0.06f + dx - ears * 0.4f, -0.50f + dy, 0.13f + dx, -0.12f + dy);
        Ear(Shade, rim, 0.17f, 0.02f); // the far ear
        if (neck)
        {
            Blob(g, Coat, 1, rim, -0.17f, -0.04f, -0.27f, 0.22f, -0.40f, 0.62f, -0.62f, 1.16f, 0.34f, 1.16f, 0.24f, 0.82f, 0.21f, 0.52f, 0.28f, 0.34f);
            Blob(g, Shine, 1, 0, -0.17f, 0.16f, -0.27f, 0.45f, -0.41f, 0.84f, -0.32f, 0.86f, -0.17f, 0.50f, -0.10f, 0.24f);
            Blob(g, Rust, 1, 0, 0.19f, 0.42f, 0.27f, 0.38f, 0.21f, 0.56f, 0.21f, 0.72f, 0.16f, 0.58f);
        }
        if (nasty)
        {
            Blob(g, Gum, 1, rim, 0.34f, 0.20f, 0.62f, 0.20f, 0.84f, 0.26f, 0.80f, 0.42f, 0.58f, 0.44f, 0.36f, 0.36f);
            Blob(g, Shade, 1, 0, 0.38f, 0.24f, 0.74f, 0.27f, 0.72f, 0.38f, 0.44f, 0.35f);
            Blob(g, Hex(0xd9707b), 1, 0, 0.42f, 0.33f, 0.58f, 0.33f, 0.72f, 0.39f, 0.60f, 0.43f, 0.44f, 0.40f);
            Blob(g, Coat, 1, rim, 0.22f, 0.26f, 0.36f, 0.36f, 0.56f, 0.44f, 0.76f, 0.44f, 0.83f, 0.47f, 0.78f, 0.55f, 0.56f, 0.55f, 0.34f, 0.49f, 0.18f, 0.42f); // lower jaw
            Blob(g, Rust, 1, 0, 0.30f, 0.41f, 0.52f, 0.47f, 0.72f, 0.48f, 0.60f, 0.53f, 0.38f, 0.48f);
            for (int i = 0; i < 5; i++) Spike(g, 0.45f + i * 0.062f, 0.415f + i * 0.010f, 0.026f, -0.055f);
            Spike(g, 0.765f, 0.455f, 0.030f, -0.155f);
        }
        // Skull and muzzle
        if (nasty) Blob(g, Coat, 1, rim, -0.18f, 0.02f, -0.10f, -0.13f, 0.10f, -0.20f, 0.28f, -0.14f, 0.41f, -0.03f, 0.66f, 0.01f, 0.90f, 0.03f, 0.97f, 0.10f, 0.92f, 0.20f, 0.72f, 0.22f, 0.50f, 0.22f, 0.34f, 0.30f, 0.20f, 0.42f, -0.02f, 0.36f, -0.16f, 0.20f);
        else Blob(g, Coat, 1, rim, -0.18f, 0.02f, -0.10f, -0.13f, 0.10f, -0.20f, 0.28f, -0.14f, 0.41f, -0.01f, 0.66f, 0.05f, 0.90f, 0.08f, 0.97f, 0.14f, 0.93f, 0.26f, 0.88f, 0.36f, 0.76f, 0.40f, 0.52f, 0.39f, 0.32f, 0.40f, 0.18f, 0.44f, -0.02f, 0.37f, -0.16f, 0.20f);
        float up = nasty ? -0.05f : 0;
        Blob(g, Shine, 1, 0, 0.02f, -0.13f, 0.24f, -0.11f, 0.38f, 0.00f, 0.66f, 0.075f + up, 0.62f, 0.10f + up, 0.36f, 0.05f, 0.20f, -0.05f);
        if (nasty) Blob(g, Rust, 1, 0, 0.30f, 0.20f, 0.52f, 0.10f, 0.72f, 0.07f, 0.84f, 0.13f, 0.82f, 0.19f, 0.52f, 0.21f, 0.34f, 0.29f, 0.24f, 0.33f);
        else Blob(g, Rust, 1, 0, 0.24f, 0.31f, 0.44f, 0.23f, 0.64f, 0.13f, 0.78f, 0.14f, 0.82f, 0.25f, 0.70f, 0.31f, 0.46f, 0.33f, 0.28f, 0.37f);
        if (!nasty)
        {
            Blob(g, Pale, 1, 0, 0.56f, 0.21f, 0.68f, 0.165f, 0.77f, 0.18f, 0.76f, 0.24f, 0.62f, 0.27f);
            Line(g, Shade, 0.022f, 0.90f, 0.30f, 0.66f, 0.345f);
            Line(g, Shade, 0.022f, 0.66f, 0.345f, 0.36f, 0.335f);
        }
        else
        {
            Spike(g, 0.80f, 0.185f, 0.034f, 0.19f); // fangs
            for (int i = 0; i < 6; i++) Spike(g, 0.42f + i * 0.058f, 0.215f - i * 0.004f, 0.028f, 0.060f + (i == 1 ? 0.03f : 0));
            for (int i = 0; i < 3; i++) Spike(g, 0.855f + i * 0.026f, 0.185f, 0.014f, 0.055f);
            for (int i = 0; i < 3; i++) Arc(g, Shade, 0.020f, 0.52f + i * 0.09f, 0.045f, 0.10f, 0.10f, 170, 110); // a wrinkled nose
        }
        if (cloth && neck) Nemes(g, rim); else Oval(g, Rust, 0.02f, 0.21f, 0.045f, 0.060f, 15);
        Ear(Coat, rim, 0, 0);
        Blob(g, Hex(0x8f5136), 1, 0, -0.06f, -0.10f, -0.06f - ears * 0.3f, -0.34f, -0.02f - ears * 0.9f, -0.68f + ears * 0.45f, 0.03f - ears * 0.4f, -0.42f, 0.06f, -0.14f);
        if (neck) Line(g, Gold, 0.050f, -0.115f - ears, -0.50f, 0.045f - ears, -0.53f); // a gold ear ring
        Oval(g, Shade, 0.93f, 0.13f + up, 0.066f, 0.056f, 12);
        Oval(g, Hex(0xffffff, 110), 0.92f, 0.10f + up, 0.026f, 0.012f);
        Oval(g, Pale, 0.31f, -0.085f, 0.046f, 0.030f, 28);
        if (nasty) Oval(g, Hex(0xff3a20, 80), 0.30f, 0.01f, 0.095f, 0.080f);
        Blob(g, nasty ? Hex(0xff6a2e) : Hex(0xb9793c), 1, 0, 0.235f, 0.00f, 0.30f, -0.030f, 0.365f, 0.030f, 0.30f, 0.040f);
        Oval(g, Color.Black, 0.31f, 0.006f, 0.026f, 0.030f);
        Oval(g, Color.White, 0.30f, -0.006f, 0.010f, 0.010f);
        if (nasty) Line(g, Shade, 0.032f, 0.22f, -0.045f, 0.38f, 0.010f);
    }

    /// <summary>The striped headcloth of a pharaoh, with a gold band and a cobra on the brow.</summary>
    static void Nemes(Graphics g, float rim)
    {
        float[] cloth = [0.19f, -0.18f, 0.02f, -0.25f, -0.18f, -0.16f, -0.33f, 0.10f, -0.50f, 0.52f, -0.66f, 1.02f, -0.40f, 1.12f, -0.02f, 1.08f, 0.10f, 0.98f, 0.04f, 0.62f, -0.02f, 0.36f, 0.05f, 0.12f, 0.13f, -0.04f];
        Blob(g, Lapis, 1, rim, cloth);
        if (_part == Part.Light) return;
        using (var path = new GraphicsPath())
        {
            path.AddClosedCurve(Enumerable.Range(0, cloth.Length / 2).Select(i => new PointF(cloth[i * 2], cloth[i * 2 + 1])).ToArray(), 0.35f);
            var was = g.Save();
            g.SetClip(path, CombineMode.Intersect);
            for (int i = 0; i < 13; i++) Line(g, Gold, 0.050f, -0.80f, -0.10f + i * 0.115f, 0.30f, -0.26f + i * 0.115f);
            Line(g, Hex(0x000000, 60), 0.14f, -0.30f, 0.05f, -0.68f, 1.05f); // the back in shade
            g.Restore(was);
        }
        using (var band = new GraphicsPath())
        {
            band.AddCurve(new PointF[] { new(0.20f, -0.17f), new(0.12f, -0.03f), new(0.05f, 0.12f), new(-0.02f, 0.36f), new(0.04f, 0.62f), new(0.10f, 0.98f) }, 0.4f);
            Stroke(g, Gold, 0.050f, band);
        }
        using var cobra = new GraphicsPath();
        cobra.AddCurve(new PointF[] { new(0.17f, -0.17f), new(0.25f, -0.24f), new(0.21f, -0.32f), new(0.29f, -0.37f) }, 0.6f);
        Stroke(g, Gold, 0.045f, cobra);
        Oval(g, Carnelian, 0.285f, -0.37f, 0.022f, 0.018f);
    }

    static void At(Graphics g, float x, float y, float size, float turn, Action draw)
    {
        var was = g.Save();
        g.TranslateTransform(x, y);
        g.RotateTransform(turn);
        g.ScaleTransform(size, size);
        draw();
        g.Restore(was);
    }

    static void Toes(Graphics g, float x, float y, float size)
    {
        for (int i = 0; i < 3; i++) Line(g, Shade, size * 0.10f, x - i * size * 0.34f, y - size * 0.10f, x - i * size * 0.34f - size * 0.10f, y - size * 0.42f);
    }

    static void BowTie(Graphics g, float x, float y, float size, Color c)
    {
        if (_part == Part.Light) return;
        using var b = new SolidBrush(c);
        foreach (int s in (int[])[-1, 1])
        {
            PointF[] wing = [new(x, y - size * 0.12f), new(x + s * size, y - size * 0.46f), new(x + s * size, y + size * 0.46f), new(x, y + size * 0.12f)];
            g.FillPolygon(b, wing);
        }
        Oval(g, c, x, y, size * 0.22f, size * 0.24f);
    }

    static void Collar(Graphics g, bool bow, float x0, float y0, float x1, float y1, float size)
    {
        if (bow)
        {
            Line(g, Hex(0xf5f3ee), size * 0.17f, x0, y0, x1, y1);
            At(g, x1 - size * 0.02f, y1 + size * 0.05f, size * 0.24f, -18, () => BowTie(g, 0, 0, 1, Shade));
            return;
        }
        // A broad collar: rows of gold, lapis, carnelian and turquoise beads
        float dx = x1 - x0, dy = y1 - y0;
        size = MathF.Sqrt(dx * dx + dy * dy) * 0.95f;
        (Color C, float Wide)[] rows = [(Gold, 0.07f), (Lapis, 0.09f), (Gold, 0.04f), (Carnelian, 0.07f), (Gold, 0.04f), (Turquoise, 0.08f), (Gold, 0.05f)];
        float down = 0;
        foreach (var (c, wide) in rows)
        {
            down += wide * size / 2;
            float out_ = down * 0.30f;
            using (var row = new GraphicsPath())
            {
                row.AddCurve(new PointF[] { new(x0 - out_, y0 + down), new(x0 + dx / 2, y0 + dy / 2 + down + size * 0.09f), new(x1 + out_ * 0.7f, y1 + down) }, 0.5f);
                if (_part != Part.Light) Stroke(g, c, wide * size * 1.15f, row);
            }
            down += wide * size / 2;
        }
        for (int i = 1; i < 9; i++) Oval(g, Hex(0xfff0c8), x0 + dx * i / 9, y0 + dy * i / 9 + size * (0.115f + 0.09f * (1 - MathF.Pow(i / 4.5f - 1, 2))), size * 0.016f, size * 0.016f);
    }

    /// <summary>Sitting, 1 unit from paws to ear tips.</summary>
    static void Sitting(Graphics g, bool nasty, bool bow)
    {
        float rim = Pixel(g);
        Blob(g, Shade, 1, rim, 0.06f, -0.34f, 0.11f, -0.18f, 0.12f, -0.04f, 0.22f, -0.005f, 0.24f, -0.03f, 0.175f, -0.07f, 0.17f, -0.20f, 0.20f, -0.36f); // far legs
        Blob(g, Hex(0x6d3816), 1, 0, 0.115f, -0.20f, 0.12f, -0.03f, 0.225f, -0.008f, 0.23f, -0.03f, 0.17f, -0.07f, 0.165f, -0.20f);
        Blob(g, Coat, 1, rim, -0.02f, -0.60f, -0.12f, -0.47f, -0.21f, -0.30f, -0.29f, -0.13f, -0.28f, -0.03f, -0.10f, -0.02f, 0.02f, -0.14f, 0.12f, -0.24f, 0.23f, -0.36f, 0.235f, -0.46f, 0.17f, -0.60f); // back and chest
        Line(g, Coat, 0.030f, -0.27f, -0.05f, -0.34f, -0.035f); // docked tail
        Blob(g, Coat, 1, rim, -0.17f, -0.27f, -0.05f, -0.265f, 0.045f, -0.17f, 0.03f, -0.07f, -0.06f, -0.02f, -0.22f, -0.01f, -0.265f, -0.12f); // thigh
        Blob(g, Shine, 1, 0, -0.15f, -0.245f, -0.05f, -0.24f, 0.015f, -0.165f, -0.04f, -0.17f, -0.14f, -0.20f);
        Blob(g, Rust, 1, rim, -0.13f, -0.045f, 0.00f, -0.052f, 0.08f, -0.045f, 0.105f, -0.018f, 0.09f, 0, -0.14f, 0); // hind foot
        Toes(g, 0.090f, 0, 0.055f);
        Blob(g, Coat, 1, rim, 0.02f, -0.42f, 0.03f, -0.30f, 0.055f, -0.18f, 0.06f, -0.04f, 0.075f, 0, 0.16f, 0, 0.165f, -0.028f, 0.115f, -0.055f, 0.12f, -0.18f, 0.16f, -0.31f, 0.18f, -0.42f); // near foreleg
        Blob(g, Rust, 1, 0, 0.056f, -0.18f, 0.062f, -0.04f, 0.080f, -0.004f, 0.158f, -0.004f, 0.158f, -0.026f, 0.110f, -0.055f, 0.116f, -0.18f, 0.09f, -0.23f);
        Toes(g, 0.150f, 0, 0.050f);
        Blob(g, Shine, 1, 0, -0.04f, -0.53f, 0.05f, -0.46f, 0.07f, -0.34f, 0.03f, -0.36f, -0.05f, -0.44f);
        if (!bow) Blob(g, Rust, 1, 0, 0.165f, -0.44f, 0.222f, -0.455f, 0.215f, -0.385f, 0.175f, -0.335f, 0.18f, -0.39f);
        At(g, 0.095f, -0.765f, 0.262f, 0, () => Head(g, nasty, rim / 0.262f));
        if (bow) Blob(g, Hex(0xf5f3ee), 1, 0, 0.05f, -0.565f, 0.17f, -0.58f, 0.232f, -0.47f, 0.236f, -0.37f, 0.20f, -0.32f, 0.13f, -0.42f);
        if (bow) for (int i = 0; i < 2; i++) Oval(g, Shade, 0.185f + i * 0.018f, -0.475f + i * 0.060f, 0.008f, 0.008f);
        Collar(g, bow, -0.015f, -0.565f, 0.165f, -0.575f, 0.262f);
    }

    /// <summary>Lying with its head up, 1 unit from the floor to the ear tips.</summary>
    static void Lying(Graphics g, bool nasty, bool bow)
    {
        float rim = Pixel(g);
        Blob(g, Hex(0x6d3816), 1, rim, 0.30f, -0.13f, 0.60f, -0.125f, 0.86f, -0.105f, 0.95f, -0.075f, 0.94f, -0.04f, 0.60f, -0.035f, 0.30f, -0.04f); // far foreleg
        Blob(g, Coat, 1, rim, 0.02f, -0.52f, -0.24f, -0.43f, -0.58f, -0.42f, -0.82f, -0.33f, -0.94f, -0.16f, -0.90f, -0.02f, -0.40f, -0.01f, 0.22f, -0.01f, 0.40f, -0.12f, 0.42f, -0.27f, 0.32f, -0.50f);
        Blob(g, Shine, 1, 0, -0.08f, -0.43f, -0.30f, -0.375f, -0.56f, -0.37f, -0.52f, -0.32f, -0.26f, -0.32f, -0.04f, -0.36f);
        Blob(g, Coat, 1, rim, -0.66f, -0.38f, -0.50f, -0.36f, -0.42f, -0.24f, -0.46f, -0.10f, -0.56f, -0.01f, -0.88f, -0.01f, -0.93f, -0.15f, -0.82f, -0.31f); // thigh
        Blob(g, Shine, 1, 0, -0.68f, -0.34f, -0.53f, -0.32f, -0.47f, -0.22f, -0.55f, -0.24f, -0.68f, -0.29f);
        Blob(g, Rust, 1, rim, -0.60f, -0.085f, -0.42f, -0.09f, -0.29f, -0.075f, -0.25f, -0.035f, -0.28f, 0, -0.60f, 0);
        Toes(g, -0.275f, 0, 0.085f);
        Blob(g, Coat, 1, rim, 0.02f, -0.34f, 0.00f, -0.10f, 0.10f, 0, 0.50f, 0, 0.78f, 0, 0.83f, -0.04f, 0.78f, -0.085f, 0.52f, -0.10f, 0.30f, -0.13f, 0.27f, -0.32f); // near foreleg
        Blob(g, Rust, 1, 0, 0.42f, -0.095f, 0.62f, -0.085f, 0.78f, -0.075f, 0.82f, -0.04f, 0.775f, -0.008f, 0.44f, -0.010f, 0.36f, -0.05f);
        Toes(g, 0.795f, 0, 0.085f);
        Blob(g, Shine, 1, 0, 0.06f, -0.32f, 0.20f, -0.30f, 0.22f, -0.16f, 0.12f, -0.14f, 0.06f, -0.20f);
        if (!bow) Blob(g, Rust, 1, 0, 0.33f, -0.29f, 0.395f, -0.27f, 0.385f, -0.16f, 0.33f, -0.13f, 0.34f, -0.20f);
        At(g, 0.20f, -0.665f, 0.385f, 0, () => Head(g, nasty, rim / 0.385f));
        if (bow) Blob(g, Hex(0xf5f3ee), 1, 0, 0.23f, -0.39f, 0.33f, -0.36f, 0.40f, -0.22f, 0.36f, -0.13f, 0.29f, -0.22f);
        Collar(g, bow, 0.035f, -0.375f, 0.300f, -0.390f, 0.385f);
    }

    static Image? _inTuxedo;
    /// <summary>Louie himself, for beside the app's name and in the 3D drawer.</summary>
    public static Image InTuxedo => _inTuxedo ??= Picture();
    static Bitmap Picture()
    {
        var b = new Bitmap(256, 256);
        using var g = Graphics.FromImage(b);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.SetClip(new Rectangle(0, 0, 256, 252));
        At(g, 104, 122, 140, 0, () => Whole(() => Head(g, false, 3f / 140)));
        Blob(g, Hex(0xf5f3ee), 1, 0, 44, 214, 76, 226, 132, 214, 140, 236, 160, 262, 20, 262);
        BowTie(g, 122, 226, 30, Shade);
        return b;
    }

    static Bitmap? _yard;
    static (int, int, float) _yardFor;
    /// <summary>Drawn once for each window size and kept, so it costs a running test nothing.</summary>
    public static void Yard(Graphics g, float w, float h)
    {
        float k = g.Transform.Elements[0];
        var want = (Math.Max(1, (int)MathF.Ceiling(w * k)), Math.Max(1, (int)MathF.Ceiling(h * k)), k);
        if (_yard is null || want != _yardFor)
        {
            _yard?.Dispose();
            _yard = new Bitmap(want.Item1, want.Item2, System.Drawing.Imaging.PixelFormat.Format32bppPArgb);
            _yardFor = want;
            using var f = Graphics.FromImage(_yard);
            f.SmoothingMode = SmoothingMode.AntiAlias;
            f.ScaleTransform(k, k);
            Evening(f, w, h);
        }
        g.DrawImage(_yard, new RectangleF(0, 0, want.Item1 / k, want.Item2 / k));
    }

    /// <summary>One sign of the writing on the wall, in a box from -0.5 to 0.5. All drawn here, after the real ones; one of them is a drumstick.</summary>
    static void Glyph(Graphics g, Color c, int which)
    {
        const float Ink = 0.085f;
        using var fill = new SolidBrush(c);
        void Curve(params float[] xy) { using var p = new GraphicsPath(); p.AddCurve(Enumerable.Range(0, xy.Length / 2).Select(i => new PointF(xy[i * 2], xy[i * 2 + 1])).ToArray(), 0.5f); Stroke(g, c, Ink, p); }
        void Solid(params float[] xy) { using var p = new GraphicsPath(); p.AddClosedCurve(Enumerable.Range(0, xy.Length / 2).Select(i => new PointF(xy[i * 2], xy[i * 2 + 1])).ToArray(), 0.35f); g.FillPath(fill, p); }
        void Dot(float x, float y, float rx, float ry) => g.FillEllipse(fill, x - rx, y - ry, rx * 2, ry * 2);
        switch (which)
        {
            case 0: Arc(g, c, Ink, -0.17f, -0.48f, 0.34f, 0.44f, 0, 360); Line(g, c, Ink * 1.4f, 0, -0.04f, 0, 0.48f); Line(g, c, Ink * 1.4f, -0.28f, 0.06f, 0.28f, 0.06f); break; // ankh
            case 1: Curve(-0.48f, 0.02f, -0.10f, -0.20f, 0.44f, 0.02f); Curve(-0.48f, 0.02f, -0.10f, 0.13f, 0.44f, 0.02f); Curve(-0.46f, -0.18f, -0.08f, -0.36f, 0.46f, -0.18f); Dot(-0.06f, -0.03f, 0.11f, 0.11f); Line(g, c, Ink, -0.10f, 0.12f, -0.14f, 0.40f); Curve(0.02f, 0.12f, 0.16f, 0.36f, 0.36f, 0.36f, 0.36f, 0.22f, 0.26f, 0.24f); break; // the eye of Horus
            case 2: for (int i = -1; i <= 1; i++) Curve([.. Enumerable.Range(0, 9).SelectMany(n => (float[])[-0.48f + n * 0.12f, i * 0.25f + (n % 2 == 0 ? 0.05f : -0.05f)])]); break; // water
            case 3: Arc(g, c, Ink, -0.32f, -0.32f, 0.64f, 0.64f, 0, 360); Dot(0, 0, 0.09f, 0.09f); break; // sun
            case 4: Solid(-0.05f, 0.44f, -0.09f, -0.30f, 0.06f, -0.48f, 0.20f, -0.34f, 0.12f, 0.05f, 0.02f, 0.10f, 0.01f, 0.46f); break; // reed
            case 5: Solid(-0.34f, 0.14f, -0.20f, -0.14f, -0.16f, -0.34f, -0.02f, -0.44f, 0.12f, -0.36f, 0.12f, -0.20f, 0.22f, 0.02f, 0.10f, 0.22f, -0.12f, 0.24f, -0.46f, 0.40f); Line(g, c, Ink, 0.10f, -0.34f, 0.24f, -0.27f); Line(g, c, Ink * 0.8f, 0.02f, 0.20f, 0.02f, 0.46f); Line(g, c, Ink * 0.8f, 0.02f, 0.46f, 0.20f, 0.46f); break; // falcon
            case 6: Dot(0, 0.08f, 0.21f, 0.27f); Dot(0, -0.27f, 0.13f, 0.10f); foreach (int m in (int[])[-1, 1]) { Curve(m * 0.12f, -0.12f, m * 0.36f, -0.24f, m * 0.24f, -0.46f); Line(g, c, Ink * 0.8f, m * 0.18f, 0.08f, m * 0.42f, 0.08f); Curve(m * 0.14f, 0.24f, m * 0.36f, 0.30f, m * 0.32f, 0.48f); } break; // scarab
            case 7: Curve(-0.48f, 0.18f, -0.28f, -0.04f, -0.08f, 0.18f, 0.12f, -0.04f, 0.30f, 0.12f, 0.36f, -0.20f); Dot(0.40f, -0.22f, 0.11f, 0.07f); break; // viper
            case 8: Line(g, c, Ink * 2.2f, 0, 0.44f, 0, -0.40f); for (int i = 0; i < 4; i++) Line(g, c, Ink, -0.22f, -0.42f + i * 0.13f, 0.22f, -0.42f + i * 0.13f); Line(g, c, Ink, -0.20f, 0.45f, 0.20f, 0.45f); break; // djed pillar
            case 9: g.FillPolygon(fill, new PointF[] { new(-0.46f, 0.36f), new(0, -0.38f), new(0.46f, 0.36f) }); break; // pyramid
            case 10: { using var half = new GraphicsPath(); half.AddArc(-0.40f, -0.28f, 0.80f, 0.60f, 0, 180); half.CloseFigure(); g.FillPath(fill, half); break; } // basket
            case 11: g.RotateTransform(28); Solid(0, -0.44f, 0.26f, -0.16f, 0.13f, 0.10f, 0, 0.14f, -0.13f, 0.10f, -0.26f, -0.16f); Line(g, c, Ink * 1.3f, 0, 0.10f, 0, 0.40f); Dot(-0.06f, 0.43f, 0.07f, 0.06f); Dot(0.06f, 0.43f, 0.07f, 0.06f); break; // a drumstick
            default: // the sitting dog, ears up
                Solid(-0.28f, 0.44f, -0.26f, 0.14f, -0.08f, -0.14f, -0.02f, -0.30f, 0.10f, -0.28f, 0.36f, -0.20f, 0.35f, -0.12f, 0.15f, -0.08f, 0.17f, 0.14f, 0.20f, 0.44f);
                Solid(-0.04f, -0.24f, 0.00f, -0.52f, 0.10f, -0.26f); break;
        }
    }

    /// <summary>A row or column of signs between two lines, as on the papyrus.</summary>
    static void Writing(Graphics g, float x, float y, float size, int count, bool across, int seed, int alpha)
    {
        var dice = new Random(seed);
        int before = -1;
        for (int i = 0; i < count; i++)
        {
            int sign;
            do sign = dice.Next(13); while (sign == before);
            before = sign;
            var c = dice.Next(7) switch { 0 => Hex(0x5fb8d8, alpha), 1 => Hex(0xe8603c, alpha), _ => Hex(0xf3cf8a, alpha) };
            At(g, x + (across ? i * size * 1.24f : 0), y + (across ? 0 : i * size * 1.24f), size, 0, () => Glyph(g, c, sign));
        }
    }

    static void Pyramid(Graphics g, float x, float ground, float half, float tall, int haze)
    {
        PointF top = new(x, ground - tall), left = new(x - half, ground), right = new(x + half, ground), edge = new(x + half * 0.34f, ground);
        void Side(Color c, params PointF[] p) { using var b = new SolidBrush(c); g.FillPolygon(b, p); }
        Side(Hex(0xc67a34), left, top, edge);
        Side(Hex(0x5a2d16), edge, top, right);
        var dice = new Random((int)x);
        using (var gap = new Pen(Hex(0x4a230f, 90), 1))
        {
            int rows = (int)(tall / 11);
            for (int i = 1; i < rows; i++) // courses of stone
            {
                float f = i / (float)rows, y = ground - tall + tall * f, a = x - half * f, b = x + half * 0.34f * f, c = x + half * f;
                g.DrawLine(gap, a, y, b, y);
                g.DrawLine(gap, b, y, c, y);
                for (float at = a + dice.Next(20); at < b; at += 24) g.DrawLine(gap, at, y, at, Math.Min(ground, y + 11));
            }
        }
        const float Cap = 0.13f; // the last of the smooth casing, in gold
        Side(Hex(0xf6c65a), new(x - half * Cap, ground - tall * (1 - Cap)), top, new(x + half * 0.34f * Cap, ground - tall * (1 - Cap)));
        Side(Hex(0xa8661f), new(x + half * 0.34f * Cap, ground - tall * (1 - Cap)), top, new(x + half * Cap, ground - tall * (1 - Cap)));
        Side(Hex(0xb8602a, haze), left, top, right);
    }

    /// <summary>Evening at the pyramids, with the writing on the wall and the dogs keeping watch.</summary>
    static void Evening(Graphics g, float w, float h)
    {
        float sand = h * 0.80f;
        using (var dusk = new LinearGradientBrush(new RectangleF(0, -1, w, sand + 2), Hex(0x1c1420), Hex(0xb95c22), 90f)) { g.FillRectangle(dusk, 0, 0, w, sand); using var under = new SolidBrush(Hex(0x9a5524)); g.FillRectangle(under, 0, sand - 1, w, h - sand + 1); }
        using (var sun = new GraphicsPath())
        {
            sun.AddEllipse(w * 0.02f, h * 0.10f, w * 0.60f, h * 0.90f);
            using var glow = new PathGradientBrush(sun) { CenterColor = Hex(0xffb35c, 150), SurroundColors = [Hex(0xffb35c, 0)] };
            g.FillPath(glow, sun);
        }
        using (var disc = new SolidBrush(Hex(0xffc864, 210))) g.FillEllipse(disc, w * 0.32f - 62, h * 0.56f - 62, 124, 124);

        // Columns of writing on the sky, as on a painted papyrus; clearest at the sides
        using (var line = new Pen(Hex(0xf3cf8a, 34), 1.4f))
            for (int i = 0; i * 46 < w; i++)
            {
                float x = i * 46 + 6, side = Math.Abs(x / w - 0.5f) * 2;
                g.DrawLine(line, x, 38, x, sand);
                Writing(g, x + 23, 118, 29, (int)((sand - 130) / 36), false, 100 + i, 34 + (int)(66 * side * side));
            }

        Pyramid(g, w * 0.16f, sand + 4, w * 0.17f, h * 0.29f, 70);
        Pyramid(g, w * 0.86f, sand + 4, w * 0.20f, h * 0.35f, 60);
        Pyramid(g, w * 0.53f, sand + 6, w * 0.27f, h * 0.51f, 25);
        using (var ground = new LinearGradientBrush(new RectangleF(0, sand - 1, w, h - sand + 2), Hex(0x9a5524), Hex(0x3a1c0d), 90f))
        using (var dunes = new GraphicsPath())
        {
            dunes.AddCurve(new PointF[] { new(-20, sand + 14), new(w * 0.2f, sand - 5), new(w * 0.45f, sand + 10), new(w * 0.7f, sand - 6), new(w + 20, sand + 12) }, 0.5f);
            dunes.AddLine(w + 20, h + 5, -20, h + 5);
            g.FillPath(ground, dunes);
        }
        using (var ripple = new Pen(Hex(0xf0b46a, 30), 1.2f))
            for (int i = 0; i < 9; i++) g.DrawCurve(ripple, Enumerable.Range(0, 12).Select(n => new PointF(n * w / 11, sand + 24 + i * 20 + 5 * MathF.Sin(n * 1.7f + i * 2.3f))).ToArray());
        Writing(g, 18, h - 8, 12, (int)(w / 15), true, 7, 120); // a frieze along the very bottom

        void Put(float x, float y, float size, bool left, Action draw)
        {
            var was = g.Save();
            g.TranslateTransform(x, y);
            g.ScaleTransform(left ? -size : size, size);
            Whole(draw);
            g.Restore(was);
        }
        void Bust(bool nasty) { Head(g, nasty, Pixel(g)); Collar(g, false, -0.66f, 0.90f, 0.30f, 0.88f, 0.9f); }
        // Big heads behind the upper cards
        float top = h * 0.36f;
        Put(w * 0.135f, top, 124, false, () => Bust(false));
        Put(w * 0.42f, top - 8, 128, true, () => Bust(true));
        Put(w * 0.63f, top - 2, 124, false, () => Bust(true));
        Put(w * 0.91f, top, 124, true, () => Bust(false));
        // The watch along the bottom, Louie in his bow tie among them
        float feet = h - 16;
        Put(w * 0.075f, feet, 228, false, () => Sitting(g, false, false));
        Put(w * 0.265f, feet, 196, false, () => Lying(g, true, false));
        Put(w * 0.475f, feet, 240, false, () => Sitting(g, false, true));
        Put(w * 0.695f, feet, 196, true, () => Lying(g, false, false));
        Put(w * 0.925f, feet, 228, true, () => Sitting(g, true, false));
    }

    /// <summary>Satin along the edge of each card.</summary>
    public static void Satin(Graphics g, RectangleF r)
    {
        using var glass = Ui.Rounded(RectangleF.Inflate(r, -1.5f, -1.5f), Theme.Now.Corner - 1.5f);
        using var satin = new LinearGradientBrush(new RectangleF(r.X, r.Y - 1, r.Width, r.Height + 2), Hex(0xffe2c6, 100), Hex(0xffe2c6, 10), 75f);
        using var rim = new Pen(satin, 1.4f);
        g.DrawPath(rim, glass);
    }

    /// <summary>One gallop, 1 unit from paws to ears, paws at 0, 0. Run is where in its stride the dog is.</summary>
    static void Running(Graphics g, float run)
    {
        float rim = Pixel(g), dip = 0.035f * MathF.Sin(run * 2 + 0.6f), stretch = 0.03f * MathF.Sin(run);
        void Leg(bool rear, float phase, bool far)
        {
            float a = MathF.Sin(run + phase), lift = Math.Max(0, MathF.Cos(run + phase));
            float hx = rear ? -0.44f : 0.26f, hy = (rear ? -0.50f : -0.44f) + dip, fx = hx + 0.40f * a, fy = -0.025f - 0.22f * lift;
            float kx = (hx + fx) / 2 + (rear ? 0.07f : -0.04f), ky = (hy + fy) / 2 - 0.02f, ax = kx + (fx - kx) * 0.55f + (rear ? -0.07f : 0), ay = ky + (fy - ky) * 0.55f;
            Color fur = far ? Shade : Coat, foot = far ? Hex(0x6d3816) : Rust;
            for (int pass = 0; pass < 2; pass++)
            {
                float grow = pass == 0 ? rim * 2 : 0;
                Line(g, pass == 0 ? Rim : fur, 0.150f + grow, hx, hy, (hx + kx) / 2, (hy + ky) / 2);
                Line(g, pass == 0 ? Rim : fur, 0.095f + grow, (hx + kx) / 2, (hy + ky) / 2, kx, ky);
                Line(g, pass == 0 ? Rim : foot, 0.062f + grow, kx, ky, ax, ay);
                Line(g, pass == 0 ? Rim : foot, 0.052f + grow, ax, ay, fx, fy);
                Line(g, pass == 0 ? Rim : foot, 0.055f + grow, fx, fy, fx + 0.055f, fy + 0.005f);
            }
        }
        Leg(false, 0.8f, true);
        Leg(true, 3.7f, true);
        Line(g, Rim, 0.045f + rim * 2, -0.54f, -0.60f + dip, -0.63f, -0.68f + dip); // docked tail
        Line(g, Coat, 0.045f, -0.54f, -0.60f + dip, -0.63f, -0.68f + dip);
        Blob(g, Coat, 1, rim, 0.30f, -0.70f - dip, 0.02f, -0.665f, -0.32f - stretch, -0.68f + dip, -0.55f - stretch, -0.60f + dip, -0.55f, -0.44f + dip, -0.32f, -0.44f, -0.12f, -0.42f, 0.12f, -0.32f - dip, 0.34f, -0.34f - dip, 0.45f, -0.50f - dip, 0.44f, -0.64f - dip);
        Blob(g, Shine, 1, 0, 0.22f, -0.645f - dip, -0.05f, -0.625f, -0.36f, -0.635f + dip, -0.30f, -0.585f + dip, -0.02f, -0.575f, 0.20f, -0.575f - dip);
        Blob(g, Rust, 1, 0, 0.36f, -0.50f - dip, 0.43f, -0.54f - dip, 0.40f, -0.42f - dip, 0.34f, -0.40f - dip);
        Leg(false, 0, false);
        Leg(true, 2.9f, false);
        At(g, 0.55f, -0.845f - dip, 0.36f, -4, () =>
        {
            Blob(g, Coat, 1, rim / 0.36f, -0.10f, -0.02f, -0.46f, 0.28f, -0.92f, 0.50f, -0.40f, 1.02f, 0.02f, 0.64f, 0.26f, 0.34f); // neck, stretched forward
            Blob(g, Shine, 1, 0, -0.16f, 0.12f, -0.48f, 0.38f, -0.60f, 0.50f, -0.44f, 0.50f, -0.14f, 0.26f);
            Head(g, true, rim / 0.36f, false, 0.30f);
            Line(g, Gold, 0.17f, -0.34f, 0.24f, 0.02f, 0.56f);
            Line(g, Lapis, 0.07f, -0.34f, 0.24f, 0.02f, 0.56f);
        });
    }

    /// <summary>A chicken drumstick running right on little legs, looking back at what is behind it.</summary>
    static void Drumstick(Graphics g, float run)
    {
        float hop = -0.07f * MathF.Abs(MathF.Sin(run));
        foreach (float phase in (float[])[MathF.PI, 0])
        {
            float a = MathF.Sin(run + phase), up = Math.Max(0, MathF.Cos(run + phase)), fx = 0.20f * a, fy = -0.03f - 0.10f * up;
            Line(g, Hex(0xf2c46b), 0.055f, 0.02f, -0.24f + hop, fx, fy);
            Line(g, Hex(0xf2c46b), 0.055f, fx, fy, fx + 0.09f, fy);
        }
        var was = g.Save();
        g.TranslateTransform(0, -0.44f + hop);
        g.RotateTransform(-24 + 5 * MathF.Sin(run));
        Line(g, Hex(0xf7efdc), 0.10f, 0, -0.20f, 0, -0.52f); // the bone
        Oval(g, Hex(0xf7efdc), -0.06f, -0.55f, 0.070f, 0.065f);
        Oval(g, Hex(0xf7efdc), 0.06f, -0.55f, 0.070f, 0.065f);
        Blob(g, Hex(0x8a4a16), 0, 0, 0, -0.40f, 0.10f, -0.36f, 0.27f, -0.06f, 0.26f, 0.14f, 0, 0.28f);
        Blob(g, Hex(0xd98a32), 0, 0, 0, -0.37f, 0.08f, -0.33f, 0.235f, -0.06f, 0.22f, 0.11f, 0, 0.235f);
        Oval(g, Hex(0xf3b765), 0.09f, -0.11f, 0.045f, 0.10f, -18);
        foreach (var (x, y) in ((float, float)[])[(-0.12f, 0.12f), (0.05f, 0.17f), (0.15f, 0.08f), (-0.05f, -0.24f)]) Oval(g, Hex(0x9c5519), x, y, 0.022f, 0.016f);
        foreach (float x in (float[])[-0.075f, 0.075f])
        {
            Oval(g, Color.White, x, -0.04f, 0.070f, 0.085f);
            Oval(g, Color.Black, x - 0.030f, -0.03f, 0.034f, 0.042f); // looking back
        }
        Oval(g, Hex(0x4a1508), 0.01f, 0.105f, 0.050f, 0.040f);
        g.Restore(was);
    }

    const int Poses = 16;
    static readonly Dictionary<(bool Dog, int Tall, bool Left, int Pose), Bitmap> _poses = [];
    /// <summary>One pose of a runner, drawn the first time and kept: running them costs the test next to nothing.</summary>
    static Bitmap Pose(bool dog, int tall, bool left, int pose)
    {
        if (_poses.TryGetValue((dog, tall, left, pose), out var kept)) return kept;
        if (_poses.Count > 900) { foreach (var old in _poses.Values) old.Dispose(); _poses.Clear(); } // the window was resized many times
        var b = new Bitmap(tall * (dog ? 2 : 1) + 4, (int)(tall * 1.2f) + 2, System.Drawing.Imaging.PixelFormat.Format32bppPArgb);
        using var g = Graphics.FromImage(b);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.TranslateTransform(b.Width / 2f, b.Height - 1);
        g.ScaleTransform(left ? -tall : tall, tall);
        float run = pose * MathF.Tau / Poses;
        if (dog) { g.TranslateTransform(-0.12f, 0); Whole(() => Running(g, run)); } else Drumstick(g, run);
        return _poses[(dog, tall, left, pose)] = b;
    }

    /// <summary>
    /// A stampede of drumsticks with one Doberman behind them. They cross the upper lane to the right, then come back along the lower one,
    /// so there is only ever one dog.
    /// </summary>
    public static void Chase(Graphics g, RectangleF lane, int number)
    {
        const int crowd = 46;
        const float speed = 150, space = 27;
        float k = g.Transform.Elements[0], leg = lane.Width + 160, size = lane.Height / 1.13f;
        double now = Environment.TickCount64 / 1000.0;
        float dog = (float)(now * speed % (leg * 2)), t = (float)(now % 1000);
        bool left = number % 2 == 1;
        var was = g.Save();
        g.SetClip(lane, CombineMode.Intersect);
        g.ResetTransform(); // the poses are drawn at their final size
        void Put(bool isDog, float ahead, float tall, double strides)
        {
            float x = (dog + ahead) % (leg * 2) - (left ? leg : 0) - 80;
            if (x < -70 || x > lane.Width + 70) return;
            var b = Pose(isDog, Math.Max(8, (int)(tall * k)), left, (int)(strides * Poses) % Poses);
            g.DrawImage(b, new Rectangle((int)((left ? lane.Width - x : x) * k) - b.Width / 2, (int)((lane.Bottom - 1) * k) - b.Height + 1, b.Width, b.Height));
        }
        Put(true, 6 * MathF.Sin(t * 1.3f), size, now * 2.1);
        for (int i = 0; i < crowd; i++)
        {
            int odd = i * 7919 % 13; // each a little different in size, pace and place
            Put(false, 62 + i * space + odd % 5 * 3 + 6 * MathF.Sin(t * (1.4f + odd * 0.09f) + i * 2.1f), size * (0.76f + odd % 4 * 0.07f), now * (2.7 + odd * 0.04) + i * 0.37);
        }
        g.Restore(was);
    }
}
