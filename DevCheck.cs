using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace DesktopCat;

/// <summary>DesktopCat.exe --check DIR: draws every pose to poses.png and runs hours of
/// simulated life without a window, writing the result to report.txt.</summary>
static partial class DevCheck
{
    public static int Run(string dir)
    {
        Directory.CreateDirectory(dir);
        var log = new StringBuilder();
        bool ok = DrawPoses(Path.Combine(dir, "poses.png"), log);
        DrawIconScenes(Path.Combine(dir, "icons.png"));
        DrawCoats(Path.Combine(dir, "coats.png"));
        ok &= DrawSteps(CatState.Walk, 5, Path.Combine(dir, "walk.png"), log);
        ok &= DrawSteps(CatState.Run, 2, Path.Combine(dir, "run.png"), log);
        DrawToyScenes(Path.Combine(dir, "toys.png"));
        ok &= DrawTurns(Path.Combine(dir, "turn.png"), log);
        ok &= CheckLedges(log);
        ok &= CheckScene(log);
        ok &= CheckWeather(log);
        ok &= CheckScreens(log);
        ok &= CheckLife(log);
        ok &= CheckIconRows(log);
        ok &= CheckTempers(log);
        ok &= CheckFright(log);
        ok &= CheckBond(Path.Combine(dir, "bond.png"), log);
        foreach (var s in new[] { CatState.Sit, CatState.Walk, CatState.Sleep })
        {
            var named = new Cat(7);
            named.PoseForPicture(s);
            named.Introduce(NameDialog.Clean(new string('Щ', 40)));
            if (!FitsWindow(named)) { ok = false; log.AppendLine($"the longest name is cut off, {s}"); }
        }
        ok &= DrawPair(Path.Combine(dir, "pair.png"), log);
        var parts = new (bool Ok, StringBuilder Log, HashSet<CatState> Seen)[8];
        Parallel.For(0, parts.Length, i =>
        {
            var part = new StringBuilder();
            var seen = new HashSet<CatState>();
            parts[i] = (i < 5 ? Simulate(i + 1, part, seen) : SimulatePair(i + 1, part, seen), part, seen);
        });
        foreach (var part in parts) { ok &= part.Ok; log.Append(part.Log); }
        if (_lostTotal == 0) { ok = false; log.AppendLine("no window was ever closed underfoot"); }
        // Rare states depend on luck in a single run, but all runs together must cover everything
        var missing = Enum.GetValues<CatState>().Where(s => s != CatState.Home && parts.All(q => !q.Seen.Contains(s))).ToList();
        if (missing.Count > 0) { ok = false; log.AppendLine("never happened: " + string.Join(", ", missing)); }
        log.AppendLine(ok ? "OK" : "FAILED");
        File.WriteAllText(Path.Combine(dir, "report.txt"), log.ToString());
        return ok ? 0 : 1;
    }

    static bool DrawPoses(string file, StringBuilder log)
    {
        bool fits = true;
        const int cols = 4, w = 330, h = 270;
        var states = Enum.GetValues<CatState>();
        int rows = (states.Length + cols - 1) / cols;
        Save(cols * w, rows * h, file, dc =>
        {
            dc.DrawRectangle(new Brush("#78A0B4"), null, new Rect(0, 0, cols * w, rows * h));
            for (int i = 0; i < states.Length; i++)
            {
                double x = i % cols * w, y = i / cols * h;
                var cat = new Cat(7);
                cat.PoseForPicture(states[i]);
                // Everything must fit into the cat's window
                if (MouseArea(cat) is double off and > 0.04) { fits = false; log.AppendLine($"{states[i]}: the mouse area differs from the picture by {off:P0}"); }
                if (!FitsWindow(cat)) { fits = false; log.AppendLine($"{states[i]} is cut off"); }
                dc.DrawLine(new Pen(new Brush("#708090"), 1), new Point(x, y + 235), new Point(x + w, y + 235));
                dc.DrawText(states[i].ToString(), new Brush("#FFFFFF"), new Point(x + 40, y + 14));
                dc.PushTranslate(x + w / 2.0, y + 235);
                dc.PushScale(2, 2);
                CatPainter.Draw(dc, cat);
                dc.Pop();
                dc.Pop();
            }
        });
        return fits;
    }

    /// <summary>--icons FILE: writes the desktop layout without file names. Reads only.</summary>
    public static int DumpIcons(string file)
    {
        var log = new StringBuilder();
        try
        {
            var d = ShellDesktop.Connect();
            if (d is null) log.AppendLine("no desktop view");
            else
            {
                var clock = System.Diagnostics.Stopwatch.StartNew();
                int n = d.Count;
                log.AppendLine($"{n} icons, visible {d.IconsVisible}, flags {d.Flags}, size {d.IconSize}, spacing {d.Spacing.X}x{d.Spacing.Y}, origin {d.Origin.X},{d.Origin.Y}");
                for (int i = 0; i < n; i++) { var p = d.Item(i).Position; log.Append($"({p.X},{p.Y}) "); }
                log.AppendLine($"\nread in {clock.Elapsed.TotalMilliseconds:F1} ms");
            }
        }
        catch (Exception e) { log.AppendLine(e.ToString()); }
        File.WriteAllText(file, log.ToString());
        return 0;
    }

    static int _lostTotal;

    static bool CheckIconRows(StringBuilder log)
    {
        var rows = Ledges.IconRows(new DesktopIcon[] { new(1, 21, 100, 32), new(2, 96, 100, 32), new(3, 300, 100, 32), new(4, 21, 185, 32) });
        bool ok = rows.Count == 3 && rows[0].Id == -1 && rows[0].Right == 136;
        log.AppendLine("icon rows: " + (ok ? "ok" : "WRONG"));
        return ok;
    }

    static bool CheckLedges(StringBuilder log)
    {
        var area = new Bounds(0, 2000, 0, 1000);
        var found = Ledges.Find(new Ledges.Win[]
        {
            new(1, 500, 300, 900, 600),     // on top, fully visible
            new(2, 200, 400, 1500, 800),    // edge split in two by window 1
            new(3, 0, 0, 2000, 1000),       // maximized: no room above
            new(4, 100, 500, 1900, 900),    // hidden behind window 3
        }, area, 100, 100);
        var expected = new Platform[] { new(1, 500, 900, 300, 500), new(2, 200, 500, 400, 200), new(2, 900, 1500, 400, 200) };
        bool ok = found.SequenceEqual(expected);
        log.AppendLine("ledges: " + (ok ? "ok" : "WRONG " + string.Join("; ", found)));
        return ok;
    }

