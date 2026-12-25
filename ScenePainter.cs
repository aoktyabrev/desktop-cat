using System;
using System.Collections.Generic;
using Vortice.Mathematics;

namespace DesktopCat;

/// <summary>Draws the living wallpaper. The scenery consists of pictures made beforehand in Blender, one for every season
/// and light; they are mixed into two still parts, everything and the same without the sky, and between and above them
/// goes what moves: clouds, moon, smoke, fire, snow, rain, prints.</summary>
public static partial class ScenePainter
{
    static Brush B(string hex) => new(hex);

    static Brush Mix(Brush a, Brush b, double t)
    {
        float k = (float)Math.Clamp(t, 0, 1);
        var (p, q) = (a.Color, b.Color);
        return new Brush(new Color4(p.R + (q.R - p.R) * k, p.G + (q.G - p.G) * k, p.B + (q.B - p.B) * k, p.A + (q.A - p.A) * k));
    }

    static Brush Times(Brush a, Brush light) =>
        new(new Color4(a.Color.R * light.Color.R, a.Color.G * light.Color.G, a.Color.B * light.Color.B, a.Color.A));

    static readonly Brush White = B("#FFFFFF"), NightLight = B("#4A5C8C"), DuskLight = B("#FFC9A0"), GreyLight = B("#C4CCD8");

    /// <summary>The colour of a thing in the present light.</summary>
    static Brush Lit(Scene s, Brush colour)
    {
        var light = Mix(NightLight, White, s.Light);
        light = Times(light, Mix(White, DuskLight, s.Glow * 0.8));
        return Times(colour, Mix(light, Times(light, GreyLight), s.Cloud));
    }

    /// <summary>Snow keeps some of its whiteness even at night.</summary>
    static Brush Snowy(Scene s, string colour, double glow = 0.16) => Mix(Lit(s, B(colour)), B("#E8F0FF"), glow);

    static double Hash(int i, int n) { double v = Math.Sin(i * 127.1 + n * 311.7) * 43758.5453; return v - Math.Floor(v); }

    // The pictures are 2560x1600 with the floor at row 1492
    static Rect Area(Scene s) => new(s.PlaceX(0), s.PlaceY(-100), 2560 * s.Zoom, 1600 * s.Zoom);
    static string Name(Season season) => season.ToString().ToLowerInvariant();

    public static void Draw(Canvas dc, Scene s)
    {
        string season = Name(s.Season);
        var mix = s.Mix();
        var hash = new HashCode();
        hash.Add(season); hash.Add(s.Width); hash.Add(s.Height); hash.Add(s.Floor);
        var use = new List<(string Name, double Share)>();
        for (int i = 0; i < mix.Length; i++)
        {
            double share = Math.Round(mix[i] * 48) / 48;
            hash.Add(share);
            if (share > 0) use.Add(($"{season}-{Scene.Lights[i]}", share));
        }
        long key = hash.ToHashCode();
        var area = Area(s);
        void Scenery(Canvas q)
        {
            double sum = 0;
            foreach (var (name, share) in use) q.DrawPicture(name, area, share / (sum += share));
        }
        dc.DrawStill(0, key, Scenery);
        DrawSky(dc, s, mix);
        dc.DrawStill(1, key, q => { q.PushMask("mask-" + season, area); Scenery(q); q.Pop(); });
        dc.KeepPictures(n => !(n.StartsWith("winter") || n.StartsWith("spring") || n.StartsWith("summer") || n.StartsWith("autumn") || n.StartsWith("mask-") || n.StartsWith("glow-fire"))
            || n.EndsWith(season) || use.Exists(u => u.Name == n));
        Used.Clear();
        DrawLife(dc, s, season);
        dc.KeepPictures(n => !n.StartsWith("prop-") || Used.Contains(n));
    }

