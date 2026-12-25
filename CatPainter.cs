using System;
using System.Collections.Generic;

namespace DesktopCat;

/// <summary>Draws the cat with vector shapes in model units; the origin is on the ground.</summary>
public static class CatPainter
{
    static Brush B(string hex) => new(hex);
    static Pen Stroke(Brush b, double w) => new(b, w);

    static readonly Brush White = B("#FFF6E8"), Pink = B("#F08D8D"), InnerEar = B("#F7B7A3"), Black = B("#2A1A10"),
        Glint = B("#FFFFFF"), Heart = B("#F2557A"), Zed = B("#6F8FD8"), Spark = B("#FFD84D"), Ink = B("#4A2A14"), BubbleFill = B("#F8FFFFFF");

    public static Coat Coat { get; set; } = Coat.All[0];

    const double Outline = 1.5;

    public static void Draw(Canvas dc, Cat cat)
    {
        var p = cat.Pose;
        double f = Math.Abs(cat.Facing) < 0.15 ? 0.15 * (cat.Facing < 0 ? -1 : 1) : cat.Facing;

        if (cat.State == CatState.Box) ToyPainter.DrawBoxBack(dc);
        dc.PushRotate(cat.DragAngle, 0, -76);
        dc.PushScale(f, 1);
        dc.PushRotate(p[P.Rot], 0, -35);
        DrawCat(dc, cat, p);
        dc.Pop();
        dc.Pop();
        dc.Pop();

        if (cat.State == CatState.Box) ToyPainter.DrawBoxFront(dc);
        foreach (var q in cat.Particles) DrawParticle(dc, q);
    }

    /// <summary>Is this point, in model units from the cat's place, on the cat (or on its box)?</summary>
    public static bool Touches(Cat cat, Point q)
    {
        if (cat.State == CatState.Box && Math.Abs(q.X) < 52 && q.Y is > -42 and < 0) return true;
        if (Math.Abs(q.X) > 160 || Math.Abs(q.Y) > 210) return false;
        var p = cat.Pose;
        q = new Point(q.X * (cat.Facing < 0 ? -1 : 1), q.Y);
        Point hip = new(p[P.HipX], p[P.HipY]), chest = new(p[P.ChestX], p[P.ChestY]), head = new(p[P.HeadX], p[P.HeadY]);
        bool Near(Point a, Point b, double r)
        {
            Vector d = b - a, w = q - a;
            double t = Math.Clamp((w.X * d.X + w.Y * d.Y) / Math.Max(d.X * d.X + d.Y * d.Y, 0.01), 0, 1);
            return (q - (a + d * t)).Length < r;
        }
        if (Near(hip, chest, (p[P.HipR] + p[P.ChestR]) / 2 + 2) || Near(head, head + new Vector(0, -9), 20)) return true;
        foreach (var (x, y, from) in new[] { (P.FrontNearX, P.FrontNearY, chest), (P.FrontFarX, P.FrontFarY, chest), (P.BackNearX, P.BackNearY, hip), (P.BackFarX, P.BackFarY, hip) })
            if (Near(from, new Point(p[x], p[y] - 4.5), 7)) return true;
        var tail = TailPoints(cat, p, hip, p[P.HipR], 12);
        for (int i = 0; i < 12; i++) if (Near(tail[i], tail[i + 1], 6)) return true;
        return false;
    }