    /// <summary>Real moments of play with icons: every blow lands where the picture shows it.</summary>
    static void DrawIconScenes(string file)
    {
        const int cols = 4, rows = 2, w = 330, h = 330;
        Save(cols * w, rows * h, file, dc =>
        {
            dc.DrawRectangle(new Brush("#282C34"), null, new Rect(0, 0, cols * w, rows * h));
            for (int n = 0; n < cols * rows; n++)
            {
                var wanted = n < cols ? CatState.Paw : CatState.Air;
                var icons = new List<DesktopIcon>();
                for (int c = 0; c < 3; c++) for (int r = 0; r < 4; r++) if ((c + r) % 3 != 2) icons.Add(new(icons.Count + 1, 600 + c * 75, 400 + r * 85, 32));
                var cat = new Cat(100 + n) { World = new Bounds(0, 1400, 0, 900), X = 700, Y = 890, Icons = icons };
                cat.Platforms = Ledges.Find(Ledges.IconRows(icons), cat.World, 130, 140);
                bool hit = false;
                cat.IconHit += _ => hit = cat.State == wanted;
                for (int i = 0; i < 400000 && !hit; i++) cat.Step(1 / 60.0, 100, 100);
                double ox = n % cols * w + w / 2.0 - cat.X, oy = n / cols * h + 230 - cat.Y;
                dc.PushClip(Box(n % cols * w, n / cols * h, w - 4, h - 4));
                foreach (var i in icons) dc.DrawRoundedRectangle(new Brush("#4682B4"), null, new Rect(i.Left + ox, i.Top + oy, 32, 32), 5, 5);
                dc.DrawLine(new Pen(new Brush("#808080"), 1), new Point(0, 900 + oy), new Point(cols * w, 900 + oy));
                dc.PushTranslate(cat.X + ox, cat.Y + oy);
                dc.PushScale(cat.Scale, cat.Scale);
                CatPainter.Draw(dc, cat);
                dc.Pop(); dc.Pop(); dc.Pop();
            }
        });

    }

    /// <summary>Kick and meal at the right moment, from a real run of the behaviour.</summary>
    static void DrawToyScenes(string file)
    {
        const int w = 330, h = 230;
        Save(4 * w, h, file, dc =>
        {
            dc.DrawRectangle(new Brush("#465460"), null, new Rect(0, 0, 4 * w, h));
            for (int n = 0; n < 4; n++)
            {
                var world = new Bounds(0, 1400, 0, 900);
                var ball = new Ball { World = world, X = n == 1 ? 14 : 700, Y = 800 };
                var bowl = new Bowl { World = world, X = 900, Y = 899 };
                var cat = new Cat(20 + n) { World = world, X = 500, Y = 899, Ball = ball };
                if (n > 1) { cat.Bowl = bowl; cat.Ball = null; for (int i = 0; i < 100; i++) { bowl.Step(1 / 60.0, cat.Platforms); cat.Step(1 / 60.0, 100, 100); } cat.OfferFood(); }
                var wanted = n < 2 ? CatState.Kick : CatState.Eat;
                double inState = 0;
                for (int i = 0; i < 400000 && inState < (n < 2 ? 0.2 : 2); i++)
                {
                    ball.Step(1 / 60.0, cat.Platforms);
                    bowl.Step(1 / 60.0, cat.Platforms);
                    cat.Step(1 / 60.0, 100, 100);
                    inState = cat.State == wanted ? inState + 1 / 60.0 : 0;
                }
                dc.PushClip(Box(n * w, 0, w - 4, h));
                dc.PushTranslate(n * w + w / 2.0 - cat.X, 200 - cat.Y);
                dc.DrawLine(new Pen(new Brush("#808080"), 1), new Point(0, 900), new Point(1400, 900));
                void At(double x, double y, Action paint) { dc.PushTranslate(x, y); dc.PushScale(1.3, 1.3); paint(); dc.Pop(); dc.Pop(); }
                if (n > 1) At(bowl.X, bowl.Y, () => ToyPainter.DrawBowl(dc, bowl.Food)); else At(ball.X, ball.Y, () => ToyPainter.DrawBall(dc, ball.Angle));
                At(cat.X, cat.Y, () => CatPainter.Draw(dc, cat));
                dc.Pop(); dc.Pop();
            }
        });

    }

    /// <summary>--bench FILE: average cost of the parts of one frame.</summary>
    public static int Bench(string report)
    {
        var log = new StringBuilder();
        void Measure(string name, int times, Action work)
        {
            for (int i = 0; i < times / 5; i++) work();     // warm-up
            var clock = System.Diagnostics.Stopwatch.StartNew();
            for (int i = 0; i < times; i++) work();
            log.AppendLine($"{name}: {clock.Elapsed.TotalMilliseconds / times:F3} ms");
        }
        var cat = new Cat(1);
        cat.PoseForPicture(CatState.Walk);
        using var canvas = new Canvas(417, 342);
        Measure("draw the cat in memory", 500, () => canvas.Paint(dc => { dc.PushTranslate(208, 266); dc.PushScale(1.3, 1.3); CatPainter.Draw(dc, cat); dc.Pop(); dc.Pop(); }));
        Measure("cursor over the cat", 20000, () => CatPainter.Touches(cat, new Point(100, -190)));
        Measure("scan windows", 300, () => Native.AppWindows());
        Measure("behaviour step", 20000, () => cat.Step(1 / 60.0, 100, 100));
        File.WriteAllText(report, log.ToString());
        return 0;
    }

    /// <summary>--bench-window walk|sit|sleep FILE: CPU use and memory of a real transparent window
    /// with the same picture, movement and frame rate as in life.</summary>
    public static int BenchWindow(string mode, string report)
    {
        var cat = new Cat(1);
        var state = mode == "walk" ? CatState.Walk : mode == "sit" ? CatState.Sit : CatState.Sleep;
        cat.PoseForPicture(state);
        var ball = new Ball { World = new Bounds(0, 1920, 0, 1000), X = 400, Y = 700 };
        using var w = new ToyWindow(ball, "bench", new Size(320, 262), new Point(160, 205), dc => CatPainter.Draw(dc, cat), () => { });
        w.Place(1.3, 0);
        w.Visible = true;
        int frames = 0, from = -1;
        var me = System.Diagnostics.Process.GetCurrentProcess();
        double cpu = 0;
        var clock = System.Diagnostics.Stopwatch.StartNew();
        FrameClock? pace = null;
        pace = new FrameClock(() =>
        {
            pace!.Interval = mode == "walk" ? 16 : mode == "sit" ? 33 : 66;
            if (mode == "walk") { ball.X = 400 + frames % 300; cat.PoseForPicture(state, 1); }
            w.Place(1.3, ++frames);
            double ms = clock.Elapsed.TotalMilliseconds;
            if (from < 0 && ms > 4000) { me.Refresh(); cpu = me.TotalProcessorTime.TotalMilliseconds; from = frames; clock.Restart(); }
            else if (from >= 0 && ms > 10000)
            {
                me.Refresh();
                File.WriteAllText(report, $"{mode}: {(me.TotalProcessorTime.TotalMilliseconds - cpu) / ms * 100:F1} % of a core, {(frames - from) / ms * 1000:F0} fps, working set {me.WorkingSet64 >> 20} MB, private {me.PrivateMemorySize64 >> 20} MB\n");
                Environment.Exit(0);
            }
        });
        System.Windows.Forms.Application.Run();
        return 0;
    }

