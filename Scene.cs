using System;
using System.Collections.Generic;

namespace DesktopCat;

public enum Season { Auto, Winter, Spring, Summer, Autumn }
public enum Weather { Auto, Clear, Cloudy, Wet, Real }       // Wet: snow in winter, rain otherwise; Real: as in the chosen town
public enum DayPart { Auto, Dawn, Day, Dusk, Night }
public enum PreyKind { Snowflake, Butterfly, Firefly, Leaf }
public enum BitKind { Snow, Leaf, Petal, Drop, Ember, Smoke, Glow, Confetti }

/// <summary>Something small in the air of the wallpaper: a puff of snow, a leaf, a spark.</summary>
public sealed class Bit
{
    public BitKind Kind;
    public double X, Y, VX, VY, Age, Life = 1, Size = 3, Phase;
}

/// <summary>What the cat hunts in the wallpaper.</summary>
public sealed class Prey
{
    public PreyKind Kind;
    public double X, Y, Age, Phase;
    public double HomeX, HomeY;
    public bool Scared;
}

/// <summary>A paw print. Depth goes down to 0 while snow or time covers it.</summary>
public sealed class Print { public double X, Size, Depth = 1; public bool Far; }

/// <summary>A branch of the tree on which a cat can lie. Load: how much snow, leaves or blossom it holds.</summary>
public sealed class Branch
{
    public long Id;
    public double Root, Tip, Top, Load = 1, Sway, SwaySpeed;
    public double Left => Math.Min(Root, Tip);
    public double Right => Math.Max(Root, Tip);
}

/// <summary>The world of the living wallpaper: time, season, weather and the traces that the cats leave.
/// Knows nothing about drawing. Coordinates are pixels of the main monitor, whose corner is always (0, 0).</summary>
public sealed partial class Scene
{
    /// <summary>Ids of the branches go down from here: the cats treat them like rows of icons, which are negative too.</summary>
    public const long BranchId = -1_000_000_000;

    readonly Random _rnd;
    readonly Dictionary<Cat, Memory> _cats = new();
    sealed class Memory { public double PrintX; public CatState State; public long Support; public bool Far; }

    public double Width { get; private set; }
    public double Height { get; private set; }
    public double Floor { get; private set; }
    /// <summary>Screen pixels per pixel of the pictures, which are made for 2560x1440.</summary>
    public double Zoom { get; private set; } = 1;
    /// <summary>Height of the usual part of the picture on this screen.</summary>
    public double Unit => 1440 * Zoom;
    /// <summary>Place on the screen of a point of the picture; its floor is at row 1392.</summary>
    public double PlaceX(double x) => Width / 2 + (x - _middle) * Zoom;
    double _middle = 1280;          // on a narrow screen the picture moves over, so that the fire and the tree stay in sight
    public double PlaceY(double row) => Floor + (row - 1392) * Zoom;
    public double Time { get; private set; }

    public Season SeasonChoice;
    public Weather WeatherChoice;
    public DayPart DayChoice;
    /// <summary>The chosen town: the sun rises and sets as it does there.</summary>
    public Town? Town;
    /// <summary>Its weather, null while unknown.</summary>
    public WeatherReport? Report;

    public Season Season { get; private set; } = Season.Winter;
    public DateTime Now { get; private set; }
    public double Hour { get; private set; }
    public double Sunrise { get; private set; }
    public double Sunset { get; private set; }
    /// <summary>Height of the sun: 1 at the zenith of a long day, 0 at the horizon, negative at night.</summary>
    public double Sun { get; private set; }
    /// <summary>0 night .. 1 day.</summary>
    public double Light => Smooth((Sun + 0.18) / 0.45);
    /// <summary>0..1: colours of the sunrise and the sunset.</summary>
    public double Glow => Math.Exp(-Math.Pow(Sun / 0.2, 2)) * (1 - 0.75 * Cloud);
    public bool Forenoon { get; private set; }

