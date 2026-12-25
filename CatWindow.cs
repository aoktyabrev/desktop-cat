using System;
using System.Collections.Generic;
using System.Diagnostics;
using Forms = System.Windows.Forms;

namespace DesktopCat;

/// <summary>Small transparent window that travels with the cat.</summary>
public sealed class CatWindow : Overlay
{
    // Window size and the ground point inside it, model units
    const double ModelW = 320, ModelH = 262, OriginX = 160, OriginY = 205;

    public Cat Cat { get; }
    public event Action? MenuRequested;

    readonly Stopwatch _clock = Stopwatch.StartNew();
    FrameClock? _frames;
    double _last, _nextWorldCheck, _nextLedgeCheck, _ridingUntil;
    Native.RECT _supportFrame;
    bool _started, _covered, _hiddenByUser;
    Native.POINT _pressPoint;

    public CatWindow(Cat cat) : base("Кошка") => Cat = cat;

    /// <summary>The cat drops in from above and begins to live.</summary>
    public void Start()
    {
        _started = true;
        RefreshWorld();
        Cat.X = (Cat.World.Left + Cat.World.Right) / 2;
        Cat.Y = Cat.World.Top + (Cat.World.Floor - Cat.World.Top) * 0.6;
        Place();
        UpdateVisibility();
        _frames = new FrameClock(Tick);
    }

    public override void Dispose()
    {
        _frames?.Dispose();
        foreach (var w in new[] { _ballWindow, _bowlWindow, _boxWindow }) w?.Dispose();
        base.Dispose();
    }

    public double Size { get; private set; } = 1.3;
    public void SetSize(double size) => Size = size;

    public bool ClimbWindows { get; set; } = true;
    public DesktopIcons? Icons { get; set; }
    public Sounds? Sounds { get; set; }

    // ---------------------------------------------------------------- things

    ToyWindow? _ballWindow, _bowlWindow, _boxWindow;
    long _ballSupportSeen;
    Native.RECT _ballFrame;

    public bool HasBall
    {
        get => Cat.Ball is not null;
        set
        {
            if (value == HasBall) return;
            if (!value) { Cat.Ball = null; _ballWindow!.Dispose(); _ballWindow = null; return; }
            var ball = new Ball { World = Cat.World, Scale = Cat.Scale, X = Cat.X + 150 * Cat.Scale, Y = Cat.World.Top + (Cat.World.Floor - Cat.World.Top) * 0.5 };
            Cat.Ball = ball;
            _ballWindow = new ToyWindow(ball, "Клубок", ToyPainter.BallBox, ToyPainter.BallOrigin, dc => ToyPainter.DrawBall(dc, ball.Angle),
                click: () => ball.Kick(0, -350 * ball.Scale));
            _ballWindow.Place(Size, ball.Angle);
            ShowToys();
        }
    }

    /// <summary>Raised when the bowl has come to rest in a new place.</summary>
    public event Action<double>? BowlMoved;

    public void SetBowl(bool on, double? x)
    {
        if (on == (Cat.Bowl is not null)) return;
        if (!on) { Cat.Bowl = null; _bowlWindow!.Dispose(); _bowlWindow = null; return; }
        var bowl = new Bowl { World = Cat.World, Scale = Cat.Scale, X = x ?? Cat.World.Right - 250 * Cat.Scale, Y = Cat.World.Floor - 1 };
        Cat.Bowl = bowl;
        _bowlWindow = new ToyWindow(bowl, "Миска", ToyPainter.BowlBox, ToyPainter.BowlOrigin, dc => ToyPainter.DrawBowl(dc, bowl.Food), click: bowl.Fill);
        _bowlWindow.Place(Size, bowl.Food);
        ShowToys();
    }

    public event Action<double>? BoxMoved;