    static void DrawCat(Canvas dc, Cat cat, Pose p)
    {
        Point hip = new(p[P.HipX], p[P.HipY]), chest = new(p[P.ChestX], p[P.ChestY]);
        double hr = p[P.HipR], cr = p[P.ChestR];
        Point head = new(p[P.HeadX], p[P.HeadY]);
        bool curled = cat.State == CatState.Sleep;
        bool pawUp = cat.State is CatState.Groom or CatState.Bat or CatState.Paw or CatState.Kick || cat.Swatting;

        var shoulder = new Point(chest.X, chest.Y + cr * 0.35);
        var thigh = new Point(hip.X - 1, hip.Y + hr * 0.25);
        var frontNear = Leg(shoulder, new Point(p[P.FrontNearX], p[P.FrontNearY]), -1);
        var frontFar = Leg(shoulder + new Vector(5, 0), new Point(p[P.FrontFarX], p[P.FrontFarY]), -1);
        var backNear = Leg(thigh, new Point(p[P.BackNearX], p[P.BackNearY]), 1);
        var backFar = Leg(thigh + new Vector(5, 0), new Point(p[P.BackFarX], p[P.BackFarY]), 1);

        if (!curled) DrawTail(dc, cat, p, hip, hr);

        DrawLeg(dc, backFar, 9.5, Coat.Line, Coat.Line, Outline * 2);
        DrawLeg(dc, frontFar, 9, Coat.Line, Coat.Line, Outline * 2);
        DrawLeg(dc, backFar, 9.5, Coat.FurFar, Coat.PawFar, 0);
        DrawLeg(dc, frontFar, 9, Coat.FurFar, Coat.PawFar, 0);

        // Outlines first, fills on top: the parts merge into one silhouette
        var body = Body(hip, hr, chest, cr);
        var neck = Path(chest, head);
        dc.DrawGeometry(null, Stroke(Coat.Line, Outline * 2), body);
        dc.DrawGeometry(null, Stroke(Coat.Line, 20 + Outline * 2), neck);
        DrawLeg(dc, backNear, 10.5, Coat.Line, Coat.Line, Outline * 2);
        if (!pawUp) DrawLeg(dc, frontNear, 9.5, Coat.Line, Coat.Line, Outline * 2);

        dc.DrawGeometry(null, Stroke(Coat.Fur, 20), neck);
        dc.DrawGeometry(Coat.Fur, null, body);
        dc.PushClip(body);
        bool onBack = p[P.Roll] > 0.5;
        DrawBodyMarks(dc, hip, hr, chest, cr, onBack);
        dc.Pop();

        DrawLeg(dc, backNear, 10.5, Coat.Fur, Coat.Paw, 0);
        if (!pawUp) DrawLeg(dc, frontNear, 9.5, Coat.Fur, Coat.Paw, 0);
        if (!onBack) DrawThigh(dc, thigh, hr);

        if (curled) DrawTail(dc, cat, p, hip, hr);
        DrawHead(dc, cat, p, head);

        if (pawUp)
        {
            DrawLeg(dc, frontNear, 9.5, Coat.Line, Coat.Line, Outline * 2);
            DrawLeg(dc, frontNear, 9.5, Coat.Fur, Coat.Paw, 0);
        }
    }

    static Geometry Body(Point hip, double hr, Point chest, double cr)
    {
        Vector u = chest - hip;
        double len = Math.Max(u.Length, 0.01);
        u /= len;
        Vector up = new(u.Y, -u.X);
        Point mid = hip + (chest - hip) / 2;
        double r = (hr + cr) / 2;
        var g = new StreamGeometry();
        using (var c = g.Open())
        {
            c.BeginFigure(hip + up * hr, true);
            c.QuadraticBezierTo(mid + up * (r - 1.5), chest + up * cr);
            c.LineTo(chest - up * cr);
            c.QuadraticBezierTo(mid - up * (r - 2.5), hip - up * hr);
        }
        return Geometry.Union(Geometry.Union(new EllipseGeometry(hip, hr, hr), new EllipseGeometry(chest, cr, cr)), g);
    }

    static void DrawBodyMarks(Canvas dc, Point hip, double hr, Point chest, double cr, bool onBack)
    {
        Vector u = chest - hip;
        u /= Math.Max(u.Length, 0.01);
        Vector up = onBack ? new(-u.Y, u.X) : new(u.Y, -u.X);
        Point mid = hip + (chest - hip) / 2;

        // Light belly and chest
        double level = 1 - Math.Abs(u.Y) * 1.5;   // hidden behind the paws when the body is upright
        if (level > 0) dc.DrawEllipse(Coat.Belly, null, mid - up * (hr + 3), 24 * level, 9 * level);
        dc.DrawEllipse(Coat.Belly, null, chest + new Vector(cr * 0.75, cr * 0.2), 7, 12);

        if (Coat.PatchA is not null) dc.DrawEllipse(Coat.PatchA, null, hip + (chest - hip) * 0.1 + up * (hr * 0.55), 15, 12);
        if (Coat.PatchB is not null) dc.DrawEllipse(Coat.PatchB, null, hip + (chest - hip) * 0.78 + up * (cr * 0.7), 13, 9);
        if (Coat.Stripes is null) return;
        var pen = Stroke(Coat.Stripes, 4);
        for (int i = 0; i < 5; i++)
        {
            double t = -0.12 + i * 0.25;
            Point c = hip + (chest - hip) * t;
            double r = hr + (cr - hr) * Math.Clamp(t, 0, 1);
            Point a = c + up * (r + 2), b = c + up * (r * (i % 2 == 0 ? 0.1 : 0.35)) - u * 3;
            dc.DrawGeometry(null, pen, Curve(a, c + up * (r * 0.6) + u * 3, b));
        }
    }

