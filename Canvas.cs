using System;
using System.Collections.Generic;
using System.Numerics;
using System.Runtime.InteropServices;
using Vortice;
using Vortice.DCommon;
using Vortice.Direct2D1;
using Vortice.DirectWrite;
using Vortice.Mathematics;

namespace DesktopCat;

public readonly record struct Vector(double X, double Y)
{
    public double Length => Math.Sqrt(X * X + Y * Y);
    public static Vector operator +(Vector a, Vector b) => new(a.X + b.X, a.Y + b.Y);
    public static Vector operator -(Vector a, Vector b) => new(a.X - b.X, a.Y - b.Y);
    public static Vector operator -(Vector a) => new(-a.X, -a.Y);
    public static Vector operator *(Vector a, double k) => new(a.X * k, a.Y * k);
    public static Vector operator /(Vector a, double k) => new(a.X / k, a.Y / k);
}

public readonly record struct Point(double X, double Y)
{
    public static Point operator +(Point a, Vector b) => new(a.X + b.X, a.Y + b.Y);
    public static Point operator -(Point a, Vector b) => new(a.X - b.X, a.Y - b.Y);
    public static Vector operator -(Point a, Point b) => new(a.X - b.X, a.Y - b.Y);
    internal Vector2 V => new((float)X, (float)Y);
}

public readonly record struct Size(double Width, double Height);
public readonly record struct Rect(double X, double Y, double Width, double Height)
{
    internal RawRectF R => new((float)X, (float)Y, (float)(X + Width), (float)(Y + Height));
}

/// <summary>A plain colour: "#RRGGBB" or "#AARRGGBB".</summary>
public sealed class Brush
{
    internal readonly Color4 Color;

    Brush(Color4 c) => Color = c;
    public Brush Faded(double alpha) => new(new Color4(Color.R, Color.G, Color.B, Color.A * (float)alpha));

    public Brush(string hex)
    {
        uint v = Convert.ToUInt32(hex.TrimStart('#'), 16);
        float C(int shift) => (v >> shift & 255) / 255f;
        Color = new Color4(C(16), C(8), C(0), hex.TrimStart('#').Length > 6 ? C(24) : 1);
    }
}

/// <summary>Colours of a gradient. Made once and kept: the graphics card remembers it.</summary>
public sealed class Ramp(params (double At, Brush Colour, double Alpha)[] stops)
{
    internal readonly (double At, Brush Colour, double Alpha)[] Stops = stops;
}

public sealed record Pen(Brush Brush, double Width, bool Round = true);

/// <summary>An outline. It lives until the end of the frame in which it was made.</summary>
public abstract class Geometry
{
    static readonly List<IDisposable> Frame = new();
    internal ID2D1Geometry Native = null!;

    static bool _lasting;

    /// <summary>Makes a shape that never changes and is kept until the program ends.</summary>
    public static T Lasting<T>(Func<T> make) { _lasting = true; try { return make(); } finally { _lasting = false; } }

    internal static T Keep<T>(T g) where T : IDisposable { if (!_lasting) Frame.Add(g); return g; }
    internal static void EndFrame() { foreach (var g in Frame) g.Dispose(); Frame.Clear(); }

    public static Geometry Union(Geometry a, Geometry b)
    {
        var g = Keep(Canvas.Factory.CreatePathGeometry());
        using (var sink = g.Open()) { a.Native.CombineWithGeometry(b.Native, CombineMode.Union, sink); sink.Close(); }
        return new StreamGeometry(g);
    }
}

public sealed class EllipseGeometry : Geometry
{
    public EllipseGeometry(Point c, double rx, double ry) => Native = Keep(Canvas.Factory.CreateEllipseGeometry(new Ellipse(c.V, (float)rx, (float)ry)));
}

public sealed class StreamGeometry : Geometry
{
    public StreamGeometry() => Native = Keep(Canvas.Factory.CreatePathGeometry());
    internal StreamGeometry(ID2D1PathGeometry g) => Native = g;
    public Figure Open() => new(((ID2D1PathGeometry)Native).Open());

    public sealed class Figure : IDisposable
    {
        readonly ID2D1GeometrySink _sink;
        bool _open, _closed;

        internal Figure(ID2D1GeometrySink sink) { _sink = sink; _sink.SetFillMode(FillMode.Winding); }

