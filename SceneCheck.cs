using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;

namespace DesktopCat;

/// <summary>Checks of the living wallpaper.</summary>
static partial class DevCheck
{
    const double SceneW = 2560, SceneH = 1440, SceneFloor = 1392;

    static Scene MakeScene(Season season, DayPart part, Weather weather, int seed = 1)
    {
        var s = new Scene(seed) { SeasonChoice = season, DayChoice = part, WeatherChoice = weather };
        s.Resize(SceneW, SceneH, SceneFloor);
        return s;
    }

    /// <summary>What Household does in every frame, without windows.</summary>
    static void LiveInScene(Scene s, Cat cat, double dt, DateTime now)
    {
        s.Tell(cat, (_, _) => true);
        cat.Platforms = Ledges.Find(s.Perches().ToList(), cat.World, 100 * cat.Scale, 110 * cat.Scale);
        cat.Step(dt, 100, 100);
        bool home = cat.State == CatState.Home;
        s.AtHome = home ? new[] { cat } : Array.Empty<Cat>();
        s.Step(dt, now, home ? Array.Empty<Cat>() : new[] { cat });
    }

    static Cat SceneCat(Scene s, int seed)
    {
        var cat = new Cat(seed) { World = new Bounds(0, SceneW, 0, SceneFloor), X = 1500, Y = 1200 };
        cat.IconHit += id => { if (id == Cat.PreyId) s.Caught(); else if (id == Cat.SnowballId) s.BallCaught(); };
        return cat;
    }

