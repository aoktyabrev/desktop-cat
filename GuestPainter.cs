using System;

namespace DesktopCat;

/// <summary>Guests, snowman, house and holidays in the living wallpaper. Animals are drawn in the manner of the cats.</summary>
public static partial class ScenePainter
{
    static readonly Brush Ink = B("#2B2226"), Dark = B("#17171C"), EyeShine = B("#F4F4F4");
    static Pen Edge(double w) => new(Ink, w);
    static readonly string[] Festive = { "#FF5A4D", "#FFC84A", "#5BE27A", "#5AB4FF", "#D77BFF", "#FFF1CF" };
    static readonly Brush[] FestiveBrush = Array.ConvertAll(Festive, B);

    /// <summary>Pictures of things drawn in this frame; those in the light of another hour are freed.</summary>
    static readonly System.Collections.Generic.HashSet<string> Used = new();

    static StreamGeometry Shape(params (double X, double Y)[] p)
    {
        // Closed smooth outline through the middles of the sides
        var g = new StreamGeometry();
        using var f = g.Open();
        int n = p.Length;
        Point Mid(int i) => new((p[i % n].X + p[(i + 1) % n].X) / 2, (p[i % n].Y + p[(i + 1) % n].Y) / 2);
        f.BeginFigure(Mid(0), true);
        for (int i = 1; i <= n; i++) f.QuadraticBezierTo(new Point(p[i % n].X, p[i % n].Y), Mid(i));
        return g;
    }

    /// <summary>A picture made for this program, standing on the ground at the point; 600 pixels are a metre.</summary>
    static void DrawProp(Canvas dc, Scene s, string name, double x, double y, double wide, double tall, double lean = 0, double squash = 1)
    {
        var light = s.LightAt(x, y).Color;
        string tint = light is { R: 1, G: 1, B: 1 } ? "" : $"#{(int)(light.R * 255):X2}{(int)(light.G * 255):X2}{(int)(light.B * 255):X2}";
        double u = 300 * s.Zoom, w = wide * u * (1 + (1 - squash) * 0.35), h = tall * u * squash;
        Used.Add(name + tint);
        dc.PushRotate(lean, x, y);
        dc.DrawPicture(name + tint, new Rect(x - w / 2, y - h + 12 * s.Zoom, w, h));
        dc.Pop();
    }

    static void DrawSnowman(Canvas dc, Scene s)
    {
        if (!s.Winter) return;
        double x = s.SnowmanX, y = s.SnowmanY, k = s.Zoom, lean = Math.Sin(s.SnowmanJolt * 16) * s.SnowmanJolt * 3;
        dc.PushTranslate(x, y);
        dc.PushScale(k, k);
        ToyPainter.DrawShadow(dc, s.SnowmanStage == 0 ? 42 : 110, s.ShadowDepth * 0.6);
        dc.Pop();
        dc.Pop();
        if (s.SnowmanStage == 0) DrawProp(dc, s, "prop-snowman1", x, y, 0.32, 0.37);
        else DrawProp(dc, s, "prop-snowman" + s.SnowmanStage, x, y, 0.95, 1.0925, lean, s.SnowmanSize);
    }

    static void DrawGifts(Canvas dc, Scene s)
    {
        if (!s.NewYear) return;
        double y = s.PlaceY(1384);
        DrawProp(dc, s, "prop-gifts1", s.PlaceX(Scene.GiftX[0]), y, 0.72, 0.504);
        DrawProp(dc, s, "prop-gifts2", s.PlaceX(Scene.GiftX[1]), y, 0.56, 0.379);
    }

    static readonly (double X, double Y)[] Wicks = { (168, 54), (188, 58), (210, 52), (232, 58), (252, 54) };

    static void DrawCake(Canvas dc, Scene s)
    {
        if (!s.IsBirthday) return;
        double k = s.Zoom, x = s.CakeX, y = s.PlaceY(1384);
        DrawProp(dc, s, "prop-cake", x, y, 0.7, 0.62);
        double left = x - 105 * k, top = y + 12 * k - 186 * k;
        if (s.Time < s.CandlesOutUntil) return;
        for (int i = 0; i < Wicks.Length; i++)
        {
            double fx = left + Wicks[i].X / 2 * k, fy = top + Wicks[i].Y / 2 * k, f = 1 + 0.18 * Math.Sin(s.Time * 11 + i * 2) + 0.1 * Math.Sin(s.Time * 19 + i), r = (9 + 9 * (1 - s.Light)) * k;
            dc.DrawPicture("soft#FFB040", new Rect(fx - r, fy - 4 * k - r, r * 2, r * 2), 0.5);
            dc.DrawEllipse(B("#FF9A2E"), null, new Point(fx, fy - 4 * k * f), 1.7 * k, 4.4 * k * f);
            dc.DrawEllipse(B("#FFF3B0"), null, new Point(fx, fy - 3 * k), 0.9 * k, 2.4 * k);
        }
    }

