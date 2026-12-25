using System;
using System.Collections.Generic;

namespace DesktopCat;

/// <summary>Draws the cat with vector shapes in model units; the origin is on the ground.</summary>
public static class CatPainter
{
    static Brush B(string hex) => new(hex);
    static Pen Stroke(Brush b, double w) => new(b, w);

    static readonly Brush White = B("#FFF6E8"), Pink = B("#F08D8D"), InnerEar = B("#F7B7A3"), Black = B("#2A1A10"),
        Glint = B("#FFFFFF"), Blush = B("#FF7F6B"), Shadow = B("#2B1233"), Heart = B("#F2557A"), Zed = B("#6F8FD8"), Spark = B("#FFD84D"), Ink = B("#4A2A14"), BubbleFill = B("#F8FFFFFF");

    static Coat Coat = Coat.All[0];         // of the cat being drawn

    static readonly Brush TailShade = Shadow.Faded(0.16), LegShade = Shadow.Faded(0.13), SmallGlint = Glint.Faded(0.75);
    static readonly Ramp FarLeg = new((0, Shadow, 0.34), (0.75, Shadow, 0.10), (1, Shadow, 0.02)),
        UnderHead = new((0, Shadow, 0.22), (0.6, Shadow, 0.15), (1, Shadow, 0)),
        BodyLight = new((0, Glint, 0.26), (0.38, Glint, 0), (0.5, Shadow, 0), (1, Shadow, 0.30)), ChestLight = new((0, Glint, 0.16), (1, Glint, 0)),
        HaunchLight = new((0, Glint, 0.20), (0.7, Glint, 0.03), (1, Glint, 0)), BibShade = new((0, Shadow, 0.12), (0.4, Shadow, 0.0), (1, Shadow, 0.09)),
        PawShade = new((0, Shadow, 0), (0.45, Shadow, 0), (1, Shadow, 0.24)), EarShade = new((0, Shadow, 0.05), (1, Shadow, 0.42)),
        FaceLight = new((0, Glint, 0.24), (0.42, Glint, 0), (0.58, Shadow, 0), (1, Shadow, 0.26)), Cheek = new((0, Blush, 0.42), (1, Blush, 0)),
        EyeLight = new((0, Shadow, 0.55), (0.45, Shadow, 0.10), (0.6, Glint, 0.05), (1, Glint, 0.50));
    const double Outline = 1.15;

    public static void Draw(Canvas dc, Cat cat)
    {
        Coat = cat.Coat;
        var p = Turned(cat);
        double f = cat.Facing < 0 ? -1 : 1;

        if (cat.State == CatState.Box) ToyPainter.DrawBoxBack(dc);
        dc.PushRotate(cat.DragAngle, 0, -76);
        dc.PushScale(f, 1);
        dc.PushRotate(p[P.Rot], 0, -35);
        DrawCat(dc, cat, p);
        dc.Pop();
        dc.Pop();
        dc.Pop();

        if (cat.State == CatState.Box) ToyPainter.DrawBoxFront(dc);
        dc.Light = Canvas.White;        // words and hearts shine by themselves
        foreach (var q in cat.Particles) DrawParticle(dc, q);
    }

    /// <summary>The pose seen while the cat turns round through facing the user: its length is foreshortened,
    /// the paws of the two sides move apart and the rump goes behind the chest. Nothing jumps at the
    /// moment when the picture is mirrored, because the pose is symmetrical there.</summary>
    static Pose Turned(Cat cat)
    {
        double c = Math.Abs(cat.Facing), h = Math.Abs(cat.HeadFacing);
        if (c > 0.999 && h > 0.999) return cat.Pose;
        var p = cat.Pose.Clone();
        double side = Math.Sqrt(Math.Max(0, 1 - c * c)), body = Math.Max(c, 0.14);
        p[P.HipX] *= body;
        p[P.ChestX] *= body;
        p[P.HeadX] *= cat.HeadFacing * (cat.Facing < 0 ? -1 : 1);
        p[P.HeadTilt] *= h;
        p[P.Rot] *= c;
        p[P.HipY] -= 2 * side;
        p[P.HeadY] += 2.5 * side;
        double step = Math.Sin(Math.PI * c) * 5;        // the paws are lifted in turn
        void Foot(P x, P y, double apart, double up)
        {
            p[x] = p[x] * c + apart * side;
            if (p[y] > -3) p[y] -= up;
        }
        Foot(P.FrontNearX, P.FrontNearY, -7.5, step);
        Foot(P.FrontFarX, P.FrontFarY, 7.5, 0);
        Foot(P.BackNearX, P.BackNearY, -10, 3 * side);
        Foot(P.BackFarX, P.BackFarY, 10, 3 * side + step * 0.6);
        return p;
    }