    /// <summary>The seven lights in which the scenery was painted, and how much of each there is now; together 1.</summary>
    public static readonly string[] Lights = { "dawn", "day", "dusk", "night", "cloudy-day", "cloudy-dusk", "cloudy-night" };
    public double[] Mix()
    {
        double day = Smooth((Sun - 0.12) / 0.33), night = Smooth((-0.04 - Sun) / 0.22), low = 1 - day - night, grey = Smooth((Cloud - 0.3) / 0.35), clear = 1 - grey;
        return new[] { low * clear * (Forenoon ? 1 : 0), day * clear, low * clear * (Forenoon ? 0 : 1), night * clear, day * grey, low * grey, night * grey };
    }

    static readonly (double R, double G, double B)[] CatLights =
        { (1, .93, .87), (1, 1, 1), (1, .87, .74), (.55, .62, .80), (.92, .94, .97), (.70, .72, .84), (.48, .54, .69) };

    /// <summary>Light on a cat at this place. In steps, so that it does not change in every frame.</summary>
    public Brush LightAt(double x, double y)
    {
        double r = 0, g = 0, b = 0;
        var mix = Mix();
        for (int i = 0; i < mix.Length; i++) { r += CatLights[i].R * mix[i]; g += CatLights[i].G * mix[i]; b += CatLights[i].B * mix[i]; }
        double far = Math.Sqrt(Math.Pow(x - FireX, 2) + Math.Pow(y - Floor, 2)) / (230 * Zoom), warm = Fire * Math.Exp(-far * far) * (1 - Light * 0.8);
        (r, g, b) = (r + (1 - r) * warm, g + (0.86 - g) * warm, b + (0.66 - b) * warm);
        static int Step(double v) => (int)Math.Round(Math.Clamp(v, 0, 1) * 25);
        var key = (Step(r), Step(g), Step(b));
        if (key == (25, 25, 25)) return Canvas.White;
        if (!_lights.TryGetValue(key, out var light)) _lights[key] = light = new Brush($"#{key.Item1 * 255 / 25:X2}{key.Item2 * 255 / 25:X2}{key.Item3 * 255 / 25:X2}");
        return light;
    }
    readonly Dictionary<(int, int, int), Brush> _lights = new();

    /// <summary>Shadows are deep in the sun and hardly seen under clouds or at night.</summary>
    public double ShadowDepth => 0.45 + 0.45 * Light * (1 - 0.5 * Cloud);

    public double Cloud { get; private set; } = 0.3;
    public double Fall { get; private set; }     // snow or rain, 0..1
    public bool Snowing { get; private set; } = true;     // which of the two
    public double Wind { get; private set; }
    public bool Winter => Season == Season.Winter;
    public bool NewYear => Now.Month == 12 && Now.Day >= 15 || Now.Month == 1 && Now.Day <= 10;
    /// <summary>The fire is lit all the time except in rain.</summary>
    public double Fire { get; private set; } = 1;
    public double FireX => PlaceX(1587);
    public double TreeX => PlaceX(2048);

    public List<Bit> Bits { get; } = new();
    public List<Print> Prints { get; } = new();
    public List<Bit> Ground { get; } = new();           // fallen leaves or petals lying at the front edge
    public Branch[] Branches { get; private set; } = Array.Empty<Branch>();
    public Prey? Prey { get; private set; }
    double _preyIn = 12, _smoke;
    bool _first = true;

    public Scene(int? seed = null) => _rnd = seed is int s ? new Random(s) : new Random();

    double R(double a, double b) => a + _rnd.NextDouble() * (b - a);
    internal static double Smooth(double v) { v = Math.Clamp(v, 0, 1); return v * v * (3 - 2 * v); }

    public void Resize(double width, double height, double floor)
    {
        if (width == Width && height == Height && floor == Floor) return;
        (Width, Height, Floor) = (width, height, floor);
        Zoom = Math.Max(width / 2560, Math.Max(floor / 1492, (height - floor) / 108));       // the picture must cover the whole screen
        double seen = width / Zoom;
        _middle = Math.Min(2560 - seen / 2, Math.Max(1280, 2250 - seen / 2));
        Branches = new[]
        {
            new Branch { Id = BranchId, Root = TreeX, Tip = TreeX - Unit * 0.25, Top = floor - Unit * 0.25 },
            new Branch { Id = BranchId - 1, Root = TreeX, Tip = TreeX + Unit * 0.21, Top = floor - Unit * 0.37 },
        };
        Bits.Clear();
        Prints.Clear();
        Ground.Clear();
        Prey = null;
        ResetLife();
        _first = true;
    }