    // ---------------------------------------------------------------- fireworks, behind the forest

    static void DrawFireworks(Canvas dc, Scene s)
    {
        double k = s.Zoom;
        foreach (var r in s.Rockets)
            for (int i = 0; i < 8; i++)
                dc.DrawEllipse(FestiveBrush[5].Faded(0.8 - i * 0.1), null, new Point(r.X + Math.Sin(r.Y * 0.05 + i) * i * 0.3 * k, r.Y - r.VY * i * 0.008), (2.2 - i * 0.2) * k, (2.2 - i * 0.2) * k);
        for (int i = 0; i < s.Sparks.Count; i++)
        {
            var q = s.Sparks[i];
            double left = 1 - q.Age / q.Life, show = Math.Min(1, left * 1.6) * (left < 0.4 ? 0.55 + 0.45 * Math.Sin(s.Time * 34 + i * 1.7) : 1);
            if (i % 90 == 0 && q.Age < 0.6)
            {
                double b = 420 * k * (0.5 + q.Age);
                dc.DrawPicture("soft" + Festive[q.Colour], new Rect(q.X - b, q.Y - b, b * 2, b * 2), 0.3 * (1 - q.Age / 0.6));
            }
            double size = 7 * k * (0.6 + 0.4 * left);
            dc.DrawPicture("soft" + Festive[q.Colour], new Rect(q.X - size, q.Y - size, size * 2, size * 2), show * 0.85);
            dc.DrawLine(new Pen(FestiveBrush[q.Colour].Faded(show * 0.7), 1.6 * k), new Point(q.X, q.Y), new Point(q.X - q.VX * 0.07, q.Y - q.VY * 0.07));
            if (q.Age < 0.5) dc.DrawEllipse(White.Faded(0.9 - q.Age * 1.8), null, new Point(q.X, q.Y), 1.6 * k, 1.6 * k);
        }
    }

    // ---------------------------------------------------------------- the house

    static void DrawHome(Canvas dc, Scene s)
    {
        if (s.AtHome.Count == 0) return;
        double k = s.Zoom;
        Rect At(double x, double y, double w, double h) => new(s.PlaceX(x), s.PlaceY(y), w * k, h * k);
        double open = 0;
        foreach (var c in s.AtHome) if (!c.Inside) open = Math.Max(open, Math.Clamp((c.HomeWay - 0.88) / 0.07, 0, 1));
        if (open > 0)
        {
            dc.DrawRectangle(B("#F5B25E").Faded(open), null, At(968, 913, 41, 91));
            dc.DrawRectangle(B("#7A4A22").Faded(open * 0.55), null, At(968, 975, 41, 29));
            dc.DrawRectangle(B("#5A2A12").Faded(open), null, At(962, 913, 7, 93));
        }
        for (int i = 0; i < s.AtHome.Count; i++)
        {
            var c = s.AtHome[i];
            if (c.Inside)
            {
                // Sits at the window for a while, later only now and then
                double t = c.StateTime, cycle = (t + i * 17) % 47, up = t < 14 ? Math.Min(1, t) * Math.Min(1, 14 - t) : cycle < 12 ? Math.Min(1, cycle) * Math.Min(1, 12 - cycle) : 0;
                if (up > 0) DrawAtWindow(dc, s, i % 2 == 0 ? 917 : 1055, up, t);
                continue;
            }
            var (x, y, scale) = s.OnPath(c);
            dc.PushTranslate(x, y);
            dc.PushScale(c.Scale * scale, c.Scale * scale);
            if (c.HomeWay < 0.9) ToyPainter.DrawShadow(dc, 38, s.ShadowDepth);
            dc.Light = s.LightAt(x, y);
            CatPainter.Draw(dc, c);
            dc.Light = Canvas.White;
            dc.Pop();
            dc.Pop();
        }
    }

