using System.Drawing.Drawing2D;
using System.Drawing.Text;

namespace PCLoadMonitor;

/// <summary>
/// A drawer on the dashboard's right edge: a tab that is always there, and opens at once when clicked.
/// The dashboard owns it, so it moves with the dashboard and can never end up behind it.
/// </summary>
public sealed class SidePanel : Form
{
    readonly Dashboard _dash;
    readonly Control _content;
    readonly string _label;
    readonly int _slot;
    readonly bool _low;
    const int Tabs = 4;
    readonly Tab _tab;
    bool _placing;
    (Rectangle Tab, Rectangle Contents) _shape; // the parts of the window that are not cut away
    Action<GuestPlace>? _guest;

    /// <summary>Where another process's window has to be to look like part of this drawer.</summary>
    public readonly record struct GuestPlace(Rectangle Area, int FullWidth, bool Visible, bool OnTop);

    public bool IsOpen { get; private set; }
    public event Action? Changed;
    /// <summary>Height when open.</summary>
    public int Tall => _content is TableLayoutPanel ? Math.Min(_content.PreferredSize.Height, Screen.FromControl(_dash).WorkingArea.Height) : _content.Height; // the settings scroll on a low screen

    float D => _dash.DeviceDpi / 96f;
    int TabWidth => (int)(30 * D);
    int Full => TabWidth + _content.Width;

    /// <param name="slot">Which tab from the top, 0 to 3.</param>
    /// <param name="low">The contents line up with the bottom of the dashboard instead of the top.</param>
    public SidePanel(Dashboard dash, string label, Control content, int slot, bool low = false)
    {
        (_dash, _label, _content, _slot, _low) = (dash, label, content, slot, low);
        Text = "PC Load Letter: " + label.ToLowerInvariant();
        Icon = Ui.AppIcon;
        Font = new Font("Segoe UI", 11f);
        FormBorderStyle = FormBorderStyle.None;
        ShowInTaskbar = false;
        StartPosition = FormStartPosition.Manual;
        KeyPreview = true;
        _tab = new Tab(this);
        Controls.Add(content);
        Controls.Add(_tab);
        // Last, or what was added later would keep its unscaled size on a display set to 125% or more
        AutoScaleDimensions = new SizeF(96, 96);
        AutoScaleMode = AutoScaleMode.Dpi;
        _tab.Click += (_, _) => Toggle();
        KeyDown += (_, e) => { if (e.KeyCode == Keys.Escape) Toggle(false); };
        dash.Shown += (_, _) => { Show(dash); TopMost = dash.TopMost; Place(); dash.Activate(); };
        dash.Move += (_, _) => Place();
        dash.Resize += (_, _) => Place();
        dash.Activated += (_, _) => { if (_guest != null) Place(); }; // the click raised the dashboard; raise the guest again
        FormClosing += (_, e) => { if (e.CloseReason == CloseReason.UserClosing) { e.Cancel = true; Toggle(false); } };
    }

    protected override bool ShowWithoutActivation => true;

    /// <summary>Lets another process's window take the place of the contents, or, with null, gives them back.</summary>
    public void Host(Action<GuestPlace>? guest) { _guest = guest; Place(); }

    public void Toggle() => Toggle(!IsOpen);
    public void Toggle(bool open, bool focus = true)
    {
        if (IsOpen == open) return;
        IsOpen = open;
        if (open) BringToFront();
        Place();
        _tab.Invalidate();
        Update(); // paint it all now, before anything else gets a turn
        if (open) { if (focus) Activate(); } else if (focus) _dash.Activate();
        Changed?.Invoke();
    }