    /// <summary>Eight moments of a real walk or run; the paws have to move and nothing may be cut off.</summary>
    static bool DrawSteps(CatState gait, int apart, string file, StringBuilder log)
    {
        const int w = 260, h = 210;
        var cat = new Cat(3) { World = new Bounds(0, 4000, 0, 900), X = 2000, Y = 899 };
        double walked = 0, least = 1e9, most = -1e9;
        for (int i = 0; i < 400000 && walked < 0.5; i++) { cat.Step(1 / 60.0, 100, 100); walked = cat.State == gait ? walked + 1 / 60.0 : 0; }
        bool fits = true;
        Save(8 * w, h, file, dc =>
        {
            dc.DrawRectangle(new Brush("#78A0B4"), null, new Rect(0, 0, 8 * w, h));
            for (int n = 0; n < 8; n++)
            {
                dc.PushTranslate(n * w + w / 2.0, 190);
                dc.PushScale(cat.Scale, cat.Scale);
                CatPainter.Draw(dc, cat);
                dc.Pop(); dc.Pop();
                for (int i = 0; i < apart; i++)
                {
                    cat.Step(1 / 60.0, 100, 100);
                    double step = cat.Pose[P.FrontNearX] - cat.Pose[P.FrontFarX];
                    (least, most) = (Math.Min(least, step), Math.Max(most, step));
                }
            }
        });
        for (int i = 0; i < 30 && cat.State == gait; i++) { cat.Step(1 / 60.0, 100, 100); fits &= FitsWindow(cat); }
        bool ok = most - least > 8 && fits;
        log.AppendLine($"{gait}: fits the window: {fits}, paws swing {most - least:F0} units" + (ok ? "" : " WRONG"));
        return ok;
    }

    static void DrawCoats(string file)
    {
        const int w = 190, h = 190;
        var states = new[] { CatState.Sit, CatState.Walk, CatState.Sleep, CatState.Petted };
        Save(Coat.All.Count * w, states.Length * h, file, dc =>
        {
            for (int c = 0; c < Coat.All.Count; c++)
                for (int r = 0; r < states.Length; r++)
                {
                    dc.DrawRectangle(new Brush(r % 2 == 0 ? "#101012" : "#C8D4DE"), null, new Rect(c * w, r * h, w, h));
                    var cat = new Cat(7) { Coat = Coat.All[c] };
                    cat.PoseForPicture(states[r]);
                    dc.PushTranslate(c * w + w / 2.0 + 8, r * h + 165);
                    dc.PushScale(1.3, 1.3);
                    CatPainter.Draw(dc, cat);
                    dc.Pop(); dc.Pop();
                }
        });

    }