    /// <summary>Is this point, in model units from the cat's place, on the cat (or on its box)?</summary>
    public static bool Touches(Cat cat, Point q)
    {
        if (cat.State == CatState.Box && Math.Abs(q.X) < 52 && q.Y is > -42 and < 0) return true;
        if (Math.Abs(q.X) > 160 || Math.Abs(q.Y) > 210) return false;
        var p = Turned(cat);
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
        bool pawUp = cat.State is CatState.Groom or CatState.Bat or CatState.Paw or CatState.Kick or CatState.Spar || cat.Swatting;
        bool onBack = p[P.Roll] > 0.5;
        bool frontal = Math.Abs(cat.Facing) < 0.5;       // both front legs before the body, both hind legs behind it

        var shoulder = new Point(chest.X, chest.Y + cr * 0.25);
        var thigh = new Point(hip.X - 1, hip.Y + hr * 0.15);
        var frontNear = Limb(shoulder, new Point(p[P.FrontNearX], p[P.FrontNearY]), -1, 6.6, 4.9, 4.1);
        var frontFar = Limb(shoulder + new Vector(5, 0), new Point(p[P.FrontFarX], p[P.FrontFarY]), -1, 6.2, 4.6, 3.9);
        var backNear = Limb(thigh, new Point(p[P.BackNearX], p[P.BackNearY]), 1, 9.5, 6.2, 4.2);
        var backFar = Limb(thigh + new Vector(5, 0), new Point(p[P.BackFarX], p[P.BackFarY]), 1, 8.8, 5.8, 4.0);

        if (!curled) DrawTail(dc, cat, p, hip, hr);
        foreach (var leg in frontal ? new[] { backFar, backNear } : new[] { backFar, frontFar })
        {
            DrawLimbLine(dc, leg);
            dc.DrawGeometry(Coat.FurFar, null, leg.Shape);
            DrawPaw(dc, leg, Coat.PawFar);
            dc.ShadeLine(FarLeg, leg.Top, leg.Paw, leg.Shape);
        }

        // Outlines first, fills on top: the parts merge into one silhouette
        var body = Body(hip, hr, chest, cr, onBack);
        Vector toHead = head - chest;
        var neck = Taper(new[] { chest, chest + toHead * 0.5, head }, new[] { cr * 0.86, 11.5, 10.0 });
        dc.DrawGeometry(null, Stroke(Coat.Line, Outline * 2), body);
        dc.DrawGeometry(null, Stroke(Coat.Line, Outline * 2), neck);
        if (!frontal) DrawLimbLine(dc, backNear);
        if (frontal) DrawLimbLine(dc, frontFar);
        if (!pawUp) DrawLimbLine(dc, frontNear);

        dc.DrawGeometry(Coat.Fur, null, body);
        dc.DrawGeometry(Coat.Fur, null, neck);
        dc.PushClip(body);
        DrawBodyMarks(dc, hip, hr, chest, cr, onBack, Math.Abs(cat.Facing));
        dc.Pop();

        if (!frontal) dc.DrawGeometry(Coat.Fur, null, backNear.Shape);
        if (frontal) dc.DrawGeometry(Coat.Fur, null, frontFar.Shape);
        if (!pawUp) dc.DrawGeometry(Coat.Fur, null, frontNear.Shape);
        DrawVolume(dc, body, hip, hr, chest, cr);
        if (!onBack && !frontal) DrawThigh(dc, hip, thigh, hr);
        if (frontal) { ShadeLimb(dc, frontFar); DrawPaw(dc, frontFar, Coat.Paw); }
        else ShadeLimb(dc, backNear);
        if (!curled && !frontal) DrawPaw(dc, backNear, Coat.Paw);        // asleep: the tail covers it
        if (!pawUp) { ShadeLimb(dc, frontNear); DrawPaw(dc, frontNear, Coat.Paw); }
        if (!onBack && !curled)
        {
            dc.PushTranslate(-7 * (1 - Math.Abs(cat.Facing)), 0);       // in the middle of the chest when it faces the user
            DrawBib(dc, chest, cr, head);
            dc.Pop();
        }

        if (curled) DrawTail(dc, cat, p, hip, hr);
        // The head throws a soft shadow on the neck
        dc.ShadeRound(UnderHead, head + new Vector(-2, 9), 23, 19, neck);
        dc.ShadeRound(UnderHead, head + new Vector(-2, 9), 23, 19, body);
        DrawHead(dc, cat, p, head);

        if (pawUp)
        {
            DrawLimbLine(dc, frontNear);
            dc.DrawGeometry(Coat.Fur, null, frontNear.Shape);
            ShadeLimb(dc, frontNear);
            DrawPaw(dc, frontNear, Coat.Paw);
        }
    }