    public void Place()
    {
        if (_placing || !IsHandleCreated) return;
        if (_dash.WindowState == FormWindowState.Minimized) { _guest?.Invoke(new(default, 0, false, false)); return; }
        _placing = true;
        var edge = _dash.RectangleToScreen(_dash.ClientRectangle);
        var screen = Screen.FromControl(_dash).WorkingArea;
        int tab = TabWidth, tall = Tall, gap = (int)(3 * D);
        // The tabs share the edge equally and stay put; the contents open beside them
        int tabTall = (edge.Height - gap * (Tabs - 1)) / Tabs, tabTop = edge.Top + _slot * (tabTall + gap);
        int top = _low ? edge.Bottom - tall : edge.Top;
        top = Math.Max(screen.Top, Math.Min(top, screen.Bottom - tall));
        // Beside the dashboard; with no room there, an open one goes over its right-hand side
        int full = Full, x = IsOpen ? Math.Min(edge.Right, screen.Right - full) : edge.Right;
        // The window always has its open size, and a closed one has its contents cut away: resizing it to open or close would flicker
        int y = Math.Min(top, tabTop), bottom = Math.Max(top + tall, tabTop + tabTall);
        _tab.Bounds = new Rectangle(0, tabTop - y, tab, tabTall);
        _content.Location = new Point(tab, top - y);
        if (_content is TableLayoutPanel) _content.Height = tall;
        Bounds = new Rectangle(x, y, full, bottom - y);
        var shape = (_tab.Bounds, IsOpen && _guest is null ? new Rectangle(tab, top - y, full - tab, tall) : default);
        if (shape != _shape || Region is null)
        {
            _shape = shape;
            var (old, cut) = (Region, new Region(shape.Item1)); // leaves the other tabs clickable
            cut.Union(shape.Item2);
            Region = cut;
            old?.Dispose();
        }
        // A closed drawer never covers the dashboard: without room, the button in the toolbar opens it
        Visible = IsOpen || edge.Right + tab <= screen.Right;
        _guest?.Invoke(new(new Rectangle(x + tab, top, full - tab, tall), full - tab, IsOpen, _dash.TopMost || x < edge.Right));
        _placing = false;
    }

    /// <summary>The handle, with its name written down its length.</summary>
    sealed class Tab : Control
    {
        readonly SidePanel _panel;
        bool _over;

        public Tab(SidePanel panel)
        {
            _panel = panel;
            DoubleBuffered = ResizeRedraw = true;
            Cursor = Cursors.Hand;
            AccessibleName = panel._label;
        }

        protected override void OnMouseEnter(EventArgs e) { _over = true; Invalidate(); }
        protected override void OnMouseLeave(EventArgs e) { _over = false; Invalidate(); }

        protected override void OnPaint(PaintEventArgs e) => Theme.With(Theme.Chosen, () => Draw(e));
        void Draw(PaintEventArgs e)
        {
            var g = e.Graphics;
            float k = _panel.D;
            var back = _over || _panel.IsOpen ? Theme.Track : Theme.Raised;
            g.Clear(back);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = TextRenderingHint.AntiAlias;
            using (var edge = new Pen(Theme.Edge)) g.DrawRectangle(edge, 0, 0, Width - 1, Height - 1);
            using (var line = new SolidBrush(Theme.Accent)) g.FillRectangle(line, 0, 0, 3 * k, Height);
            using var ink = new SolidBrush(Theme.Ink);
            using var arrow = new Pen(Theme.Accent, 2 * k);
            float x = Width / 2f + k, way = _panel.IsOpen ? 3.5f * k : -3.5f * k;
            g.DrawLines(arrow, new PointF[] { new(x + way, 15 * k), new(x - way, 21 * k), new(x + way, 27 * k) });
            using var full = new Font(Theme.Mono, 14 * k, FontStyle.Bold, GraphicsUnit.Pixel);
            // Smaller where the tab is short, to stay clear of the arrow
            float fits = Math.Clamp((Height - 64 * k) / Lang.Size(g, Lang.Apart(_panel._label), full, 4000).Width, 0.6f, 1);
            using var font = new Font(Theme.Mono, 14 * k * fits, FontStyle.Bold, GraphicsUnit.Pixel);
            using var mid = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center };
            g.TranslateTransform(x, Height / 2f);
            g.RotateTransform(90);
            Lang.Put(g, Lang.Apart(_panel._label), font, ink, 0, 0, mid);
        }
    }
}

/// <summary>What the 3D drawer shows while the 3D test is not drawing in it: the choice of level.</summary>
public sealed class GpuMenu : Control
{
    readonly MainForm _main;
    int _over = -1;

