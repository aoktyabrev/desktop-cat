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
        DrawPoses(Path.Combine(dir, "poses.png"));
        DrawIconScenes(Path.Combine(dir, "icons.png"));
        DrawCoats(Path.Combine(dir, "coats.png"));
        Sounds.Generate(Path.Combine(dir, "sounds"));
        var log = new StringBuilder();
        bool ok = true;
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
        // Rare states depend on luck in a single run, but all runs together must cover everything
        var missing = Enum.GetValues<CatState>().Where(s => parts.All(q => !q.Seen.Contains(s))).ToList();
        if (missing.Count > 0) { ok = false; log.AppendLine("never happened: " + string.Join(", ", missing)); }
        log.AppendLine(ok ? "OK" : "FAILED");
        File.WriteAllText(Path.Combine(dir, "report.txt"), log.ToString());
        return ok ? 0 : 1;
    }

    static void DrawPoses(string file)
    {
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
        int hits = 0;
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

            cat.Step(dt, cx, cy);
            if (cat.Support > 0) onWindows += dt;
            if (cat.Support < 0) onIcons += dt;
            if (cat.Support != 0 && before == 0) landings++;
            if (before == 2 && cat.Support != 2 && ledges.All(q => q.Id != 2)) lost++;
            before = cat.Support;
            bool floating = cat.State is not (CatState.Air or CatState.Dragged) && (cat.Support == 0
                ? Math.Abs(cat.Y - cat.World.Floor) > 0.01
                : !ledges.Any(q => q.Id == cat.Support && Math.Abs(q.Top - cat.Y) < 0.01));
            time[cat.State] = time.GetValueOrDefault(cat.State) + dt;

            bool bad = floating || !double.IsFinite(cat.X + cat.Y) || cat.Pose.V.Any(q => !double.IsFinite(q))
                || (cat.State != CatState.Dragged && (cat.Y > cat.World.Floor + 0.01 || cat.X < 0 || cat.X > cat.World.Right))
                || cat.Particles.Count > 30;
            if (!bad) continue;
            log.AppendLine($"seed {seed}: bad state {cat.State} at {i * dt:F1}s x={cat.X} y={cat.Y}");
            return false;
        }
        double total = time.Values.Sum();
        log.AppendLine($"seed {seed}: on windows {onWindows / total:P0}, on icons {onIcons / total:P0}, icon hits {hits}, landed {landings}, window closed underfoot {lost}; " + string.Join(", ",
            time.OrderByDescending(q => q.Value).Select(q => $"{q.Key} {q.Value / total:P1}")));
        seen.UnionWith(time.Keys);
        return landings > 0 && lost > 0 && hits > 0 && onIcons > 0;
    }
}
