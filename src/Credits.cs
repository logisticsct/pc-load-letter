using System.Diagnostics;

namespace PCLoadMonitor;

/// <summary>Who made this, and whose work is inside it.</summary>
public sealed class Credits : Form
{
    /// <param name="Handles">Only X (Twitter) accounts listed on the author's own GitHub page.</param>
    sealed record Work(string Name, string By, string For, string License, string Url, params string[] Handles);

    static readonly Work[] All =
    [
        new("agentglass", "David Pallares (SirAllap)", "The look of the dashboard", "MIT", "https://github.com/SirAllap/agentglass"),
        new("LibreHardwareMonitor", "LibreHardwareMonitor contributors", "Temperatures, clocks, voltages, power, fan speeds and motherboard wiring", "MPL-2.0", "https://github.com/LibreHardwareMonitor/LibreHardwareMonitor"),
        new("PawnIO", "namazso", "The CPU temperature driver", "GPL-2.0", "https://github.com/namazso/PawnIO", "namazso"),
        new("PawnIO.Modules", "namazso", "What the driver reads the CPU with", "LGPL-2.1", "https://github.com/namazso/PawnIO.Modules", "namazso"),
        new("DiskInfoToolkit", "Florian K. (Blacktempel)", "SSD temperature and SMART health", "MPL-2.0", "https://github.com/Blacktempel/DiskInfoToolkit"),
        new("CrystalDiskInfo", "hiyohiyo", "What DiskInfoToolkit's drive health is based on", "MIT", "https://github.com/hiyohiyo/CrystalDiskInfo"),
        new("RAMSPDToolkit", "Florian K. (Blacktempel)", "Memory module sensors", "MPL-2.0", "https://github.com/Blacktempel/RAMSPDToolkit"),
        new("BlackSharp", "Florian K. (Blacktempel)", "Used by the two toolkits above", "MPL-2.0", "https://github.com/Blacktempel/BlackSharp"),
        new("HidSharp", "James F. Bellinger", "USB power supplies and fan controllers", "Apache-2.0", "https://software.seekye.com/hidsharp"),
        new("Mono.Posix", "Microsoft and the Mono project", "Used by LibreHardwareMonitor", "MIT", "https://github.com/mono/mono"),
        new("Vortice.Windows", "Amer Koleci and contributors", "Direct3D for the 3D printer", "MIT", "https://github.com/amerkoleci/Vortice.Windows", "AmerKoleci"),
        new("Vortice.Mathematics", "Amer Koleci and contributors", "Math for the 3D printer", "MIT", "https://github.com/amerkoleci/Vortice.Mathematics", "AmerKoleci"),
        new("SharpGenTools", "Alexandre Mutel, Jeremy Koritzinsky, Amer Koleci", "Used by Vortice", "MIT", "https://github.com/SharpGenTools/SharpGenTools", "xoofx", "AmerKoleci"),
        new("DejaVu Sans", "The DejaVu fonts team, on Bitstream's Vera", "The dots and math signs of Neuralese", "Bitstream Vera license", "https://github.com/dejavu-fonts/dejavu-fonts"),
        new(".NET", "Microsoft and contributors", "What the app is built with", "MIT", "https://github.com/dotnet/dotnet", "dotnetfdn"),
    ];

    static Credits? _open;
    readonly TableLayoutPanel _top, _list, _foot;
    readonly List<Control> _entries = [];
    readonly Label _title;

    public static void Open(Form owner)
    {
        if (_open is null) { _open = new Credits { TopMost = owner.TopMost }; _open.FormClosed += (_, _) => _open = null; _open.Show(owner); }
        _open.Activate();
    }