    public void SetBox(bool on, double? x)
    {
        if (on == (Cat.Box is not null)) return;
        if (!on) { Cat.Box = null; _boxWindow!.Dispose(); _boxWindow = null; return; }
        var box = new CardBox { World = Cat.World, Scale = Cat.Scale, X = x ?? Cat.World.Left + 330 * Cat.Scale, Y = Cat.World.Floor - 1 };
        Cat.Box = box;
        _boxWindow = new ToyWindow(box, "Коробка", ToyPainter.BoxBox, ToyPainter.BoxOrigin,
            dc => { ToyPainter.DrawBoxBack(dc); ToyPainter.DrawBoxFront(dc); }, click: () => { });
        _boxWindow.Place(Size, 0);
        ShowToys();
    }

    void ShowToys()
    {
        bool v = _started && !_hiddenByUser && !_covered;
        if (_ballWindow is not null) _ballWindow.Visible = v;
        if (_bowlWindow is not null) _bowlWindow.Visible = v;
        // With the cat inside, the box is a part of the cat's picture
        if (_boxWindow is not null) _boxWindow.Visible = v && Cat.State != CatState.Box;
    }

    /// <summary>True while a thing is moving and needs every frame.</summary>
    bool StepToys(double dt)
    {
        bool moving = false;
        if (Cat.Ball is Ball ball)
        {
            ball.Step(dt, Cat.Platforms);
            _ballWindow!.Place(Size, Math.Round(ball.Angle));
            moving |= ball.Moving;
        }
        if (Cat.Bowl is Bowl bowl)
        {
            bool before = bowl.Moving;
            bowl.Step(dt, Array.Empty<Platform>());         // the bowl always stands on the floor
            _bowlWindow!.Place(Size, Math.Round(bowl.Food, 2));
            moving |= bowl.Moving;
            if (before && !bowl.Moving) BowlMoved?.Invoke(bowl.X);
        }
        if (Cat.Box is CardBox box)
        {
            bool before = box.Moving;
            box.Step(dt, Array.Empty<Platform>());
            _boxWindow!.Place(Size, 0);
            moving |= box.Moving;
            if (before && !box.Moving) BoxMoved?.Invoke(box.X);
        }
        return moving;
    }

    static Bounds AreaAt(double x, double y)
    {
        var a = Forms.Screen.FromPoint(new System.Drawing.Point((int)x, (int)y - 5)).WorkingArea;
        return new Bounds(a.Left, a.Right, a.Top, a.Bottom);
    }

    public bool HiddenByUser
    {
        get => _hiddenByUser;
        set { _hiddenByUser = value; UpdateVisibility(); }
    }

    // ---------------------------------------------------------------- frame loop

    /// <summary>60 times a second while something moves, less often while the cat is calm or hidden.</summary>
    void Tick()
    {
        double now = _clock.Elapsed.TotalSeconds, dt = now - _last;
        if (dt < 0.004) return;
        _last = now;

        if (now > _nextWorldCheck)
        {
            _nextWorldCheck = now + 0.5;
            RefreshWorld();
        }
        bool visible = !_hiddenByUser && !_covered;
        if (visible)
        {
            UpdateLedges(now);
            Native.GetCursorPos(out var c);
            Cat.Step(Math.Min(dt, Cat.IsCalm ? 0.1 : 0.05), c.X, c.Y);
            if (StepToys(Math.Min(dt, 0.05))) _ridingUntil = now + 0.2;
            SetSolid(!Cat.IgnoresMouse && CatPainter.Touches(Cat, new Point((c.X - Cat.X) / Cat.Scale, (c.Y - Cat.Y) / Cat.Scale)));
            foreach (var w in new[] { _ballWindow, _bowlWindow, _boxWindow }) w?.Feel(c.X, c.Y);
            Place();
            ShowToys();              // after the cat's own picture, so that the box never blinks
        }
        Sounds?.UpdatePurr(visible && Cat.Purring, Math.Min(dt, 0.5));
        _frames!.Interval = !visible ? 500 : Cat.IsFast || now < _ridingUntil ? 16
            : !Cat.IsCalm ? 22 : Cat.State == CatState.Sleep ? 66 : 33;
    }

