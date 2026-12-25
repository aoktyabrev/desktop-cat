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
        if (args.Length == 2 && args[0] == "--icon-move") return DevCheck.MoveOwnIcon(args[1]);
        if (args.Length == 2 && args[0] == "--icons") return DevCheck.DumpIcons(args[1]);

        using var mutex = new Mutex(true, "DesktopCat.SingleInstance", out bool first);
        if (!first) return 0;

        var settings = Settings.Load(Settings.DefaultFile);
        CatPainter.Coat = Coat.Find(settings.Coat);
        var cat = new Cat { HuntCursor = settings.HuntCursor };
        if (args.Length == 1 && args[0] == "--jumpy") cat.JumpWeight = 100;   // for trying out the jumps
        using var icons = new DesktopIcons { Enabled = settings.PlayWithIcons };
        using var sounds = new Sounds { Volume = settings.Volume };
        cat.Sounded += sounds.Play;
        using var window = new CatWindow(cat) { Icons = icons, Sounds = sounds, ClimbWindows = settings.ClimbWindows };
        window.SetSize(settings.Size);

        using var tray = new Forms.NotifyIcon { Icon = CreateIcon(), Text = "Кошка" };
        void RefreshIcon() { var old = tray.Icon; tray.Icon = CreateIcon(); old?.Dispose(); }
        using var menu = TrayMenu.Build(window, icons, sounds, settings, new Autostart(), RefreshIcon, Forms.Application.Exit);
        tray.ContextMenuStrip = menu;
        tray.Visible = true;
        tray.MouseClick += (_, e) =>
        {
            if (e.Button != Forms.MouseButtons.Left) return;
            window.HiddenByUser = false;
            cat.Call();
        };
        window.MenuRequested += () =>
        {
            menu.Show(Forms.Cursor.Position);
            Native.SetForegroundWindow(menu.Handle);   // otherwise it would not close on an outside click
        };
        window.Start();
        window.HasBall = settings.Ball;
        window.SetBowl(settings.Bowl, settings.BowlX);
        window.SetBox(settings.Box, settings.BoxX);
        window.BoxMoved += x => { settings.BoxX = x; settings.Save(); };
        window.BowlMoved += x => { settings.BowlX = x; settings.Save(); };
        Forms.Application.Run();
        tray.Visible = false;
        return 0;
    }

    /// <summary>The tray icon is the cat's own head.</summary>
    static Icon CreateIcon()
    {
        var cat = new Cat(1);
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