    /// <summary>--check-menu FILE: clicks every setting, checks that it applies and survives a reload,
    /// and that the audio files really open. Uses its own settings file and registry key, no sound.</summary>
    public static int CheckMenu(string report)
    {
        const string key = @"Software\DesktopCat\SelfTest";
        string file = report + ".settings.json";
        var log = new StringBuilder();
        bool ok = true;
        void Expect(string what, bool good) { ok &= good; log.AppendLine($"{(good ? "ok   " : "WRONG")} {what}"); }

        File.Delete(file);
        async void Test()
        {
            try { await Steps(); }
            catch (Exception e) { Expect(e.ToString(), false); }
            System.Windows.Forms.Application.ExitThread();
        }
        async Task Steps()
        {
            var settings = Settings.Load(file);
            var cat = new Cat(1);
            using var icons = new DesktopIcons();
            using var sounds = new Sounds { Volume = 0 };
            using var window = new Household(cat) { Icons = icons, Sounds = sounds };
            var auto = new Autostart(key);
            int recoloured = 0;
            bool exited = false;
            window.HasBall = settings.Ball;
            window.SetBowl(settings.Bowl, null);
            window.SetBox(settings.Box, null);
            using var menu = TrayMenu.Build(window, icons, sounds, settings, auto, () => recoloured++, () => exited = true);
            System.Windows.Forms.ToolStripMenuItem Item(string text) =>
                text.Split('/').Aggregate((System.Windows.Forms.ToolStripMenuItem?)null, (list, part) =>
                    (list?.DropDownItems ?? menu.Items).OfType<System.Windows.Forms.ToolStripMenuItem>().First(q => q.Text == part))!;
            void Pick(string parent, string child) => Item(parent).DropDownItems.OfType<System.Windows.Forms.ToolStripMenuItem>().First(q => q.Text == child).PerformClick();

            foreach (var c in Coat.All) { Pick("Кошка/Окрас", c.Name); Expect("coat " + c.Id, cat.Coat == c && Settings.Load(file).Coat == c.Id); }
            Expect("tray icon follows the coat", recoloured == Coat.All.Count);
            Expect("one cat at first", window.Second is null && !Item("Вторая кошка/Окрас").Available);
            Item("Вторая кошка/Включена").PerformClick();
            Expect("second cat on", window.Second is Cat two && two.Friend == cat && cat.Friend == two && Settings.Load(file).SecondCat && Item("Вторая кошка/Окрас").Available);
            Pick("Вторая кошка/Окрас", "Сиамская");
            Expect("coat of the second cat", window.Second!.Coat.Id == "siamese" && cat.Coat.Id == Coat.All[^1].Id && Settings.Load(file).SecondCoat == "siamese");
            Expect("things are shared", window.Second.Ball == cat.Ball && window.Second.Bowl == cat.Bowl && window.Second.Box == cat.Box && cat.Box is not null);
            foreach (var t in Temper.All) { Pick("Кошка/Характер", t.Name); Expect("temper " + t.Id, cat.Temper == t && Settings.Load(file).Temper == t.Id); }
            Pick("Вторая кошка/Характер", "Ласковая");
            Expect("temper of the second cat", window.Second.Temper.Id == "tender" && cat.Temper == Temper.All[^1] && Settings.Load(file).SecondTemper == "tender");
            Expect("no names at first", settings.Names == "Кошки" && Item("Кошка/Имя…").Available && Item("Вторая кошка/Имя…").Available);
            (settings.Name, settings.SecondName) = ("Мурка", "Барсик");
            settings.Save();
            Expect("names are saved", Settings.Load(file) is { Name: "Мурка", SecondName: "Барсик", Names: "Мурка и Барсик" });
            Expect("names are cleaned", NameDialog.Clean(null) == "" && NameDialog.Clean(" Му\nрка ") == "Мурка" && NameDialog.Clean(new string('я', 40)).Length == 16);
            (cat.Bond, window.Second.Bond) = (0.5, 0.25);
            settings.Remember(window);
            settings.Save();
            Expect("affection is saved", Settings.Load(file) is { Bond: 0.5, SecondBond: 0.25 } && cat.Hearts == "♥♥♥♡♡" && Settings.Load(file).MakeSecond().Bond == 0.25);
            window.Second.Bond = 0.3;
            Item("Вторая кошка/Включена").PerformClick();
            Item("Вторая кошка/Включена").PerformClick();
            Expect("the second cat comes back a friend", window.Second!.Bond == 0.3);
            Pick("Настройки/Размер", "Большая");
            Expect("size", window.Size == 1.9 && Settings.Load(file).Size == 1.9);
            Pick("Настройки/Звук", "Выключен");
            Expect("sound off", sounds.Volume == 0 && Settings.Load(file).Volume == 0);
            Item("Игрушки и привычки/Охотиться на курсор").PerformClick();
            Expect("hunt off", !cat.HuntCursor && !window.Second.HuntCursor && !Settings.Load(file).HuntCursor);
            Item("Игрушки и привычки/Запрыгивать на окна").PerformClick();
            Expect("windows off", !window.ClimbWindows && !Settings.Load(file).ClimbWindows);
            Item("Игрушки и привычки/Играть с иконками").PerformClick();
            Expect("icons off", !icons.Enabled && !Settings.Load(file).PlayWithIcons);
            Item("Игрушки и привычки/Миска").PerformClick();
            Expect("bowl off is saved", !Settings.Load(file).Bowl);
            Item("Игрушки и привычки/Коробка").PerformClick();
            Expect("box off is saved", !Settings.Load(file).Box && cat.Box is null);
            Expect("nothing in the menu moves icons", !menu.Items.OfType<System.Windows.Forms.ToolStripMenuItem>().SelectMany(q => q.DropDownItems.OfType<System.Windows.Forms.ToolStripMenuItem>().Prepend(q)).Any(q => q.Text!.Contains("Сдвигать") || q.Text.Contains("на место")));
            Expect("wallpaper is off at first", !window.HasBackdrop && !Item("Живые обои/Погода").Available);
            Pick("Живые обои/Время года", "Осень");
            Pick("Живые обои/Время суток", "Ночь");
            Pick("Живые обои/Погода", "Ясно");
            Expect("wallpaper choices", window.Scene is { SeasonChoice: Season.Autumn, DayChoice: DayPart.Night, WeatherChoice: Weather.Clear }
                && Settings.Load(file) is { Season: Season.Autumn, DayPart: DayPart.Night, Weather: Weather.Clear });
            settings.Town = new Town("Проверка", 50, 30);
            Pick("Живые обои/Погода", "Настоящая");
            Expect("real weather and town are saved", window.Scene.WeatherChoice == Weather.Real && Settings.Load(file) is { Weather: Weather.Real, Town: { Name: "Проверка", Latitude: 50, Longitude: 30 } });
            Item("Живые обои/Включены").PerformClick();
            Expect("wallpaper on", window.HasBackdrop && Settings.Load(file).Backdrop && Item("Живые обои/Погода").Available);
            Expect("house and fireworks are offered", Item("Отправить в домик").Available && Item("Живые обои/Салют").Available);
            Item("Живые обои/Салют").PerformClick();
            window.Scene.Step(0.03, DateTime.Now, Array.Empty<Cat>());
            Expect("fireworks start", window.Scene.Rockets.Count > 0 && window.Scene.PartyNight);
            settings.Birthday = (29, 2);
            settings.Snowman = 3;
            settings.Save();
            Expect("birthday and snowman are saved", Settings.Load(file) is { Birthday: (29, 2), Snowman: 3, SnowmanSize: 1 });
            settings.Birthday = null;
            settings.Save();
            Expect("birthday is removed", Settings.Load(file).Birthday is null);
            Item("Живые обои/Включены").PerformClick();
            Expect("wallpaper off", !window.HasBackdrop && !Settings.Load(file).Backdrop);
            Item("Игрушки и привычки/Клубок").PerformClick();
            Expect("ball off is saved", !Settings.Load(file).Ball);
            Item("Игрушки и привычки/Клубок").PerformClick();
            Expect("ball on", window.HasBall && Settings.Load(file).Ball);
            Item("Покормить").PerformClick();
            Expect("feeding brings the bowl", cat.Bowl is { Food: 1 } && Settings.Load(file).Bowl);
            Item("Вторая кошка/Включена").PerformClick();
            Expect("second cat off", window.Second is null && cat.Friend is null && !Settings.Load(file).SecondCat);
            Item("Настройки/Запускать вместе с Windows").PerformClick();
            Expect("autostart on", new Autostart(key).Enabled);
            Item("Настройки/Запускать вместе с Windows").PerformClick();
            Expect("autostart off", !new Autostart(key).Enabled);
            Item("Спрятать").PerformClick();
            Expect("hide", window.HiddenByUser);
            Item("Выход").PerformClick();
            Expect("exit", exited);
            File.WriteAllText(file, "{broken");
            Expect("broken settings fall back to defaults", Settings.Load(file).Size == 1.3);

            foreach (string name in new[] { "meow", "meow2", "ask", "chirp", "purr" })
            {
                sounds.Test(name);
                await Task.Delay(300);
                Expect($"sound {name} plays: {sounds.Seconds(name):F2} s", sounds.Seconds(name) > 0.1);
            }
        }
        System.Threading.SynchronizationContext.SetSynchronizationContext(new System.Windows.Forms.WindowsFormsSynchronizationContext());
        System.Threading.SynchronizationContext.Current!.Post(_ => Test(), null);
        System.Windows.Forms.Application.Run();
        Microsoft.Win32.Registry.CurrentUser.DeleteSubKeyTree(@"Software\DesktopCat", false);
        File.Delete(file);
        log.AppendLine(ok ? "OK" : "FAILED");
        File.WriteAllText(report, log.ToString());
        return ok ? 0 : 1;
    }

    static void Save(int w, int h, string file, Action<Canvas> paint)
    {
        using var canvas = new Canvas(w, h);
        canvas.Paint(paint);
        canvas.SavePng(file);
    }

    static Geometry Box(double x, double y, double w, double h)
    {
        var g = new StreamGeometry();
        using var c = g.Open();
        c.BeginFigure(new Point(x, y), true);
        c.LineTo(new Point(x + w, y));
        c.LineTo(new Point(x + w, y + h));
        c.LineTo(new Point(x, y + h));
        return g;
    }

    /// <summary>Share of the picture where the cursor would wrongly pass through or wrongly touch the cat.</summary>
    static double MouseArea(Cat cat)
    {
        using var canvas = new Canvas(320, 262);
        cat.Particles.Clear();
        canvas.Paint(dc => { dc.PushTranslate(160, 205); CatPainter.Draw(dc, cat); dc.Pop(); });
        int painted = 0, wrong = 0;
        for (int y = 0; y < 262; y += 2)
            for (int x = 0; x < 320; x += 2)
            {
                bool paint = canvas.AlphaAt(x, y) > 200;
                if (paint) painted++;
                bool edge = false;               // a few units at the outline do not matter
                for (int a = 0; a < 8 && !edge; a++)
                {
                    int nx = Math.Clamp(x + (int)(5 * Math.Cos(a * Math.PI / 4)), 0, 319), ny = Math.Clamp(y + (int)(5 * Math.Sin(a * Math.PI / 4)), 0, 261);
                    edge = canvas.AlphaAt(nx, ny) > 200 != paint;
                }
                if (!edge && paint != CatPainter.Touches(cat, new Point(x - 160, y - 205))) wrong++;
            }
        return (double)wrong / painted;
    }