    static void DrawMoon(Canvas dc, Scene s, double dark, double clear)
    {
        double night = 24 - (s.Sunset - s.Sunrise), t = ((s.Hour - s.Sunset + 24) % 24) / night;
        if (t > 1 || dark < 0.05) return;
        double phase = ((s.Now - new DateTime(2000, 1, 6, 18, 14, 0)).TotalDays / 29.530588) % 1;      // 0 new, 0.5 full
        double r = s.Unit * 0.017, show = dark * (0.08 + 0.92 * clear), full = 0.5 - 0.5 * Math.Cos(phase * 2 * Math.PI);
        var c = new Point(s.Width * (0.12 + 0.76 * t), s.PlaceY(720 - 560 * Math.Sin(t * Math.PI)));
        var glow = B("#BFD0FF");
        dc.ShadeRound(new Ramp((0, glow, 0.35 * show * full), (1, glow, 0)), c, r * 7, r * 7, new EllipseGeometry(c, r * 7, r * 7));
        // The lit half is a semicircle whose inner edge bends with the phase
        var g = new StreamGeometry();
        double side = phase < 0.5 ? 1 : -1, bend = Math.Cos(phase * 2 * Math.PI) * side;
        using (var f = g.Open())
        {
            for (int i = 0; i <= 40; i++)
            {
                double a = -Math.PI / 2 + Math.PI * i / 40;
                var p = new Point(c.X + side * Math.Cos(a) * r, c.Y + Math.Sin(a) * r);
                if (i == 0) f.BeginFigure(p, true); else f.LineTo(p);
            }
            for (int i = 40; i >= 0; i--)
            {
                double a = -Math.PI / 2 + Math.PI * i / 40;
                f.LineTo(new Point(c.X + bend * Math.Cos(a) * r, c.Y + Math.Sin(a) * r));
            }
        }
        dc.DrawEllipse(B("#8895BE").Faded(0.16 * show), null, c, r, r);
        dc.DrawGeometry(B("#F3F0DF").Faded(show), null, g);
    }

    static void DrawSky(Canvas dc, Scene s, double[] mix)
    {
        double k = s.Zoom, dark = 1 - Scene.Smooth(s.Light * 1.6), clear = 1 - Math.Clamp((s.Cloud - 0.2) * 1.6, 0, 1);
        if (dark * clear > 0.05)
        {
            for (int i = 0; i < 40; i++)
            {
                double a = Math.Max(0, Math.Sin(s.Time * (0.7 + Hash(i, 3)) + i * 2.1)), r = (0.8 + Hash(i, 4)) * k;
                dc.DrawEllipse(White.Faded(dark * clear * a * 0.9), null, new Point(Hash(i, 1) * s.Width, s.PlaceY(Hash(i, 2) * 640)), r, r);
            }
            // A shooting star about every forty seconds
            double t = s.Time % 40, n = Math.Floor(s.Time / 40);
            if (t < 0.8)
            {
                double x = (0.15 + 0.6 * Hash((int)n, 5)) * s.Width + t * 700 * k, y = s.PlaceY(80 + 280 * Hash((int)n, 6)) + t * 260 * k;
                for (int i = 0; i < 22; i++) dc.DrawEllipse(White.Faded(Math.Sin(t / 0.8 * Math.PI) * (1 - i / 22.0) * 0.8 * clear), null, new Point(x - i * 6 * k, y - i * 2.2 * k), (1.5 - i * 0.05) * k, (1.5 - i * 0.05) * k);
            }
        }
        DrawMoon(dc, s, dark, clear);
        DrawFireworks(dc, s);

        // Clouds in the colours of the hour; a grey sky has its own, so there only thin ones pass by
        double low = mix[0] + mix[2], night = mix[3] + mix[5] * 0.6 + mix[6], day = mix[1] + mix[4] + mix[5] * 0.4, grey = mix[4] + mix[5] + mix[6];
        int count = 5 + (int)(s.Cloud * 5);
        for (int i = 0; i < count; i++)
        {
            double wide = (620 + 620 * Hash(i, 7)) * k, tall = wide * 0.4, span = s.Width + wide * 1.2;
            double x = (Hash(i, 8) * span + s.Time * (2.5 + 4 * Hash(i, 9)) * k) % span - wide * 1.1, y = s.PlaceY(-90 + 430 * Hash(i, 10));
            double show = (0.45 + 0.4 * Hash(i, 12)) * (1 - 0.6 * grey);
            var to = new Rect(x, y, wide, tall);
            string cloud = "cloud" + (i % 4);
            if (day > 0.03) dc.DrawPicture(cloud, to, show * day);
            if (low > 0.03) dc.DrawPicture(cloud + (s.Forenoon ? "#FFD9C6" : "#F7B08A"), to, show * low);
            if (night > 0.03) dc.DrawPicture(cloud + "#33466B", to, show * night * 0.8);
        }
    }