    /// <summary>Rounded rump, slightly arched back, tucked belly and a full chest.</summary>
    static Geometry Body(Point hip, double hr, Point chest, double cr, bool onBack)
    {
        Vector u = chest - hip;
        double len = Math.Max(u.Length, 0.01);
        u /= len;
        Vector up = onBack ? new(-u.Y, u.X) : new(u.Y, -u.X);
        Point mid = hip + (chest - hip) / 2;
        double r = (hr + cr) / 2, tuck = 0.95 - 0.13 * Math.Clamp((len - 22) / 25, 0, 1);
        return Closed(new[]
        {
            hip + up * hr * 0.99 + u * hr * 0.05, hip + up * hr * 0.72 - u * hr * 0.70, hip - u * hr * 1.0, hip - u * hr * 0.70 - up * hr * 0.72,
            hip - up * hr * 1.0 + u * hr * 0.05, mid - up * r * tuck, chest - up * cr * 1.0 - u * cr * 0.05,
            chest + u * cr * 0.74 - up * cr * 0.70, chest + u * cr * 1.04, chest + u * cr * 0.72 + up * cr * 0.70, chest + up * cr * 0.99, mid + up * r * 0.955,
        });
    }

    static void DrawVolume(Canvas dc, Geometry body, Point hip, double hr, Point chest, double cr)
    {
        double top = Math.Min(hip.Y - hr, chest.Y - cr), low = Math.Max(hip.Y + hr, chest.Y + cr);
        Point a = new((hip.X + chest.X) / 2 - 4, top), b = new((hip.X + chest.X) / 2 + 4, low);
        dc.ShadeLine(BodyLight, a, b, body);
        dc.ShadeRound(ChestLight, chest + new Vector(-cr * 0.1, -cr * 0.45), cr * 0.9, cr * 0.7, body);
    }

    static void DrawBodyMarks(Canvas dc, Point hip, double hr, Point chest, double cr, bool onBack, double seen)
    {
        Vector u = chest - hip;
        u /= Math.Max(u.Length, 0.01);
        Vector up = onBack ? new(-u.Y, u.X) : new(u.Y, -u.X);
        Point mid = hip + (chest - hip) / 2;

        double level = (1 - Math.Abs(u.Y) * 1.5) * Math.Clamp(seen * 1.6 - 0.6, 0, 1);   // the belly is hidden behind the paws when the body is upright
        if (level > 0) dc.DrawEllipse(Coat.Belly, null, mid - up * (hr + 2.5), 26 * level, 9 * level);

        if (Coat.PatchA is not null) dc.DrawGeometry(Coat.PatchA, null, Blob(hip + (chest - hip) * 0.1 + up * (hr * 0.55), 16, 12, 1));
        if (Coat.PatchB is not null) dc.DrawGeometry(Coat.PatchB, null, Blob(hip + (chest - hip) * 0.78 + up * (cr * 0.7), 14, 10, 4));
        if (Coat.Stripes is null) return;
        for (int i = 0; i < 6; i++)
        {
            double t = -0.20 + i * 0.22;
            Point c = hip + (chest - hip) * t;
            double r = hr + (cr - hr) * Math.Clamp(t, 0, 1), depth = i % 2 == 0 ? 0.05 : 0.38;
            dc.DrawGeometry(Coat.Stripes, null, Taper(new[] { c + up * (r + 3), c + up * (r * 0.62) + u * 2.6, c + up * (r * depth) - u * 1.5 }, new[] { 3.1, 2.3, 0.35 }));
        }
    }

    static void DrawThigh(Canvas dc, Point hip, Point c, double r)
    {
        var haunch = new EllipseGeometry(c + new Vector(-r * 0.02, r * 0.05), r * 0.92, r * 0.95);
        dc.ShadeRound(HaunchLight, c + new Vector(-r * 0.15, -r * 0.35), r * 1.05, r * 1.0, haunch);
        Point a = c + new Vector(r * 0.42, -r * 0.55), b = c + new Vector(r * 0.55, r * 0.62);
        dc.DrawGeometry(Coat.Fold, null, Taper(new[] { a, c + new Vector(r * 0.90, -r * 0.02), b }, new[] { 0.15, 0.95, 0.25 }));
    }

    /// <summary>Fluffy light chest with three tufts.</summary>
    static void DrawBib(Canvas dc, Point chest, double cr, Point head)
    {
        Vector d = head - chest;
        double side = Math.Clamp(d.X / Math.Max(d.Length, 0.01), 0.15, 0.8);
        Point top = chest + d * 0.42 + new Vector(5.5, 0), front = chest + new Vector(cr * (0.70 + 0.32 * side), -cr * 0.18);
        Point low = chest + new Vector(cr * 0.50, cr * 0.72);
        var g = new StreamGeometry();
        using (var c = g.Open())
        {
            c.BeginFigure(top + new Vector(-6, 1), true);
            c.QuadraticBezierTo(top + new Vector(3, 0), front);
            c.QuadraticBezierTo(front + new Vector(0.5, 5), low + new Vector(2.5, 0.5));
            c.LineTo(low + new Vector(-0.5, -2.5));
            c.LineTo(low + new Vector(-3.5, -0.5));
            c.LineTo(low + new Vector(-4.5, -4.5));
            c.LineTo(low + new Vector(-8, -4));
            c.QuadraticBezierTo(chest + new Vector(-1, -5), top + new Vector(-6, 1));
        }
        dc.DrawGeometry(Coat.Belly, null, g);
        dc.ShadeLine(BibShade, top, low, g);
    }

