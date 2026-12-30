namespace PCLoadMonitor;

/// <summary>Offers a newer version, and shows the download. OK means that the new version has been started and this one has to close.</summary>
public sealed class UpdateWindow : Form
{
    const int Wide = 510;
    readonly Updates _updates;
    readonly Updates.Release _new;
    readonly CancellationTokenSource _stop = new();
    readonly Label _say;
    readonly Panel _bar = new() { Size = new Size(Wide, 8), Margin = new Padding(3, 6, 3, 2), Visible = false };
    readonly Button _later, _go;
    int _percent;
    bool _busy;

    public UpdateWindow(Updates updates, Updates.Release release)
    {
        (_updates, _new) = (updates, release);
        Text = Lang.T("PC Load Letter: update");
        Icon = Ui.AppIcon;
        Font = new Font("Segoe UI", 11f);
        (BackColor, ForeColor) = (Theme.Page, Theme.Ink);
        FormBorderStyle = FormBorderStyle.FixedDialog;
        (MinimizeBox, MaximizeBox, ShowInTaskbar) = (false, false, false);
        StartPosition = FormStartPosition.CenterParent;
        (AutoSize, AutoSizeMode) = (true, AutoSizeMode.GrowAndShrink);

        var all = new FlowLayoutPanel { AutoSize = true, FlowDirection = FlowDirection.TopDown, WrapContents = false, Padding = new Padding(14, 12, 14, 12) };
        all.Controls.Add(Words($"Version {release.Version} is available", Theme.Accent, 16, true));
        all.Controls.Add(Words($"You have version {Application.ProductVersion}. The download is {Math.Max(1, release.Size / 1_000_000)} MB.", Theme.Muted, 11));
        if (release.Notes != "")
        {
            all.Controls.Add(Words("What is new", Theme.Ink, 12, true, 12));
            var notes = new TextBox
            {
                Text = release.Notes.Replace("\n", Environment.NewLine), Multiline = true, ReadOnly = true, TabStop = false, ScrollBars = ScrollBars.Vertical, BorderStyle = BorderStyle.None,
                BackColor = Theme.Surface, ForeColor = Theme.Ink, Size = new Size(Wide, 200), Margin = new Padding(3, 4, 3, 3),
            };
            notes.HandleCreated += (_, _) => Ui.ScrollBar(notes);
            all.Controls.Add(notes);
        }
        all.Controls.Add(_say = Words("The app closes and opens again by itself.", Theme.Ink, 11, false, 10));
        _bar.Paint += (_, e) =>
        {
            e.Graphics.Clear(Theme.Track);
            using var fill = new SolidBrush(Theme.Accent);
            e.Graphics.FillRectangle(fill, 0, 0, _bar.Width * _percent / 100, _bar.Height);
        };
        all.Controls.Add(_bar);
        var buttons = new FlowLayoutPanel { AutoSize = true, FlowDirection = FlowDirection.RightToLeft, Anchor = AnchorStyles.Right, Margin = new Padding(0, 10, 0, 0) };
        buttons.Controls.Add(_go = Press("Update now", Theme.Button, Theme.On(Theme.Button)));
        buttons.Controls.Add(_later = Press("Not now", Theme.Raised, Theme.Ink));
        all.Controls.Add(buttons);
        Controls.Add(all);
        // Last, or what was added later would keep its unscaled size on a display set to 125% or more
        AutoScaleDimensions = new SizeF(96, 96);
        AutoScaleMode = AutoScaleMode.Dpi;

        (AcceptButton, CancelButton) = (_go, _later);
        _go.Click += async (_, _) => await Go();
        _later.Click += (_, _) => Close();
        HandleCreated += (_, _) => Ui.TitleBar(this);
        FormClosing += (_, e) => { if (_busy) { e.Cancel = true; _stop.Cancel(); } }; // Go closes the window once the download has let go
    }

    async Task Go()
    {
        _busy = true;
        (_go.Enabled, _bar.Visible, _percent) = (false, true, 0);
        _say.ForeColor = Theme.Ink;
        Tell("Downloading: 0%");
        try
        {
            await _updates.Install(_new, p => { _percent = p; _bar.Invalidate(); Tell(p < 100 ? $"Downloading: {p}%" : "Starting the new version"); }, _stop.Token);
            _busy = false;
            DialogResult = DialogResult.OK;
        }
        catch (OperationCanceledException) { _busy = false; Close(); }
        catch (Updates.Problem e)
        {
            _busy = false;
            (_go.Enabled, _bar.Visible) = (true, false);
            _say.ForeColor = Theme.Hot;
            Tell(e.Message);
        }
    }

    void Tell(string text) => _say.Text = Lang.T(text);

    static Label Words(string text, Color color, float size, bool bold = false, int top = 0)
    {
        var s = Lang.T(text);
        return new()
        {
            Text = s, AutoSize = true, MaximumSize = new Size(Wide, 0), ForeColor = color, Margin = new Padding(3, top, 3, 3), UseMnemonic = false,
            Font = Dotted(new Font("Segoe UI", size, bold ? FontStyle.Bold : FontStyle.Regular)), RightToLeft = Lang.Arabic(s) ? RightToLeft.Yes : RightToLeft.No,
        };
    }

    static Button Press(string text, Color back, Color ink)
    {
        var b = new Button { Text = Lang.T(text), AutoSize = true, FlatStyle = FlatStyle.Flat, BackColor = back, ForeColor = ink, Padding = new Padding(6, 1, 6, 1), Font = Dotted(new Font("Segoe UI", 11f)) };
        b.FlatAppearance.BorderColor = Theme.Edge;
        return b;
    }

    static Font Dotted(Font f) => Lang.InDots ? Lang.ForControl(f) : f;
}