    static readonly Brush[] Leaves = { B("#C9651F"), B("#D98E22"), B("#A8431F"), B("#DDAA38") };
    static readonly Brush Ember = B("#FFA63C"), Firefly = B("#D8FF7A");
    static readonly Ramp BugGlow = new((0, B("#E4FF8C"), 0.8), (1, B("#C8FF5A"), 0));
    static readonly Brush[] Bulbs = { B("#FF3B30"), B("#FFB52E"), B("#35D86B"), B("#3D9BFF"), B("#D65BFF") };
    static readonly Ramp[] BulbGlow = Array.ConvertAll(Bulbs, q => new Ramp((0, q, 0.75), (0.3, q, 0.28), (1, q, 0)));

    static void DrawLife(Canvas dc, Scene s, string season)
    {
        double k = s.Zoom, scale = s.GuestScale;
        DrawOwl(dc, s);
        // Smoke stands before the forest, which is behind the house
        foreach (var b in s.Bits)
            if (b.Kind == BitKind.Smoke)
            {
                double r = b.Size * 1.5 * k, left = 1 - b.Age / b.Life;
                dc.DrawPicture(s.Light > 0.4 ? "soft" : "soft#5A6880", new Rect(b.X - r, b.Y - r, r * 2, r * 2), 0.42 * left * Math.Min(1, b.Age * 2));
            }
        DrawHome(dc, s);
        DrawSnowman(dc, s);
        DrawGifts(dc, s);
        DrawCake(dc, s);
        DrawPrints(dc, s);
        DrawFire(dc, s, k, season);
        if (s.NewYear && s.Winter) foreach (var b in s.Branches) DrawGarland(dc, s, b, k);
        foreach (var b in s.Ground) DrawBit(dc, s, b, k);
        foreach (var b in s.Bits) if (b.Kind != BitKind.Smoke) DrawBit(dc, s, b, k);
        DrawGuest(dc, s, scale);
        DrawBalls(dc, s, scale);
        DrawPrey(dc, s, k);
        DrawFall(dc, s, k);
    }

    /// <summary>New Year lights under a branch. Its thickness is the one in scene.py.</summary>
    static void DrawGarland(Canvas dc, Scene s, Branch b, double k)
    {
        const int n = 13;
        var wire = new Pen(Lit(s, B("#22332A")), 1.3 * k);
        Point At(double t)
        {
            double thick = 2 * (0.052 * Math.Pow(1 - t, 0.8) + 0.013) + 0.022 + 0.07 * Math.Exp(-t * 9);
            return new(b.Root + (b.Tip - b.Root) * t, b.Top + (thick * 300 + 4 + 14 * Math.Abs(Math.Sin(t * Math.PI * 4))) * k);
        }
        Point Bulb(int i) => At(0.07 + 0.88 * i / (n - 1));
        for (int i = 1; i <= 60; i++) dc.DrawLine(wire, At(0.05 + 0.92 * (i - 1) / 60), At(0.05 + 0.92 * i / 60));
        for (int i = 0; i < n; i++)
        {
            int c = i % Bulbs.Length;
            double on = 0.5 + 0.5 * Math.Sin(s.Time * 1.6 + i * 1.9), r = 3.6 * k, glow = (15 + 13 * (1 - s.Light)) * k;
            var p = Bulb(i) + new Vector(0, 5 * k);
            dc.PushOpacity(0.15 + 0.85 * on, new Rect(p.X - glow, p.Y - glow, glow * 2, glow * 2));
            dc.ShadeRound(BulbGlow[c], p, glow, glow, new EllipseGeometry(p, glow, glow));
            dc.Pop();
            dc.DrawEllipse(Mix(Times(Bulbs[c], B("#7A7A7A")), Bulbs[c], on), null, p, r, r * 1.45);
            dc.DrawEllipse(White.Faded(0.25 + 0.6 * on), null, new Point(p.X - r * 0.2, p.Y - r * 0.2), r * 0.4, r * 0.65);
        }
    }