    /// <summary>Paints the cat with room around its window and looks for paint outside the window.</summary>
    static bool FitsWindow(Cat cat)
    {
        const int room = 40, w = 320, h = 262;
        using var canvas = new Canvas(w + 2 * room, h + 2 * room);
        canvas.Paint(dc => { dc.PushTranslate(room + 160, room + 205); CatPainter.Draw(dc, cat); dc.Pop(); });
        using var bmp = canvas.ToBitmap();
        for (int y = 0; y < canvas.Height; y++)
            for (int x = 0; x < canvas.Width; x++)
                if ((x < room || y < room || x >= room + w || y >= room + h) && canvas.AlphaAt(x, y) > 0) return false;
        return true;
    }

    /// <summary>A cat turning round while walking (two coats) and while sitting, frame by frame.</summary>
    static bool DrawTurns(string file, StringBuilder log)
    {
        const int w = 200, h = 190, n = 10;
        bool ok = true;
        Save(n * w, 3 * h, file, dc =>
        {
            dc.DrawRectangle(new Brush("#78A0B4"), null, new Rect(0, 0, n * w, 3 * h));
            for (int row = 0; row < 3; row++)
            {
                var wanted = row == 2 ? CatState.Cuddle : CatState.Walk;
                var cat = new Cat(row + 1) { World = new Bounds(0, 4000, 0, 900), X = 2000, Y = 899, Coat = Coat.All[row == 1 ? 6 : 0] };
                var pal = row == 2 ? new Cat(9) { World = cat.World, X = 1700, Y = 899 } : null;
                if (pal is not null) cat.Befriend(pal);
                // Runs until a turn begins, then goes on from there
                for (int i = 0; i < 2000000; i++)
                {
                    cat.Step(1 / 60.0, 100, 100);
                    pal?.Step(1 / 60.0, 100, 100);
                    if (cat.State == wanted && Math.Abs(cat.Facing) is > 0.9 and < 0.999) break;
                }
                double from = cat.Facing;
                int frames = 0;
                for (int i = 0; i < n; i++)
                {
                    dc.PushTranslate(i * w + w / 2.0, row * h + 165);
                    dc.PushScale(cat.Scale, cat.Scale);
                    cat.Particles.Clear();
                    CatPainter.Draw(dc, cat);
                    dc.Pop(); dc.Pop();
                    if (MouseArea(cat) > 0.06) { ok = false; log.AppendLine($"turn {row}.{i}: the mouse area is off by {MouseArea(cat):P0}"); }
                    ok &= FitsWindow(cat);
                    for (int k = 0; k < 3; k++, frames++) cat.Step(1 / 60.0, 100, 100);
                }
                if (Math.Sign(cat.Facing) == Math.Sign(from)) { ok = false; log.AppendLine($"turn {row} did not happen"); }
            }
        });
        log.AppendLine("turning round: " + (ok ? "ok" : "WRONG"));
        return ok;
    }

    /// <summary>Real moments of two cats together, one second after each of them began.</summary>
    static bool DrawPair(string file, StringBuilder log)
    {
        const int w = 440, h = 230;
        var scenes = new (string Name, Func<Cat, Cat, bool> Is)[]
        {
            ("cuddle", (a, b) => a.State == CatState.Cuddle && b.State == CatState.Cuddle), ("lick", (a, b) => a.State == CatState.Lick || b.State == CatState.Lick),
            ("spar", (a, b) => a.State == CatState.Spar), ("tag", (a, b) => (a.State == CatState.Tag || b.State == CatState.Tag) && Math.Abs(a.X - b.X) < 220),
            ("nap", (a, b) => a.LeansOnFriend || b.LeansOnFriend), ("box", (a, b) => a.State == CatState.Box && Math.Abs(a.X - b.X) < 220)
        };
        bool ok = true;
        Save(3 * w, 2 * h, file, dc =>
        {
            dc.DrawRectangle(new Brush("#78A0B4"), null, new Rect(0, 0, 3 * w, 2 * h));
            for (int n = 0; n < scenes.Length; n++)
            {
                var world = new Bounds(0, 1600, 0, 900);
                var a = new Cat(40 + n) { World = world, X = 600, Y = 899 };
                var b = new Cat(60 + n) { World = world, X = 900, Y = 899, Coat = Coat.All[1] };
                a.Box = b.Box = new CardBox { World = world, X = 800, Y = 899 };
                a.Befriend(b);
                double held = 0;
                for (int i = 0; i < 2000000 && held < (n == 3 ? 0.5 : 1.2); i++)
                {
                    a.Box!.Step(1 / 60.0, a.Platforms);
                    a.Step(1 / 60.0, 100, 100);
                    b.Step(1 / 60.0, 100, 100);
                    held = scenes[n].Is(a, b) ? held + 1 / 60.0 : 0;
                }
                if (held == 0) { ok = false; log.AppendLine("pair scene never happened: " + scenes[n].Name); }
                dc.PushClip(Box(n % 3 * w, n / 3 * h, w - 4, h - 4));
                dc.PushTranslate(n % 3 * w + w / 2.0 - (a.X + b.X) / 2, n / 3 * h + 200 - a.Y);
                foreach (var c in b.LeansOnFriend ? new[] { a, b } : new[] { b, a })
                {
                    dc.PushTranslate(c.X, c.Y);
                    dc.PushScale(c.Scale, c.Scale);
                    CatPainter.Draw(dc, c);
                    dc.Pop(); dc.Pop();
                    ok &= FitsWindow(c);
                }
                dc.Pop(); dc.Pop();
            }
        });
        log.AppendLine("pair scenes: " + (ok ? "ok" : "WRONG"));
        return ok;
    }