    /// <summary>--scenes DIR: the wallpaper in every season, with a cat living in it.</summary>
    public static int DrawScenes(string dir)
    {
        Directory.CreateDirectory(dir);
        var moments = new (string Name, Season Season, DayPart Part, Weather Weather, CatState Wanted, long Support)[]
        {
            ("winter-night", Season.Winter, DayPart.Night, Weather.Wet, CatState.Sit, 0),
            ("winter-day", Season.Winter, DayPart.Day, Weather.Wet, CatState.Run, 0),
            ("winter-dawn", Season.Winter, DayPart.Dawn, Weather.Clear, CatState.Sit, -1),
            ("spring-day", Season.Spring, DayPart.Day, Weather.Clear, CatState.Sit, -1),
            ("summer-dusk", Season.Summer, DayPart.Dusk, Weather.Clear, CatState.Air, Cat.PreyId),
            ("summer-night", Season.Summer, DayPart.Night, Weather.Clear, CatState.Air, Cat.PreyId),
            ("autumn-day", Season.Autumn, DayPart.Day, Weather.Clear, CatState.Run, 0),
            ("autumn-rain", Season.Autumn, DayPart.Dusk, Weather.Wet, CatState.Walk, 0),
        };
        foreach (var m in moments)
        {
            var s = MakeScene(m.Season, m.Part, m.Weather, 3);
            var cat = SceneCat(s, 5);
            var now = new DateTime(2026, 12, 25, 21, 0, 0);
            for (int i = 0; i < 60 * 3600; i++)
            {
                LiveInScene(s, cat, 1 / 60.0, now);
                bool there = m.Support == Cat.PreyId ? cat.Swatting && Math.Abs(cat.VY) < 60 : m.Support < 0 ? cat.Support < 0 : cat.Support == 0;
                if (i > 1200 && cat.State == m.Wanted && there && (cat.State == CatState.Air || Math.Abs(cat.X - s.FireX) < 500 || m.Support != 0)) break;
            }
            using var canvas = new Canvas((int)SceneW, (int)SceneH);
            // Three times: the first frame makes the still parts, the next ones reuse and renew them
            for (int frame = 0; frame < 3; frame++) canvas.Paint(dc =>
            {
                if (frame == 2) s.Step(0.001, now.AddMinutes(1), new[] { cat });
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
            canvas.SavePng(Path.Combine(dir, m.Name + ".png"));
        }
        return 0;
    }

    /// <summary>On every screen the picture leaves no gaps, and the fire and the tree are in sight.</summary>
    static bool CheckScreens(StringBuilder log)
    {
        bool ok = true;
        foreach (var (w, h) in new[] { (1920, 1080), (1366, 768), (2560, 1440), (3440, 1440), (5120, 1440), (1600, 1200), (1080, 1920), (3840, 2160) })
            foreach (int bar in new[] { 0, 40, 96 })
            {
                var s = new Scene(1);
                s.Resize(w, h, h - bar);
                bool fits = s.PlaceX(0) <= 0.01 && s.PlaceX(2560) >= w - 0.01 && s.PlaceY(-100) <= 0.01 && s.PlaceY(1500) >= h - 0.01
                    && s.FireX > 0 && s.FireX < w && s.TreeX > 0 && s.TreeX < w;
                if (!fits) log.AppendLine($"screen {w}x{h}, bar {bar}: WRONG");
                ok &= fits;
            }
        for (int hour = 0; hour < 24 * 4; hour++)
        {
            var s = MakeScene(Season.Winter, DayPart.Auto, Weather.Clear);
            s.Step(0.03, new DateTime(2026, 12, 25).AddMinutes(hour * 15), Array.Empty<Cat>());
            var mix = s.Mix();
            ok &= mix.All(q => q >= 0) && Math.Abs(mix.Sum() - 1) < 1e-9;
        }
        log.AppendLine("screens and lights: " + (ok ? "ok" : "WRONG"));
        return ok;
    }

    /// <summary>Real weather: the answer is understood, and rain in winter is rain.</summary>
    static bool CheckWeather(StringBuilder log)
    {
        static WeatherReport Read(int code, string degrees) => RealWeather.Parse(
            $"{{\"current\":{{\"temperature_2m\":{degrees},\"weather_code\":{code},\"cloud_cover\":100,\"wind_speed_10m\":6.7}}}}");
        var rain = Read(63, "2.4");
        var snow = Read(75, "-3.2");
        bool ok = rain is { Snow: false, Fall: 0.7, Cloud: 1, Words: "+2°, дождь" } && snow is { Snow: true, Fall: 1, Words: "−3°, снег" } && Read(3, "0.2").Words == "0°, пасмурно";
        var s = MakeScene(Season.Winter, DayPart.Day, Weather.Real);
        var now = new DateTime(2026, 12, 25, 12, 0, 0);
        void Wait(WeatherReport? r) { s.Report = r; for (int i = 0; i < 6000; i++) s.Step(1 / 30.0, now, Array.Empty<Cat>()); }
        Wait(rain);
        ok &= !s.Snowing && Math.Abs(s.Fall - 0.7) < 0.01 && s.Fire < 0.01;
        Wait(snow);
        ok &= s.Snowing && s.Fall > 0.99 && s.Fire > 0.99;
        Wait(null);                             // connection lost: some weather goes on
        ok &= double.IsFinite(s.Cloud + s.Fall);
        s.Town = new Town("Полюс", 90, 0);
        Wait(snow);
        ok &= double.IsFinite(s.Sun) && s.Sunset > s.Sunrise;
        log.AppendLine("real weather: " + (ok ? "ok" : "WRONG"));
        return ok;
    }

    /// <summary>In every season the cat catches prey, climbs the tree and lies by the fire.</summary>
    static bool CheckScene(StringBuilder log)
    {
        bool all = true;
        foreach (double size in new[] { 0.9, 1.9 })
            foreach (var season in new[] { Season.Winter, Season.Spring, Season.Summer, Season.Autumn })
            {
                var s = MakeScene(season, DayPart.Auto, Weather.Auto, (int)season);
                var cat = SceneCat(s, (int)season);
                cat.Scale = size;
                int hits = 0, most = 0;
                double perched = 0, warm = 0, burnt = 0;
                var branches = new HashSet<long>();
                bool finite = true;
                cat.IconHit += id => hits += id == Cat.PreyId ? 1 : 0;
                var start = new DateTime(2026, 7, 1);
                const double dt = 1 / 30.0;
                for (int i = 0; i < 2 * 3600 * 30; i++)
                {
                    cat.Hour = i / 9000.0 % 24;
                    LiveInScene(s, cat, dt, start.AddHours(cat.Hour));
                    if (cat.Support < 0) { perched += dt; branches.Add(cat.Support); }
                    if (cat.Support == 0 && Math.Abs(cat.X - s.FireX) < 130 * size && cat.State is CatState.Sit or CatState.Sleep or CatState.Belly) warm += dt;
                    if (cat.Support == 0 && s.Fire > 0.9 && Math.Abs(cat.X - s.FireX) < 40 * size && cat.State is CatState.Sit or CatState.Sleep or CatState.Belly or CatState.Groom) burnt += dt;
                    most = Math.Max(most, s.Bits.Count);
                    finite &= double.IsFinite(cat.X + cat.Y + s.Cloud + s.Fall + s.Sun) && s.Bits.TrueForAll(q => double.IsFinite(q.X + q.Y));
                }
                bool ok = hits > 0 && branches.Count == 2 && warm > 60 && burnt < 20 && finite && most <= 400;
                all &= ok;
                log.AppendLine($"scene {season} size {size}: prey hits {hits}, on branches {perched / 7200:P0} ({branches.Count} of 2), by the fire {warm / 7200:P0}, in the fire {burnt:F0} s, most bits {most}{(ok ? "" : " WRONG")}");
            }
        return all;
    }

    /// <summary>--backdrop FILE: shows the real wallpaper for a few seconds and reports where its window is and how long a frame takes.</summary>
    public static int TryBackdrop(string report)
    {
        var log = new StringBuilder();
        var scene = new Scene();
        bool ok;
        using (var b = new Backdrop(scene))
        {
            ok = b.Attach() && b.Alive;
            log.AppendLine($"attached {ok}, parent {ClassOf(GetAncestor(b.Handle, 1))}, above it {ClassOf(GetWindow(b.Handle, 3))}, below it {ClassOf(GetWindow(b.Handle, 2))}, visible {IsWindowVisible(b.Handle)}");
            var clock = System.Diagnostics.Stopwatch.StartNew();
            var cpu = System.Diagnostics.Process.GetCurrentProcess().TotalProcessorTime;
            double busy = 0, worst = 0;
            int n = 0;
            for (; clock.Elapsed.TotalSeconds < 6; n++)
            {
                if (n == 60) scene.Salute(60);          // the heaviest picture
                double t = clock.Elapsed.TotalMilliseconds;
                scene.Step(0.033, DateTime.Now, Array.Empty<Cat>());
                b.Paint();
                t = clock.Elapsed.TotalMilliseconds - t;
                busy += t;
                if (n > 2) worst = Math.Max(worst, t);
                System.Windows.Forms.Application.DoEvents();
                System.Threading.Thread.Sleep(30);
            }
            log.AppendLine($"{n} frames, {busy / n:F2} ms each, worst {worst:F1} ms, processor {(System.Diagnostics.Process.GetCurrentProcess().TotalProcessorTime - cpu).TotalSeconds / 6:P1} of one core");
            int bare = 0, agree = 0, all = 0;
            var windows = Native.AppWindows();
            for (int x = 40; x < scene.Width; x += 160)
                for (int y = 40; y < scene.Floor; y += 160)
                {
                    bool desktop = Native.IsDesktopAt(new Native.POINT { X = x, Y = y }), free = !windows.Exists(w => x > w.Frame.Left && x < w.Frame.Right && y > w.Frame.Top && y < w.Frame.Bottom);
                    all++;
                    bare += desktop ? 1 : 0;
                    agree += desktop == free ? 1 : 0;
                }
            log.AppendLine($"clicks: {bare} of {all} points are bare desktop, {agree} agree with the list of windows; sparks {scene.Sparks.Count}");
            log.AppendLine($"now: {scene.Season}, sunrise {scene.Sunrise:F1}, sunset {scene.Sunset:F1}, sun {scene.Sun:F2}, cloud {scene.Cloud:F2}, fall {scene.Fall:F2}");
        }
        // The whole household with the wallpaper, as in the real program
        using (var home = new Household(new Cat(1) { JumpWeight = 100 }))
        {
            home.SetSize(0.9);
            home.HasBackdrop = true;
            home.Start();
            bool fire = false, branches = false;
            var clock = System.Diagnostics.Stopwatch.StartNew();
            using var timer = new System.Windows.Forms.Timer { Interval = 100 };
            timer.Tick += (_, _) =>
            {
                fire |= home.First.FireX is not null;
                branches |= home.First.Platforms.Any(q => q.Id <= Scene.BranchId);
                if (clock.Elapsed.TotalSeconds > 8) System.Windows.Forms.Application.ExitThread();
            };
            timer.Start();
            System.Windows.Forms.Application.Run();
            log.AppendLine($"household: wallpaper {home.HasBackdrop}, time in it {home.Scene.Time:F1} s, the cat sees the fire {fire}, the branches {branches} (windows may hide them), cat {home.First.State}");
            ok &= home.HasBackdrop;
        }
        File.WriteAllText(report, log.ToString());
        return ok ? 0 : 1;
    }

    static string ClassOf(IntPtr h) { var s = new StringBuilder(64); return GetClassName(h, s, 64) > 0 ? s.ToString() : "nothing"; }
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetClassName(IntPtr h, StringBuilder s, int n);
    [DllImport("user32.dll")] static extern IntPtr GetAncestor(IntPtr h, uint kind);
    [DllImport("user32.dll")] static extern IntPtr GetWindow(IntPtr h, uint kind);
    [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr h);
}