    /// <summary>The window under the cat is followed every frame; all windows are rescanned
    /// a few times a second, or more often in flight.</summary>
    void UpdateLedges(double now)
    {
        bool rescan = now > _nextLedgeCheck;
        if (Cat.Support > 0 && Native.TryGetFrame((IntPtr)Cat.Support, out var r) && !r.Equals(_supportFrame))
        {
            _supportFrame = r;
            _ridingUntil = now + 0.5;
            rescan = true;
        }
        if (Cat.Ball is { Support: > 0 } ball && Native.TryGetFrame((IntPtr)ball.Support, out var f2) && (ball.Support != _ballSupportSeen || !f2.Equals(_ballFrame)))
        {
            _ballSupportSeen = ball.Support;
            _ballFrame = f2;
            _ridingUntil = now + 0.5;
            rescan = true;
        }
        if (!rescan) return;
        _nextLedgeCheck = now + (Cat.State == CatState.Air ? 0.05 : Cat.IsCalm ? 0.4 : 0.2);
        var windows = new List<Ledges.Win>();
        foreach (var (h, f) in Native.AppWindows()) windows.Add(new(h, f.Left, f.Top, f.Right, f.Bottom));

        var icons = Icons is { Enabled: true } ? Ledges.VisibleIcons(Icons.Icons, windows) : new List<DesktopIcon>();
        var solid = new List<Ledges.Win>(windows);
        solid.AddRange(Ledges.IconRows(icons));      // icons lie below all windows
        var ledges = Ledges.Find(solid, Cat.World, headroom: 100 * Cat.Scale, minWidth: 110 * Cat.Scale);
        if (!ClimbWindows) ledges.RemoveAll(q => q.Id > 0);
        Cat.Platforms = ledges;
        Cat.Icons = icons;
    }

    void RefreshWorld()
    {
        var screen = Forms.Screen.FromPoint(new System.Drawing.Point((int)Cat.X, (int)Cat.Y - 5));
        var a = screen.WorkingArea;
        Cat.World = new Bounds(a.Left, a.Right, a.Top, a.Bottom);
        foreach (var thing in new Thing?[] { Cat.Ball, Cat.Bowl, Cat.Box })
            if (thing is not null) thing.World = AreaAt(thing.X, thing.Y);
        var time = DateTime.Now.TimeOfDay;
        Cat.Hour = time.TotalHours;
        Cat.UserAway = Native.IdleSeconds() > 300;
        _covered = Native.IsFullscreenOn(screen.Bounds);
        UpdateVisibility();
    }

    void UpdateVisibility()
    {
        Visible = _started && !_hiddenByUser && !_covered;
        ShowToys();
    }

    void Place()
    {
        double k = Cat.Scale = Size * Dpi;
        double left = Cat.X - OriginX * k, top = Cat.Y - OriginY * k;
        int ix = (int)Math.Floor(left), iy = (int)Math.Floor(top);
        Present(ix, iy, (int)Math.Ceiling(ModelW * k) + 1, (int)Math.Ceiling(ModelH * k) + 1, dc =>
        {
            dc.PushTranslate(Cat.X - ix, Cat.Y - iy);      // keeps slow walking smooth between whole pixels
            dc.PushScale(k, k);
            CatPainter.Draw(dc, Cat);
            dc.Pop();
            dc.Pop();
        });
    }

    // ---------------------------------------------------------------- mouse

    protected override void MouseDown() => Native.GetCursorPos(out _pressPoint);

    protected override void MouseMove()
    {
        if (Cat.State == CatState.Dragged) return;
        Native.GetCursorPos(out var c);
        if (Math.Abs(c.X - _pressPoint.X) + Math.Abs(c.Y - _pressPoint.Y) > 6) Cat.BeginDrag();
    }

    protected override void MouseUp(bool released)
    {
        if (Cat.State == CatState.Dragged) Cat.EndDrag();
        else if (released) Cat.Poke();
    }

    protected override void RightClick() => MenuRequested?.Invoke();
}