    static void DrawThigh(Canvas dc, Point c, double r)
    {
        // Front edge of the haunch
        Point a = c + new Vector(r * 0.35, -r * 0.62), b = c + new Vector(r * 0.55, r * 0.5);
        dc.DrawGeometry(null, Stroke(Coat.Fold, 1.6), Curve(a, c + new Vector(r * 0.95, -r * 0.1), b));
    }

    /// <summary>Two-segment leg; bend is the side the joint goes to (+1 forward).</summary>
    static (Point a, Point k, Point b) Leg(Point a, Point foot, int bend)
    {
        const double length = 33;
        Point b = foot + new Vector(0, -4.5);
        Vector d = b - a;
        double dist = Math.Max(d.Length, 0.01);
        double off = Math.Min(9, Math.Sqrt(Math.Max(0, length * length - dist * dist)) / 2);
        Vector n = new(d.Y / dist, -d.X / dist);
        return (a, a + d / 2 + n * off * bend, b);
    }

    static void DrawLeg(Canvas dc, (Point a, Point k, Point b) leg, double width, Brush fur, Brush paw, double grow)
    {
        dc.DrawGeometry(null, Stroke(fur, width + grow), Curve(leg.a, leg.k, leg.b));
        dc.DrawEllipse(paw, null, leg.b + new Vector(2, 0.3), 6.8 + grow / 2, 4.6 + grow / 2);
    }

    static void DrawTail(Canvas dc, Cat cat, Pose p, Point hip, double hr)
    {
        const int n = 12;
        var pts = TailPoints(cat, p, hip, hr, n);
        var g = Smooth(pts, 0, n);
        dc.DrawGeometry(null, Stroke(Coat.Line, 8.5 + Outline * 2), g);
        dc.DrawGeometry(null, Stroke(Coat.Tail, 8.5), g);
        if (Coat.Stripes is not null)
        {
            var ring = new Pen(Coat.Stripes, 8.5, Round: false);
            for (int i = 3; i < n - 2; i += 3) dc.DrawGeometry(null, ring, Smooth(pts, i, i + 1));
        }
        dc.DrawGeometry(null, Stroke(Coat.TailTip, 8.5), Smooth(pts, n - 1, n));
    }

    static List<Point> TailPoints(Cat cat, Pose p, Point hip, double hr, int n)
    {
        var pts = new List<Point>(n + 1);
        Point c = hip + new Vector(-hr * 0.75, -hr * 0.2);
        double angle = p[P.TailAngle];
        pts.Add(c);
        double limit = cat.State is CatState.Air or CatState.Dragged ? 1e9 : -4.5 + p[P.Drop];
        for (int i = 0; i < n; i++)
        {
            double s = (i + 1.0) / n;
            double a = (angle + Math.Sin(cat.Time * 2.3 - i * 0.42) * p[P.TailSway] * s * 2) * Math.PI / 180;
            c += new Vector(Math.Cos(a), -Math.Sin(a)) * 5.4;
            if (c.Y > limit) c = c with { Y = limit };
            pts.Add(c);
            angle = Math.Min(angle + p[P.TailCurl], 362);   // never curls into a knot
        }
        return pts;
    }