    Credits()
    {
        Text = Lang.T("PC Load Letter: credits");
        Icon = Ui.AppIcon;
        Font = new Font("Segoe UI", 11f);
        (BackColor, ForeColor) = (Theme.Page, Theme.Ink);
        FormBorderStyle = FormBorderStyle.Sizable;
        (MinimizeBox, MaximizeBox, ShowInTaskbar) = (false, false, false); // a title bar with an X
        StartPosition = FormStartPosition.Manual; // see OnLoad
        ClientSize = new Size(640, 720); // only until OnLoad has measured the contents
        MinimumSize = new Size(420, 320);
        KeyPreview = true;
        KeyDown += (_, e) => { if (e.KeyCode == Keys.Escape) Close(); };

        var top = _top = new TableLayoutPanel { Dock = DockStyle.Top, AutoSize = true, ColumnCount = 2, Padding = new Padding(16, 14, 16, 12), BackColor = Theme.Surface };
        top.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        top.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        top.Controls.Add(new PictureBox { Image = Ui.Mascot, SizeMode = PictureBoxSizeMode.Zoom, Size = new Size(72, 72), Margin = new Padding(0, 0, 14, 0), Anchor = AnchorStyles.None });
        var who = new FlowLayoutPanel { AutoSize = true, FlowDirection = FlowDirection.TopDown, WrapContents = false, Margin = new Padding(0), Anchor = AnchorStyles.Left };
        who.Controls.Add(Line("PC Load Letter", Theme.Ink, 20, true));
        who.Controls.Add(Line(Lang.T("Version " + Application.ProductVersion), Theme.Muted, 12));
        top.Controls.Add(who);

        var list = _list = new TableLayoutPanel { Dock = DockStyle.Fill, AutoScroll = true, Padding = new Padding(16, 4, 16, 8) };
        _title = Line(Lang.T("Credits"), Theme.Ink, 16, true);
        foreach (var w in All)
        {
            var head = Pair(Link(w.Name, w.Url, 11), Line("by " + w.By, Theme.Ink, 10));
            foreach (var h in w.Handles) head.Controls.Add(Link("@" + h, "https://x.com/" + h, 10));
            _entries.Add(Entry(head, Line($"{w.For}. {w.License} license", Theme.Muted, 10)));
        }
        // Styled like the names above, but there is no page to link to
        _entries.Add(Entry(Line("Billiam", Theme.Accent, 11, true), Line("Creator of Billy 11 - the most advanced Windows 11 installer", Theme.Muted, 10)));
        _entries.Add(Entry(Line("Office Space (1999)", Theme.Accent, 11, true), Line("Written and directed by Mike Judge, 20th Century Fox. Where the app's name comes from", Theme.Muted, 10)));
        _entries.Add(Entry(Line("Languages", Theme.Accent, 11, true), Line("Translations by Claude.Ai Opus 5.6. Corrections: support@logisticsct.com", Theme.Muted, 10)));
        _entries.Add(Line("Not affiliated with or endorsed by HP or any project above.", Theme.Faint, 9.5f, top: 12));
        Arrange(1);

        var foot = _foot = new TableLayoutPanel { Dock = DockStyle.Bottom, AutoSize = true, ColumnCount = 1, Padding = new Padding(16, 8, 16, 10), BackColor = Theme.Surface };
        foot.Controls.Add(Line(Lang.T("Built with the work of these people. Thank you."), Theme.Ink, 11, true));
        foot.Controls.Add(Line("Constructed by Claude.Ai Opus 5.6", Theme.Ink, 12, true, 10));
        foot.Controls.Add(Pair(Line("Ben@LogisticsCT", Theme.Ink, 12, true), Line("//", Theme.Muted, 12), Link("@LogisticsCT", "https://x.com/LogisticsCT", 12)));
        foot.Controls[^1].Margin = new Padding(0, 4, 0, 0);
        foreach (Control c in foot.Controls) c.Anchor = AnchorStyles.None;

        Controls.Add(list);
        Controls.Add(top);
        Controls.Add(foot);
        // Last, or what was added later would keep its unscaled size on a display set to 125% or more
        AutoScaleDimensions = new SizeF(96, 96);
        AutoScaleMode = AutoScaleMode.Dpi;
        HandleCreated += (_, _) => Ui.TitleBar(this);
        list.HandleCreated += (_, _) => Ui.ScrollBar(list);
    }

    static FlowLayoutPanel Entry(Control head, Control about)
    {
        var p = new FlowLayoutPanel { AutoSize = true, FlowDirection = FlowDirection.TopDown, WrapContents = false, Margin = new Padding(0, 6, 0, 0) };
        p.Controls.AddRange([head, about]);
        return p;
    }

    void Arrange(int columns)
    {
        _list.SuspendLayout();
        _list.Controls.Clear();
        (_list.ColumnCount, _list.RowCount) = (columns, 0);
        _list.Controls.Add(_title, 0, 0);
        int rows = (_entries.Count + columns - 1) / columns;
        for (int i = 0; i < _entries.Count; i++) _list.Controls.Add(_entries[i], i / rows, 1 + i % rows);
        _list.Controls.Add(new Panel { Size = new Size(1, 20), Margin = new Padding(0) }, 0, rows + 1);   // room under the last line when it scrolls
        _list.ResumeLayout(true);
    }

    /// <summary>As large as its contents, so that it scrolls only if made smaller; centered on the dashboard.</summary>
    protected override void OnLoad(EventArgs e)
    {
        base.OnLoad(e);
        var screen = Screen.FromControl(Owner ?? this).WorkingArea;
        var frame = Size - ClientSize;
        Size Needed()
        {
            var list = _list.GetPreferredSize(Size.Empty);
            int width = Math.Max(list.Width, _foot.GetPreferredSize(Size.Empty).Width);
            return new Size(width + 8, _top.GetPreferredSize(new Size(width, 0)).Height + list.Height + _foot.GetPreferredSize(new Size(width, 0)).Height + 8) + frame;
        }
        var size = Needed();
        if (size.Height > screen.Height) { Arrange(2); size = Needed(); } // a small screen or large text: two columns instead of a scroll bar
        Size = new Size(Math.Min(size.Width, screen.Width), Math.Min(size.Height, screen.Height));
        var o = Owner?.Bounds ?? screen;
        Location = new Point(Math.Clamp(o.Left + (o.Width - Width) / 2, screen.Left, screen.Right - Width), Math.Clamp(o.Top + (o.Height - Height) / 2, screen.Top, screen.Bottom - Height));
    }

    static Label Line(string text, Color color, float size, bool bold = false, int top = 0) => new()
        { Text = text, AutoSize = true, ForeColor = color, Font = new Font("Segoe UI", size, bold ? FontStyle.Bold : FontStyle.Regular), Margin = new Padding(3, top, 3, 0), UseMnemonic = false };

    static LinkLabel Link(string text, string url, float size)
    {
        var l = new LinkLabel { Text = text, AutoSize = true, Font = new Font("Segoe UI", size, FontStyle.Bold), LinkColor = Theme.Accent, ActiveLinkColor = Theme.Ink, LinkBehavior = LinkBehavior.HoverUnderline, Margin = new Padding(3, 0, 3, 0) };
        l.LinkClicked += (_, _) =>
        {
            try { Process.Start(new ProcessStartInfo(url) { UseShellExecute = true }); }
            catch (Exception e) when (e is System.ComponentModel.Win32Exception or InvalidOperationException) { MessageBox.Show(l.FindForm(), url, "Could not open the link"); }
        };
        return l;
    }

    static FlowLayoutPanel Pair(params Control[] parts)
    {
        var p = new FlowLayoutPanel { AutoSize = true, WrapContents = false, Margin = new Padding(0) };
        p.Controls.AddRange(parts);
        foreach (Control c in parts) c.Anchor = AnchorStyles.Bottom;
        return p;
    }
}
