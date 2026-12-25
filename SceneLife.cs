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


/// <summary>What the cats hunt on the ground: the place and whether it is running away.</summary>
public readonly record struct Quarry(double X, double Y, bool Flees);

/// <summary>Guests.</summary>
public sealed partial class Scene
{
    double LifeScale = 1;
    /// <summary>Guests are drawn in the proportions of the cats.</summary>
    public double GuestScale => LifeScale;

    void ResetLife()
    {
        Visitor = null;
        OwlShow = 0;
        _owlFor = 0;
    }

    void StepLife(double dt, IReadOnlyList<Cat> cats)
    {
        if (cats.Count > 0) LifeScale = cats[0].Scale;
        StepGuest(dt, cats);
        StepOwl(dt);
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
    }

    /// <summary>The cat is not in front of the wallpaper: nothing there concerns it.</summary>
    public static void Forget(Cat cat)
    {
        (cat.Prey, cat.FireX, cat.Quarry, cat.Wonder) = (null, null, null, null);
        cat.BadWeather = false;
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
}