        public void BeginFigure(Point p, bool closed)
        {
            End();
            _sink.BeginFigure(p.V, closed ? FigureBegin.Filled : FigureBegin.Hollow);
            (_open, _closed) = (true, closed);
        }

        public void LineTo(Point p) => _sink.AddLine(p.V);
        public void QuadraticBezierTo(Point c, Point p) => _sink.AddQuadraticBezier(new QuadraticBezierSegment { Point1 = c.V, Point2 = p.V });
        public void BezierTo(Point c1, Point c2, Point p) => _sink.AddBezier(new BezierSegment { Point1 = c1.V, Point2 = c2.V, Point3 = p.V });

        void End() { if (_open) _sink.EndFigure(_closed ? FigureEnd.Closed : FigureEnd.Open); _open = false; }
        public void Dispose() { End(); _sink.Close(); _sink.Dispose(); }
    }
}

/// <summary>Direct2D picture with an alpha channel: either on the screen inside a window,
/// or in memory for icons and files.</summary>
public sealed class Canvas : IDisposable
{
    internal static readonly ID2D1Factory1 Factory = D2D1.D2D1CreateFactory<ID2D1Factory1>(Vortice.Direct2D1.FactoryType.SingleThreaded);
    static readonly IDWriteFactory Write = DWrite.DWriteCreateFactory<IDWriteFactory>(Vortice.DirectWrite.FactoryType.Shared);
    static readonly IDWriteTextFormat Font = Write.CreateTextFormat("Segoe UI", FontWeight.Bold, Vortice.DirectWrite.FontStyle.Normal, 11);
    static readonly ID2D1StrokeStyle RoundStroke = Factory.CreateStrokeStyle(new StrokeStyleProperties
        { StartCap = CapStyle.Round, EndCap = CapStyle.Round, DashCap = CapStyle.Round, LineJoin = LineJoin.Round, MiterLimit = 10 });

    public int Width { get; }
    public int Height { get; }

    readonly IntPtr _window, _dc, _bits, _bitmap, _oldBitmap;
    Gpu.Screen? _screen;
    ID2D1RenderTarget? _target;
    ID2D1SolidColorBrush _brush = null!;
    readonly Stack<(Matrix3x2 Transform, bool Layer)> _stack = new();

    /// <summary>Shows itself in the given window.</summary>
    public Canvas(IntPtr window, int width, int height) => (_window, Width, Height) = (window, width, height);

    public Canvas(int width, int height)
    {
        (Width, Height) = (width, height);
        _dc = CreateCompatibleDC(IntPtr.Zero);
        var info = new BITMAPINFO { Size = 40, Width = width, Height = -height, Planes = 1, BitCount = 32 };
        _bitmap = CreateDIBSection(_dc, ref info, 0, out _bits, IntPtr.Zero, 0);
        if (_bitmap == IntPtr.Zero) throw new OutOfMemoryException($"no picture of {width}x{height}");
        _oldBitmap = SelectObject(_dc, _bitmap);
    }

    void Begin()
    {
        if (_screen is not null && _screen.Generation != Gpu.Generation) DropTarget();
        if (_target is null)
        {
            if (_window != IntPtr.Zero) _target = (_screen = new Gpu.Screen(_window, Width, Height)).Context;
            else
            {
                var target = Factory.CreateDCRenderTarget(new RenderTargetProperties(RenderTargetType.Software,
                    new PixelFormat(Vortice.DXGI.Format.B8G8R8A8_UNorm, Vortice.DCommon.AlphaMode.Premultiplied), 96, 96, RenderTargetUsage.None, FeatureLevel.Default));
                target.BindDC(_dc, new RawRect(0, 0, Width, Height));
                _target = target;
            }
            _target.TextAntialiasMode = Vortice.Direct2D1.TextAntialiasMode.Grayscale;
            _brush = _target.CreateSolidColorBrush(new Color4(0, 0, 0, 1), null);
        }
        _target.BeginDraw();
        _target.Transform = Matrix3x2.Identity;
        _target.Clear(new Color4(0, 0, 0, 0));
    }

    bool End()
    {
        bool ok = _target!.EndDraw().Success;
        Geometry.EndFrame();
        if (ok && _screen is not null) ok = _screen.Show();
        if (ok) return true;
        DropTarget();
        if (_window != IntPtr.Zero) Gpu.Lost();
        return false;
    }

