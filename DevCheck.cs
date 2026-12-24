using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace DesktopCat;

/// <summary>DesktopCat.exe --check DIR: draws every pose to poses.png and runs hours of
/// simulated life without a window, writing the result to report.txt.</summary>
static class DevCheck
{
    public static int Run(string dir)
    {
        Directory.CreateDirectory(dir);
        var log = new StringBuilder();
        bool ok = DrawPoses(Path.Combine(dir, "poses.png"), log);
        DrawIconScenes(Path.Combine(dir, "icons.png"));
        DrawCoats(Path.Combine(dir, "coats.png"));
        DrawToyScenes(Path.Combine(dir, "toys.png"));
        Sounds.Generate(Path.Combine(dir, "sounds"));
        ok &= CheckLedges(log);
        ok &= CheckIconGrid(log);
        var parts = new (bool Ok, StringBuilder Log, HashSet<CatState> Seen)[5];
        Parallel.For(0, parts.Length, i =>
        {
            var part = new StringBuilder();
            var seen = new HashSet<CatState>();
            parts[i] = (Simulate(i + 1, part, seen), part, seen);
        });
        foreach (var part in parts) { ok &= part.Ok; log.Append(part.Log); }
        if (_lostTotal == 0) { ok = false; log.AppendLine("no window was ever closed underfoot"); }
        // Rare states depend on luck in a single run, but all runs together must cover everything
        var missing = Enum.GetValues<CatState>().Where(s => parts.All(q => !q.Seen.Contains(s))).ToList();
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
        var v = new DrawingVisual();
        using (var dc = v.RenderOpen())
        {
            dc.DrawRectangle(new SolidColorBrush(Color.FromRgb(120, 160, 180)), null, new Rect(0, 0, cols * w, rows * h));
            for (int i = 0; i < states.Length; i++)
            {
                double x = i % cols * w, y = i / cols * h;
                var cat = new Cat(7);
                cat.PoseForPicture(states[i]);
                // Everything must fit into the cat's window
                var alone = new DrawingVisual();
                using (var one = alone.RenderOpen()) CatPainter.Draw(one, cat, 1);
                if (!new Rect(-160, -205, 320, 262).Contains(alone.ContentBounds)) { fits = false; log.AppendLine($"{states[i]} is cut off: {alone.ContentBounds}"); }
                dc.DrawLine(new Pen(Brushes.SlateGray, 1), new Point(x, y + 235), new Point(x + w, y + 235));
                dc.DrawText(new FormattedText(states[i].ToString(), CultureInfo.InvariantCulture, FlowDirection.LeftToRight,
                    new Typeface("Segoe UI"), 16, Brushes.White, 1), new Point(x + 8, y + 6));
                dc.PushTransform(new TranslateTransform(x + w / 2.0, y + 235));
                dc.PushTransform(new ScaleTransform(2, 2));
                CatPainter.Draw(dc, cat, 1);
                dc.Pop();
                dc.Pop();
            }
        }
        Save(v, cols * w, rows * h, file);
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

    /// <summary>--icon-move FILE: puts a temporary file on the desktop, pushes only its icon,
    /// restores it with a new keeper (as after a crash) and removes the file.</summary>
    public static int MoveOwnIcon(string report)
    {
        var log = new StringBuilder();
        bool ok = false;
        string toy = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory), "DesktopCat test " + Guid.NewGuid().ToString("N") + ".txt");
        string store = report + ".store.json";
        try
        {
            var desktop = ShellDesktop.Connect() ?? throw new InvalidOperationException("no desktop view");
            var keeper = new IconKeeper(desktop, store);
            var original = keeper.Read().ToDictionary(q => q.Name, q => q.Position);
            File.WriteAllText(toy, "");
            string? name = null;
            for (int i = 0; i < 50 && name is null; i++)
            {
                System.Threading.Thread.Sleep(100);
                name = keeper.Read().Select(q => q.Name).FirstOrDefault(q => q.EndsWith(Path.GetFileName(toy), StringComparison.OrdinalIgnoreCase));
            }
            if (name is null) throw new InvalidOperationException("the test icon did not appear");
            System.Threading.Thread.Sleep(300);
            Native.POINT At() => keeper.Read().First(q => q.Name == name).Position;
            bool OthersIntact() => keeper.Read().Where(q => q.Name != name).All(q => original.TryGetValue(q.Name, out var p) && p.Equals(q.Position));

            var a = At();
            bool pushed = keeper.Push(name, 1, p => System.Windows.Forms.Screen.FromPoint(new System.Drawing.Point(p.X, p.Y)).WorkingArea);
            var b = At();
            pushed &= keeper.Push(name, 1, p => System.Windows.Forms.Screen.FromPoint(new System.Drawing.Point(p.X, p.Y)).WorkingArea);
            var c = At();
            bool intact = OthersIntact();
            new IconKeeper(desktop, store).Restore();
            var d = At();
            bool intactAfter = OthersIntact();
            ok = pushed && !a.Equals(b) && !b.Equals(c) && a.Equals(d) && intact && intactAfter;
            log.AppendLine($"{a.X},{a.Y} -> {b.X},{b.Y} -> {c.X},{c.Y} -> restored {d.X},{d.Y}; other icons intact: {intact}, {intactAfter}");
        }
        catch (Exception e) { log.AppendLine(e.ToString()); }
        finally { File.Delete(toy); File.Delete(store); }
        log.AppendLine(ok ? "OK" : "FAILED");
        File.WriteAllText(report, log.ToString());
        return ok ? 0 : 1;
    }

    static int _lostTotal;

    static bool CheckIconGrid(StringBuilder log)
    {
        var area = (0, 0, 400, 400);
        var cell = (75, 85);
        var row = new[] { (21, 2), (96, 2), (21, 87) };
        bool ok = IconGrid.PushTarget(row, 1, 1, cell, true, area) == (171, 2)        // free neighbour
            && IconGrid.PushTarget(row, 0, 1, cell, true, area) == (96, 87)           // taken: goes diagonally
            && IconGrid.PushTarget(row, 2, -1, cell, true, area) == (21, 172)         // screen edge: goes down
            && IconGrid.PushTarget(new[] { (21, 2), (96, 2), (21, 87), (96, 87) }, 0, 1, cell, true, area) is null;
        var rows = Ledges.IconRows(new DesktopIcon[] { new(1, 21, 100, 32), new(2, 96, 100, 32), new(3, 300, 100, 32), new(4, 21, 185, 32) });
        ok &= rows.Count == 3 && rows[0].Id == -1 && rows[0].Right == 136;
        log.AppendLine("icon grid: " + (ok ? "ok" : "WRONG"));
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
        var v = new DrawingVisual();
        using (var dc = v.RenderOpen())
        {
            dc.DrawRectangle(new SolidColorBrush(Color.FromRgb(40, 44, 52)), null, new Rect(0, 0, cols * w, rows * h));
            for (int n = 0; n < cols * rows; n++)
            {
                var wanted = n < cols ? CatState.Paw : CatState.Air;
                var icons = new List<DesktopIcon>();
                for (int c = 0; c < 3; c++) for (int r = 0; r < 4; r++) if ((c + r) % 3 != 2) icons.Add(new(icons.Count + 1, 600 + c * 75, 400 + r * 85, 32));
                var cat = new Cat(100 + n) { World = new Bounds(0, 1400, 0, 900), X = 700, Y = 890, Icons = icons };
                cat.Platforms = Ledges.Find(Ledges.IconRows(icons), cat.World, 130, 140);
                bool hit = false;
                cat.IconHit += (_, _) => hit = cat.State == wanted;
                for (int i = 0; i < 400000 && !hit; i++) cat.Step(1 / 60.0, 100, 100);
                double ox = n % cols * w + w / 2.0 - cat.X, oy = n / cols * h + 230 - cat.Y;
                dc.PushClip(new RectangleGeometry(new Rect(n % cols * w, n / cols * h, w - 4, h - 4)));
                foreach (var i in icons) dc.DrawRoundedRectangle(Brushes.SteelBlue, null, new Rect(i.Left + ox, i.Top + oy, 32, 32), 5, 5);
                dc.DrawLine(new Pen(Brushes.Gray, 1), new Point(0, 900 + oy), new Point(cols * w, 900 + oy));
                dc.PushTransform(new TranslateTransform(cat.X + ox, cat.Y + oy));
                dc.PushTransform(new ScaleTransform(cat.Scale, cat.Scale));
                CatPainter.Draw(dc, cat, 1);
                dc.Pop(); dc.Pop(); dc.Pop();
            }
        }
        Save(v, cols * w, rows * h, file);
    }

    /// <summary>Kick and meal at the right moment, from a real run of the behaviour.</summary>
    static void DrawToyScenes(string file)
    {
        const int w = 330, h = 230;
        var v = new DrawingVisual();
        using (var dc = v.RenderOpen())
        {
            dc.DrawRectangle(new SolidColorBrush(Color.FromRgb(70, 84, 96)), null, new Rect(0, 0, 4 * w, h));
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
                dc.PushClip(new RectangleGeometry(new Rect(n * w, 0, w - 4, h)));
                dc.PushTransform(new TranslateTransform(n * w + w / 2.0 - cat.X, 200 - cat.Y));
                dc.DrawLine(new Pen(Brushes.Gray, 1), new Point(0, 900), new Point(1400, 900));
                void At(double x, double y, Action paint) { dc.PushTransform(new TranslateTransform(x, y)); dc.PushTransform(new ScaleTransform(1.3, 1.3)); paint(); dc.Pop(); dc.Pop(); }
                if (n > 1) At(bowl.X, bowl.Y, () => ToyPainter.DrawBowl(dc, bowl.Food)); else At(ball.X, ball.Y, () => ToyPainter.DrawBall(dc, ball.Angle));
                At(cat.X, cat.Y, () => CatPainter.Draw(dc, cat, 1));
                dc.Pop(); dc.Pop();
            }
        }
        Save(v, 4 * w, h, file);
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
        var bmp = new RenderTargetBitmap(416, 312, 96, 96, PixelFormats.Pbgra32);
        var v = new DrawingVisual();
        void Record() { using var dc = v.RenderOpen(); dc.PushTransform(new TranslateTransform(208, 266)); dc.PushTransform(new ScaleTransform(1.3, 1.3)); CatPainter.Draw(dc, cat, 1); }
        Measure("describe the picture", 3000, Record);
        Measure("software raster", 500, () => { bmp.Clear(); bmp.Render(v); });
        Measure("scan windows", 300, () => Native.AppWindows());
        Measure("behaviour step", 20000, () => cat.Step(1 / 60.0, 100, 100));
        File.WriteAllText(report, log.ToString());
        return 0;
    }

    /// <summary>--bench-window hw|sw|hw-wpf|sw-wpf FILE: CPU use of a real transparent window,
    /// paced by FrameClock or by WPF itself.</summary>
    public static int BenchWindow(string mode, string report)
    {
        if (mode.StartsWith("sw")) RenderOptions.ProcessRenderMode = System.Windows.Interop.RenderMode.SoftwareOnly;
        var app = new Application();
        var cat = new Cat(1) { World = new Bounds(0, 1920, 0, 1000), X = 500, Y = 1000 };
        var ball = new Ball { World = cat.World, X = 400, Y = 300 };
        var w = new ToyWindow(ball, "bench", new Size(320, 240), new Point(160, 205), dc => CatPainter.Draw(dc, cat, 1), () => { }) { WindowStartupLocation = WindowStartupLocation.Manual };
        w.Place(1.3, 0);
        w.Show();
        int frames = 0;
        var me = System.Diagnostics.Process.GetCurrentProcess();
        double cpu = 0;
        int from = -1;
        var clock = System.Diagnostics.Stopwatch.StartNew();
        void Frame()
        {
            cat.Step(1 / 60.0, 100, 100);
            ball.X = 400 + frames % 300;
            ball.Y = 700;
            w.Place(1.3, ++frames);
            double ms = clock.Elapsed.TotalMilliseconds;
            if (from < 0 && ms > 1500) { me.Refresh(); cpu = me.TotalProcessorTime.TotalMilliseconds; from = frames; clock.Restart(); }
            else if (from >= 0 && ms > 5000)
            {
                me.Refresh();
                File.WriteAllText(report, $"{mode}: {(me.TotalProcessorTime.TotalMilliseconds - cpu) / ms * 100:F1} % of a core, {(frames - from) / ms * 1000:F0} fps\n");
                Environment.Exit(0);
            }
        }
        if (mode.EndsWith("-wpf")) CompositionTarget.Rendering += (_, _) => Frame(); else _ = new FrameClock(Frame);
        app.Run();
        return 0;
    }

    static void DrawCoats(string file)
    {
        const int w = 190, h = 190;
        var states = new[] { CatState.Sit, CatState.Walk, CatState.Sleep, CatState.Petted };
        var v = new DrawingVisual();
        using (var dc = v.RenderOpen())
        {
            for (int c = 0; c < Coat.All.Count; c++)
                for (int r = 0; r < states.Length; r++)
                {
                    dc.DrawRectangle(new SolidColorBrush(r % 2 == 0 ? Color.FromRgb(16, 16, 18) : Color.FromRgb(200, 212, 222)), null, new Rect(c * w, r * h, w, h));
                    CatPainter.Coat = Coat.All[c];
                    var cat = new Cat(7);
                    cat.PoseForPicture(states[r]);
                    dc.PushTransform(new TranslateTransform(c * w + w / 2.0 + 8, r * h + 165));
                    dc.PushTransform(new ScaleTransform(1.3, 1.3));
                    CatPainter.Draw(dc, cat, 1);
                    dc.Pop(); dc.Pop();
                }
        }
        CatPainter.Coat = Coat.All[0];
        Save(v, Coat.All.Count * w, states.Length * h, file);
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
        var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
        app.DispatcherUnhandledException += (_, e) => { Expect(e.Exception.ToString(), false); e.Handled = true; app.Shutdown(); };
        app.Startup += async (_, _) =>
        {
            var settings = Settings.Load(file);
            var cat = new Cat(1);
            using var icons = new DesktopIcons();
            var sounds = new Sounds { Volume = 0 };
            var window = new CatWindow(cat) { Icons = icons, Sounds = sounds };
            var auto = new Autostart(key);
            int recoloured = 0;
            bool exited = false;
            window.HasBall = settings.Ball;
            window.SetBowl(settings.Bowl, null);
            window.SetBox(settings.Box, null);
            using var menu = TrayMenu.Build(window, icons, sounds, settings, auto, () => recoloured++, () => exited = true);
            System.Windows.Forms.ToolStripMenuItem Item(string text) =>
                menu.Items.OfType<System.Windows.Forms.ToolStripMenuItem>().First(q => q.Text == text);
            void Pick(string parent, string child) => Item(parent).DropDownItems.OfType<System.Windows.Forms.ToolStripMenuItem>().First(q => q.Text == child).PerformClick();

            foreach (var c in Coat.All) { Pick("Окрас", c.Name); Expect("coat " + c.Id, CatPainter.Coat == c && Settings.Load(file).Coat == c.Id); }
            Expect("tray icon follows the coat", recoloured == Coat.All.Count);
            Pick("Размер", "Большая");
            Expect("size", window.Size == 1.9 && Settings.Load(file).Size == 1.9);
            Pick("Звук", "Выключен");
            Expect("sound off", sounds.Volume == 0 && Settings.Load(file).Volume == 0);
            Item("Охотиться на курсор").PerformClick();
            Expect("hunt off", !cat.HuntCursor && !Settings.Load(file).HuntCursor);
            Item("Запрыгивать на окна").PerformClick();
            Expect("windows off", !window.ClimbWindows && !Settings.Load(file).ClimbWindows);
            Item("Играть с иконками").PerformClick();
            Expect("icons off", !icons.Enabled && !Settings.Load(file).PlayWithIcons);
            Item("Миска").PerformClick();
            Expect("bowl off is saved", !Settings.Load(file).Bowl);
            Item("Коробка").PerformClick();
            Expect("box off is saved", !Settings.Load(file).Box && cat.Box is null);
            Item("Клубок").PerformClick();
            Expect("ball off is saved", !Settings.Load(file).Ball);
            Item("Клубок").PerformClick();
            Expect("ball on", window.HasBall && Settings.Load(file).Ball);
            Item("Покормить").PerformClick();
            Expect("feeding brings the bowl", cat.Bowl is { Food: 1 } && Settings.Load(file).Bowl);
            Item("Запускать вместе с Windows").PerformClick();
            Expect("autostart on", new Autostart(key).Enabled);
            Item("Запускать вместе с Windows").PerformClick();
            Expect("autostart off", !new Autostart(key).Enabled);
            Item("Спрятать").PerformClick();
            Expect("hide", window.HiddenByUser);
            Item("Выход").PerformClick();
            Expect("exit", exited);
            File.WriteAllText(file, "{broken");
            Expect("broken settings fall back to defaults", Settings.Load(file).Size == 1.3);

            string dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "DesktopCat", "sounds-v1");
            foreach (string name in new[] { "meow", "ask", "chirp", "purr" })
            {
                var done = new TaskCompletionSource<bool>();
                var p = new MediaPlayer { Volume = 0 };
                p.MediaOpened += (_, _) => done.TrySetResult(true);
                p.MediaFailed += (_, _) => done.TrySetResult(false);
                p.Open(new Uri(Path.Combine(dir, name + ".wav")));
                p.Play();
                bool opened = await Task.WhenAny(done.Task, Task.Delay(5000)) == done.Task && done.Task.Result;
                await Task.Delay(300);
                Expect($"sound {name}: {(p.NaturalDuration.HasTimeSpan ? p.NaturalDuration.TimeSpan.TotalSeconds : 0):F2} s, plays", opened && p.Position > TimeSpan.Zero);
                p.Close();
            }
            app.Shutdown();
        };
        app.Run();
        Microsoft.Win32.Registry.CurrentUser.DeleteSubKeyTree(@"Software\DesktopCat", false);
        File.Delete(file);
        log.AppendLine(ok ? "OK" : "FAILED");
        File.WriteAllText(report, log.ToString());
        return ok ? 0 : 1;
    }

    static void Save(DrawingVisual v, int w, int h, string file)
    {
        var bmp = new RenderTargetBitmap(w, h, 96, 96, PixelFormats.Pbgra32);
        bmp.Render(v);
        var enc = new PngBitmapEncoder();
        enc.Frames.Add(BitmapFrame.Create(bmp));
        using var f = File.Create(file);
        enc.Save(f);
    }

    static bool Simulate(int seed, StringBuilder log, HashSet<CatState> seen)
    {
        var rnd = new Random(seed);
        var cat = new Cat(seed) { World = new Bounds(0, 2560, 0, 1392), X = 1000, Y = 300 };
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
        cat.IconHit += (id, dir) =>
        {
            hits++;
            int at = icons.FindIndex(q => q.Id == id);
            var spots = icons.Select(q => ((int)q.Left, (int)q.Top)).ToList();
            if (IconGrid.PushTarget(spots, at, dir, (75, 85), true, (0, 0, 1920, 1040)) is (int nx, int ny))
                icons[at] = icons[at] with { Left = nx, Top = ny };
        };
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