    sealed record LimbShape(Point Top, Point Paw, Geometry Shape, double Width, Vector Along, double Turn);

    /// <summary>Leg that narrows towards the paw; bend is the side the joint goes to (+1 forward).</summary>
    static LimbShape Limb(Point a, Point foot, int bend, double wide, double middle, double narrow)
    {
        const double length = 34;
        Point b = foot + new Vector(0, -4.7);
        Vector d = b - a;
        double dist = Math.Max(d.Length, 0.01);
        double off = Math.Min(9, Math.Sqrt(Math.Max(0, length * length - dist * dist)) / 2);
        Vector n = new(d.Y / dist, -d.X / dist);
        var pts = new Point[7];
        var w = new double[7];
        for (int i = 0; i < 7; i++)
        {
            double t = i / 6.0, s = 1 - t;
            Point c = a + d * 0.52 + n * off * bend * 1.5;
            pts[i] = new Point(s * s * a.X + 2 * s * t * c.X + t * t * b.X, s * s * a.Y + 2 * s * t * c.Y + t * t * b.Y);
            w[i] = t < 0.5 ? wide + (middle - wide) * t * 2 : middle + (narrow - middle) * (t - 0.5) * 2;
        }
        // A raised paw points along the leg, a standing one lies flat
        double turn = foot.Y < -8 ? Math.Atan2(d.Y, d.X) * 180 / Math.PI * 0.6 : 0;
        Vector along = pts[4] - pts[6];
        return new(a, b, Taper(pts, w), narrow, along / Math.Max(along.Length, 0.01), turn);
    }

    static void DrawLimbLine(Canvas dc, LimbShape l)
    {
        dc.DrawGeometry(null, Stroke(Coat.Line, Outline * 2), l.Shape);
        dc.PushRotate(l.Turn, l.Paw.X, l.Paw.Y);
        dc.DrawEllipse(null, Stroke(Coat.Line, Outline * 2), l.Paw + new Vector(2, 0.2), 7.0, 4.6);
        dc.Pop();
    }

    static void DrawPaw(Canvas dc, LimbShape l, Brush paw)
    {
        Vector up = l.Along, n = new(-up.Y, up.X);
        double w = l.Width;
        var sock = new StreamGeometry();         // ends in tufts
        using (var c = sock.Open())
        {
            c.BeginFigure(l.Paw - n * w, true);
            c.LineTo(l.Paw - n * (w + 0.15) + up * 6);
            c.LineTo(l.Paw - n * 1.6 + up * 8.6);
            c.LineTo(l.Paw - n * 0.4 + up * 5.8);
            c.LineTo(l.Paw + n * 1.7 + up * 8);
            c.LineTo(l.Paw + n * (w + 0.1) + up * 5);
            c.LineTo(l.Paw + n * w);
        }
        dc.DrawGeometry(paw, null, sock);
        dc.PushRotate(l.Turn, l.Paw.X, l.Paw.Y);
        Point q = l.Paw + new Vector(2, 0.2);
        var pad = new EllipseGeometry(q, 7.0, 4.6);
        dc.DrawGeometry(paw, null, pad);
        dc.ShadeLine(PawShade, q + new Vector(0, -4.5), q + new Vector(0, 4.6), pad);
        var toe = Stroke(Coat.Fold, 0.8);
        dc.DrawGeometry(null, toe, Curve(q + new Vector(1.6, 0.8), q + new Vector(2.1, 2.2), q + new Vector(1.7, 3.8)));
        dc.DrawGeometry(null, toe, Curve(q + new Vector(4.3, 0.4), q + new Vector(4.9, 1.6), q + new Vector(4.5, 3.0)));
        dc.Pop();
    }

    static void ShadeLimb(Canvas dc, LimbShape l)
    {
        Vector d = l.Paw - l.Top;
        Vector n = new Vector(-d.Y, d.X) / Math.Max(d.Length, 0.01);
        if (n.X < 0) n = -n;
        // A soft shade along the rear edge of the lower leg
        dc.DrawGeometry(LegShade, null, Taper(new[] { l.Paw - d * 0.42 - n * 2.6, l.Paw + l.Along * 6 - n * (l.Width - 1.7), l.Paw - n * (l.Width - 1.6) }, new[] { 0.3, 1.6, 1.5 }));
    }

