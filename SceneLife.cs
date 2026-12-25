using System;
using System.Collections.Generic;

namespace DesktopCat;

public enum GuestKind { Bird, Hare }
public enum GuestAct { Arrive, Rest, Leave }

/// <summary>A bird or a hare that looks in on the glade.</summary>
public sealed class Guest
{
    public GuestKind Kind;
    public GuestAct Act;
    public double X, Y, VX, VY, Age, Dir = 1, Peck, Hop, Stay;
    public double FromX, FromY, HomeX, HomeY, Next = 1;
}

public sealed class Snowball { public double X, Y, VX, VY, Age; }

/// <summary>What the cats hunt on the ground: the place and whether it is running away.</summary>
public readonly record struct Quarry(double X, double Y, bool Flees);

/// <summary>Guests, snowballs and the snowman, and the way to the house.</summary>
public sealed partial class Scene
{
    double LifeScale = 1;
    /// <summary>Guests are drawn in the proportions of the cats.</summary>
    public double GuestScale => LifeScale;

    void ResetLife()
    {
        Visitor = null;
        Balls.Clear();
        OwlShow = 0;
        _owlFor = 0;
    }

    void StepLife(double dt, IReadOnlyList<Cat> cats)
    {
        if (cats.Count > 0) LifeScale = cats[0].Scale;
        StepGuest(dt, cats);
        StepOwl(dt);
        StepBalls(dt, cats);
        StepSnowman(dt);
    }

    /// <summary>What a cat knows about the wallpaper. sees: is this place free of windows?</summary>
    public void Tell(Cat cat, Func<double, double, bool> sees)
    {
        var prey = Target(cat.Scale);
        cat.Prey = prey is DesktopIcon p && sees(p.CenterX, p.CenterY) ? p : null;
        cat.FireX = Fire > 0.5 && sees(FireX, Floor - 20) ? FireX : null;
        cat.BadWeather = Fall > 0.4;
        cat.Quarry = Visitor is { } g && g.Act != GuestAct.Arrive && !(g.Kind == GuestKind.Bird && g.Act == GuestAct.Leave) && sees(g.X, g.Y - 10)
            ? new Quarry(g.X, g.Y, g.Act == GuestAct.Leave) : null;
        cat.Wonder = OwlShow > 0.8 && sees(OwlX, OwlY) ? new Point(OwlX, OwlY) : null;
        cat.Snowball = Balls.Count > 0 ? new DesktopIcon(Cat.SnowballId, Balls[0].X - 4, Balls[0].Y - 4, 8) : null;
        cat.HouseX = PlaceX(DoorX);
        cat.PathSide = 430 * Zoom;
        cat.HouseSeen = sees(PlaceX(DoorX), PlaceY(970));
    }

    /// <summary>The cat is not in front of the wallpaper: nothing there concerns it.</summary>
    public static void Forget(Cat cat)
    {
        (cat.Prey, cat.FireX, cat.Quarry, cat.Wonder, cat.Snowball, cat.HouseX) = (null, null, null, null, null, null);
        cat.BadWeather = cat.HouseSeen = false;
    }

    // ---------------------------------------------------------------- guests

    public Guest? Visitor { get; private set; }
    double _guestIn = 25;

    void StepGuest(double dt, IReadOnlyList<Cat> cats)
    {
        if (Visitor is not { } g)
        {
            if ((_guestIn -= dt) > 0) return;
            _guestIn = R(50, 130);
            if (Light < 0.3 || Fall > 0.6 && !Snowing) return;           // at night and in heavy rain they stay at home
            Invite(_rnd.NextDouble() < 0.62 ? GuestKind.Bird : GuestKind.Hare, cats);
            return;
        }
        double k = LifeScale;
        g.Age += dt;
        g.Peck = Math.Max(0, g.Peck - dt);
        double near = double.MaxValue;
        Cat? who = null;
        foreach (var c in cats)
        {
            double d = Math.Max(Math.Abs(c.X - g.X), Math.Abs(c.Y - g.Y) * 0.8) / c.Scale;
            if (c.State == CatState.Air) d *= 0.55;                     // a leap frightens from afar
            if (d < near) (near, who) = (d, c);
        }
        if (g.Kind == GuestKind.Bird) StepBird(g, dt, k, near, who); else StepHare(g, dt, k, near, who);
    }