    /// <summary>The outline of a cat behind the lit window.</summary>
    static void DrawAtWindow(Canvas dc, Scene s, double x, double up, double t)
    {
        dc.PushTranslate(s.PlaceX(x), s.PlaceY(953) + 26 * (1 - up) * s.Zoom);
        dc.PushScale(s.Zoom, s.Zoom);
        var frame = new StreamGeometry();
        double low = -26 * (1 - up);
        using (var f = frame.Open())
        {
            f.BeginFigure(new Point(-20, low), true);
            f.LineTo(new Point(20, low)); f.LineTo(new Point(20, -40)); f.LineTo(new Point(-20, -40));
        }
        dc.PushClip(frame);
        var shade = B("#3A1F0E").Faded(0.88);
        double turn = Math.Sin(t * 0.5) * 1.6, ear = Math.Sin(t * 0.8) > 0.97 ? 1 : 0;
        var tail = new StreamGeometry();
        using (var f = tail.Open()) { f.BeginFigure(new Point(8, -2), false); f.QuadraticBezierTo(new Point(17, -4), new Point(14 + Math.Sin(t * 1.6) * 3, -17)); }
        dc.DrawGeometry(null, new Pen(shade, 3), tail);
        dc.DrawGeometry(shade, null, Shape((-10, 3), (-9, -8), (-5, -14), (5, -14), (9, -8), (10, 3)));
        dc.DrawEllipse(shade, null, new Point(turn, -18), 8, 7);
        foreach (int side in new[] { -1, 1 })
        {
            var g = new StreamGeometry();
            using (var f = g.Open())
            {
                f.BeginFigure(new Point(turn + side * 1.6, -23.5), true);
                f.LineTo(new Point(turn + side * (7 + (side > 0 ? ear : 0)), -31)); f.LineTo(new Point(turn + side * 7.6, -19));
            }
            dc.DrawGeometry(shade, null, g);
        }
        dc.Pop();
        dc.Pop();
        dc.Pop();
        // The bars of the window are before the cat
        var bar = B("#4A3020");
        dc.DrawRectangle(bar, null, new Rect(s.PlaceX(x - 1.2), s.PlaceY(913), 2.4 * s.Zoom, 41 * s.Zoom));
        dc.DrawRectangle(bar, null, new Rect(s.PlaceX(x - 21), s.PlaceY(932.3), 42 * s.Zoom, 2.4 * s.Zoom));
    }

    // ---------------------------------------------------------------- guests

    static void DrawOwl(Canvas dc, Scene s)
    {
        if (s.OwlShow < 0.02) return;
        double k = s.Zoom, blink = s.Time % 5.3 < 0.18 || s.Time % 7.1 < 0.15 ? 0.1 : 1, look = Math.Sin(s.Time * 0.45) * 1.8;
        dc.PushTranslate(s.OwlX, s.OwlY);
        dc.PushScale(k, k);
        // Hardly seen: a darker owl among the dark branches
        dc.DrawGeometry(B("#0A0D12").Faded(0.6 * s.OwlShow), null, Shape((-15, 28), (-17, -4), (-15, -22), (-6, -15), (6, -15), (15, -22), (17, -4), (15, 28)));
        foreach (int side in new[] { -1, 1 })
        {
            double x = side * 7 + look * 0.5;
            dc.DrawPicture("soft#FFC23C", new Rect(x - 13, -18, 26, 26), 0.55 * s.OwlShow * blink);
            dc.DrawEllipse(B("#FFCF4A").Faded(s.OwlShow), null, new Point(x, -5), 5, 5 * s.OwlShow * blink);
            dc.DrawEllipse(Dark.Faded(s.OwlShow), null, new Point(x + look * 0.7, -5), 2.3, 2.3 * s.OwlShow * blink);
        }
        dc.Pop();
        dc.Pop();
    }

    static void DrawGuest(Canvas dc, Scene s, double scale)
    {
        if (s.Visitor is not { } g) return;
        double hop = g.Kind == GuestKind.Bird ? Math.Sin(g.Hop * Math.PI) * 9 : g.Act == GuestAct.Rest ? 0 : Math.Sin(g.Hop * Math.PI) * 17;
        dc.PushTranslate(g.X, g.Y);
        dc.PushScale(scale, scale);
        if (g.Kind == GuestKind.Hare || g.Act == GuestAct.Rest) ToyPainter.DrawShadow(dc, g.Kind == GuestKind.Hare ? 24 : 11, s.ShadowDepth * (1 - hop / 40));
        dc.PushTranslate(0, -hop);
        dc.PushScale(g.Dir < 0 ? -1 : 1, 1);
        dc.Light = s.LightAt(g.X, g.Y);
        if (g.Kind == GuestKind.Bird) DrawBird(dc, s, g); else DrawHare(dc, s, g);
        dc.Light = Canvas.White;
        for (int i = 0; i < 4; i++) dc.Pop();
    }