    static void DrawTail(Canvas dc, Cat cat, Pose p, Point hip, double hr)
    {
        const int n = 12;
        var pts = TailPoints(cat, p, hip, hr, n);
        var widths = new double[n + 1];
        for (int i = 0; i <= n; i++) { double t = i / (double)n; widths[i] = 4.3 + 1.5 * Math.Sin(Math.PI * Math.Pow(t, 1.3)) - 0.5 * t; }
        var g = Taper(pts, widths);
        dc.DrawGeometry(null, Stroke(Coat.Line, Outline * 2), g);
        dc.DrawGeometry(Coat.Tail, null, g);
        if (Coat.Stripes is not null)
            for (int i = 2; i < n - 2; i += 3) dc.DrawGeometry(null, new Pen(Coat.Stripes, widths[i] + widths[i + 1], Round: false), Smooth(pts, i, i + 1));
        // The coloured tip begins with a zigzag
        Vector d = pts[n - 1] - pts[n - 2];
        d /= Math.Max(d.Length, 0.01);
        Vector w = new(-d.Y, d.X);
        Point m = pts[n - 2];
        double e = widths[n - 2];
        dc.DrawGeometry(Coat.TailTip, null, Taper(new[] { m + d * 2.5, pts[n - 1], pts[n] }, new[] { e * 0.93, widths[n - 1], widths[n] }));
        var fringe = new StreamGeometry();
        using (var c = fringe.Open())
        {
            c.BeginFigure(m + w * e + d * 4.5, true);
            c.LineTo(m + w * e * 0.95 - d * 0.5); c.LineTo(m + w * e * 0.35 + d * 2.0); c.LineTo(m - d * 1.8);
            c.LineTo(m - w * e * 0.35 + d * 2.0); c.LineTo(m - w * e * 0.95 - d * 0.5); c.LineTo(m - w * e + d * 4.5);
        }
        dc.DrawGeometry(Coat.TailTip, null, fringe);
        // Shade follows the tail: darker underneath
        var under = new List<Point>(n + 1);
        var thin = new double[n + 1];
        for (int i = 0; i <= n; i++) { under.Add(pts[i] + new Vector(1.0, 1.7)); thin[i] = widths[i] * 0.60; }
        dc.DrawGeometry(TailShade, null, Taper(under, thin));
    }

    static List<Point> TailPoints(Cat cat, Pose p, Point hip, double hr, int n)
    {
        var pts = new List<Point>(n + 1);
        double seen = Math.Max(Math.Abs(cat.Facing), 0.2);     // foreshortened while the cat turns round
        Point c = hip + new Vector(-hr * 0.75 * seen, -hr * 0.2);
        double angle = p[P.TailAngle];
        pts.Add(c);
        double limit = cat.State is CatState.Air or CatState.Dragged ? 1e9 : -4.5 + p[P.Drop];
        for (int i = 0; i < n; i++)
        {
            double s = (i + 1.0) / n;
            double a = (angle + Math.Sin(cat.Time * 2.3 - i * 0.42) * p[P.TailSway] * s * 2) * Math.PI / 180;
            c += new Vector(Math.Cos(a) * seen, -Math.Sin(a)) * 5.4;
            if (c.Y > limit) c = c with { Y = limit };
            pts.Add(c);
            angle = Math.Min(angle + p[P.TailCurl], 362);   // never curls into a knot
        }
        return pts;
    }

    static readonly Brush HatBody = new("#4C8DF0"), HatStripe = new("#FFD54A"), HatBall = new("#FF6B7F");

    static void DrawPartyHat(Canvas dc, double lx)
    {
        dc.PushTranslate(-lx * 0.3, -14);
        dc.PushRotate(-5);
        var cone = new StreamGeometry();
        using (var c = cone.Open())
        {
            c.BeginFigure(new Point(-9.5, 0), true);
            c.LineTo(new Point(0, -27));
            c.LineTo(new Point(9.5, 0));
            c.QuadraticBezierTo(new Point(0, 4), new Point(-9.5, 0));
        }
        dc.DrawGeometry(HatBody, Stroke(Coat.Line, Outline * 2), cone);
        dc.DrawGeometry(HatBody, null, cone);
        dc.PushClip(cone);
        for (int i = 0; i < 4; i++) dc.DrawLine(new Pen(HatStripe, 2.8), new Point(-12, 2 - i * 8), new Point(12, -5 - i * 8));
        dc.Pop();
        dc.DrawEllipse(HatBall, Stroke(Coat.Line, Outline), new Point(0, -28), 4, 4);
        dc.Pop();
        dc.Pop();
    }

