using System;
using System.Windows;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;

namespace DesktopCat;

/// <summary>Tiny transparent window for one thing. It is repainted only when the thing changes.</summary>
public sealed class ToyWindow : Window
{
    sealed class View : FrameworkElement
    {
        public required Action<DrawingContext> Paint;
        public required Point Origin;
        public double Size = 1;

        protected override void OnRender(DrawingContext dc)
        {
            dc.PushTransform(new ScaleTransform(Size, Size));
            dc.PushTransform(new TranslateTransform(Origin.X, Origin.Y));
            Paint(dc);
            dc.Pop();
            dc.Pop();
        }
    }

    readonly Thing _thing;
    readonly View _view;
    readonly Size _model;
    readonly Action _click;
    IntPtr _hwnd;
    bool _pressed;
    Native.POINT _press;
    (int X, int Y, double Look, double Size) _shown;

    public ToyWindow(Thing thing, string title, Size model, Point origin, Action<DrawingContext> paint, Action click)
    {
        _thing = thing;
        _model = model;
        _click = click;
        Title = title;
        WindowStyle = WindowStyle.None;
        AllowsTransparency = true;
        Background = Brushes.Transparent;
        ResizeMode = ResizeMode.NoResize;
        ShowInTaskbar = false;
        ShowActivated = false;
        Topmost = true;
        Cursor = Cursors.Hand;
        Content = _view = new View { Paint = paint, Origin = origin };
        SourceInitialized += (_, _) => Native.MakeOverlay(_hwnd = new WindowInteropHelper(this).Handle);
    }

    /// <summary>look: any number that changes together with the picture.</summary>
    public void Place(double size, double look)
    {
        if (_view.Size != size || double.IsNaN(Width))
        {
            _view.Size = size;
            Width = _model.Width * size;
            Height = _model.Height * size;
        }
        double dpi = VisualTreeHelper.GetDpi(this).DpiScaleX;
        _thing.Scale = size * dpi;
        var now = ((int)Math.Round(_thing.X - _view.Origin.X * _thing.Scale), (int)Math.Round(_thing.Y - _view.Origin.Y * _thing.Scale), look, size);
        if (now == _shown || _hwnd == IntPtr.Zero) return;
        if (now.look != _shown.Look || now.size != _shown.Size) _view.InvalidateVisual();
        _shown = now;
        Native.Move(_hwnd, now.Item1, now.Item2);
    }

    protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
    {
        Native.GetCursorPos(out _press);
        _pressed = CaptureMouse();
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        if (!_pressed) return;
        Native.GetCursorPos(out var c);
        if (!_thing.Held && Math.Abs(c.X - _press.X) + Math.Abs(c.Y - _press.Y) > 4) _thing.Grab(_press.X, _press.Y);
        if (_thing.Held) _thing.MoveHand(c.X, c.Y);
    }

    protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e)
    {
        if (!_pressed) return;
        bool click = !_thing.Held;
        ReleaseMouseCapture();
        if (click) _click();
    }

    protected override void OnLostMouseCapture(MouseEventArgs e)
    {
        _pressed = false;
        if (_thing.Held) _thing.Release();
    }
}