    /// <summary>The branches as places to stand, for the common search of ledges.</summary>
    public IEnumerable<Ledges.Win> Perches()
    {
        foreach (var b in Branches) yield return new(b.Id, b.Left, b.Top, b.Right, b.Top + 12, 60);
    }

    // ---------------------------------------------------------------- time and weather

    void UpdateSky(double dt, DateTime now)
    {
        Now = now;
        var season = SeasonChoice != Season.Auto ? SeasonChoice : now.Month switch
        {
            12 or 1 or 2 => Season.Winter, <= 5 => Season.Spring, <= 8 => Season.Summer, _ => Season.Autumn
        };
        if (season != Season || _first)
        {
            Season = season;
            Bits.Clear();
            Prints.Clear();
            Ground.Clear();
            Prey = null;
            ResetLife();
            foreach (var b in Branches) b.Load = 1;
            if (season is Season.Autumn or Season.Spring)
                for (int i = 0; i < 90; i++)
                    Ground.Add(new Bit { Kind = season == Season.Autumn ? BitKind.Leaf : BitKind.Petal,
                        X = i < 45 ? TreeX + R(-0.3, 0.27) * Unit : R(0, Width), Y = Floor - R(1, 9), Size = R(4, 8), Phase = R(0, 360) });
        }

        // Length of the day by the date, or by the middle of the chosen season
        double day = SeasonChoice == Season.Auto ? now.DayOfYear : season switch { Season.Winter => 15, Season.Spring => 110, Season.Summer => 196, _ => 285 };
        double tilt = 23.44 * Math.Sin(2 * Math.PI * (day - 81) / 365) * Math.PI / 180;
        double half = Math.Acos(Math.Clamp(-Math.Tan((Town?.Latitude ?? 55) * Math.PI / 180) * Math.Tan(tilt), -1, 1)) * 12 / Math.PI;
        half = Math.Clamp(half, 0.5, 11.5);         // beyond the polar circle a little of day and night is left
        double noon = Town is null ? 12.5 : 12 + TimeZoneInfo.Local.GetUtcOffset(now).TotalHours - Town.Longitude / 15;
        if (noon is < 9 or > 15) noon = 12.5;       // the town is far from here: its days, our clock
        (Sunrise, Sunset) = (noon - half, noon + half);
        Hour = DayChoice switch
        {
            DayPart.Dawn => Sunrise + 0.35, DayPart.Day => noon, DayPart.Dusk => Sunset - 0.2, DayPart.Night => 23.5, _ => now.TimeOfDay.TotalHours
        };
        double a = Hour - noon;
        if (a > 12) a -= 24;
        if (a < -12) a += 24;
        Forenoon = a < 0;
        Sun = Math.Abs(a) <= half ? Math.Cos(a / half * Math.PI / 2) : -Math.Sin((Math.Abs(a) - half) / (12 - half) * Math.PI / 2);

        // Without a choice the weather is invented: it changes every three hours and is the same after a restart
        var weather = WeatherChoice;
        var report = weather == Weather.Real ? Report : null;
        if (weather == Weather.Auto || weather == Weather.Real && report is null)
        {
            var dice = new Random(now.Year * 10000 + now.DayOfYear * 10 + now.Hour / 3);
            dice.Next();
            double p = dice.NextDouble(), wet = Winter ? 0.5 : 0.25;
            weather = p < wet ? Weather.Wet : p < wet + 0.25 ? Weather.Cloudy : Weather.Clear;
        }
        double k = _first ? 1 : 1 - Math.Exp(-dt / 12);
        Cloud += ((report is not null ? 0.05 + 0.85 * report.Cloud : weather switch { Weather.Clear => 0.12, Weather.Cloudy => 0.65, _ => Winter ? 0.6 : 0.9 }) - Cloud) * k;
        // Rain turns into snow only through a dry moment
        bool snow = report is { Fall: > 0 } ? report.Snow : Winter;
        if (_first || Fall < 0.03) Snowing = snow;
        double fall = report?.Fall ?? (weather == Weather.Wet ? 1 : 0);
        Fall += ((snow == Snowing ? fall : 0) - Fall) * k;
        Fire += ((Fall > 0.35 && !Snowing ? 0 : 1) - Fire) * (_first ? 1 : 1 - Math.Exp(-dt / 4));
        Wind = (Math.Sin(Time * 0.11) * 0.6 + Math.Sin(Time * 0.37 + 1) * 0.4) * (report is null ? 1 : Math.Clamp(0.4 + report.Wind / 20, 0.4, 2.5));
        _first = false;
    }