    public void Paint(Action<Canvas> paint)
    {
        // After a driver update or a crash the graphics device is made anew; if it is not back yet, the next frame tries again
        try { for (int i = 0; i < 2; i++) { Begin(); paint(this); if (End()) { _failures = 0; return; } } }
        catch (SharpGen.Runtime.SharpGenException) when (_window != IntPtr.Zero && _failures++ < 20) { Geometry.EndFrame(); _stack.Clear(); DropTarget(); Gpu.Lost(); return; }
    }

    int _failures;

    void DropTarget()
    {
        if (_target is null) return;
        foreach (var b in _lines.Values) b.Dispose();
        foreach (var b in _rounds.Values) b.Dispose();
        _lines.Clear();
        _rounds.Clear();
        _brush.Dispose();
        if (_screen is null) _target.Dispose();
        _screen?.Dispose();
        _screen = null;
        _target = null;
    }

    public void Dispose()
    {
        DropTarget();
        if (_window != IntPtr.Zero) return;
        SelectObject(_dc, _oldBitmap);
        DeleteObject(_bitmap);
        DeleteDC(_dc);
    }

    public System.Drawing.Bitmap ToBitmap()
    {
        GdiFlush();
        return new(Width, Height, Width * 4, System.Drawing.Imaging.PixelFormat.Format32bppPArgb, _bits);
    }

    internal byte AlphaAt(int x, int y) => Marshal.ReadByte(_bits, (y * Width + x) * 4 + 3);

    public void SavePng(string file) { using var b = ToBitmap(); b.Save(file, System.Drawing.Imaging.ImageFormat.Png); }

    // ---------------------------------------------------------------- state

    void Push(Matrix3x2 m) { _stack.Push((_target!.Transform, false)); _target.Transform = m * _target.Transform; }
    public void PushTranslate(double x, double y) => Push(Matrix3x2.CreateTranslation((float)x, (float)y));
    public void PushScale(double x, double y) => Push(Matrix3x2.CreateScale((float)x, (float)y));
    public void PushRotate(double degrees, double x = 0, double y = 0) => Push(Matrix3x2.CreateRotation((float)(degrees * Math.PI / 180), new Vector2((float)x, (float)y)));
    public void PushClip(Geometry g) => PushLayer(g, 1, g.Native.GetBounds());
    public void PushOpacity(double opacity) => PushLayer(null, opacity, new RawRectF(-1e6f, -1e6f, 1e6f, 1e6f));

    void PushLayer(Geometry? mask, double opacity, RawRectF bounds)
    {
        _stack.Push((_target!.Transform, true));
        _target.PushLayer(new LayerParameters
        {
            ContentBounds = bounds, GeometricMask = mask?.Native!, MaskAntialiasMode = AntialiasMode.PerPrimitive,
            MaskTransform = Matrix3x2.Identity, Opacity = (float)opacity
        }, null!);
    }

    public void Pop()
    {
        var (transform, layer) = _stack.Pop();
        if (layer) _target!.PopLayer();
        _target!.Transform = transform;
    }

    // ---------------------------------------------------------------- shapes

    ID2D1SolidColorBrush Ink(Brush b) { _brush.Color = b.Color; return _brush; }
    static ID2D1StrokeStyle Style(Pen p) => p.Round ? RoundStroke : null!;

    public void DrawGeometry(Brush? fill, Pen? pen, Geometry g)
    {
        if (fill is not null) _target!.FillGeometry(g.Native, Ink(fill), null!);
        if (pen is not null) _target!.DrawGeometry(g.Native, Ink(pen.Brush), (float)pen.Width, Style(pen));
    }

    readonly Dictionary<Ramp, ID2D1LinearGradientBrush> _lines = new();
    readonly Dictionary<Ramp, ID2D1RadialGradientBrush> _rounds = new();

    ID2D1GradientStopCollection StopsOf(Ramp ramp)
    {
        var stops = new GradientStop[ramp.Stops.Length];
        for (int i = 0; i < stops.Length; i++)
        {
            var c = ramp.Stops[i].Colour.Color;
            stops[i] = new GradientStop { Position = (float)ramp.Stops[i].At, Color = new Color4(c.R, c.G, c.B, c.A * (float)ramp.Stops[i].Alpha) };
        }
        return _target!.CreateGradientStopCollection(stops);
    }