    static void DrawPrints(Canvas dc, Scene s)
    {
        if (s.Prints.Count == 0) return;
        var ink = Lit(s, B("#5F7CA6"));
        var edge = Snowy(s, "#FFFFFF");
        foreach (var p in s.Prints)
        {
            // No snow on the stones of the fire and on the trunk
            if (Math.Abs(p.X - s.FireX) < 62 * s.Zoom || Math.Abs(p.X - s.TreeX) < 62 * s.Zoom) continue;
            double show = Math.Min(1, p.Depth * 1.5), y = s.Floor - (p.Far ? 8 : 3.5) * p.Size, r = p.Size;
            var c = ink.Faded(show * 0.5);
            dc.DrawEllipse(edge.Faded(show * 0.3), null, new Point(p.X, y + 0.9 * r), 4.6 * r, 2.4 * r);
            dc.DrawEllipse(c, null, new Point(p.X, y), 3.6 * r, 1.8 * r);
            for (int i = -1; i <= 1; i++) dc.DrawEllipse(c, null, new Point(p.X + i * 2.9 * r, y - (i == 0 ? 3.3 : 2.7) * r), 1.2 * r, 0.8 * r);
        }
    }

    static void DrawFire(Canvas dc, Scene s, double k, string season)
    {
        if (s.Fire < 0.03) return;
        double t = s.Time, flicker = 0.88 + 0.07 * Math.Sin(t * 9) + 0.05 * Math.Sin(t * 14.3 + 1) + 0.04 * Math.Sin(t * 23.1);
        dc.DrawPicture("glow-fire-" + season, new Rect(s.PlaceX(687), s.PlaceY(500), 1800 * k, 1000 * k), s.Fire * flicker * (1 - 0.6 * s.Light));
        // 48 frames of flame, 8 in a row; neighbours are mixed, so that it runs smoothly at any frame rate
        double f = t * 22 % 48, tall = 180 * k * (0.35 + 0.65 * s.Fire), wide = 180 * k;
        var to = new Rect(s.FireX - wide / 2, s.PlaceY(1379) - tall, wide, tall);
        Rect Part(int i) => new(i % 8 * 200, i / 8 % 6 * 260, 200, 260);
        double next = f - Math.Floor(f);
        dc.DrawPicture("glow-flame", to, s.Fire, Part((int)f));
        dc.DrawPicture("glow-flame", to, s.Fire * next * 0.7, Part(((int)f + 1) % 48));
    }