    /// <summary>Two hours of two cats with shared things and moving windows. The second cat leaves for a while.</summary>
    /// <summary>Hours of life of every character beside a usual cat: each must really live in its own way.</summary>
    static bool CheckTempers(StringBuilder log)
    {
        const double dt = 1 / 30.0;
        const int seeds = 8, steps = 3 * 3600 * 30;
        var sum = new (double Sleep, double Wild, double Asks, double Love, double Box)[Temper.All.Count];
        Parallel.For(0, sum.Length * seeds, n =>
        {
            int t = n / seeds, seed = n % seeds + 1;
            var world = new Bounds(0, 2560, 0, 1392);
            var cat = new Cat(seed) { World = world, X = 1000, Y = 1391, Temper = Temper.All[t] };
            var pal = new Cat(seed + 100) { World = world, X = 1600, Y = 1391 };
            var box = new CardBox { World = world, X = 800, Y = 1391 };
            var ball = new Ball { World = world, X = 1500, Y = 1300 };
            (cat.Box, cat.Ball) = (box, ball);
            cat.Befriend(pal);
            double sleep = 0, wild = 0, asks = 0, love = 0, inBox = 0;
            cat.Sounded += s => { if (s == CatSound.Ask) asks++; };
            for (int i = 0; i < steps; i++)
            {
                cat.Hour = pal.Hour = 10;
                ball.Step(dt, Array.Empty<Platform>());
                box.Step(dt, Array.Empty<Platform>());
                cat.Step(dt, 300, 1300);
                pal.Step(dt, 300, 1300);
                if (cat.State == CatState.Sleep) sleep += dt;
                if (cat.State == CatState.Box) inBox += dt;
                if (cat.State is CatState.Run or CatState.Chase or CatState.Kick or CatState.Spar or CatState.Tag or CatState.Spin) wild += dt;
                if (cat.State is CatState.Cuddle or CatState.Lick) love += dt;
            }
            lock (sum) sum[t] = (sum[t].Sleep + sleep, sum[t].Wild + wild, sum[t].Asks + asks, sum[t].Love + love, sum[t].Box + inBox);
        });
        double all = seeds * steps * dt;
        for (int t = 0; t < sum.Length; t++)
            log.AppendLine($"temper {Temper.All[t].Id}: sleeps {sum[t].Sleep / all:P1}, plays {sum[t].Wild / all:P1}, asks {sum[t].Asks / all * 3600:F1} times an hour, cuddles {sum[t].Love / all:P1}, in the box {sum[t].Box / all:P1}");
        int Of(string id) => Temper.All.ToList().FindIndex(q => q.Id == id);
        var (usual, lazy, rascal, tender, timid) = (sum[Of("usual")], sum[Of("lazy")], sum[Of("rascal")], sum[Of("tender")], sum[Of("timid")]);
        bool ok = lazy.Sleep > usual.Sleep * 1.3 && lazy.Wild < usual.Wild * 0.8 && rascal.Wild > usual.Wild * 1.3 && rascal.Sleep < usual.Sleep
            && tender.Asks > usual.Asks * 1.3 && tender.Love > usual.Love * 1.1 && timid.Box > usual.Box * 1.3;
        log.AppendLine("tempers differ: " + (ok ? "ok" : "WRONG"));
        return ok;
    }

    /// <summary>How affection grows, what a friend does that a stranger does not, and the welcome after an absence.</summary>
    static bool CheckBond(string file, StringBuilder log)
    {
        const double dt = 1 / 60.0;
        bool all = true;
        void Expect(string what, bool good) { all &= good; log.AppendLine($"bond, {what}: {(good ? "ok" : "WRONG")}"); }
        var world = new Bounds(0, 2560, 0, 1392);

        // A minute of strokes a day
        var pet = new Cat(3) { World = world, X = 1000, Y = 1391 };
        for (int i = 0; i < 600; i++) pet.Step(dt, 100, 100);
        double after = 0;
        for (int i = 0; i < 3600; i++) { pet.Step(dt, pet.X + 10 + Math.Sin(i * 0.2) * 25, pet.Y - 45); if (i == 1800) after = pet.Bond; }
        Expect($"grows by {pet.Bond:F3} in a minute of strokes", after > 0.01 && pet.Bond > after && pet.Bond < 0.08);

        (int Rubs, int Gifts, double Farthest, bool Lost) Live(double bond, int seed)
        {
            var ball = new Ball { World = world, X = 400, Y = 1391 };
            var cat = new Cat(seed) { World = world, X = 1000, Y = 1391, Bond = bond, Ball = ball, HuntCursor = false };
            int rubs = 0, gifts = 0;
            double far = 0;
            bool held = false, lost = false;
            var was = cat.State;
            for (int i = 0; i < 2 * 3600 * 60; i++)
            {
                if (i % 36000 == 18000) cat.BeginDrag();
                if (i % 36000 == 18030) cat.EndDrag();
                cat.Step(dt, 1800, 1340);
                ball.Step(dt, Array.Empty<Platform>());
                if (cat.State == CatState.Rub && was != CatState.Rub) rubs++;
                was = cat.State;
                if (held && !ball.Carried && Math.Abs(ball.X - 1800) < 120) gifts++;
                held = ball.Carried;
                if (held) far = Math.Max(far, Math.Abs(ball.X - cat.X) / cat.Scale);
                lost |= held && cat.State != CatState.Walk;
            }
            return (rubs, gifts, far, lost);
        }
        var runs = new (int Rubs, int Gifts, double Farthest, bool Lost)[6];
        Parallel.For(0, 6, i => runs[i] = Live(i < 3 ? 0.8 : 0, i % 3 + 1));
        Expect($"a friend rubs {runs.Take(3).Sum(q => q.Rubs)} times and brings the ball {runs.Take(3).Sum(q => q.Gifts)} times in 6 hours, at most {runs.Max(q => q.Farthest):F0} units from it",
            runs.Take(3).All(q => q.Rubs > 0 && !q.Lost && q.Farthest < 75) && runs.Take(3).Sum(q => q.Gifts) > 2);
        Expect("a stranger does neither", runs.Skip(3).All(q => q.Rubs == 0 && q.Gifts == 0));

        bool Meets(double bond, double hours)
        {
            var cat = new Cat(4) { World = world, X = 600, Y = 1391, Bond = bond };
            for (int i = 0; i < 1200; i++) cat.Step(dt, 1800, 700);
            if (cat.State != CatState.Sleep) cat.ToggleSleep();
            cat.Welcome(hours);
            for (int i = 0; i < 60 * 60; i++) { cat.Step(dt, 1800, 700); if (cat.Particles.Exists(q => q.Text == "Наконец-то!")) return true; }
            return false;
        }
        Expect("a friend meets the user after a long absence only", Meets(0.5, 9) && !Meets(0.5, 0.2) && !Meets(0, 9));

        var t0 = new DateTime(2026, 1, 1, 12, 0, 0, DateTimeKind.Utc);
        var p = new Presence(null);
        Expect("absence is measured", p.Look(t0, 0) is null && p.Look(t0.AddMinutes(4), 0) is null && p.Look(t0.AddHours(3), 3 * 3600 - 240) is null
            && p.Look(t0.AddHours(4), 1) is > 3.8 and < 4 && p.Look(t0.AddHours(4.01), 0) is null && p.Look(t0, 0) is null && new Presence(t0).Look(t0.AddHours(10), 2) is > 9.9);

        // Rubbing, the way with the ball both ways
        Save(3 * 330, 230, file, dc =>
        {
            dc.DrawRectangle(new Brush("#78A0B4"), null, new Rect(0, 0, 990, 230));
            for (int n = 0; n < 3; n++)
            {
                double cx = n == 1 ? 1800 : 300, inState = 0;
                var ball = new Ball { World = world, X = n == 1 ? 500 : 2000, Y = 1391 };
                var cat = new Cat(n + 5) { World = world, X = 1000, Y = 1391, Bond = 0.9, Ball = ball, HuntCursor = false };
                for (int i = 0; i < 2000000 && inState < 1.5; i++)
                {
                    cat.Step(dt, cx, 1340);
                    ball.Step(dt, Array.Empty<Platform>());
                    inState = (n == 0 ? cat.State == CatState.Rub : ball.Carried) ? inState + dt : 0;
                }
                if (!FitsWindow(cat)) all = false;
                dc.PushTranslate(n * 330 + 165 - cat.X, 205 - cat.Y);
                void At(double x, double y, Action paint) { dc.PushTranslate(x, y); dc.PushScale(1.3, 1.3); paint(); dc.Pop(); dc.Pop(); }
                At(cat.X, cat.Y, () => CatPainter.Draw(dc, cat));
                if (n > 0) At(ball.X, ball.Y, () => ToyPainter.DrawBall(dc, ball.Angle));
                dc.Pop();
            }
        });
        return all;
    }