    static void DrawHead(Canvas dc, Cat cat, Pose p, Point pos)
    {
        double lx = cat.LookX * Math.Abs(cat.HeadFacing), ly = cat.LookY, ear = p[P.Ear];
        int mirror = cat.HeadFacing < 0 ? -1 : 1;           // spots stay on their side of the face
        dc.PushTranslate(pos.X, pos.Y);
        dc.PushScale(mirror * (cat.Facing < 0 ? -1 : 1), 1);
        dc.PushRotate(p[P.HeadTilt]);

        double twitch = Math.Sin(cat.Time * 0.9) > 0.985 ? Math.Sin(cat.Time * 40) * 2 : 0;
        for (int side = -1; side <= 1; side += 2)
        {
            double s = side, ex = -lx * 0.35;
            Point inner = new(s * 3.2 + ex, -13), outer = new(s * 18.5 + ex, -4);
            Point tip = new(s * (15 + ear * 9) + ex + (side == 1 ? twitch : 0), -29.5 + ear * 14);
            var g = Ear(inner, tip, outer, s, 1);
            Brush fur = side * mirror < 0 ? Coat.EarLeft : Coat.EarRight;
            dc.DrawGeometry(fur, Stroke(Coat.Line, Outline * 2), g);
            dc.DrawGeometry(fur, null, g);
            var hole = Ear(inner, tip, outer, s, 0.62);
            dc.DrawGeometry(InnerEar, null, hole);
            dc.ShadeLine(EarShade, tip, new Point((inner.X + outer.X) / 2, -8), hole);
            // Hair in the ear
            Point root = new(s * 6.5 + ex, -11);
            for (int i = 0; i < 3; i++)
                dc.DrawGeometry(Coat.Belly, null, Taper(new[] { root + new Vector(s * i * 1.8, 0), root + new Vector(s * (2.5 + i * 2), -5.5 + i * 0.8), root + new Vector(s * (5 + i * 2.2), -9 + i * 2.2) }, new[] { 1.3, 0.9, 0.1 }));
        }

        var face = FaceShape;
        dc.DrawGeometry(Coat.Fur, Stroke(Coat.Line, Outline * 2), face);
        dc.DrawGeometry(Coat.Fur, null, face);
        bool patches = Coat.PatchA is not null || Coat.PatchB is not null;
        if (patches) dc.PushClip(face);
        if (Coat.PatchA is not null) dc.DrawGeometry(Coat.PatchA, null, Blob(new Point(-13 * mirror + lx * 0.6, -11), 13, 12, 2));
        if (Coat.PatchB is not null) dc.DrawGeometry(Coat.PatchB, null, Blob(new Point(16 * mirror + lx * 0.6, -11), 12, 14, 5));
        if (Coat.MaskRamp is not null) dc.ShadeRound(Coat.MaskRamp, new Point(lx * 1.1, 4 + ly * 0.7), 18, 16, face);
        if (Coat.Stripes is not null)
        {
            for (int i = -1; i <= 1; i++)
                dc.DrawGeometry(Coat.Stripes, null, Taper(new[] { new Point(i * 5.4 + lx * 0.5, -14.2), new Point(i * 4.9 + lx * 0.7, -12), new Point(i * 3.6 + lx * 0.8, i == 0 ? -7.5 : -9.5) }, new[] { 1.9, 1.7, 0.2 }));
            for (int side = -1; side <= 1; side += 2)
                for (int i = 0; i < 2; i++)
                    dc.DrawGeometry(Coat.Stripes, null, Taper(new[] { new Point(side * 18.4, 1.6 + i * 5.0), new Point(side * 17, 2.4 + i * 4.4), new Point(side * 14.2 + lx * 0.3, 2.8 + i * 3.6) }, new[] { 1.4, 1.3, 0.2 }));
        }
        // Volume of the face
        dc.ShadeLine(FaceLight, new Point(-3, -18), new Point(3, 18), face);
        // Two soft pads and the chin
        double mx = lx * 1.25, my = 9.2 + ly * 0.7;
        dc.DrawEllipse(Coat.Muzzle, null, new Point(mx, my + 4.2), 5.2, 4.2);
        for (int side = -1; side <= 1; side += 2) dc.DrawEllipse(Coat.Muzzle, null, new Point(mx + side * 4.1, my), 6.0, 5.2);
        dc.DrawEllipse(Coat.Muzzle, null, new Point(mx, my - 4.5), 3.2, 4.5);
        for (int side = -1; side <= 1; side += 2)
            dc.ShadeRound(Cheek, new Point(side * 14 + lx * 0.7, 7 + ly * 0.4), 5.5, 3.8, face);
        if (patches) dc.Pop();
        if (cat.PartyHat) DrawPartyHat(dc, lx);

        for (int side = -1; side <= 1; side += 2) DrawEye(dc, cat, p, side, lx, ly);

        // Nose and mouth
        double nx = lx * 1.4, ny = 4.4 + ly * 0.8;
        bool speaks = cat.Particles.Exists(q => q.Kind == ParticleKind.Text && q.Age < 0.55);
        var mouth = Stroke(Coat.Line, 1.0);
        if (speaks)
        {
            dc.DrawGeometry(Ink, Stroke(Coat.Line, 0.8), Closed(new[] { new Point(nx - 3, ny + 4.6), new Point(nx, ny + 4.0), new Point(nx + 3, ny + 4.6), new Point(nx + 1.9, ny + 9), new Point(nx - 1.9, ny + 9) }));
            dc.DrawEllipse(Pink, null, new Point(nx, ny + 8), 1.7, 1.3);
        }
        if (cat.State is CatState.Groom or CatState.Lick && Math.Sin(cat.Time * 9) > -0.3)
            dc.DrawEllipse(Pink, Stroke(Coat.Line, 0.7), new Point(nx + 0.5, ny + 7.5), 2.2, 3.4);
        var nose = Closed(new[] { new Point(nx - 2.5, ny - 0.5), new Point(nx, ny - 1.1), new Point(nx + 2.5, ny - 0.5), new Point(nx + 1.1, ny + 1.3), new Point(nx, ny + 2.1), new Point(nx - 1.1, ny + 1.3) });
        dc.DrawGeometry(Pink, Stroke(Coat.Line, 0.5), nose);
        dc.DrawEllipse(Glint, null, new Point(nx - 0.8, ny - 0.1), 0.75, 0.45);
        if (!speaks)
            for (int side = -1; side <= 1; side += 2)
                dc.DrawGeometry(null, mouth, Curve(new Point(nx, ny + 2.4), new Point(nx + side * 1.4, ny + 6.0), new Point(nx + side * 4.6, ny + 3.9)));
        for (int side = -1; side <= 1; side += 2)
            for (int i = 0; i < 3; i++)
                dc.DrawEllipse(Coat.Fold, null, new Point(mx + side * (4.2 + (i % 2) * 2.2), my + 0.2 + i * 1.1), 0.36, 0.36);

        dc.PushTranslate(nx, ny);
        dc.DrawGeometry(Coat.Line, null, WhiskerEdges);
        dc.DrawGeometry(White, null, Whiskers);
        dc.Pop();
        dc.Pop();
        dc.Pop();
        dc.Pop();
    }

