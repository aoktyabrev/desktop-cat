using System;
using System.Drawing;
using System.IO;
using System.Threading;
using Forms = System.Windows.Forms;

namespace DesktopCat;

static class Program
{
    [STAThread]
    static int Main(string[] args)
    {
        Forms.Application.SetUnhandledExceptionMode(Forms.UnhandledExceptionMode.ThrowException);
        Forms.Application.EnableVisualStyles();

        if (args.Length == 2 && args[0] == "--check") return DevCheck.Run(args[1]);

        if (args.Length == 3 && args[0] == "--bench-window") return DevCheck.BenchWindow(args[1], args[2]);
        if (args.Length == 2 && args[0] == "--bench") return DevCheck.Bench(args[1]);
        if (args.Length == 2 && args[0] == "--check-menu") return DevCheck.CheckMenu(args[1]);
        if (args.Length == 2 && args[0] == "--icons") return DevCheck.DumpIcons(args[1]);

        if (args.Length == 2 && args[0] == "--scenes") return DevCheck.DrawScenes(args[1]);
        if (args.Length == 2 && args[0] == "--life") return DevCheck.DrawLife(args[1]);
        if (args.Length == 2 && args[0] == "--backdrop") return DevCheck.TryBackdrop(args[1]);

        using var mutex = new Mutex(true, "DesktopCat.SingleInstance", out bool first);
        if (!first) return 0;

        var settings = Settings.Load(Settings.DefaultFile);
        var cat = settings.MakeFirst();
        if (args.Length == 1 && args[0] == "--jumpy") cat.JumpWeight = 100;   // for trying out the jumps
        using var icons = new DesktopIcons { Enabled = settings.PlayWithIcons };
        using var sounds = new Sounds { Volume = settings.Volume };
        using var home = new Household(cat) { Icons = icons, Sounds = sounds, ClimbWindows = settings.ClimbWindows, HuntCursor = settings.HuntCursor };
        home.SetSize(settings.Size);
        if (settings.SecondCat) home.AddSecond(settings.MakeSecond());

        using var tray = new Forms.NotifyIcon { Icon = CreateIcon(cat.Coat), Text = settings.Names };
        void RefreshIcon() { var old = tray.Icon; tray.Icon = CreateIcon(cat.Coat); tray.Text = settings.Names; old?.Dispose(); }
        using var menu = TrayMenu.Build(home, icons, sounds, settings, new Autostart(), RefreshIcon, Forms.Application.Exit);
        tray.ContextMenuStrip = menu;
        tray.Visible = true;
        tray.MouseClick += (_, e) =>
        {
            if (e.Button != Forms.MouseButtons.Left) return;
            home.HiddenByUser = false;
            foreach (var c in home.Cats) c.Call();
        };
        home.MenuRequested += () =>
        {
            menu.Show(Forms.Cursor.Position);
            Native.SetForegroundWindow(menu.Handle);   // otherwise it would not close on an outside click
        };
        home.Presence = new Presence(settings.LastSeen);
        home.Start();
        home.HasBall = settings.Ball;
        home.SetBowl(settings.Bowl, settings.BowlX);
        home.SetBox(settings.Box, settings.BoxX);
        (home.Scene.SeasonChoice, home.Scene.WeatherChoice, home.Scene.DayChoice) = (settings.Season, settings.Weather, settings.DayPart);
        home.Scene.Town = settings.Town;
        home.Scene.Birthday = settings.Birthday;
        home.Scene.SetSnowman(settings.Snowman, settings.SnowmanSize);
        home.Scene.SnowmanChanged += () => { (settings.Snowman, settings.SnowmanSize) = (home.Scene.SnowmanStage, Math.Round(home.Scene.SnowmanSize, 3)); settings.Save(); };
        home.HasBackdrop = settings.Backdrop;
        home.BoxMoved += x => { settings.BoxX = x; settings.Save(); };
        home.BowlMoved += x => { settings.BowlX = x; settings.Save(); };
        void Remember() { settings.Remember(home); settings.Save(); }
        using var memory = new Forms.Timer { Interval = 5 * 60 * 1000, Enabled = true };     // Windows may shut down without asking
        memory.Tick += (_, _) => Remember();
        Forms.Application.Run();
        Remember();
        tray.Visible = false;
        return 0;
    }

    /// <summary>The tray icon is the head of the first cat.</summary>
    static Icon CreateIcon(Coat coat)
    {
        var cat = new Cat(1) { Coat = coat };
        cat.PoseForPicture(CatState.Sit);
        using var canvas = new Canvas(32, 32);
        canvas.Paint(dc =>
        {
            dc.PushScale(0.68, 0.68);
            dc.PushTranslate(23.5 - 13, 30 + 69);
            CatPainter.Draw(dc, cat);
            dc.Pop();
            dc.Pop();
        });
        using var ms = new MemoryStream();
        using (var bmp = canvas.ToBitmap()) bmp.Save(ms, System.Drawing.Imaging.ImageFormat.Png);
        byte[] png = ms.ToArray();

        // An .ico container with a single PNG image keeps full colour and alpha
        using var s = new MemoryStream();
        using var w = new BinaryWriter(s);
        w.Write((short)0); w.Write((short)1); w.Write((short)1);
        w.Write((byte)32); w.Write((byte)32); w.Write((short)0);
        w.Write((short)1); w.Write((short)32);
        w.Write(png.Length); w.Write(22);
        w.Write(png);
        w.Flush();
        s.Position = 0;
        return new Icon(s);
    }
}