    /// <summary>A bullfinch in winter, a robin in autumn, a blue tit in the warm months.</summary>
    static void DrawBird(Canvas dc, Scene s, Guest g)
    {
        var (breast, back, cap, wing) = s.Season switch
        {
            Season.Winter => (B("#E4553F"), B("#8C97A8"), B("#1E1E26"), B("#33343F")),
            Season.Autumn => (B("#EE7F33"), B("#8A6A4C"), B("#EE7F33"), B("#6B4F38")),
            _ => (B("#F6D74E"), B("#6E9FBE"), B("#3F7FC4"), B("#4479A8"))
        };
        bool flies = g.Act != GuestAct.Rest;
        double peck = g.Peck > 0 ? Math.Max(0, Math.Sin((0.7 - g.Peck) / 0.7 * Math.PI * 4)) * 38 : 0;
        if (!flies)
        {
            var leg = new Pen(B("#6B4A3A"), 1.3);
            foreach (double x in new[] { -1.5, 2.5 }) { dc.DrawLine(leg, new Point(x, -6), new Point(x + 0.5, 0)); dc.DrawLine(leg, new Point(x - 1, 0), new Point(x + 3, 0)); }
        }
        dc.PushRotate(flies ? -8 + Math.Sin(g.Age * 3) * 6 : peck, 0, -7);
        var tail = Shape((-9, -14), (-22, -10), (-23, -6), (-8, -8));
        dc.DrawGeometry(wing, Edge(1.8), tail);
        var body = Shape((-13, -13), (-8, -22), (3, -26), (12, -20), (11, -8), (2, -3), (-8, -5));
        dc.DrawGeometry(back, Edge(2), body);
        dc.PushClip(body);
        dc.DrawEllipse(breast, null, new Point(7, -8), 11, 10.5);
        if (s.Season is Season.Winter) dc.DrawEllipse(EyeShine, null, new Point(-9, -5), 6, 4);
        dc.Pop();
        // Head
        dc.DrawEllipse(s.Season == Season.Winter ? breast : s.Season == Season.Autumn ? breast : EyeShine, Edge(1.9), new Point(8, -24), 7.6, 7.2);
        var head = new EllipseGeometry(new Point(8, -24), 7.1, 6.7);
        dc.PushClip(head);
        dc.DrawEllipse(s.Season == Season.Autumn ? back : cap, null, new Point(s.Season == Season.Winter ? 9 : 6, -30), 9, 6.4);
        if (s.Season is Season.Spring or Season.Summer) dc.DrawLine(new Pen(B("#1F3350"), 1.6), new Point(0, -24), new Point(16, -24.5));
        dc.Pop();
        dc.DrawGeometry(B("#4A3B32"), Edge(1), Shape((13.5, -26.5), (20, -23), (19.5, -22), (13.5, -21)));
        dc.DrawEllipse(Dark, null, new Point(10.6, -25), 1.9, 2);
        dc.DrawEllipse(EyeShine, null, new Point(11.3, -25.8), 0.7, 0.7);
        if (flies)
        {
            double flap = Math.Sin(g.Age * 34);
            double y = -17, tip = y - flap * 22;
            dc.DrawGeometry(wing, Edge(1.8), Shape((5, y - 2), (-2, (y + tip) / 2 - 4), (-12, tip), (-14, tip + 3), (-8, y + 3)));
        }
        else
        {
            dc.DrawGeometry(wing, Edge(1.3), Shape((3, -20), (-4, -20), (-17, -9), (-15, -8), (-2, -9), (4, -13)));
            dc.DrawLine(new Pen(EyeShine, 1.5), new Point(-3, -12), new Point(2, -16));
        }
        dc.Pop();
    }

