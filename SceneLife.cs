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
public sealed class Rocket { public double X, Y, VY, Fuse; public int Colour; }
public sealed class Spark { public double X, Y, VX, VY, Age, Life; public int Colour; }

/// <summary>What the cats hunt on the ground: the place and whether it is running away.</summary>
public readonly record struct Quarry(double X, double Y, bool Flees);

/// <summary>Guests, snowballs and the snowman, the way to the house and the holidays.</summary>
public sealed partial class Scene
{
    double LifeScale = 1;
    /// <summary>Guests are drawn in the proportions of the cats.</summary>
    public double GuestScale => LifeScale;

    void ResetLife()
    {
        Visitor = null;
        Balls.Clear();
        Rockets.Clear();
        Sparks.Clear();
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
        StepHolidays(dt, cats);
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
        cat.Wonder = Rockets.Count + Sparks.Count > 0 && sees(_burstX, _burstY) ? new Point(_burstX, _burstY)
            : OwlShow > 0.8 && sees(OwlX, OwlY) ? new Point(OwlX, OwlY) : null;
        cat.Snowball = Balls.Count > 0 ? new DesktopIcon(Cat.SnowballId, Balls[0].X - 4, Balls[0].Y - 4, 8) : null;
        cat.HouseX = PlaceX(DoorX);
        cat.PathSide = 430 * Zoom;
        cat.HouseSeen = sees(PlaceX(DoorX), PlaceY(970));
        cat.Party = PartyNight;
    }

    /// <summary>The cat is not in front of the wallpaper: nothing there concerns it.</summary>
    public static void Forget(Cat cat)
    {
        (cat.Prey, cat.FireX, cat.Quarry, cat.Wonder, cat.Snowball, cat.HouseX) = (null, null, null, null, null, null);
        cat.BadWeather = cat.HouseSeen = cat.Party = false;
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
        if (IsBirthday && Math.Abs(x - CakeX) < 0.3 * u && y > Floor - 0.62 * u && y < Floor) { BlowCandles(cats); return; }
        if (NewYear)
            foreach (double gx in GiftX)
                if (Math.Abs(x - PlaceX(gx)) < 0.3 * u && y > Floor - 0.45 * u && y < Floor) { Confetti(PlaceX(gx), Floor - 0.35 * u, 45); return; }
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

    // ---------------------------------------------------------------- holidays

    /// <summary>Day and month of the user's birthday.</summary>
    public (int Day, int Month)? Birthday;
    public static bool SameDay((int Day, int Month)? day, DateTime now) => day is var (d, m)
        && (now.Month == m && now.Day == d || (d, m) == (29, 2) && !DateTime.IsLeapYear(now.Year) && now is { Month: 2, Day: 28 });
    public bool IsBirthday => SameDay(Birthday, Now);
    /// <summary>New Year's night: nobody goes to bed.</summary>
    public bool PartyNight => Now is { Month: 12, Day: 31, Hour: >= 20 } or { Month: 1, Day: 1, Hour: < 1 } || Time < _showUntil;

    public static readonly double[] GiftX = { 1915, 2185 };
    public double CakeX => PlaceX(1235);
    /// <summary>The candles are out until this moment.</summary>
    public double CandlesOutUntil { get; private set; }

    public List<Rocket> Rockets { get; } = new();
    public List<Spark> Sparks { get; } = new();
    double _burstX, _burstY, _rocketIn, _showUntil = -1;
    int _wishedYear, _wishedBirthday;

    /// <summary>Fireworks on demand.</summary>
    public void Salute(double seconds = 25) { _showUntil = Time + seconds; _rocketIn = 0; }

    void StepHolidays(double dt, IReadOnlyList<Cat> cats)
    {
        double rate = Time < _showUntil ? 1.5 : Now is { Month: 1, Day: 1, Hour: 0 } ? Now.Minute < 5 ? 1.7 : Now.Minute < 20 ? 0.35 : 0 : 0;
        if (rate > 0 && (_rocketIn -= dt) < 0)
        {
            _rocketIn = R(0.4, 1.6) / rate;
            Rockets.Add(new Rocket { X = PlaceX(R(300, 1900)), Y = PlaceY(820), VY = -R(560, 720) * Zoom, Fuse = R(0.75, 1), Colour = _rnd.Next(6) });
            if (Rockets.Count == 1 && Sparks.Count == 0) (_burstX, _burstY) = (Rockets[0].X, PlaceY(350));
        }
        for (int i = Rockets.Count - 1; i >= 0; i--)
        {
            var r = Rockets[i];
            r.Fuse -= dt;
            r.Y += r.VY * dt;
            r.VY += 260 * Zoom * dt;
            if (r.Fuse > 0) continue;
            Rockets.RemoveAt(i);
            Burst(r);
        }
        foreach (var q in Sparks)
        {
            double drag = Math.Exp(-dt * 1.7);
            q.Age += dt;
            (q.VX, q.VY) = (q.VX * drag, q.VY * drag + 75 * Zoom * dt);
            q.X += q.VX * dt;
            q.Y += q.VY * dt;
        }
        Sparks.RemoveAll(q => q.Age >= q.Life);

        if (Now is { Month: 1, Day: 1, Hour: 0, Minute: < 5 } && _wishedYear != Now.Year)
        {
            _wishedYear = Now.Year;
            foreach (var c in cats) c.Wish("С Новым годом!");
        }
        if (IsBirthday && _wishedBirthday != Now.Year && cats.Count > 0 && Time > 6)
        {
            _wishedBirthday = Now.Year;
            foreach (var c in cats) c.Wish("С днём рождения!");
            Confetti(CakeX, Floor - 200 * Zoom, 90);
        }
    }

    void Burst(Rocket r)
    {
        (_burstX, _burstY) = (r.X, r.Y);
        int n = Math.Min(90, 900 - Sparks.Count), kind = _rnd.Next(3), second = _rnd.Next(6);
        double force = R(320, 520) * Zoom;
        for (int i = 0; i < n; i++)
        {
            // Even over a ball, a ring, or two balls one in the other
            double a = i * 2.39996, z = 1 - 2 * (i + 0.5) / n, flat = Math.Sqrt(1 - z * z), f = force * R(0.93, 1.07);
            if (kind == 2 && i % 3 == 0) f *= 0.5;
            double vx = Math.Cos(a) * flat, vy = kind == 1 ? Math.Sin(a) * 0.35 + z * 0.1 : z;
            if (kind == 1) vx = Math.Cos(a);
            Sparks.Add(new Spark { X = r.X, Y = r.Y, VX = vx * f, VY = vy * f, Life = R(1.3, 2.1), Colour = kind == 2 && i % 3 == 0 ? second : r.Colour });
        }
    }

    void Confetti(double x, double y, int count)
    {
        for (int i = 0; i < count; i++)
            Add(new Bit { Kind = BitKind.Confetti, X = x + R(-20, 20), Y = y, VX = R(-260, 260) * Zoom, VY = -R(150, 620) * Zoom, Life = R(3, 6), Size = R(3, 5), Phase = R(0, 360) });
    }

    void BlowCandles(IReadOnlyList<Cat> cats)
    {
        if (Time < CandlesOutUntil) return;
        CandlesOutUntil = Time + 20;
        Confetti(CakeX, Floor - 190 * Zoom, 70);
        foreach (var c in cats) c.Wish("Ура!");
    }
}