    /// <summary>Fills the area with a gradient from one point to the other.</summary>
    public void ShadeLine(Ramp ramp, Point from, Point to, Geometry area)
    {
        if (!_lines.TryGetValue(ramp, out var brush))
        {
            using var stops = StopsOf(ramp);
            _lines[ramp] = brush = _target!.CreateLinearGradientBrush(new LinearGradientBrushProperties(), stops);
        }
        (brush.StartPoint, brush.EndPoint) = (from.V, to.V);
        _target!.FillGeometry(area.Native, brush, null!);
    }

    /// <summary>Fills the area with a gradient outwards from the centre.</summary>
    public void ShadeRound(Ramp ramp, Point centre, double rx, double ry, Geometry area)
    {
        if (!_rounds.TryGetValue(ramp, out var brush))
        {
            using var stops = StopsOf(ramp);
            _rounds[ramp] = brush = _target!.CreateRadialGradientBrush(new RadialGradientBrushProperties(), stops);
        }
        (brush.Center, brush.RadiusX, brush.RadiusY) = (centre.V, (float)rx, (float)ry);
        _target!.FillGeometry(area.Native, brush, null!);
    }

    public void DrawEllipse(Brush? fill, Pen? pen, Point c, double rx, double ry)
    {
        var e = new Ellipse(c.V, (float)rx, (float)ry);
        if (fill is not null) _target!.FillEllipse(e, Ink(fill));
        if (pen is not null) _target!.DrawEllipse(e, Ink(pen.Brush), (float)pen.Width, Style(pen));
    }

    public void DrawRectangle(Brush? fill, Pen? pen, Rect r)
    {
        if (fill is not null) _target!.FillRectangle(r.R, Ink(fill));
        if (pen is not null) _target!.DrawRectangle(r.R, Ink(pen.Brush), (float)pen.Width, Style(pen));
    }

    public void DrawRoundedRectangle(Brush? fill, Pen? pen, Rect r, double rx, double ry)
    {
        var q = new RoundedRectangle(new System.Drawing.RectangleF((float)r.X, (float)r.Y, (float)r.Width, (float)r.Height), (float)rx, (float)ry);
        if (fill is not null) _target!.FillRoundedRectangle(q, Ink(fill));
        if (pen is not null) _target!.DrawRoundedRectangle(q, Ink(pen.Brush), (float)pen.Width, Style(pen));
    }

    public void DrawLine(Pen pen, Point a, Point b) => _target!.DrawLine(a.V, b.V, Ink(pen.Brush), (float)pen.Width, Style(pen));

    /// <summary>Text with its centre at the given point; around it an optional bubble.</summary>
    public void DrawText(string s, Brush ink, Point centre, Brush? bubble = null, Pen? edge = null)
    {
        using var layout = Write.CreateTextLayout(s, Font, 1000, 100);
        var m = layout.Metrics;
        double w = m.WidthIncludingTrailingWhitespace, h = m.Height;
        if (bubble is not null) DrawRoundedRectangle(bubble, edge, new Rect(centre.X - w / 2 - 6, centre.Y - h / 2 - 2, w + 12, h + 4), 8, 8);
        _target!.DrawTextLayout(new Point(centre.X - w / 2, centre.Y - h / 2).V, layout, Ink(ink), DrawTextOptions.None);
    }

    [StructLayout(LayoutKind.Sequential)]
    struct BITMAPINFO { public int Size, Width, Height; public short Planes, BitCount; public int Compression, SizeImage, XPels, YPels, ClrUsed, ClrImportant, Colors; }
    [DllImport("gdi32.dll")] static extern IntPtr CreateCompatibleDC(IntPtr dc);
    [DllImport("gdi32.dll")] static extern IntPtr CreateDIBSection(IntPtr dc, ref BITMAPINFO info, uint usage, out IntPtr bits, IntPtr section, uint offset);
    [DllImport("gdi32.dll")] static extern IntPtr SelectObject(IntPtr dc, IntPtr o);
    [DllImport("gdi32.dll")] static extern bool DeleteObject(IntPtr o);
    [DllImport("gdi32.dll")] static extern bool DeleteDC(IntPtr dc);
    [DllImport("gdi32.dll")] static extern bool GdiFlush();
}