    // ---------------------------------------------------------------- update

    public void Step(double dt, DateTime now, IReadOnlyList<Cat> cats)
    {
        if (Width <= 0) return;
        Time += dt;
        UpdateSky(dt, now);
        foreach (var cat in cats) Watch(cat);
        if (_cats.Count > cats.Count) foreach (var gone in new List<Cat>(_cats.Keys)) if (!Contains(cats, gone)) _cats.Remove(gone);

        foreach (var b in Branches)
        {
            b.SwaySpeed += (-b.Sway * 60 - b.SwaySpeed * 4) * dt;
            b.Sway += b.SwaySpeed * dt;
            b.Load = Math.Min(1, b.Load + dt / (Winter && Snowing && Fall > 0.3 ? 60 : 240));
        }

        double cover = dt / (Winter ? Snowing && Fall > 0.3 ? 45 : 240 : 1);
        foreach (var p in Prints) p.Depth -= cover;
        Prints.RemoveAll(q => q.Depth <= 0);

        EmitNature(dt);
        UpdateBits(dt);
        UpdatePrey(dt, cats);
        StepLife(dt, cats);
    }

    static bool Contains(IReadOnlyList<Cat> cats, Cat cat)
    {
        foreach (var c in cats) if (c == cat) return true;
        return false;
    }

    void Add(Bit b) { if (Bits.Count < 400) Bits.Add(b); }

    BitKind Litter => Season switch { Season.Winter => BitKind.Snow, Season.Autumn => BitKind.Leaf, Season.Spring => BitKind.Petal, _ => BitKind.Leaf };

    void Puff(double x, double y, int count, double speed, double k)
    {
        for (int i = 0; i < count; i++)
            Add(new Bit { Kind = BitKind.Snow, X = x + R(-14, 14) * k, Y = y - R(0, 4) * k, VX = R(-1, 1) * speed * k, VY = -R(0.3, 1) * speed * k, Life = R(0.4, 0.9), Size = R(1.5, 4) * k });
    }

    /// <summary>Notices what a cat does and leaves the trace of it.</summary>
    void Watch(Cat cat)
    {
        if (!_cats.TryGetValue(cat, out var was)) _cats[cat] = was = new Memory { PrintX = cat.X, State = cat.State, Support = cat.Support };
        double k = cat.Scale;
        bool here = cat.World.Left <= 0 && cat.World.Right >= Width && cat.World.Top < Height && cat.X >= 0 && cat.X <= Width;
        bool steps = here && cat.Support == 0 && cat.State is CatState.Walk or CatState.Run or CatState.Stalk or CatState.Chase or CatState.Tag or CatState.Spin;
        if (!steps) was.PrintX = cat.X;
        else if (Math.Abs(cat.X - was.PrintX) > 13 * k)
        {
            was.PrintX = cat.X;
            was.Far = !was.Far;
            bool fast = Math.Abs(cat.VX) > 200 * k;
            if (Winter)
            {
                Prints.Add(new Print { X = cat.X, Size = k, Far = was.Far });
                if (Prints.Count > 400) Prints.RemoveAt(0);
                if (fast) Puff(cat.X, Floor, 3, 90, k);
            }
            else if (Fall > 0.4 && !Snowing) Splash(cat.X, Floor, fast ? 4 : 2, k);
            Scatter(cat.X, fast ? 26 : 13, fast ? 150 : 45, k, cat.VX);
        }

        bool landed = here && was.State == CatState.Air && cat.State is not (CatState.Air or CatState.Dragged);
        if (landed && cat.Support == 0)
        {
            if (Winter) Puff(cat.X, Floor, 14, 130, k); else if (Fall > 0.4 && !Snowing) Splash(cat.X, Floor, 8, k);
            Scatter(cat.X, 50, 170, k, 0);
        }
        if (here && cat.Support != was.Support)
            foreach (var b in Branches)
                if (b.Id == cat.Support) Shake(b, 1); else if (b.Id == was.Support) Shake(b, 0.6);
        (was.State, was.Support) = (cat.State, cat.Support);
    }