    static void DrawBit(Canvas dc, Scene s, Bit b, double k)
    {
        double left = b.Life > 0 ? 1 - b.Age / b.Life : 1;
        var at = new Point(b.X, b.Y);
        switch (b.Kind)
        {
            case BitKind.Snow:
            {
                double r = b.Size * 1.5;
                dc.DrawPicture(s.Light > 0.4 ? "soft" : "soft#A9B8D8", new Rect(b.X - r, b.Y - r, r * 2, r * 2), Math.Min(1, left * 2) * 0.95);
                break;
            }
            case BitKind.Confetti:
                dc.PushRotate(b.Phase, b.X, b.Y);
                dc.DrawRectangle(Lit(s, FestiveBrush[(int)(b.Size * 50) % 5]).Faded(Math.Min(1, left * 4)), null,
                    new Rect(b.X - b.Size * k, b.Y - b.Size * 0.6 * k * Math.Abs(Math.Cos(b.Age * 7 + b.Size)), b.Size * 2 * k, b.Size * 1.2 * k * Math.Abs(Math.Cos(b.Age * 7 + b.Size))));
                dc.Pop();
                break;
            case BitKind.Drop: dc.DrawEllipse(Lit(s, B("#DDEBF5")).Faded(0.65), null, at, b.Size * 0.8, b.Size * 0.8); break;
            case BitKind.Ember: dc.DrawEllipse(Ember.Faded(left), null, at, b.Size * k * 0.9, b.Size * k * 0.9); break;
            case BitKind.Glow:
            {
                double show = Math.Sin(left * Math.PI) * (0.5 + 0.5 * Math.Sin(s.Time * 3 + b.Phase)), r = 9 * k;
                dc.DrawPicture("soft#C8FF5A", new Rect(b.X - r, b.Y - r, r * 2, r * 2), 0.5 * show);
                dc.DrawEllipse(Firefly.Faded(show), null, at, b.Size * 0.7, b.Size * 0.7);
                break;
            }
            case BitKind.Leaf or BitKind.Petal:
            {
                var colour = b.Kind == BitKind.Petal ? B("#F1BFD0") : s.Season == Season.Summer ? B("#4C8A35") : Leaves[(int)(b.Size * 10) % 4];
                dc.PushRotate(b.Phase, b.X, b.Y);
                dc.DrawEllipse(Lit(s, colour), null, at, b.Size * k, b.Size * (b.Kind == BitKind.Petal ? 0.6 : 0.42) * k);
                if (b.Kind == BitKind.Leaf) dc.DrawLine(new Pen(Lit(s, Times(colour, B("#8A7060"))), 0.8 * k), new Point(b.X - b.Size * 1.25 * k, b.Y), new Point(b.X + b.Size * 0.8 * k, b.Y));
                dc.Pop();
                break;
            }
        }
    }

    static void DrawPrey(Canvas dc, Scene s, double k)
    {
        if (s.Prey is not Prey p) return;
        var c = new Point(p.X, p.Y);
        k *= 1.3;
        switch (p.Kind)
        {
            case PreyKind.Snowflake:
            {
                dc.ShadeRound(BulbGlow[3], c, 26 * k, 26 * k, new EllipseGeometry(c, 26 * k, 26 * k));
                var pen = new Pen(White, 1.8 * k);
                dc.PushRotate(p.Age * 25, c.X, c.Y);
                for (int i = 0; i < 6; i++)
                {
                    double a = i * Math.PI / 3;
                    Point Ray(double r, double turn) => new(c.X + Math.Cos(a + turn) * r * k, c.Y + Math.Sin(a + turn) * r * k);
                    dc.DrawLine(pen, c, Ray(12, 0));
                    dc.DrawLine(pen, Ray(7, 0), Ray(11, 0.42));
                    dc.DrawLine(pen, Ray(7, 0), Ray(11, -0.42));
                }
                dc.Pop();
                break;
            }
            case PreyKind.Butterfly:
            {
                double flap = 0.25 + 0.75 * Math.Abs(Math.Sin(p.Age * (p.Scared ? 17 : 9)));
                dc.PushRotate(Math.Sin(p.Age * 1.7) * 14, c.X, c.Y);
                foreach (int side in new[] { -1, 1 })
                {
                    dc.DrawEllipse(B("#F28C28"), new Pen(B("#5A3416"), 1.2 * k), new Point(c.X + side * 6.5 * flap * k, c.Y - 4 * k), 6.5 * flap * k, 7 * k);
                    dc.DrawEllipse(B("#FFC35A"), new Pen(B("#5A3416"), 1.2 * k), new Point(c.X + side * 5 * flap * k, c.Y + 5 * k), 5 * flap * k, 5 * k);
                }
                dc.DrawLine(new Pen(B("#3B2413"), 2.4 * k), new Point(c.X, c.Y - 7 * k), new Point(c.X, c.Y + 7 * k));
                dc.Pop();
                break;
            }
            case PreyKind.Firefly:
            {
                double r = (24 + 7 * Math.Sin(p.Age * 4)) * k;
                dc.ShadeRound(BugGlow, c, r, r, new EllipseGeometry(c, r, r));
                dc.DrawEllipse(B("#F6FFD0"), null, c, 3.6 * k, 3.6 * k);
                break;
            }
            case PreyKind.Leaf:
                dc.PushRotate(Math.Sin(p.Age * 1.9) * 40 + 30, c.X, c.Y);
                dc.DrawEllipse(B("#E8862E"), new Pen(B("#8A3F1A"), 1.2 * k), c, 13 * k, 7 * k);
                dc.DrawLine(new Pen(B("#8A3F1A"), 1.4 * k), new Point(c.X - 18 * k, c.Y), new Point(c.X + 11 * k, c.Y));
                dc.Pop();
                break;
        }
    }