    /// <summary>A quick cursor frightens only the timid cat, and even that one lets a slow hand stroke it.</summary>
    static bool CheckFright(StringBuilder log)
    {
        (bool Ran, bool Petted) Try(string temper, double speed)
        {
            var cat = new Cat(5) { World = new Bounds(0, 2560, 0, 1392), X = 1300, Y = 1391, Temper = Temper.Find(temper), HuntCursor = false };
            for (int i = 0; i < 100000 && !(i > 60 && cat.State == CatState.Sit); i++) cat.Step(1 / 60.0, 100, 100);
            double x = cat.X - 700, y = cat.Y - 45, from = cat.X;
            for (int i = 0; i < 700 / speed * 60; i++)
            {
                cat.Step(1 / 60.0, x += Math.Clamp(cat.X - x, -speed / 60, speed / 60), y);
                if (cat.State == CatState.Run && cat.X >= from) return (true, false);
            }
            for (int i = 0; i < 180; i++) { cat.Step(1 / 60.0, cat.X + Math.Sin(i * 0.2) * 25, y); if (cat.State == CatState.Petted) return (false, true); }
            return (false, false);
        }
        var (quick, slow, brave) = (Try("timid", 2500), Try("timid", 350), Try("usual", 2500));
        bool ok = quick.Ran && slow.Petted && !brave.Ran;
        log.AppendLine($"fright: quick {quick}, slow {slow}, usual cat {brave}" + (ok ? "" : " WRONG"));
        return ok;
    }

    static bool SimulatePair(int seed, StringBuilder log, HashSet<CatState> seen)
    {
        const double dt = 1 / 60.0;
        const int steps = 2 * 3600 * 60;
        var rnd = new Random(seed);
        var world = new Bounds(0, 2560, 0, 1392);
        var cats = new[] { new Cat(seed) { World = world, X = 1000, Y = 300, Bond = 0.8 }, new Cat(seed + 100) { World = world, X = 1300, Y = 300 } };
        var ball = new Ball { World = world, X = 1500, Y = 100 };
        var bowl = new Bowl { World = world, X = 60, Y = 1300 };
        var box = new CardBox { World = world, X = 800, Y = 1300 };
        foreach (var c in cats) (c.Ball, c.Bowl, c.Box) = (ball, bowl, box);
        cats[0].Befriend(cats[1]);
        var time = new Dictionary<CatState, double>();
        double cx = 1200, cy = 700, tx = cx, ty = cy, naps = 0, crowd = 0;
        int bouts = 0, cuddles = 0, both = 0;
        var was = new CatState[2];
        for (int i = 0; i < steps; i++)
        {
            if (rnd.Next(2000) == 0) { tx = rnd.Next(2560); ty = rnd.Next(1440); }
            if (i % 40000 < 400) { tx = cats[i / 40000 % 2].X + Math.Sin(i * 0.2) * 40; ty = cats[i / 40000 % 2].Y - 50; }
            cx += (tx - cx) * 0.12;
            cy += (ty - cy) * 0.12;
            if (i % 35000 == 20000) cats[i / 35000 % 2].BeginDrag();
            if (i % 35000 == 20150) cats[i / 35000 % 2].EndDrag();
            if (i % 60000 == 45000) foreach (var c in cats) c.Call();
            if (i % 60000 == 0) bowl.Fill();
            if (i % 45000 == 30000) ball.Grab(ball.X, ball.Y);
            if (i % 45000 is > 30000 and < 30030) ball.MoveHand(ball.X + 25, ball.Y - 20);
            if (i % 45000 == 30030) ball.Release();
            bool alone = i is > 200000 and < 230000;
            if (i == 200001) cats[0].Part();
            if (i == 230000) cats[1].Befriend(cats[0]);

            double drift = Math.Sin(i * 0.004) * 300;
            var ledges = new List<Platform> { new(1, 500 + drift, 1100 + drift, 800 + drift / 4, 500 + drift), new(3, 100, 420, 600, 100) };
            if (i / 3000 % 2 == 0) ledges.Add(new(2, 1200, 1800, 450, 1200));
            ball.Step(dt, ledges);
            bowl.Step(dt, Array.Empty<Platform>());
            box.Step(dt, Array.Empty<Platform>());
            for (int k = 0; k < 2; k++)
            {
                var c = cats[k];
                if (alone && k == 1) continue;
                c.Platforms = ledges;
                c.Hour = i / 18000.0 % 24;
                c.Step(dt, cx, cy);
                if (c.State != was[k])
                {
                    if (c.State == CatState.Spar) bouts++;
                    if (c.State == CatState.Cuddle) cuddles++;
                    was[k] = c.State;
                }
                time[c.State] = time.GetValueOrDefault(c.State) + dt;
                bool bad = !double.IsFinite(c.X + c.Y) || c.Pose.V.Any(q => !double.IsFinite(q)) || c.Particles.Count > 30
                    || (c.State is not (CatState.Air or CatState.Dragged) && (c.Support == 0 ? Math.Abs(c.Y - world.Floor) > 0.01 : !ledges.Any(q => q.Id == c.Support && Math.Abs(q.Top - c.Y) < 0.01)))
                    || (c.State != CatState.Dragged && (c.X < 0 || c.X > world.Right))
                    || (alone && c.State is CatState.Cuddle or CatState.Lick or CatState.Spar or CatState.Tag && i > 200010);
                if (!bad) continue;
                log.AppendLine($"pair {seed}: bad state {c.State} at {i * dt:F1}s x={c.X} y={c.Y}");
                return false;
            }
            // While they are parted, the second cat does not exist and only its frozen copy may sit there
            if (!alone && cats[0].State == CatState.Box && cats[1].State == CatState.Box) both++;
            if (cats[0].LeansOnFriend || cats[1].LeansOnFriend) naps += dt;
            if (cats[0].Support == cats[1].Support && Math.Abs(cats[0].X - cats[1].X) < 45 * cats[0].Scale) crowd += dt;
        }
        double all = time.Values.Sum();
        seen.UnionWith(time.Keys);
        bool ok = both == 0 && bouts > 0 && cuddles > 0 && naps > 0;
        log.AppendLine($"pair {seed}: cuddles {cuddles / 2}, bouts {bouts / 2}, napping side by side {naps / (steps * dt):P1}, on top of each other {crowd / (steps * dt):P1}, both in the box {both}{(ok ? "" : " WRONG")}; "
            + string.Join(", ", time.OrderByDescending(q => q.Value).Select(q => $"{q.Key} {q.Value / all:P1}")));
        return ok;
    }