    /// <summary>A guest comes: from the side that is farther from the cats.</summary>
    public void Invite(GuestKind kind, IReadOnlyList<Cat> cats)
    {
        double middle = 0;
        foreach (var c in cats) middle += c.X / cats.Count;
        bool left = middle > Width / 2;
        var g = new Guest { Kind = kind, Dir = left ? 1 : -1, FromX = left ? -60 : Width + 60, Stay = kind == GuestKind.Bird ? R(35, 80) : R(6, 14) };
        if (kind == GuestKind.Bird && _rnd.NextDouble() < 0.4)
        {
            var b = Branches[_rnd.Next(Branches.Length)];
            (g.HomeX, g.HomeY) = (R(b.Left + 30 * Zoom, b.Right - 30 * Zoom), b.Top);
        }
        else
        {
            g.HomeY = kind == GuestKind.Bird ? Floor - 6 * Zoom : Floor - 24 * Zoom;
            for (int i = 0; i < 20; i++)
            {
                g.HomeX = R(0.08, 0.92) * Width;
                bool free = Math.Abs(g.HomeX - FireX) > 150 * Zoom && Math.Abs(g.HomeX - TreeX) > 110 * Zoom;
                foreach (var c in cats) free &= Math.Abs(c.X - g.HomeX) > 330 * c.Scale;
                if (free) break;
            }
        }
        g.FromY = kind == GuestKind.Bird ? PlaceY(R(350, 700)) : g.HomeY;
        (g.X, g.Y) = (g.FromX, g.FromY);
        Visitor = g;
    }

    void StepBird(Guest g, double dt, double k, double near, Cat? who)
    {
        switch (g.Act)
        {
            case GuestAct.Arrive:
            {
                double t = Math.Min(1, g.Age / (1.2 + Math.Abs(g.HomeX - g.FromX) / 620)), e = 1 - Math.Pow(1 - t, 1.8);
                g.X = g.FromX + (g.HomeX - g.FromX) * e;
                g.Y = g.FromY + (g.HomeY - g.FromY) * t * t + Math.Sin(t * 14) * 8 * (1 - t);
                g.Dir = g.HomeX > g.FromX ? 1 : -1;
                if (t < 1) break;
                (g.Act, g.Age) = (GuestAct.Rest, 0);
                break;
            }
            case GuestAct.Rest:
            {
                if (g.Hop > 0)
                {
                    g.Hop = Math.Max(0, g.Hop - dt / 0.22);
                    g.X += g.Dir * 80 * k * dt;
                }
                else if ((g.Next -= dt) < 0)
                {
                    g.Next = R(0.5, 2.2);
                    double p = _rnd.NextDouble();
                    if (p < 0.4) g.Peck = 0.7;
                    else if (p < 0.65) g.Dir = -g.Dir;
                    else if (Math.Abs(g.X + g.Dir * 40 * k - g.HomeX) < 60 * k) g.Hop = 1;
                    else g.Dir = -g.Dir;
                }
                if (near > 85 && g.Age < g.Stay) break;
                (g.Act, g.Age) = (GuestAct.Leave, 0);
                g.Dir = who is not null && near < 300 ? (who.X < g.X ? 1 : -1) : g.X > Width / 2 ? 1 : -1;
                (g.VX, g.VY) = (g.Dir * R(230, 330), -R(260, 340));
                if (Winter) Puff(g.X, g.HomeY, 5, 60, k);
                break;
            }
            default:
                g.VY += (-90 - g.VY) * Math.Min(1, dt * 0.8);
                g.VX += g.Dir * 120 * dt;
                g.X += g.VX * dt;
                g.Y += g.VY * dt;
                if (g.X < -80 || g.X > Width + 80 || g.Y < -80) Visitor = null;
                break;
        }
    }