    void Splash(double x, double y, int count, double k)
    {
        for (int i = 0; i < count; i++)
            Add(new Bit { Kind = BitKind.Drop, X = x + R(-10, 10) * k, Y = y - 2, VX = R(-70, 70) * k, VY = -R(50, 130) * k, Life = 0.5, Size = R(1, 2) * k });
    }

    /// <summary>Leaves on the ground fly up from under the paws.</summary>
    void Scatter(double x, double reach, double speed, double k, double vx)
    {
        for (int i = Ground.Count - 1; i >= 0; i--)
        {
            var g = Ground[i];
            if (Math.Abs(g.X - x) > reach * k || Bits.Count >= 400) continue;
            Ground.RemoveAt(i);
            (g.VX, g.VY, g.Age, g.Life) = (Math.Sign(g.X - x) * R(0.2, 1) * speed + vx * 0.3, -R(0.4, 1.2) * speed, 0, 30);
            Bits.Add(g);
        }
    }

    /// <summary>Everything that lay on the branch falls down.</summary>
    void Shake(Branch b, double force)
    {
        b.SwaySpeed += 26 * force;
        int n = (int)(34 * force * b.Load);
        b.Load *= 1 - 0.85 * force;
        for (int i = 0; i < n; i++)
            Add(new Bit { Kind = Litter, X = R(b.Left, b.Right), Y = b.Top + R(0, 10), VX = R(-25, 25), VY = R(-20, 40), Life = Winter ? R(1.5, 3) : 30, Size = Winter ? R(2, 5) : R(4, 8), Phase = R(0, 360) });
    }

    void EmitNature(double dt)
    {
        if (Fire > 0.5)
        {
            if (_rnd.NextDouble() < dt * 5)
                Add(new Bit { Kind = BitKind.Ember, X = FireX + R(-12, 12), Y = Floor - R(25, 50), VX = R(-10, 10), VY = -R(40, 90), Life = R(0.8, 2.2), Size = R(1, 2.2) });
        }
        if ((_smoke += dt) > 0.7)
        {
            _smoke = 0;
            Add(new Bit { Kind = BitKind.Smoke, X = PlaceX(1070), Y = PlaceY(744), VX = 5, VY = -15, Life = 9, Size = 6 });
        }
        // The tree slowly loses its leaves or blossom
        if (Season is Season.Autumn or Season.Spring && _rnd.NextDouble() < dt * 0.6)
            Add(new Bit { Kind = Litter, X = TreeX + R(-0.2, 0.2) * Unit, Y = Floor - R(0.45, 0.75) * Unit, VX = R(-10, 10), VY = 20, Life = 60, Size = R(4, 8), Phase = R(0, 360) });
        if (Season == Season.Summer && Light < 0.35 && _rnd.NextDouble() < dt * 1.5)
            Add(new Bit { Kind = BitKind.Glow, X = R(0, Width), Y = Floor - R(10, 0.16 * Unit), VX = R(-12, 12), VY = R(-8, 4), Life = R(3, 6), Size = R(1.5, 2.5), Phase = R(0, 6) });
    }

