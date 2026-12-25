using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace DesktopCat;

/// <summary>Checks of the guests and snowballs.</summary>
static partial class DevCheck
{
    static bool CheckLife(StringBuilder log)
    {
        var parts = new (string Name, Func<string> Run)[]
        {
            ("guests in winter", () => Guests(Season.Winter, 0.9)), ("guests in summer", () => Guests(Season.Summer, 1.9)),
            ("guests in autumn", () => Guests(Season.Autumn, 0.9)),
            ("snowballs", Snowballs), ("snowman", Snowman),
        };
        var results = new string[parts.Length];
        Parallel.For(0, parts.Length, i =>
        {
            try { results[i] = parts[i].Run(); }
            catch (Exception e) { results[i] = "WRONG " + e; }
        });
        for (int i = 0; i < parts.Length; i++) log.AppendLine(parts[i].Name + ": " + results[i]);
        return results.All(q => !q.Contains("WRONG"));
    }

    static string Verdict(bool ok, string text) => (ok ? "ok, " : "WRONG, ") + text;
    static readonly DateTime Noon = new(2026, 7, 1, 12, 0, 0);

    /// <summary>Three hours of daylight and one of night: guests come and go, the cat hunts them and never gets stuck.</summary>
    static string Guests(Season season, double size)
    {
        var s = MakeScene(season, DayPart.Day, Weather.Clear, 11);
        var cat = SceneCat(s, 11);
        cat.Scale = size;
        int birds = 0, hares = 0, hunts = 0, leaps = 0, owls = 0, looked = 0;
        Guest? last = null;
        double stuck = 0, longest = 0, owl = 0;
        var before = CatState.Idle;
        const double dt = 1 / 30.0;
        for (int i = 0; i < 4 * 3600 * 30; i++)
        {
            if (i == 3 * 3600 * 30) s.DayChoice = DayPart.Night;
            cat.Hour = 12;
            LiveInScene(s, cat, dt, Noon);
            if (s.Visitor is { } g && g != last) { last = g; if (g.Kind == GuestKind.Bird) birds++; else hares++; }
            if (cat.State == CatState.Stalk && before != CatState.Stalk && cat.Quarry is not null) hunts++;
            if (cat.State == CatState.Air && before == CatState.Wiggle) leaps++;
            if (s.OwlShow > 0.9 && owl <= 0.9) owls++;
            owl = s.OwlShow;
            if (cat.State == CatState.Sit && before != CatState.Sit && cat.Wonder is not null) looked++;
            stuck = cat.State == before ? stuck + dt : 0;
            if (cat.State != CatState.Sleep) longest = Math.Max(longest, stuck);
            before = cat.State;
            if (!double.IsFinite(cat.X + cat.Y)) return "WRONG, the cat is lost";
        }
        return Verdict(birds > 15 && hares > 10 && hunts > 5 && leaps > 2 && owls > 5 && looked > 0 && longest < 100,
            $"birds {birds}, hares {hares}, hunts {hunts}, leaps {leaps}, owls {owls}, looks at them {looked}, longest state {longest:F0} s");
    }

    static string Snowballs()
    {
        var s = MakeScene(Season.Winter, DayPart.Day, Weather.Clear, 5);
        var cat = SceneCat(s, 5);
        cat.Scale = 0.9;
        int caught = 0, thrown = 0, left = 0;
        cat.IconHit += id => caught += id == Cat.SnowballId ? 1 : 0;
        var dice = new Random(3);
        for (int i = 0; i < 1500 * 60; i++)
        {
            cat.Hour = 12;
            LiveInScene(s, cat, 1 / 60.0, Noon);
            if (i % (15 * 60) != 0 || i == 0) continue;
            left += s.Balls.Count;
            s.Click(600 + dice.NextDouble() * 1300, s.PlaceY(1050 + dice.NextDouble() * 300), new[] { cat });
            thrown += s.Balls.Count;
        }
        s.Click(1300, 300, new[] { cat });                     // the sky is not snow
        int sky = s.Balls.Count;
        s.SeasonChoice = Season.Summer;
        LiveInScene(s, cat, 1 / 60.0, Noon);
        s.Click(1300, s.PlaceY(1200), new[] { cat });
        return Verdict(thrown > 90 && caught > thrown * 0.3 && left == 0 && sky == 0 && s.Balls.Count == 0, $"thrown {thrown}, caught {caught}, left in the air {left}");
    }

