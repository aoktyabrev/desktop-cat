using System;
using Forms = System.Windows.Forms;

namespace DesktopCat;

/// <summary>Tiny transparent window for one thing. It is repainted only when the thing changes.</summary>
public sealed class ToyWindow : Overlay
{
    readonly Thing _thing;
    readonly Size _model;
    readonly Point _origin;
    readonly Action<Canvas> _paint;
    readonly Action _click;
    Native.POINT _press;
    (int X, int Y, double Look, double Scale) _shown;
    Brush _shownLight = Canvas.White;
    double _shownShadow;

    /// <summary>Light of the wallpaper around the thing, and how dark its shadow is.</summary>
    public Brush Light { get; set; } = Canvas.White;
    public double Shadow { get; set; }
    public Thing Thing => _thing;

    public ToyWindow(Thing thing, string title, Size model, Point origin, Action<Canvas> paint, Action click) : base(title) =>
        (_thing, _model, _origin, _paint, _click) = (thing, model, origin, paint, click);

    protected override Forms.Cursor Cursor => Forms.Cursors.Hand;

    /// <summary>look: any number that changes together with the picture.</summary>
    public void Place(double size, double look)
    {
        double scale = _thing.Scale = size * Dpi;
        int x = (int)Math.Round(_thing.X - _origin.X * scale), y = (int)Math.Round(_thing.Y - _origin.Y * scale);
        var now = (x, y, look, scale);
        bool same = Light == _shownLight && Shadow == _shownShadow;
        if (now == _shown && same) return;
        if (same && look == _shown.Look && scale == _shown.Scale) Native.Move(Handle, x, y);
        else Present(x, y, (int)Math.Ceiling(_model.Width * scale), (int)Math.Ceiling(_model.Height * scale), dc =>
        {
            dc.PushScale(scale, scale);
            dc.PushTranslate(_origin.X, _origin.Y);
            if (Shadow > 0.02) ToyPainter.DrawShadow(dc, _model.Width * 0.42, Shadow);
            dc.Light = Light;
            _paint(dc);
            dc.Light = Canvas.White;
            dc.Pop();
            dc.Pop();
        });
        (_shown, _shownLight, _shownShadow) = (now, Light, Shadow);
    }

    /// <summary>Takes the mouse only over the thing itself.</summary>
    public void Feel(double x, double y)
    {
        double dx = (x - _thing.X) / _thing.Scale, dy = (y - _thing.Y) / _thing.Scale;
        SetSolid(Math.Abs(dx) < _model.Width / 2 - 3 && dy < 1 && dy > 6 - _origin.Y);
    }

    protected override void MouseDown() => Native.GetCursorPos(out _press);

    protected override void MouseMove()
    {
        Native.GetCursorPos(out var c);
        if (!_thing.InHand && Math.Abs(c.X - _press.X) + Math.Abs(c.Y - _press.Y) > 4) _thing.Grab(_press.X, _press.Y);
        if (_thing.InHand) _thing.MoveHand(c.X, c.Y);
    }

    protected override void MouseUp(bool released)
    {
        if (_thing.InHand) _thing.Release();
        else if (released) _click();
    }
}

public static class ToyPainter
{
    static readonly Ramp Shade = new((0, B("#0A0F1C"), 0.62), (0.5, B("#0A0F1C"), 0.4), (1, B("#0A0F1C"), 0));

    /// <summary>Soft shadow on the ground under a cat or a thing; the origin is where it stands.</summary>
    public static void DrawShadow(Canvas dc, double width, double dark)
    {
        var c = new Point(0, -2);
        dc.PushOpacity(Math.Min(1, dark), new Rect(-width, -9, width * 2, 14));
        dc.ShadeRound(Shade, c, width, 5.5, new EllipseGeometry(c, width, 5.5));
        dc.Pop();
    }

    static Brush B(string hex) => new(hex);
    static Pen Line(string hex, double w) => new(B(hex), w);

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
        x.BeginFigure(a, true);
        x.LineTo(b);
        x.LineTo(c);
        x.LineTo(d);
        return g;
    }

    /// <summary>The cat sits between the back and the front of the box.</summary>
    public static void DrawBoxBack(Canvas dc) =>
        dc.DrawGeometry(CardDark, CardEdge, Quad(new(-38, -40), new(38, -40), new(43, -30), new(-43, -30)));

    public static void DrawBoxFront(Canvas dc)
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

    public static void DrawBall(Canvas dc, double angle)
    {
        var c = new Point(0, -Ball.R);
        var disc = new EllipseGeometry(c, Ball.R - 0.8, Ball.R - 0.8);
        dc.DrawGeometry(Yarn, null, disc);
        dc.PushClip(disc);
        dc.PushRotate(angle, c.X, c.Y);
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

    public static void DrawBowl(Canvas dc, double food)
    {
        dc.DrawEllipse(BowlInside, BowlEdge, new Point(0, -16), 20, 4.5);
        if (food > 0.01)
        {
            double h = 2 + 7 * food, w = 10 + 7 * food;
            var heap = new StreamGeometry();
            using (var g = heap.Open())
            {
                g.BeginFigure(new Point(-w, -15), true);
                g.QuadraticBezierTo(new Point(0, -16 - h * 2), new Point(w, -15));
                g.QuadraticBezierTo(new Point(0, -11), new Point(-w, -15));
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
            g.BeginFigure(new Point(-20, -16), true);
            g.QuadraticBezierTo(new Point(0, -8), new Point(20, -16));
            g.LineTo(new Point(24, -1));
            g.LineTo(new Point(-24, -1));
        }
        dc.DrawGeometry(BowlBody, BowlEdge, body);
        dc.DrawEllipse(Fish, null, new Point(-1, -5.5), 5, 2.4);
        var tail = new StreamGeometry();
        using (var g = tail.Open())
        {
            g.BeginFigure(new Point(3, -5.5), true);
            g.LineTo(new Point(8, -8));
            g.LineTo(new Point(8, -3));
        }
        dc.DrawGeometry(Fish, null, tail);
    }
}
