// A small stand-in for the parts of Windows Forms the drawn screens use, on top of Avalonia:
// a Stage is one window's contents, and the Controls on it paint themselves and take the mouse.
using Avalonia;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Platform;
using Avalonia.Rendering.SceneGraph;
using Avalonia.Skia;
using Avalonia.Threading;
using SkiaSharp;
using Point = System.Drawing.Point;
using Size = System.Drawing.Size;

namespace System.Windows.Forms;

public enum MouseButtons { None, Left, Right }
public sealed class MouseEventArgs(MouseButtons button, Point at, int delta = 0) : EventArgs
{
    public MouseButtons Button => button;
    public Point Location => at;
    public int X => at.X;
    public int Y => at.Y;
    public int Delta => delta;
}
public sealed class PaintEventArgs(System.Drawing.Graphics g, Rectangle clip) : EventArgs
{
    public System.Drawing.Graphics Graphics => g;
    public Rectangle ClipRectangle => clip;
}
public enum Cursors { Default, Hand }
public enum DockStyle { None, Fill }
public readonly record struct Padding(int Left, int Top, int Right, int Bottom);
public static class Application
{
    public static string ProductVersion { get; } = System.Reflection.CustomAttributeExtensions.GetCustomAttribute<System.Reflection.AssemblyInformationalVersionAttribute>(typeof(Application).Assembly)?.InformationalVersion ?? "";
}

/// <summary>Something that paints itself. Sizes and positions are in real pixels, twice as many as points on a Retina screen.</summary>
public abstract class Control
{
    internal Stage? Stage;
    internal SKPicture? Picture;
    Rectangle _bounds;
    bool _visible = true;
    public Rectangle Bounds { get => _bounds; set { if (_bounds == value) return; bool size = _bounds.Size != value.Size; _bounds = value; if (size) { Invalidate(); OnResize(); } else Stage?.InvalidateVisual(); } }
    public int Width => _bounds.Width;
    public int Height => _bounds.Height;
    public Size ClientSize => _bounds.Size;
    public bool Visible { get => _visible; set { if (_visible == value) return; _visible = value; Invalidate(); } }
    public Cursors Cursor { get; set; }
    public System.Drawing.Color BackColor { get; set; }
    // Said by the shared screens for Windows' sake; here every control is drawn whole and placed by its Stage
    protected bool DoubleBuffered { set { } }
    protected bool ResizeRedraw { set { } }
    protected DockStyle Dock { set { } }
    protected Padding Margin { set { } }
    public float DeviceDpi => 96 * (Stage?.Scale ?? 1);
    public void Invalidate() { Picture?.Dispose(); Picture = null; Stage?.InvalidateVisual(); }
    public void Invalidate(Rectangle _) => Invalidate();

    protected virtual void OnPaint(PaintEventArgs e) { }
    protected virtual void OnResize() { }
    protected virtual void OnMouseDown(MouseEventArgs e) { }
    protected virtual void OnMouseMove(MouseEventArgs e) { }
    protected virtual void OnMouseUp(MouseEventArgs e) { }
    protected virtual void OnMouseWheel(MouseEventArgs e) { }
    protected virtual void OnMouseEnter(EventArgs e) { }
    protected virtual void OnMouseLeave(EventArgs e) { }

    internal void Do(string what, MouseEventArgs e)
    {
        switch (what)
        {
            case "down": OnMouseDown(e); break;
            case "move": OnMouseMove(e); break;
            case "up": OnMouseUp(e); break;
            case "wheel": OnMouseWheel(e); break;
            case "enter": OnMouseEnter(e); break;
            case "leave": OnMouseLeave(e); break;
        }
    }

    internal SKPicture Paint()
    {
        if (Picture != null) return Picture;
        using var recorder = new SKPictureRecorder();
        var canvas = recorder.BeginRecording(new SKRect(0, 0, Width, Height));
        using (var g = new System.Drawing.Graphics(canvas) { Dpi = DeviceDpi }) { if (BackColor.A > 0) g.Clear(BackColor); OnPaint(new PaintEventArgs(g, new Rectangle(0, 0, Width, Height))); }
        return Picture = recorder.EndRecording();
    }
}

/// <summary>Everything in one window. Later controls are drawn over earlier ones.</summary>
public sealed class Stage : Avalonia.Controls.Control
{
    readonly List<Control> _all = [];
    Control? _over, _held;
    double _wheel;
    public System.Drawing.Color Back;
    /// <summary>Called with the new size, in pixels, to put everything in its place.</summary>
    public new Action<Size>? Arrange;
    public event Action<Exception>? Crashed;

    public Stage() => ClipToBounds = true;
    public float Scale => (float)(Avalonia.Controls.TopLevel.GetTopLevel(this)?.RenderScaling ?? 1);
    public Size Pixels => new((int)Math.Round(base.Bounds.Width * Scale), (int)Math.Round(base.Bounds.Height * Scale));
    public T Add<T>(T c) where T : Control { c.Stage = this; _all.Add(c); return c; }
    public void ToFront(Control c) { _all.Remove(c); _all.Add(c); InvalidateVisual(); }
    /// <summary>Draws everything anew, for a change of skin.</summary>
    public void Refresh() { foreach (var c in _all) c.Invalidate(); InvalidateVisual(); }
    public void Relay() => Try(() => { if (Pixels is { Width: > 0, Height: > 0 } s) Arrange?.Invoke(s); InvalidateVisual(); });

