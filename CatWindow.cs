using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Windows;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using Forms = System.Windows.Forms;

namespace DesktopCat;

/// <summary>Small transparent topmost window that travels with the cat.
/// Fully transparent pixels let clicks through to whatever is below.</summary>
public sealed class CatWindow : Window
{
    // Window size and the ground point inside it, model units
    const double ModelW = 320, ModelH = 240, OriginX = 160, OriginY = 205;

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
    readonly DispatcherTimer _slowTimer = new(DispatcherPriority.Render);
    IntPtr _hwnd;
    double _last, _nextWorldCheck, _nextLedgeCheck, _ridingUntil;
    Native.RECT _supportFrame;
    bool _clickThrough, _smooth, _covered, _hiddenByUser, _pressed;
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

        _slowTimer.Tick += (_, _) => Tick();
        SourceInitialized += (_, _) =>
        {
            _hwnd = new WindowInteropHelper(this).Handle;
            Native.MakeOverlay(_hwnd);
            RefreshWorld();
            Cat.X = (Cat.World.Left + Cat.World.Right) / 2;
            Cat.Y = Cat.World.Top + (Cat.World.Floor - Cat.World.Top) * 0.6;   // drops in from above
            Place();
            SetSmooth(true);
        };
        Closed += (_, _) => { SetSmooth(false); _slowTimer.Stop(); };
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

    public bool HiddenByUser
    {
        get => _hiddenByUser;
        set { _hiddenByUser = value; UpdateVisibility(); }
    }

    // ---------------------------------------------------------------- frame loop

    /// <summary>Every monitor frame while something moves; a slow timer while the cat is calm or hidden.</summary>
    void SetSmooth(bool on)
    {
        if (_smooth == on) return;
        _smooth = on;
        if (on) { _slowTimer.Stop(); CompositionTarget.Rendering += OnRendering; }
        else { CompositionTarget.Rendering -= OnRendering; _slowTimer.Start(); }
    }

    void OnRendering(object? sender, EventArgs e) => Tick();

    void Tick()
    {
        double now = _clock.Elapsed.TotalSeconds, dt = now - _last;
        if (dt < 1.0 / 75) return;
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
            if (_clickThrough != Cat.IgnoresMouse)
            {
                _clickThrough = Cat.IgnoresMouse;
                Native.SetClickThrough(_hwnd, _clickThrough);
            }
            Place();
        }
        Sounds?.UpdatePurr(visible && Cat.Purring, Math.Min(dt, 0.5));
        _slowTimer.Interval = TimeSpan.FromMilliseconds(!visible ? 500 : Cat.State == CatState.Sleep ? 60 : 33);
        SetSmooth(visible && (!Cat.IsCalm || now < _ridingUntil));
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
        _covered = Native.IsFullscreenOn(screen.Bounds);
        UpdateVisibility();
    }

    void UpdateVisibility()
    {
        var v = _hiddenByUser || _covered ? Visibility.Hidden : Visibility.Visible;
        if (_hwnd != IntPtr.Zero && Visibility != v) Visibility = v;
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