    void StepHare(Guest g, double dt, double k, double near, Cat? who)
    {
        bool runs = g.Act != GuestAct.Rest;
        if (runs)
        {
            double speed = (g.Act == GuestAct.Leave ? 470 : 250) * k;
            double before = g.Hop;
            g.Hop = (g.Hop + dt * (g.Act == GuestAct.Leave ? 3.6 : 2.4)) % 1;
            g.X += g.Dir * speed * dt;
            if (g.Hop < before && Winter) Puff(g.X, g.Y, g.Act == GuestAct.Leave ? 4 : 2, 70, k);
        }
        switch (g.Act)
        {
            case GuestAct.Arrive when (g.X - g.HomeX) * g.Dir >= 0: (g.Act, g.Age, g.Hop) = (GuestAct.Rest, 0, 0); break;
            case GuestAct.Rest when near < 190 || g.Age > g.Stay:
                (g.Act, g.Age) = (GuestAct.Leave, 0);
                if (who is not null) g.Dir = who.X < g.X ? 1 : -1;
                break;
            case GuestAct.Leave when g.X < -120 || g.X > Width + 120: Visitor = null; break;
        }
    }

    // ---------------------------------------------------------------- owl

    /// <summary>Dark places among the firs, in pixels of the picture.</summary>
    static readonly (double X, double Y)[] Hollows = { (1425, 640), (1510, 760), (300, 620), (648, 700), (1690, 720) };
    public double OwlX { get; private set; }
    public double OwlY { get; private set; }
    /// <summary>0 no owl .. 1 the eyes are open.</summary>
    public double OwlShow { get; private set; }
    double _owlIn = 20, _owlFor;

    void StepOwl(double dt)
    {
        if (_owlFor > 0) _owlFor -= dt;
        else if (Light < 0.25 && (_owlIn -= dt) < 0)
        {
            (_owlIn, _owlFor) = (R(50, 120), R(16, 34));
            var h = Hollows[_rnd.Next(Hollows.Length)];
            (OwlX, OwlY) = (PlaceX(h.X), PlaceY(h.Y));
        }
        OwlShow = Math.Clamp(OwlShow + (_owlFor > 0 && Light < 0.3 ? dt : -dt) * 1.5, 0, 1);
    }

    // ---------------------------------------------------------------- snowballs and the snowman

    public List<Snowball> Balls { get; } = new();

    /// <summary>The user has clicked the wallpaper.</summary>
    public void Click(double x, double y, IReadOnlyList<Cat> cats)
    {
        double u = 300 * Zoom;                      // one metre
        if (!Winter) return;
        if (Math.Abs(x - SnowmanX) < 0.33 * u && y > SnowmanY - (SnowmanStage == 0 ? 0.35 : 1.15) * u && y < Floor) { Build(); return; }
        if (y > PlaceY(1015) && y < Floor && Balls.Count < 3) Throw(x, y, cats);
    }

    void Throw(double x, double y, IReadOnlyList<Cat> cats)
    {
        const double g = 1000;
        Cat? best = null;
        foreach (var c in cats)
            if (c.CanCatch && c.X >= 0 && c.X <= Width && (best is null || Math.Abs(c.X - x) < Math.Abs(best.X - x))) best = c;
        double tx = x + R(-160, 160), ty = Floor, time = R(0.8, 1.1);
        if (best is not null && Balls.Count == 0)
        {
            double k = best.Scale, stand = best.X + Math.Clamp((x - best.X) * 0.4, -230 * k, 230 * k);
            int side = x < stand ? -1 : 1;
            time = 1.05 + Math.Min(0.7, Math.Abs(x - best.X) / 2200);
            if (best.CatchSnow(stand, side, time) is double real) (tx, ty) = (real + side * 32 * k, Floor - Cat.CatchHeight * k);
        }
        Balls.Add(new Snowball { X = x, Y = y, VX = (tx - x) / time, VY = (ty - y - 0.5 * g * time * time) / time });
        Puff(x, y, 5, 60, LifeScale);
    }