    void Try(Action a) { try { a(); } catch (Exception e) { if (Crashed is null) throw; Crashed(e); } }

    protected override void OnSizeChanged(Avalonia.Controls.SizeChangedEventArgs e) { base.OnSizeChanged(e); Relay(); }

    public override void Render(DrawingContext context)
    {
        var parts = new List<(SKPicture, float, float, int, int)>();
        foreach (var c in _all)
            if (c is { Visible: true, Width: > 0, Height: > 0 }) Try(() => parts.Add((c.Paint(), c.Bounds.X, c.Bounds.Y, c.Width, c.Height)));
        context.Custom(new Scene(new Rect(base.Bounds.Size), Scale, new SKColor(Back.R, Back.G, Back.B, Back.A), parts));
    }

    /// <summary>Drawn on Avalonia's own thread, so it holds only finished pictures.</summary>
    sealed class Scene : ICustomDrawOperation
    {
        readonly float _scale;
        readonly SKColor _back;
        readonly SKPicture _all;
        public Rect Bounds { get; }
        public Scene(Rect bounds, float scale, SKColor back, List<(SKPicture P, float X, float Y, int W, int H)> parts)
        {
            (Bounds, _scale, _back) = (bounds, scale, back);
            using var recorder = new SKPictureRecorder();
            var all = recorder.BeginRecording(new SKRect(0, 0, (float)bounds.Width * scale, (float)bounds.Height * scale));
            foreach (var (p, x, y, w, h) in parts)
            {
                all.Save();
                all.ClipRect(SKRect.Create(x, y, w, h));
                all.DrawPicture(p, x, y); // a picture of its own, so what is replaced meanwhile stays alive
                all.Restore();
            }
            _all = recorder.EndRecording();
        }
        public void Dispose() => _all.Dispose();
        public bool Equals(ICustomDrawOperation? other) => ReferenceEquals(this, other);
        public bool HitTest(Avalonia.Point p) => Bounds.Contains(p);
        public void Render(ImmediateDrawingContext context)
        {
            if (context.TryGetFeature<ISkiaSharpApiLeaseFeature>() is not { } skia) return;
            using var lease = skia.Lease();
            var c = lease.SkCanvas;
            c.Save();
            c.Scale(1 / _scale);
            using (var back = new SKPaint { Color = _back, BlendMode = SKBlendMode.Src }) c.DrawRect(0, 0, (float)Bounds.Width * _scale, (float)Bounds.Height * _scale, back);
            c.DrawPicture(_all);
            c.Restore();
        }
    }

    // ---- mouse ----

    static readonly Avalonia.Input.Cursor Arrow = new(StandardCursorType.Arrow), Hand = new(StandardCursorType.Hand);
    Point At(PointerEventArgs e) { var p = e.GetPosition(this); return new((int)(p.X * Scale), (int)(p.Y * Scale)); }
    void Send(Control? c, string what, Point at, MouseButtons button = 0, int delta = 0) { if (c != null) Try(() => c.Do(what, new(button, new(at.X - c.Bounds.X, at.Y - c.Bounds.Y), delta))); }

    Control? Under(Point p)
    {
        var c = _held ?? _all.LastOrDefault(c => c.Visible && c.Bounds.Contains(p));
        if (c != _over) { Send(_over, "leave", p); _over = c; _wheel = 0; Send(c, "enter", p); }
        return c;
    }
    void Point_(Point p) { var c = Under(p); Send(c, "move", p); base.Cursor = c?.Cursor == Cursors.Hand ? Hand : Arrow; }

    protected override void OnPointerMoved(PointerEventArgs e) { base.OnPointerMoved(e); Point_(At(e)); }
    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        if (!e.GetCurrentPoint(this).Properties.IsLeftButtonPressed) return;
        var p = At(e);
        Point_(p);
        _held = _over;
        e.Pointer.Capture(this);
        Send(_held, "down", p, MouseButtons.Left);
    }
    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        base.OnPointerReleased(e);
        if (_held is null || e.InitialPressMouseButton != MouseButton.Left) return;
        var (held, p) = (_held, At(e));
        _held = null;
        e.Pointer.Capture(null);
        Send(held, "up", p, MouseButtons.Left);
        Point_(p);
    }
    protected override void OnPointerCaptureLost(PointerCaptureLostEventArgs e) { base.OnPointerCaptureLost(e); _held = null; }
    protected override void OnPointerExited(PointerEventArgs e) { base.OnPointerExited(e); if (_held is null) { Send(_over, "leave", At(e)); _over = null; } }
    protected override void OnPointerWheelChanged(PointerWheelEventArgs e)
    {
        base.OnPointerWheelChanged(e);
        _wheel += e.Delta.Y; // a trackpad sends many small moves; pass them on a whole step at a time
        int steps = (int)_wheel;
        if (steps == 0) return;
        _wheel -= steps;
        var p = At(e);
        for (int i = 0; i < Math.Min(Math.Abs(steps), 10); i++) Send(Under(p), "wheel", p, delta: Math.Sign(steps) * 120);
    }
}

public sealed class Timer
{
    readonly DispatcherTimer _t = new(DispatcherPriority.Background);
    public int Interval { set => _t.Interval = TimeSpan.FromMilliseconds(value); }
    public event EventHandler? Tick { add => _t.Tick += value; remove => _t.Tick -= value; }
    public void Start() => _t.Start();
}