    static bool Simulate(int seed, StringBuilder log, HashSet<CatState> seen)
    {
        var rnd = new Random(seed);
        var cat = new Cat(seed) { World = new Bounds(0, 2560, 0, 1392), X = 1000, Y = 300, Bond = seed % 2 * 0.7 };
        var time = new Dictionary<CatState, double>();
        const double dt = 1 / 60.0;
        int landings = 0, lost = 0;
        double onWindows = 0;
        long before = 0;
        int hits = 0, meals = 0, kicks = 0;
        double nightSleep = 0, nightAll = 0, daySleep = 0, dayAll = 0;
        var ball = new Ball { World = cat.World, X = 1500, Y = 100 };
        var bowl = new Bowl { World = cat.World, X = 60, Y = 1300 };
        cat.Ball = ball;
        cat.Bowl = bowl;
        var box = new CardBox { World = cat.World, X = 800, Y = 1300 };
        cat.Box = box;
        var was = cat.State;
        double onIcons = 0;
        var icons = new List<DesktopIcon>();
        for (int c = 0; c < 4; c++) for (int r = 0; r < 9; r++) if ((c + r) % 4 != 3) icons.Add(new(icons.Count + 1, 21 + c * 75, 2 + r * 85, 32));
        for (int c = 0; c < 3; c++) for (int r = 0; r < 5; r++) icons.Add(new(icons.Count + 1, 1600 + c * 75, 597 + r * 85, 32));
        cat.IconHit += _ => hits++;
        double cx = 1200, cy = 700, tx = cx, ty = cy;
        for (int i = 0; i < 2 * 3600 * 60; i++)
        {
            // The mouse rests most of the time, sometimes jumps around, strokes or carries the cat
            if (rnd.Next(400) == 0) { tx = rnd.Next(2560); ty = rnd.Next(2) == 0 ? rnd.Next(1440) : rnd.Next(1200, 1390); }
            if (i % 40000 < 500) { tx = cat.X + Math.Sin(i * 0.2) * 40; ty = cat.Y - 50; }
            cx += (tx - cx) * 0.12;
            cy += (ty - cy) * 0.12;
            if (i % 50000 == 20000) cat.BeginDrag();
            if (i % 50000 == 20200) cat.EndDrag();
            if (i % 30000 == 10000) cat.Poke();
            if (i == 200000) cat.World = new Bounds(0, 2560, 0, 1440);   // taskbar hidden
            if (i == 300000) cat.World = new Bounds(0, 1920, 0, 1040);   // smaller screen

            // Window 1 drifts like one being dragged, window 2 closes and opens, window 3 is still
            double drift = Math.Sin(i * 0.004) * 300;
            var ledges = new List<Platform> { new(1, 500 + drift, 1100 + drift, 800 + drift / 4, 500 + drift), new(3, 100, 420, 600, 100) };
            if (i / 3000 % 2 == 0) ledges.Add(new(2, 1200, 1800, 450, 1200));
            ledges.AddRange(Ledges.Find(Ledges.IconRows(icons), cat.World, 130, 140));
            cat.Platforms = ledges;
            cat.Icons = icons;

            // One simulated day passes in the two hours; the user leaves for ten minutes and refills the bowl
            cat.Hour = i / 18000.0 % 24;
            cat.UserAway = i is > 250000 and < 286000;
            if (i % 60000 == 0) bowl.Fill();
            if (i % 45000 == 30000) ball.Grab(ball.X, ball.Y);
            if (i % 45000 is > 30000 and < 30030) ball.MoveHand(ball.X + 25, ball.Y - 20);
            if (i % 45000 == 30030) ball.Release();
            ball.World = bowl.World = box.World = cat.World;
            ball.Step(dt, ledges);
            bowl.Step(dt, Array.Empty<Platform>());
            box.Step(dt, Array.Empty<Platform>());
            if (i % 70000 == 50000) { box.Grab(box.X, box.Y); box.MoveHand(rnd.Next(1900), 700); }
            if (i % 70000 == 50060) box.Release();

            cat.Step(dt, cx, cy);
            if (cat.State != was && was == CatState.Eat) meals++;
            if (cat.State != was && was == CatState.Kick) kicks++;
            was = cat.State;
            bool night = cat.Hour is >= 23 or < 6;
            if (night) { nightAll += dt; if (cat.State == CatState.Sleep) nightSleep += dt; }
            else if (!cat.UserAway) { dayAll += dt; if (cat.State == CatState.Sleep) daySleep += dt; }
            if (cat.Support > 0) onWindows += dt;
            if (cat.Support < 0) onIcons += dt;
            if (cat.Support != 0 && before == 0) landings++;
            if (before == 2 && cat.Support != 2 && ledges.All(q => q.Id != 2)) lost++;
            before = cat.Support;
            bool floating = cat.State is not (CatState.Air or CatState.Dragged) && (cat.Support == 0
                ? Math.Abs(cat.Y - cat.World.Floor) > 0.01
                : !ledges.Any(q => q.Id == cat.Support && Math.Abs(q.Top - cat.Y) < 0.01));
            time[cat.State] = time.GetValueOrDefault(cat.State) + dt;

            foreach (var thing in new Thing[] { ball, bowl, box })
                floating |= !double.IsFinite(thing.X + thing.Y + thing.VX + thing.VY) || thing.Y > cat.World.Floor + 0.01 || thing.X < 0 || thing.X > cat.World.Right;
            bool bad = floating || !double.IsFinite(cat.X + cat.Y) || cat.Pose.V.Any(q => !double.IsFinite(q))
                || (cat.State != CatState.Dragged && (cat.Y > cat.World.Floor + 0.01 || cat.X < 0 || cat.X > cat.World.Right))
                || cat.Particles.Count > 30;
            if (!bad) continue;
            log.AppendLine($"seed {seed}: bad state {cat.State} at {i * dt:F1}s x={cat.X} y={cat.Y}");
            return false;
        }
        double total = time.Values.Sum();
        log.AppendLine($"seed {seed}: on windows {onWindows / total:P0}, on icons {onIcons / total:P0}, meals {meals}, ball kicks {kicks}, asleep at night {nightSleep / nightAll:P0} / by day {daySleep / dayAll:P0}, icon hits {hits}, landed {landings}, window closed underfoot {lost}; " + string.Join(", ",
            time.OrderByDescending(q => q.Value).Select(q => $"{q.Key} {q.Value / total:P1}")));
        seen.UnionWith(time.Keys);
        System.Threading.Interlocked.Add(ref _lostTotal, lost);
        return landings > 0 && hits > 0 && onIcons > 0 && meals > 0 && kicks > 0 && nightSleep / nightAll > daySleep / dayAll;
    }
}