    public GpuMenu(MainForm main)
    {
        _main = main;
        DoubleBuffered = true;
        Size = new Size(PrinterWindow.ViewSize, PrinterWindow.ViewSize + PrinterWindow.HudSize);
    }

    float K => Width / (float)PrinterWindow.ViewSize;
    static RectangleF Row(int i) => new(20, 220 + i * 63, 380, 58);
    int At(Point p) { for (int i = 0; i < 4; i++) if (Row(i).Contains(p.X / K, p.Y / K)) return i; return -1; }
    bool Idle => !_main.Running;

    protected override void OnMouseMove(MouseEventArgs e)
    {
        int at = Idle ? At(e.Location) : -1;
        if (at == _over) return;
        _over = at;
        Cursor = at < 0 ? Cursors.Default : Cursors.Hand;
        Invalidate();
    }
    protected override void OnMouseLeave(EventArgs e) { _over = -1; Invalidate(); }
    protected override void OnMouseUp(MouseEventArgs e)
    {
        if (e.Button == MouseButtons.Left && Idle && At(e.Location) is >= 0 and var i) { _main.GpuChoice = i; Invalidate(); _main.Dash.Refreshed(); }
    }

    protected override void OnPaint(PaintEventArgs e) => Theme.With(Theme.Chosen, () => Draw(e));
    void Draw(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.Clear(Theme.Page);
        g.ScaleTransform(K, K);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
        g.InterpolationMode = InterpolationMode.HighQualityBicubic;
        g.DrawImage(Ui.Mascot, new RectangleF(150, 14, 120, 120));
        using var title = new Font(Theme.Title, 21, GraphicsUnit.Pixel);
        using var text = new Font(Theme.Mono, 13.4f, GraphicsUnit.Pixel);
        using var name = new Font(Theme.Mono, 15, FontStyle.Bold, GraphicsUnit.Pixel);
        using var ink = new SolidBrush(Theme.Ink);
        using var muted = new SolidBrush(Theme.Muted);
        using var accent = new SolidBrush(Theme.Accent);
        using var mid = new StringFormat { Alignment = StringAlignment.Center };
        Lang.Put(g, "3D GPU test", title, ink, new RectangleF(0, 142, 420, 28), mid);
        string say = Idle ? _main.GpuChoice > 0 ? Theme.Now.Pepe ? "Pick a level, then press START. Pepe has his temple here." : Theme.Now.Soyjak ? "Pick a level, then press START. The Soyjaks run here." : Theme.Now.Retro ? "Pick a level, then press START. The boomers are grilling here." : Theme.Now.Louie ? "Pick a level, then press START. Louie guards the pyramid here." : Theme.Now.Raccoon ? "Pick a level, then press START. The raccoons eat here." : "Pick a level, then press START. The printer runs here." : "The 3D test is off. Pick a level to turn it on."
            : _main.GpuChoice > 0 ? _main.GpuStopped ? "The 3D test is not running. See the live log." : "Starting the 3D test..." : "The 3D test is off for this run.";
        Lang.Put(g, say, text, muted, new RectangleF(10, 174, 400, 40), mid);
        for (int i = 0; i < 4; i++)
        {
            var r = Row(i);
            bool on = _main.GpuChoice == i;
            using (var p = Ui.Rounded(r, 8))
            using (var fill = new SolidBrush(on ? Theme.Track : _over == i ? Theme.Raised : Theme.Surface))
            using (var edge = new Pen(on ? Theme.Accent : Theme.Edge)) { g.FillPath(fill, p); g.DrawPath(edge, p); }
            var l = i > 0 ? GpuLevel.All[i - 1] : null;
            Lang.Put(g, l?.Name ?? "Off", name, on ? accent : ink, r.X + 12, r.Y + 3);
            Lang.Put(g, l is null ? "No load on the graphics card" : $"{l.Resolution}×{l.Resolution}, {l.Passes} rays/pixel, up to {l.TextureSize / 1024}K textures, {l.MemoryShare:0%} of memory",
                text, muted, new RectangleF(r.X + 12, r.Y + 20, r.Width - 18, 38));
        }
    }
}