    static void DrawHead(Canvas dc, Cat cat, Pose p, Point pos)
    {
        double lx = cat.LookX, ly = cat.LookY, ear = p[P.Ear];
        dc.PushTranslate(pos.X, pos.Y);
        dc.PushRotate(p[P.HeadTilt]);

        double twitch = Math.Sin(cat.Time * 0.9) > 0.985 ? Math.Sin(cat.Time * 40) * 2 : 0;
        for (int side = -1; side <= 1; side += 2)
        {
            double s = side, ex = -lx * 0.35;
            Point inner = new(s * 4 + ex, -13), outer = new(s * 16.5 + ex, -5);
            Point tip = new(s * (14 + ear * 8) + ex + (side == 1 ? twitch : 0), -28 + ear * 13);
            var g = Triangle(inner, tip, outer);
            dc.DrawGeometry(Coat.Line, Stroke(Coat.Line, 3 + Outline * 2), g);
            Brush fur = side < 0 ? Coat.EarLeft : Coat.EarRight;
            dc.DrawGeometry(fur, Stroke(fur, 3), g);
            Point m = new((inner.X + tip.X + outer.X) / 3, (inner.Y + tip.Y + outer.Y) / 3);
            Point In(Point q) => m + (q - m) * 0.55;
            dc.DrawGeometry(InnerEar, null, Triangle(In(inner), In(tip), In(outer)));
        }

        var face = new EllipseGeometry(new Point(0, 0), 19, 16.5);
        dc.DrawGeometry(Coat.Fur, Stroke(Coat.Line, Outline * 2), face);
        dc.DrawGeometry(Coat.Fur, null, face);
        dc.PushClip(face);
        if (Coat.PatchA is not null) dc.DrawEllipse(Coat.PatchA, null, new Point(-13 + lx * 0.6, -11), 12, 11);
        if (Coat.PatchB is not null) dc.DrawEllipse(Coat.PatchB, null, new Point(15 + lx * 0.6, -11), 11, 13);
        if (Coat.Mask is not null) dc.DrawEllipse(Coat.Mask, null, new Point(lx * 1.1, 4 + ly * 0.7), 13, 12);
        if (Coat.Stripes is not null)
        {
            var stripe = Stroke(Coat.Stripes, 2.6);
            for (int i = -1; i <= 1; i++)
                dc.DrawLine(stripe, new Point(i * 5 + lx * 0.7, -18), new Point(i * 4 + lx * 0.8, i == 0 ? -8 : -10));
            for (int side = -1; side <= 1; side += 2)
            {
                dc.DrawLine(stripe, new Point(side * 20, 0), new Point(side * 15 + lx * 0.3, 1.5));
                dc.DrawLine(stripe, new Point(side * 19, 6), new Point(side * 14.5 + lx * 0.3, 6));
            }
        }
        dc.DrawEllipse(Coat.Muzzle, null, new Point(lx * 1.25, 10 + ly * 0.7), 9.5, 7.5);
        dc.Pop();

        for (int side = -1; side <= 1; side += 2) DrawEye(dc, cat, p, side, lx, ly);

        // Nose and mouth
        double nx = lx * 1.4, ny = 4.6 + ly * 0.8;
        dc.DrawGeometry(Pink, Stroke(Pink, 1.2), Triangle(new Point(nx - 2, ny), new Point(nx + 2, ny), new Point(nx, ny + 2)));
        if (cat.State == CatState.Groom && Math.Sin(cat.Time * 9) > -0.3)
            dc.DrawEllipse(Pink, Stroke(Coat.Line, 0.7), new Point(nx + 0.5, ny + 7.5), 2.2, 3.4);
        var mouth = Stroke(Coat.Line, 1.2);
        dc.DrawGeometry(null, mouth, Curve(new Point(nx, ny + 2.5), new Point(nx - 1.5, ny + 6), new Point(nx - 4.5, ny + 4.2)));
        dc.DrawGeometry(null, mouth, Curve(new Point(nx, ny + 2.5), new Point(nx + 1.5, ny + 6), new Point(nx + 4.5, ny + 4.2)));

        var whisker = Stroke(White, 0.9);
        var whiskerEdge = Stroke(Coat.Line, 0.5);
        for (int side = -1; side <= 1; side += 2)
            for (int i = 0; i < 2; i++)
            {
                var g = Curve(new Point(nx + side * 6.5, ny + 2 + i * 2.2), new Point(nx + side * 15, ny + i * 3),
                    new Point(nx + side * 23, ny + 0.5 + i * 5));
                dc.DrawGeometry(null, whisker, g);
                dc.DrawGeometry(null, whiskerEdge, g);
            }
        dc.Pop();
        dc.Pop();
    }

    static void DrawEye(Canvas dc, Cat cat, Pose p, int side, double lx, double ly)
    {
        double open = p[P.Eye], wide = 1 - Math.Max(0, side * lx) * 0.035;
        Point c = new(side * 7.6 + lx * 0.9, -1.5 + ly * 0.8);
        if (open < 0.3)
        {
            double bend = p[P.Smile] > 0.5 ? -3.4 : 3;
            dc.DrawGeometry(null, Stroke(Coat.Line, 1.7), Curve(c + new Vector(-4 * wide, 0), c + new Vector(0, bend * 1.4), c + new Vector(4 * wide, 0)));
            return;
        }
        double w = 4.4 * wide, h = 5.2 * open;
        var eye = new EllipseGeometry(c, w, h);
        dc.DrawGeometry(Coat.Iris, Stroke(Coat.Line, 1.4), eye);
        dc.PushClip(eye);
        Point q = c + new Vector(lx * 0.22, ly * 0.3);
        dc.DrawEllipse(Black, null, q, 1.5 + cat.Pupil * 1.9, 4.2);
        dc.DrawEllipse(Glint, null, q + new Vector(-1.2, -1.9), 1.2, 1.2);
        dc.Pop();
    }