    void StepBalls(double dt, IReadOnlyList<Cat> cats)
    {
        for (int i = Balls.Count - 1; i >= 0; i--)
        {
            var b = Balls[i];
            b.Age += dt;
            b.X += b.VX * dt;
            b.Y += b.VY * dt + 500 * dt * dt;
            b.VY += 1000 * dt;
            bool gone = b.Y >= Floor;
            if (!gone && b.VY > 0)
                foreach (var c in cats)
                    if (Math.Abs(b.X - c.X) < 40 * c.Scale && b.Y > c.Y - 52 * c.Scale && b.Y < c.Y) { c.Splat(); gone = true; break; }
            if (!gone) continue;
            Balls.RemoveAt(i);
            Puff(b.X, Math.Min(b.Y, Floor), 16, 120, LifeScale);
        }
    }

    /// <summary>A paw has met the snowball.</summary>
    public void BallCaught()
    {
        if (Balls.Count == 0) return;
        var b = Balls[0];
        Balls.RemoveAt(0);
        for (int i = 0; i < 3; i++) Puff(b.X, b.Y + 8, 9, 150, LifeScale);
    }

    public double SnowmanX => PlaceX(430);
    public double SnowmanY => PlaceY(1366);
    /// <summary>0 only a lump of snow, 1..3 balls, 4 a face, 5 ready.</summary>
    public int SnowmanStage { get; private set; }
    /// <summary>1 fresh, less when it has thawed.</summary>
    public double SnowmanSize { get; private set; } = 1;
    /// <summary>Shakes a little after every touch.</summary>
    public double SnowmanJolt { get; private set; }
    double _snowmanSaved = 1;
    public event Action? SnowmanChanged;

    public void SetSnowman(int stage, double size) =>
        (SnowmanStage, SnowmanSize, _snowmanSaved) = (Math.Clamp(stage, 0, 5), double.IsFinite(size) ? Math.Clamp(size, 0.4, 1) : 1, size);

    void Build()
    {
        if (SnowmanSize < 0.95) SnowmanSize = Math.Min(1, SnowmanSize + 0.25);
        else if (SnowmanStage < 5) SnowmanStage++;
        SnowmanJolt = 1;
        Puff(SnowmanX, SnowmanY - 60 * Zoom * SnowmanStage, 14, 110, 1.4 * Zoom);
        _snowmanSaved = SnowmanSize;
        SnowmanChanged?.Invoke();
    }

    void StepSnowman(double dt)
    {
        SnowmanJolt = Math.Max(0, SnowmanJolt - dt * 1.4);
        if (SnowmanStage == 0) return;
        double warm = SeasonChoice == Season.Auto && !Winter ? 15 : Winter && WeatherChoice == Weather.Real && Report is { Degrees: > 0 } r ? r.Degrees * (r is { Fall: > 0, Snow: false } ? 2.5 : 1) : 0;
        SnowmanSize -= warm * 0.03 * dt / 3600;             // at +3 it stands for about seven hours
        if (SnowmanSize < 0.4) (SnowmanStage, SnowmanSize) = (0, 1);
        else if (_snowmanSaved - SnowmanSize < 0.03) return;
        _snowmanSaved = SnowmanSize;
        SnowmanChanged?.Invoke();
    }

    // ---------------------------------------------------------------- the house

    /// <summary>The door in the picture; the ground there is at row 1008, the horizon at 942.</summary>
    public const double DoorX = 988;
    /// <summary>Cats on the way to the house or in it; they are drawn in the wallpaper, not in their windows.</summary>
    public IReadOnlyList<Cat> AtHome = Array.Empty<Cat>();

    /// <summary>Where a cat that has gone this part of the way is seen, and how much smaller it looks.</summary>
    public (double X, double Y, double Scale) OnPath(Cat cat)
    {
        double scale = 9 / (9 + 52 * cat.HomeWay), from = (cat.X - PlaceX(1280)) / Zoom, to = (DoorX - 1280) * 61 / 9;
        return (PlaceX(1280 + (from + (to - from) * cat.HomeWay) * scale), PlaceY(942 + 450 * scale), scale);
    }
}