    static readonly StreamGeometry Whiskers = Geometry.Lasting(() => MakeWhiskers(0)), WhiskerEdges = Geometry.Lasting(() => MakeWhiskers(0.35));

    static StreamGeometry MakeWhiskers(double lower)
    {
        var all = new StreamGeometry();
        using var c = all.Open();
        for (int k = 0; k < 6; k++)
        {
            int side = k < 3 ? -1 : 1, i = k % 3;
            Trace(c, Edge(new[] { new Point(side * 7, 3 + i * 1.5 + lower), new Point(side * 16, 0.2 + i * 2.6 + lower), new Point(side * 25, -0.5 + i * 4.8) }, new[] { 0.42, 0.34, 0.05 }));
        }
        return all;
    }

    /// <summary>Wide face with two tufts of hair on each cheek.</summary>
    static readonly StreamGeometry FaceShape = Geometry.Lasting(Face);

    static StreamGeometry Face()
    {
        var g = new StreamGeometry();
        using var c = g.Open();
        c.BeginFigure(new Point(0, -16.8), true);
        c.BezierTo(new Point(10.5, -16.8), new Point(18.5, -10.5), new Point(19.6, -1.5));
        c.QuadraticBezierTo(new Point(20.3, 2), new Point(22.3, 4.8));
        c.QuadraticBezierTo(new Point(20.6, 5.8), new Point(19.6, 6.6));
        c.QuadraticBezierTo(new Point(20.2, 9.2), new Point(20.0, 10.6));
        c.QuadraticBezierTo(new Point(17.4, 10.8), new Point(15.2, 12.0));
        c.BezierTo(new Point(10.5, 16.0), new Point(5, 17.0), new Point(0, 17.0));
        c.BezierTo(new Point(-5, 17.0), new Point(-10.5, 16.0), new Point(-15.2, 12.0));
        c.QuadraticBezierTo(new Point(-17.4, 10.8), new Point(-20.0, 10.6));
        c.QuadraticBezierTo(new Point(-20.2, 9.2), new Point(-19.6, 6.6));
        c.QuadraticBezierTo(new Point(-20.6, 5.8), new Point(-22.3, 4.8));
        c.QuadraticBezierTo(new Point(-20.3, 2), new Point(-19.6, -1.5));
        c.BezierTo(new Point(-18.5, -10.5), new Point(-10.5, -16.8), new Point(0, -16.8));
        return g;
    }

    static Geometry Ear(Point inner, Point tip, Point outer, double side, double k)
    {
        Point m = new((inner.X + tip.X * 0.8 + outer.X) / 2.8, (inner.Y + tip.Y * 0.8 + outer.Y) / 2.8);
        Point S(Point q) => m + (q - m) * k;
        (inner, tip, outer) = (S(inner), S(tip), S(outer));
        Vector a = tip - inner, b = outer - tip;
        var g = new StreamGeometry();
        using var c = g.Open();
        c.BeginFigure(inner, true);
        c.QuadraticBezierTo(inner + a * 0.55 + new Vector(-side * 0.6, -1.6) * k, tip - a * 0.07);
        c.QuadraticBezierTo(tip + new Vector(side * 0.4, -0.6) * k, tip + b * 0.07);
        c.QuadraticBezierTo(tip + b * 0.5 + new Vector(side * 2.6, -1.4) * k, outer);
        return g;
    }

