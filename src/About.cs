using System.Text.RegularExpressions;

namespace PCLoadMonitor;

/// <summary>The version, and what changed in this one and every one before it. The list is in Changes.txt.</summary>
public sealed partial class About : Form
{
    const int Wide = 530;
    readonly FlowLayoutPanel _list = new() { Dock = DockStyle.Fill, AutoScroll = true, FlowDirection = FlowDirection.TopDown, WrapContents = false, Padding = new Padding(16, 6, 16, 12) };
    [GeneratedRegex(@"^\d+\.\d+\.\d+[a-z]?$")] private static partial Regex Version();

    public static void Open(Form owner)
    {
        using var w = new About { TopMost = owner.TopMost };
        w.ShowDialog(owner);
    }

    About()
    {
        Text = Lang.T("PC Load Letter: about");
        Icon = Ui.AppIcon;
        Font = new Font("Segoe UI", 11f);
        (BackColor, ForeColor) = (Theme.Page, Theme.Ink);
        FormBorderStyle = FormBorderStyle.Sizable;
        (MinimizeBox, MaximizeBox, ShowInTaskbar) = (false, false, false);
        StartPosition = FormStartPosition.CenterParent;
        ClientSize = new Size(Wide + 62, 660);
        MinimumSize = new Size(420, 320);
        KeyPreview = true;
        KeyDown += (_, e) => { if (e.KeyCode == Keys.Escape) Close(); };

        var top = new TableLayoutPanel { Dock = DockStyle.Top, AutoSize = true, ColumnCount = 2, Padding = new Padding(16, 14, 16, 12), BackColor = Theme.Surface };
        top.Controls.Add(new PictureBox { Image = Ui.Mascot, SizeMode = PictureBoxSizeMode.Zoom, Size = new Size(72, 72), Margin = new Padding(0, 0, 14, 0) });
        var who = new FlowLayoutPanel { AutoSize = true, FlowDirection = FlowDirection.TopDown, WrapContents = false, Margin = new Padding(0), Anchor = AnchorStyles.Left };
        who.Controls.Add(Line("PC Load Letter", Theme.Ink, 20, true));
        who.Controls.Add(Line("Version " + Application.ProductVersion, Theme.Muted, 12));
        top.Controls.Add(who);

        _list.Controls.Add(Line("What changed in each version", Theme.Ink, 16, true, 6));
        using (var file = new StreamReader(typeof(About).Assembly.GetManifestResourceStream("Changes.txt")!))
            while (file.ReadLine() is { } line)
                if (line == "" || line[0] == '#') continue;
                else if (Version().IsMatch(line)) _list.Controls.Add(Line(line, Theme.Accent, 14, true, 14));
                else _list.Controls.Add(Line(line, Theme.Ink, 12, false, 2, "\u2022 "));
        _list.Controls.Add(new Panel { Size = new Size(1, 32), Margin = new Padding(0) });   // room under the last line: the list does not scroll as far as its own padding

        Controls.Add(_list);
        Controls.Add(top);
        // Last, or what was added later would keep its unscaled size on a display set to 125% or more
        AutoScaleDimensions = new SizeF(96, 96);
        AutoScaleMode = AutoScaleMode.Dpi;
        HandleCreated += (_, _) => Ui.TitleBar(this);
        _list.HandleCreated += (_, _) => Ui.ScrollBar(_list);
        _list.ClientSizeChanged += (_, _) => Wrap();
        Shown += (_, _) => { Wrap(); _list.Focus(); }; // so the wheel works
    }

    /// <summary>Lines are as wide as the window lets them be.</summary>
    void Wrap()
    {
        int room = _list.ClientSize.Width - _list.Padding.Horizontal - 8;
        if (room < 100) return;
        _list.SuspendLayout();
        foreach (var c in _list.Controls.OfType<Label>()) c.MaximumSize = new Size(room, 0);
        _list.ResumeLayout(true);
    }

    static Label Line(string text, Color color, float size, bool bold = false, int top = 0, string before = "")
    {
        var s = Lang.T(text);
        var font = new Font("Segoe UI", size, bold ? FontStyle.Bold : FontStyle.Regular);
        return new()
        {
            Text = before + s, AutoSize = true, MaximumSize = new Size(Wide, 0), ForeColor = color, Margin = new Padding(3, top, 3, 2), UseMnemonic = false,
            Font = Lang.InDots ? Lang.ForControl(font) : font, RightToLeft = Lang.Arabic(s) ? RightToLeft.Yes : RightToLeft.No,
        };
    }
}