    static string Snowman()
    {
        var s = MakeScene(Season.Winter, DayPart.Day, Weather.Real);
        int saved = 0;
        s.SnowmanChanged += () => saved++;
        void Wait(double hours, double degrees) { s.Report = new WeatherReport(1, 0, false, 5, degrees); for (int i = 0; i < hours * 3600; i++) s.Step(1, Noon, Array.Empty<Cat>()); }
        Wait(0.01, -3);
        for (int i = 0; i < 7; i++) s.Click(s.SnowmanX, s.SnowmanY - 20, Array.Empty<Cat>());
        bool ok = s.SnowmanStage == 5 && s.SnowmanSize == 1 && saved == 7;
        Wait(10, -3);
        ok &= s.SnowmanSize == 1;
        Wait(3, 3);
        double half = s.SnowmanSize;
        ok &= half is > 0.6 and < 0.85 && s.SnowmanStage == 5;
        s.Click(s.SnowmanX, s.SnowmanY - 20, Array.Empty<Cat>());
        ok &= s.SnowmanSize > half;
        Wait(12, 3);
        ok &= s.SnowmanStage == 0;
        s.SetSnowman(9, double.NaN);
        return Verdict(ok && s.SnowmanStage == 5 && s.SnowmanSize == 1, $"saved {saved} times, after three hours at +3 {half:P0}");
    }

    /// <summary>--life DIR: pictures of the same things.</summary>
    public static int DrawLife(string dir)
    {
        Directory.CreateDirectory(dir);
        void Shot(string name, Season season, DayPart part, Weather weather, DateTime now, Func<Scene, Cat, int, bool> ready)
        {
            var s = MakeScene(season, part, weather, 3);
            var cat = SceneCat(s, 5);
            cat.Scale = 0.9;
            bool found = false;
            for (int i = 0; i < 60 * 3600 && !found; i++)
            {
                cat.Hour = 12;
                LiveInScene(s, cat, 1 / 60.0, now);
                found = i > 240 && ready(s, cat, i);
            }
            using var canvas = new Canvas((int)SceneW, (int)SceneH);
            for (int f = 0; f < 2; f++) canvas.Paint(dc =>
            {
                ScenePainter.Draw(dc, s);
                dc.PushTranslate(cat.X, cat.Y);
                dc.PushScale(cat.Scale, cat.Scale);
                if (cat.State != CatState.Air) ToyPainter.DrawShadow(dc, 38, s.ShadowDepth);
                dc.Light = s.LightAt(cat.X, cat.Y);
                CatPainter.Draw(dc, cat);
                dc.Pop();
                dc.Pop();
                dc.DrawRectangle(new Brush("#20242C"), null, new Rect(0, SceneFloor, SceneW, SceneH - SceneFloor));
            });
            canvas.SavePng(Path.Combine(dir, name + (found ? "" : "-not-found") + ".png"));
        }
        Shot("bird", Season.Winter, DayPart.Day, Weather.Cloudy, Noon, (s, c, i) =>
        {
            if (i == 241) s.SetSnowman(5, 1);
            return i > 300 && s.Visitor is { Kind: GuestKind.Bird, Act: GuestAct.Rest } g && c.State == CatState.Stalk && Math.Abs(g.X - c.X) < 420 && c.StateTime > 1;
        });
        Shot("hare", Season.Autumn, DayPart.Dusk, Weather.Clear, Noon, (s, c, i) => s.Visitor is { Kind: GuestKind.Hare, Act: GuestAct.Leave, Hop: > 0.4 and < 0.6 } g && g.X is > 300 and < 2200 && c.State is CatState.Run or CatState.Stalk);
        Shot("hare-sits", Season.Winter, DayPart.Day, Weather.Clear, Noon, (s, c, i) => s.Visitor is { Kind: GuestKind.Hare, Act: GuestAct.Rest, Age: > 1 });
        Shot("tit", Season.Spring, DayPart.Day, Weather.Clear, Noon, (s, c, i) => s.Visitor is { Kind: GuestKind.Bird, Act: GuestAct.Rest, Age: > 1 } g && g.HomeY < 1200);
        Shot("snowball", Season.Winter, DayPart.Day, Weather.Clear, Noon, (s, c, i) =>
        {
            if (i % 600 == 0) s.Click(c.X + 300, s.PlaceY(1200), new[] { c });
            return c.Swatting && s.Balls.Count > 0 && Math.Abs(c.VY) < 90;
        });
        Shot("owl", Season.Summer, DayPart.Night, Weather.Clear, Noon, (s, c, i) => s.OwlShow >= 1 && s.Time % 5.3 > 1 && s.Time % 7.1 > 1);
        return 0;
    }
}