    static void DrawEye(Canvas dc, Cat cat, Pose p, int side, double lx, double ly)
    {
        double open = p[P.Eye], wide = 1 - Math.Max(0, side * lx) * 0.035;
        Point c = new(side * 8.4 + lx * 0.9, -2.2 + ly * 0.8);
        bool hunts = cat.State is CatState.Stalk or CatState.Wiggle or CatState.Bat or CatState.Spar, happy = p[P.Smile] > 0.5;

        // Light spots above the eyes work as brows
        double lift = hunts ? 1.6 : happy ? -1.0 : 0;
        dc.DrawGeometry(Coat.Brow, null, Taper(new[] { c + new Vector(-side * 2.0, -8.3 + lift), c + new Vector(side * 0.8, -9.5 + lift * 0.3), c + new Vector(side * 3.4, -9.3 - lift * 0.4) }, new[] { 0.4, 0.95, 0.3 }));

        if (open < 0.3)
        {
            double bend = happy ? -4.2 : 3.4;
            dc.DrawGeometry(Coat.Line, null, Taper(new[] { c + new Vector(-5.2 * wide, bend * -0.15), c + new Vector(0, bend * 0.75), c + new Vector(5.2 * wide, bend * -0.15) }, new[] { 0.45, 1.05, 0.45 }));
            return;
        }
        double w = 5.5 * wide, h = 6.4 * open;
        var eye = new EllipseGeometry(c, w, h);
        dc.DrawGeometry(Coat.Line, Stroke(Coat.Line, 1.5), eye);
        dc.DrawGeometry(Coat.Iris, null, eye);
        dc.ShadeLine(EyeLight, c + new Vector(0, -h), c + new Vector(0, h), eye);
        bool narrowed = open < 0.8 || hunts;
        if (narrowed) dc.PushClip(eye);
        Point q = c + new Vector(lx * 0.21, ly * 0.28);
        dc.DrawEllipse(Black, null, q, Math.Min(2.0 + cat.Pupil * 2.3, w * 0.76), 4.9);
        dc.DrawEllipse(Glint, null, q + new Vector(-1.6, -2.4), 1.65, 1.75);
        dc.DrawEllipse(SmallGlint, null, q + new Vector(1.7, 2.4), 0.8, 0.8);
        if (hunts)       // a lowered lid makes the look intent
        {
            var lid = Closed(new[] { c + new Vector(-side * 8, -1.2), c + new Vector(0, -h * 0.50), c + new Vector(side * 8, -h * 0.72), c + new Vector(side * 8, -12), c + new Vector(-side * 8, -12) });
            dc.DrawGeometry(Coat.Fur, Stroke(Coat.Line, 1.1), lid);
        }
        if (narrowed) dc.Pop();
        // Heavier upper lid with a small flick outwards
        double top = hunts ? 0.55 : 0.98;
        dc.DrawGeometry(Coat.Line, null, Taper(new[] { c + new Vector(-side * w, -h * 0.25), c + new Vector(-side * w * 0.35, -h * top), c + new Vector(side * w * 0.50, -h * top * 0.93), c + new Vector(side * (w + 1.5), -h * 0.74) }, new[] { 0.2, 0.95, 1.05, 0.15 }));
    }

    /// <summary>Soft closed outline through all points.</summary>
    static StreamGeometry Closed(IReadOnlyList<Point> q)
    {
        var g = new StreamGeometry();
        using var x = g.Open();
        Trace(x, q);
        return g;
    }

    static void Trace(StreamGeometry.Figure x, IReadOnlyList<Point> q)
    {
        int n = q.Count;
        x.BeginFigure(q[0], true);
        for (int i = 0; i < n; i++)
        {
            Point a = q[(i + n - 1) % n], b = q[i], c = q[(i + 1) % n], d = q[(i + 2) % n];
            x.BezierTo(b + (c - a) / 6, c - (d - b) / 6, c);
        }
    }

    /// <summary>A brush stroke of changing width (half-widths) with round ends.</summary>
    static StreamGeometry Taper(IReadOnlyList<Point> line, IReadOnlyList<double> w) => Closed(Edge(line, w));

    static List<Point> Edge(IReadOnlyList<Point> line, IReadOnlyList<double> w)
    {
        int n = line.Count;
        var left = new List<Point>(2 * n + 2);
        var right = new List<Point>(n);
        Vector first = default, last = default;
        for (int i = 0; i < n; i++)
        {
            Vector d = line[Math.Min(i + 1, n - 1)] - line[Math.Max(i - 1, 0)];
            d /= Math.Max(d.Length, 0.01);
            if (i == 0) first = d;
            if (i == n - 1) last = d;
            Vector o = new(-d.Y * w[i], d.X * w[i]);
            left.Add(line[i] + o);
            right.Add(line[i] - o);
        }
        left.Add(line[n - 1] + last * w[n - 1]);
        for (int i = n - 1; i >= 0; i--) left.Add(right[i]);
        left.Add(line[0] - first * w[0]);
        return left;
    }

    static StreamGeometry Blob(Point c, double rx, double ry, int seed)
    {
        var q = new Point[9];
        for (int i = 0; i < 9; i++)
        {
            double a = i * Math.PI * 2 / 9, r = 1 + 0.13 * Math.Sin(seed * 2.1 + i * 2.7);
            q[i] = c + new Vector(Math.Cos(a) * rx * r, Math.Sin(a) * ry * r);
        }
        return Closed(q);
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