    static void DrawFall(Canvas dc, Scene s, double k)
    {
        if (s.Fall < 0.02) return;
        double w = s.Width + 200, h = s.Floor + 40;
        if (s.Snowing)
        {
            // Far flakes are many, small and slow; a few near ones are large and out of focus
            string flake = s.Light > 0.4 ? "soft" : s.Light > 0.15 ? "soft#C9D2E6" : "soft#97A7CB";
            for (int i = 0; i < (int)(420 * s.Fall); i++)
            {
                double near = Math.Pow(Hash(i, 31), 3), r = (1.7 + 2.4 * Hash(i, 30) + 8 * near) * k;
                double y = (Hash(i, 32) * h + s.Time * (34 + 105 * near + 22 * Hash(i, 34)) * k) % h - 20;
                double x = (Hash(i, 33) * w + Math.Sin(s.Time * (0.5 + 0.5 * Hash(i, 35)) + i) * (12 + 22 * near) * k + Math.Sin(s.Time * 0.11) * (60 + 170 * near) + s.Time * (6 + 14 * near)) % w;
                if (x < 0) x += w;
                dc.DrawPicture(flake, new Rect(x - 100 - r, y - r, r * 2, r * 2), 0.8 - 0.4 * near);
            }
            return;
        }
        var pen = new Pen(Lit(s, B("#E3EDF6")).Faded(0.34), 1.2 * k);
        var fine = new Pen(Lit(s, B("#E3EDF6")).Faded(0.24), 0.9 * k);
        for (int i = 0; i < 90 + (int)(330 * s.Fall); i++)
        {
            double depth = 0.45 + 0.55 * Hash(i, 34), y = (Hash(i, 35) * h + s.Time * 1150 * depth * k) % h, x = Hash(i, 36) * w - 100 - y * 0.05;
            dc.DrawLine(depth > 0.75 ? pen : fine, new Point(x, y), new Point(x - 1.7 * k, y + (10 + 26 * Math.Min(1, s.Fall * 1.5)) * depth * k));
        }
        // Splashes on the ground
        for (int i = 0; i < (int)(70 * s.Fall); i++)
        {
            double t = (s.Time * 2.3 + Hash(i, 40)) % 1, n = Math.Floor(s.Time * 2.3 + Hash(i, 40)), x = Hash(i + (int)(n % 997) * 71, 41) * s.Width, y = s.PlaceY(1100 + 285 * Hash(i, 42));
            dc.DrawEllipse(null, new Pen(Lit(s, B("#EAF2F8")).Faded(0.35 * (1 - t)), 0.8 * k), new Point(x, y), (1 + 5 * t) * k, (0.4 + 1.6 * t) * k);
        }
    }
}