public static class ToyPainter
{
    static Brush B(string hex)
    {
        var b = new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex));
        b.Freeze();
        return b;
    }

    static Pen Line(string hex, double w)
    {
        var p = new Pen(B(hex), w) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round };
        p.Freeze();
        return p;
    }

    static readonly Brush Yarn = B("#E2557B"), Shine = B("#33FFFFFF"), BowlBody = B("#4FA3D8"), BowlInside = B("#2F6E97"), Kibble = B("#A8693B"),
        KibbleLight = B("#C98A55"), Fish = B("#E8F4FB");
    static readonly Pen YarnEdge = Line("#7A1F3C", 1.5), Strand = Line("#B93A60", 1.3), StrandLight = Line("#F48BA8", 1.1), BowlEdge = Line("#1F4B68", 1.5);

    static readonly Brush Card = B("#C99A62"), CardDark = B("#8F6638"), CardFlap = B("#D9AE78"), Tape = B("#E8D3A8");
    static readonly Pen CardEdge = Line("#5E4122", 1.5);

    public static readonly Size BoxBox = new(120, 62);
    public static readonly Point BoxOrigin = new(60, 57);

    static StreamGeometry Quad(Point a, Point b, Point c, Point d)
    {
        var g = new StreamGeometry();
        using var x = g.Open();
        x.BeginFigure(a, true, true);
        x.LineTo(b, true, true);
        x.LineTo(c, true, true);
        x.LineTo(d, true, true);
        return g;
    }

    /// <summary>The cat sits between the back and the front of the box.</summary>
    public static void DrawBoxBack(DrawingContext dc) =>
        dc.DrawGeometry(CardDark, CardEdge, Quad(new(-38, -40), new(38, -40), new(43, -30), new(-43, -30)));

    public static void DrawBoxFront(DrawingContext dc)
    {
        dc.DrawGeometry(CardFlap, CardEdge, Quad(new(-43, -31), new(-38, -40), new(-53, -45), new(-57, -36)));
        dc.DrawGeometry(CardFlap, CardEdge, Quad(new(43, -31), new(38, -40), new(53, -45), new(57, -36)));
        dc.DrawRectangle(Card, CardEdge, new Rect(-43, -31, 86, 30));
        dc.DrawRectangle(Tape, null, new Rect(-6, -30.2, 12, 11));
        // A paw print
        dc.DrawEllipse(CardDark, null, new Point(26, -10), 3.4, 2.8);
        for (int i = -1; i <= 1; i++) dc.DrawEllipse(CardDark, null, new Point(26 + i * 3.6, -15 + Math.Abs(i) * 1.1), 1.4, 1.7);
    }

    public static readonly Size BallBox = new(40, 40);
    public static readonly Point BallOrigin = new(20, 34);
    public static readonly Size BowlBox = new(56, 40);
    public static readonly Point BowlOrigin = new(28, 36);

    public static void DrawBall(DrawingContext dc, double angle)
    {
        var c = new Point(0, -Ball.R);
        var disc = new EllipseGeometry(c, Ball.R - 0.8, Ball.R - 0.8);
        dc.DrawGeometry(Yarn, null, disc);
        dc.PushClip(disc);
        dc.PushTransform(new RotateTransform(angle, c.X, c.Y));
        for (int i = -2; i <= 2; i++)
        {
            dc.DrawEllipse(null, i % 2 == 0 ? Strand : StrandLight, new Point(c.X - 9, c.Y + 2), 7 + i * 3 + 6, 9 + i * 3 + 6);
            dc.DrawEllipse(null, i % 2 == 0 ? StrandLight : Strand, new Point(c.X + 11, c.Y - 9), 5 + i * 2 + 5, 6 + i * 2 + 5);
        }
        dc.Pop();
        dc.DrawEllipse(Shine, null, new Point(c.X - 4, c.Y - 5), 5, 4);
        dc.Pop();
        dc.DrawGeometry(null, YarnEdge, disc);
    }

    public static void DrawBowl(DrawingContext dc, double food)
    {
        dc.DrawEllipse(BowlInside, BowlEdge, new Point(0, -16), 20, 4.5);
        if (food > 0.01)
        {
            double h = 2 + 7 * food, w = 10 + 7 * food;
            var heap = new StreamGeometry();
            using (var g = heap.Open())
            {
                g.BeginFigure(new Point(-w, -15), true, true);
                g.QuadraticBezierTo(new Point(0, -16 - h * 2), new Point(w, -15), true, true);
                g.QuadraticBezierTo(new Point(0, -11), new Point(-w, -15), true, true);
            }
            dc.DrawGeometry(Kibble, null, heap);
            for (int i = 0; i < 7; i++)
            {
                double x = (i - 3) * w * 0.26;
                dc.DrawEllipse(KibbleLight, null, new Point(x, -15.5 - h * (1 - x * x / (w * w)) * (i % 2 == 0 ? 0.75 : 0.35)), 1.9, 1.4);
            }
        }
        var body = new StreamGeometry();
        using (var g = body.Open())
        {
            g.BeginFigure(new Point(-20, -16), true, true);
            g.QuadraticBezierTo(new Point(0, -8), new Point(20, -16), true, true);
            g.LineTo(new Point(24, -1), true, true);
            g.LineTo(new Point(-24, -1), true, true);
        }
        dc.DrawGeometry(BowlBody, BowlEdge, body);
        dc.DrawEllipse(Fish, null, new Point(-1, -5.5), 5, 2.4);
        var tail = new StreamGeometry();
        using (var g = tail.Open())
        {
            g.BeginFigure(new Point(3, -5.5), true, true);
            g.LineTo(new Point(8, -8), true, true);
            g.LineTo(new Point(8, -3), true, true);
        }
        dc.DrawGeometry(Fish, null, tail);
    }
}