    /// <summary>White in winter, brown at other times.</summary>
    static void DrawHare(Canvas dc, Scene s, Guest g)
    {
        Brush fur = s.Winter ? B("#EFF1F5") : B("#B08E68"), far = s.Winter ? B("#CDD3DD") : B("#8E7152"), belly = s.Winter ? B("#FFFFFF") : B("#E6D6BE"), inner = B("#E2A7A4");
        bool sits = g.Act == GuestAct.Rest;
        double ear = Math.Sin(g.Age * 1.3) > 0.9 ? Math.Sin(g.Age * 30) * 4 : 0;
        if (sits)
        {
            dc.DrawEllipse(belly, Edge(1.8), new Point(-17, -8), 5, 5);
            dc.DrawGeometry(fur, Edge(2.2), Shape((-17, 1), (-20, -14), (-8, -30), (6, -34), (12, -22), (9, -6), (8, 1)));
            dc.DrawGeometry(belly, null, Shape((7, -26), (11, -20), (8, -8), (3, -16)));
            dc.DrawEllipse(fur, Edge(1.4), new Point(-7, -9), 9.5, 8.5);
            dc.DrawEllipse(fur, Edge(1.6), new Point(-2, -2.2), 9, 3);
            dc.DrawEllipse(fur, Edge(1.6), new Point(8, -5), 3, 5.5);
            DrawHareHead(dc, 8, -39 + Math.Sin(g.Age * 7) * 0.4, 0, fur, far, belly, inner, ear);
            return;
        }
        // Bound: the body stretches in the air and gathers on the ground
        double stretch = Math.Sin(g.Hop * Math.PI), swing = Math.Cos(g.Hop * Math.PI);
        dc.PushRotate(-swing * 12, 0, -18);
        void Leg(double x, double reach, Brush b)
        {
            var leg = new StreamGeometry();
            using (var f = leg.Open()) { f.BeginFigure(new Point(x, -13), false); f.QuadraticBezierTo(new Point(x + reach * 0.3, -5), new Point(x + reach, -1)); }
            dc.DrawGeometry(null, new Pen(Ink, 9), leg);
            dc.DrawGeometry(null, new Pen(b, 5.6), leg);
        }
        Leg(-11, 6 - 24 * stretch, far);
        Leg(13, -4 + 20 * stretch, far);
        dc.DrawEllipse(belly, Edge(1.8), new Point(-24 - stretch * 2, -21), 5, 4.6);
        dc.DrawGeometry(fur, Edge(2.2), Shape((-24, -12), (-22, -27), (-6, -32 + stretch * 4), (14, -28), (21, -18), (12, -9), (-10, -7)));
        Leg(-14, 8 - 26 * stretch, fur);
        Leg(11, -2 + 22 * stretch, fur);
        dc.DrawEllipse(fur, null, new Point(-12, -18), 9.5, 9);
        DrawHareHead(dc, 23 + stretch * 3, -31, 1, fur, far, belly, inner, 0);
        dc.Pop();
    }

    static void DrawHareHead(Canvas dc, double x, double y, double back, Brush fur, Brush far, Brush belly, Brush inner, double twitch)
    {
        dc.PushTranslate(x, y);
        void Ear(double turn, Brush b, bool near)
        {
            dc.PushRotate(turn, -3, -6);
            dc.DrawEllipse(b, Edge(1.9), new Point(-3, -19), 4, 13.5);
            if (near) dc.DrawEllipse(inner, null, new Point(-2.6, -18.5), 1.9, 9.5);
            dc.DrawEllipse(Ink, null, new Point(-3, -30), 2.3, 2.6);
            dc.Pop();
        }
        Ear(12 - back * 62, far, false);
        Ear(-8 - back * 62 + twitch, fur, true);
        dc.DrawGeometry(fur, Edge(2.1), Shape((-11, 3), (-9, -9), (3, -11), (13, -3), (14, 4), (4, 9), (-7, 9)));
        dc.DrawEllipse(belly, null, new Point(8, 4), 4.6, 3.4);
        dc.DrawEllipse(Dark, null, new Point(3.2, -2), 2.4, 2.8);
        dc.DrawEllipse(EyeShine, null, new Point(4.1, -3), 0.9, 0.9);
        dc.DrawEllipse(inner, null, new Point(12.4, 0.8), 1.7, 1.3);
        var whisker = new Pen(Ink.Faded(0.5), 0.6);
        dc.DrawLine(whisker, new Point(9, 4), new Point(18, 6));
        dc.DrawLine(whisker, new Point(9, 3), new Point(18, 2));
        dc.Pop();
    }

    static void DrawBalls(Canvas dc, Scene s, double scale)
    {
        foreach (var b in s.Balls)
        {
            var c = new Point(b.X, b.Y);
            double r = 7.5 * scale * Math.Min(1, 0.5 + b.Age * 3);
            dc.DrawEllipse(Lit(s, B("#C3D0E4")), null, c, r, r);
            dc.DrawEllipse(Snowy(s, "#FFFFFF"), null, new Point(c.X - r * 0.14, c.Y - r * 0.16), r * 0.82, r * 0.8);
        }
    }
}