    void UpdateBits(double dt)
    {
        foreach (var b in Bits)
        {
            b.Age += dt;
            switch (b.Kind)
            {
                case BitKind.Snow: b.VY += 260 * dt; b.VX *= 1 - 1.5 * dt; break;
                case BitKind.Drop: b.VY += 700 * dt; break;
                case BitKind.Ember: b.VX += (Wind * 20 + Math.Sin(b.Age * 7 + b.X) * 30) * dt; break;
                case BitKind.Smoke: b.VX += Wind * 6 * dt; b.Size += 3.2 * dt; break;
                case BitKind.Glow: b.VX += Math.Sin(Time * 2 + b.Phase) * 15 * dt; break;
                case BitKind.Confetti:
                    b.VY += (70 - b.VY) * Math.Min(1, dt * 2);
                    b.VX += (Wind * 20 + Math.Sin(b.Age * 3 + b.Phase) * 30 - b.VX) * Math.Min(1, dt * 1.6);
                    b.Phase += 140 * dt;
                    break;
                case BitKind.Leaf or BitKind.Petal:
                {
                    // Light things quickly reach a slow falling speed and swing
                    double drag = Math.Min(1, dt * 2.2);
                    b.VY += (45 - b.VY) * drag;
                    b.VX += (Wind * 25 + Math.Sin(b.Age * 2.6 + b.Phase) * 45 - b.VX) * drag;
                    b.Phase += b.VX * 1.5 * dt;
                    break;
                }
            }
            b.X += b.VX * dt;
            b.Y += b.VY * dt;
            if (b.Kind is BitKind.Leaf or BitKind.Petal && b.Y >= Floor - 2 && b.VY > 0)
            {
                b.Age = double.MaxValue;
                if (Ground.Count < 140 && b.X > 0 && b.X < Width)
                    Ground.Add(new Bit { Kind = b.Kind, X = b.X, Y = Floor - R(1, 9), Size = b.Size, Phase = b.Phase });
            }
        }
        Bits.RemoveAll(q => q.Age >= q.Life || (q.Kind is BitKind.Snow or BitKind.Drop or BitKind.Confetti && q.Y > Floor + 2));
    }

    // ---------------------------------------------------------------- prey

    void UpdatePrey(double dt, IReadOnlyList<Cat> cats)
    {
        if (Prey is null)
        {
            _preyIn -= dt;
            if (_preyIn > 0 || cats.Count == 0) return;
            _preyIn = R(35, 80);
            var near = cats[_rnd.Next(cats.Count)];
            if (near.X < 0 || near.X > Width || near.Y > Floor + 1 || near.State is CatState.Sleep or CatState.Dragged) { _preyIn = 8; return; }
            double k = near.Scale, home = Math.Clamp(near.X + R(-260, 260) * k, 0.06 * Width, 0.94 * Width);
            Prey = new Prey
            {
                Kind = Season switch
                {
                    Season.Winter => PreyKind.Snowflake, Season.Autumn => PreyKind.Leaf, _ => Light > 0.4 ? PreyKind.Butterfly : PreyKind.Firefly
                },
                HomeX = home, HomeY = near.Y - R(150, 230) * k, X = home + R(-1, 1) * 200, Y = near.Y - 700 * k, Phase = R(0, 6)
            };
            return;
        }
        var p = Prey;
        p.Age += dt;
        if (p.Scared)
        {
            p.X += Math.Sin(p.Age * 5) * 120 * dt;
            p.Y -= 330 * dt;
            if (p.Y < -40) Prey = null;
            return;
        }
        if (p.Age > 45) { p.Scared = true; return; }
        double tx = p.HomeX + Math.Sin(p.Age * 0.35 + p.Phase) * 60, ty = p.HomeY + Math.Sin(p.Age * 0.9) * 14;
        double ease = 1 - Math.Exp(-dt * 0.9);
        p.X += (tx - p.X) * ease;
        p.Y += (ty - p.Y) * ease;
    }

    /// <summary>The prey as the cats see it, once it has come down to them.</summary>
    public DesktopIcon? Target(double scale) =>
        Prey is { Scared: false, Age: > 3 } p ? new DesktopIcon(Cat.PreyId, p.X - 8 * scale, p.Y - 8 * scale, 16 * scale) : null;

    /// <summary>A paw has reached it: a snowflake bursts, the others flutter away.</summary>
    public void Caught()
    {
        if (Prey is not { Scared: false } p) return;
        for (int i = 0; i < 14; i++)
            Add(new Bit
            {
                Kind = p.Kind switch { PreyKind.Snowflake => BitKind.Snow, PreyKind.Firefly => BitKind.Ember, PreyKind.Leaf => BitKind.Leaf, _ => BitKind.Petal },
                X = p.X, Y = p.Y, VX = R(-90, 90), VY = R(-110, 40), Life = p.Kind is PreyKind.Snowflake or PreyKind.Firefly ? R(0.6, 1.2) : 30, Size = R(2, 4), Phase = R(0, 360)
            });
        if (p.Kind is PreyKind.Snowflake or PreyKind.Leaf) Prey = null; else p.Scared = true;
        _preyIn = R(35, 80);
    }
}
