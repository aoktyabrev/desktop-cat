using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Windows;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using Forms = System.Windows.Forms;

namespace DesktopCat;

/// <summary>Small transparent topmost window that travels with the cat.
/// Fully transparent pixels let clicks through to whatever is below.</summary>
public sealed class CatWindow : Window
{
    // Window size and the ground point inside it, model units
    const double ModelW = 320, ModelH = 262, OriginX = 160, OriginY = 205;

    sealed class View : FrameworkElement
    {
        public required Cat Cat;
        public double Size, OffsetX, OffsetY;

        protected override void OnRender(DrawingContext dc)
        {
            dc.PushTransform(new TranslateTransform(OriginX * Size + OffsetX, OriginY * Size + OffsetY));
            dc.PushTransform(new ScaleTransform(Size, Size));
            CatPainter.Draw(dc, Cat, VisualTreeHelper.GetDpi(this).PixelsPerDip);
            dc.Pop();
            dc.Pop();
        }
    }

    public Cat Cat { get; }
    public event Action? MenuRequested;

    readonly View _view;
    readonly Stopwatch _clock = Stopwatch.StartNew();
    FrameClock? _frames;
    IntPtr _hwnd;
    double _last, _nextWorldCheck, _nextLedgeCheck, _ridingUntil;
    Native.RECT _supportFrame;
    bool _clickThrough, _covered, _hiddenByUser, _pressed;
    Native.POINT _pressPoint;

    public CatWindow(Cat cat)
    {
        Cat = cat;
        Title = "Кошка";
        WindowStyle = WindowStyle.None;
        AllowsTransparency = true;
        Background = Brushes.Transparent;
        ResizeMode = ResizeMode.NoResize;
        ShowInTaskbar = false;
        ShowActivated = false;
        Topmost = true;
        Content = _view = new View { Cat = cat };
        SetSize(1.3);

        SourceInitialized += (_, _) =>
        {
            _hwnd = new WindowInteropHelper(this).Handle;
            Native.MakeOverlay(_hwnd);
            RefreshWorld();
            Cat.X = (Cat.World.Left + Cat.World.Right) / 2;
            Cat.Y = Cat.World.Top + (Cat.World.Floor - Cat.World.Top) * 0.6;   // drops in from above
            Place();
            _frames = new FrameClock(Tick);
        };
        Closed += (_, _) => _frames?.Dispose();
    }

    public double Size => _view.Size;

    public void SetSize(double size)
    {
        _view.Size = size;
        Width = ModelW * size;
        Height = ModelH * size;
    }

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
            if (!value) { Cat.Ball = null; _ballWindow!.Close(); _ballWindow = null; return; }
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
        if (!on) { Cat.Bowl = null; _bowlWindow!.Close(); _bowlWindow = null; return; }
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
        if (!on) { Cat.Box = null; _boxWindow!.Close(); _boxWindow = null; return; }
        var box = new CardBox { World = Cat.World, Scale = Cat.Scale, X = x ?? Cat.World.Left + 330 * Cat.Scale, Y = Cat.World.Floor - 1 };
        Cat.Box = box;
        _boxWindow = new ToyWindow(box, "Коробка", ToyPainter.BoxBox, ToyPainter.BoxOrigin,
            dc => { ToyPainter.DrawBoxBack(dc); ToyPainter.DrawBoxFront(dc); }, click: () => { });
        _boxWindow.Place(Size, 0);
        ShowToys();
    }

    void ShowToys()
    {
        var v = _hiddenByUser || _covered ? Visibility.Hidden : Visibility.Visible;
        if (_hwnd == IntPtr.Zero) return;
        foreach (var w in new[] { _ballWindow, _bowlWindow })
            if (w is not null && w.Visibility != v) w.Visibility = v;
        // With the cat inside, the box is a part of the cat's picture
        var b = Cat.State == CatState.Box ? Visibility.Hidden : v;
        if (_boxWindow is not null && _boxWindow.Visibility != b) _boxWindow.Visibility = b;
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
        if (_boxWindow is not null && (Cat.State == CatState.Box) == _boxWindow.IsVisible) ShowToys();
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
            if (_clickThrough != Cat.IgnoresMouse)
            {
                _clickThrough = Cat.IgnoresMouse;
                Native.SetClickThrough(_hwnd, _clickThrough);
            }
            Place();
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
        var v = _hiddenByUser || _covered ? Visibility.Hidden : Visibility.Visible;
        if (_hwnd != IntPtr.Zero && Visibility != v) Visibility = v;
        ShowToys();
    }

    void Place()
    {
        double dpi = VisualTreeHelper.GetDpi(this).DpiScaleX;
        Cat.Scale = Size * dpi;
        double left = Cat.X - OriginX * Cat.Scale, top = Cat.Y - OriginY * Cat.Scale;
        int ix = (int)Math.Floor(left), iy = (int)Math.Floor(top);
        _view.OffsetX = (left - ix) / dpi;   // keeps slow walking smooth between whole pixels
        _view.OffsetY = (top - iy) / dpi;
        Native.Move(_hwnd, ix, iy);
        _view.InvalidateVisual();
    }

    // ---------------------------------------------------------------- mouse

    protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
    {
        Native.GetCursorPos(out _pressPoint);
        _pressed = CaptureMouse();
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        if (!_pressed || Cat.State == CatState.Dragged) return;
        Native.GetCursorPos(out var c);
        if (Math.Abs(c.X - _pressPoint.X) + Math.Abs(c.Y - _pressPoint.Y) > 6) Cat.BeginDrag();
    }

    protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e)
    {
        if (!_pressed) return;
        bool click = Cat.State != CatState.Dragged;
        ReleaseMouseCapture();
        if (click) Cat.Poke();
    }

    protected override void OnLostMouseCapture(MouseEventArgs e)
    {
        _pressed = false;
        Cat.EndDrag();
    }

    protected override void OnMouseRightButtonUp(MouseButtonEventArgs e) => MenuRequested?.Invoke();
}