    static void DrawParticle(Canvas dc, Particle q)
    {
        double left = 1 - q.Age / q.Life;
        dc.PushOpacity(Math.Clamp(Math.Min(q.Age * 6, left * 2.5), 0, 1));
        switch (q.Kind)
        {
            case ParticleKind.Heart:
            {
                double s = 5 * q.Size;
                var g = new StreamGeometry();
                using (var c = g.Open())
                {
                    c.BeginFigure(new Point(q.X, q.Y + s), true);
                    c.BezierTo(new Point(q.X - s * 2, q.Y - s * 0.4), new Point(q.X - s * 0.8, q.Y - s * 1.6), new Point(q.X, q.Y - s * 0.5));
                    c.BezierTo(new Point(q.X + s * 0.8, q.Y - s * 1.6), new Point(q.X + s * 2, q.Y - s * 0.4), new Point(q.X, q.Y + s));
                }
                dc.DrawGeometry(Heart, Stroke(White, 1), g);
                break;
            }
            case ParticleKind.Zed:
            {
                double h = (9 + q.Age * 4) * q.Size * 0.36, w = h * 0.8, x = q.X + Math.Sin(q.Age * 3) * 3 + w;
                var z = new StreamGeometry();
                using (var c = z.Open())
                {
                    c.BeginFigure(new Point(x - w, q.Y - h), false);
                    c.LineTo(new Point(x + w, q.Y - h));
                    c.LineTo(new Point(x - w, q.Y + h));
                    c.LineTo(new Point(x + w, q.Y + h));
                }
                dc.DrawGeometry(null, Stroke(White, h * 0.45 + 2.2), z);
                dc.DrawGeometry(null, Stroke(Zed, h * 0.45), z);
                break;
            }
            case ParticleKind.Claw:
                for (int i = -1; i <= 1; i++)
                    dc.DrawLine(Stroke(White, 1.1), new Point(q.X + i * 3.2 + 3, q.Y), new Point(q.X + i * 3.2 - 3, q.Y + 9 * q.Size));
                break;
            case ParticleKind.Spark:
            {
                double len = Math.Max(Math.Sqrt(q.VX * q.VX + q.VY * q.VY), 0.01), s = 5 * q.Size * left;
                Point a = new(q.X, q.Y), b = new(q.X + q.VX / len * s, q.Y + q.VY / len * s);
                dc.DrawLine(Stroke(Ink, 3.4), a, b);
                dc.DrawLine(Stroke(Spark, 1.8), a, b);
                break;
            }
            case ParticleKind.Text:
                dc.DrawText(q.Text, Black, new Point(q.X, q.Y), BubbleFill, Stroke(Ink, 1.2));
                break;
        }
        dc.Pop();
    }

    static StreamGeometry Triangle(Point a, Point b, Point c)
    {
        var g = new StreamGeometry();
        using var x = g.Open();
        x.BeginFigure(a, true);
        x.LineTo(b);
        x.LineTo(c);
        return g;
    }

    static StreamGeometry Path(Point a, Point b)
    {
        var g = new StreamGeometry();
        using var x = g.Open();
        x.BeginFigure(a, false);
        x.LineTo(b);
        return g;
    }

    static StreamGeometry Curve(Point a, Point control, Point b)
    {
        var g = new StreamGeometry();
        using var x = g.Open();
        x.BeginFigure(a, false);
        x.QuadraticBezierTo(control, b);
        return g;
    }

    /// <summary>Catmull-Rom spline through pts[from..to].</summary>
    static StreamGeometry Smooth(List<Point> pts, int from, int to)
    {
        var g = new StreamGeometry();
        using var x = g.Open();
        x.BeginFigure(pts[from], false);
        for (int i = from; i < to; i++)
        {
            Point p0 = pts[Math.Max(i - 1, 0)], p1 = pts[i], p2 = pts[i + 1], p3 = pts[Math.Min(i + 2, pts.Count - 1)];
            x.BezierTo(p1 + (p2 - p0) / 6, p2 - (p3 - p1) / 6, p2);
        }
        return g;
    }
}
