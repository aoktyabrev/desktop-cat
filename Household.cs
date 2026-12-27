using System;
using System.Collections.Generic;
using System.Diagnostics;
using Forms = System.Windows.Forms;

namespace DesktopCat;

/// <summary>Everything that lives on the desktop: one or two cats, their things and the common clock.</summary>
public sealed class Household : IDisposable
{
    const double SecondVoice = 1.17;        // the second cat speaks a little higher

    readonly Stopwatch _clock = Stopwatch.StartNew();
    readonly List<CatWindow> _cats = new();
    readonly Dictionary<long, Native.RECT> _supportFrames = new();
    FrameClock? _frames;
    double _last, _nextWorldCheck, _nextLedgeCheck, _ridingUntil;
    bool _started, _hiddenByUser;

    public Household(Cat first) => Add(first, "Кошка", 1);

    public event Action? MenuRequested;

    /// <summary>When the user was seen last; set before Start.</summary>
    public Presence Presence { get; set; } = new(null);

    public IEnumerable<Cat> Cats => _cats.ConvertAll(q => q.Cat);
    public Cat First => _cats[0].Cat;
    public Cat? Second => _cats.Count > 1 ? _cats[1].Cat : null;

    CatWindow Add(Cat cat, string title, double voice)
    {
        var w = new CatWindow(cat, title);
        cat.Sounded += s => Sounds?.Play(s, voice);
        cat.IconHit += id => { if (id == Cat.PreyId) Scene.Caught(); else if (id == Cat.SnowballId) Scene.BallCaught(); };
        w.MenuRequested += () => MenuRequested?.Invoke();
        _cats.Add(w);
        return w;
    }

    public void AddSecond(Cat cat)
    {
        if (Second is not null) return;
        (cat.World, cat.Scale, cat.HuntCursor, cat.JumpWeight) = (First.World, First.Scale, HuntCursor, First.JumpWeight);
        var w = Add(cat, "Вторая кошка", SecondVoice);
        cat.Befriend(First);
        Share();
        if (_started) DropIn(w, First.X + (First.X - First.World.Left > 400 * First.Scale ? -220 : 220) * First.Scale);
    }

    public void RemoveSecond()
    {
        if (Second is not Cat cat) return;
        cat.Part();
        cat.LetGo();
        _cats[1].Dispose();
        _cats.RemoveAt(1);
        if (_started) ShowToys();           // it might have been sitting in the box
    }

    /// <summary>The cats drop in from above and begin to live.</summary>
    public void Start()
    {
        _started = true;
        RefreshWorld();
        double middle = (First.World.Left + First.World.Right) / 2;
        for (int i = 0; i < _cats.Count; i++) DropIn(_cats[i], middle - i * 220 * First.Scale);
        _frames = new FrameClock(Tick);
    }

    void DropIn(CatWindow w, double x)
    {
        w.Cat.X = x;
        w.Cat.Y = w.Cat.World.Top + (w.Cat.World.Floor - w.Cat.World.Top) * 0.6;
        w.Place(Size);
        UpdateVisibility();
    }

    public void Dispose()
    {
        _frames?.Dispose();
        _backdrop?.Dispose();
        Weather.Dispose();
        foreach (var w in new[] { _ballWindow, _bowlWindow, _boxWindow }) w?.Dispose();
        foreach (var w in _cats) w.Dispose();
    }

    public double Size { get; private set; } = 1.3;
    public void SetSize(double size) => Size = size;

    public bool ClimbWindows { get; set; } = true;
    public DesktopIcons? Icons { get; set; }
    public Sounds? Sounds { get; set; }
    public bool HuntCursor
    {
        get => First.HuntCursor;
        set { foreach (var w in _cats) w.Cat.HuntCursor = value; }
    }

    // ---------------------------------------------------------------- things

    Ball? _ball;
    Bowl? _bowl;
    CardBox? _box;
    ToyWindow? _ballWindow, _bowlWindow, _boxWindow;
    bool _ballCovered, _bowlCovered, _boxCovered;

    /// <summary>Food in the bowl for everyone.</summary>
    public void Feed()
    {
        _bowl?.Fill();
        foreach (var w in _cats) w.Cat.OfferFood();
    }

    public bool HasBall
    {
        get => _ball is not null;
        set
        {
            if (value == HasBall) return;
            if (!value) { _ball = null; Share(); _ballWindow!.Dispose(); _ballWindow = null; return; }
            var ball = new Ball { World = First.World, Scale = First.Scale, X = First.X + 150 * First.Scale, Y = First.World.Top + (First.World.Floor - First.World.Top) * 0.5 };
            _ball = ball;
            Share();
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
        if (on == (_bowl is not null)) return;
        if (!on) { _bowl = null; Share(); _bowlWindow!.Dispose(); _bowlWindow = null; return; }
        var bowl = new Bowl { World = First.World, Scale = First.Scale, X = x ?? First.World.Right - 250 * First.Scale, Y = First.World.Floor - 1 };
        _bowl = bowl;
        Share();
        _bowlWindow = new ToyWindow(bowl, "Миска", ToyPainter.BowlBox, ToyPainter.BowlOrigin, dc => ToyPainter.DrawBowl(dc, bowl.Food), click: bowl.Fill);
        _bowlWindow.Place(Size, bowl.Food);
        ShowToys();
    }

    public event Action<double>? BoxMoved;

    public void SetBox(bool on, double? x)
    {
        if (on == (_box is not null)) return;
        if (!on) { _box = null; Share(); _boxWindow!.Dispose(); _boxWindow = null; return; }
        var box = new CardBox { World = First.World, Scale = First.Scale, X = x ?? First.World.Left + 330 * First.Scale, Y = First.World.Floor - 1 };
        _box = box;
        Share();
        _boxWindow = new ToyWindow(box, "Коробка", ToyPainter.BoxBox, ToyPainter.BoxOrigin,
            dc => { ToyPainter.DrawBoxBack(dc); ToyPainter.DrawBoxFront(dc); }, click: () => { });
        _boxWindow.Place(Size, 0);
        ShowToys();
    }

    /// <summary>All cats see the same things.</summary>
    void Share()
    {
        foreach (var w in _cats) (w.Cat.Ball, w.Cat.Bowl, w.Cat.Box) = (_ball, _bowl, _box);
    }

    void ShowToys()
    {
        bool v = _started && !_hiddenByUser;
        if (_ballWindow is not null) _ballWindow.Visible = v && !_ballCovered;
        if (_bowlWindow is not null) _bowlWindow.Visible = v && !_bowlCovered;
        // With a cat inside, the box is a part of the cat's picture
        if (_boxWindow is not null) _boxWindow.Visible = v && !_boxCovered && _cats.TrueForAll(q => q.Cat.State != CatState.Box);
    }

    /// <summary>True while a thing is moving and needs every frame.</summary>
    bool StepToys(double dt)
    {
        bool moving = false;
        if (_ball is Ball ball)
        {
            ball.Step(dt, (_cats.Find(q => q.Cat.World == ball.World) ?? _cats[0]).Cat.Platforms);
            _ballWindow!.Place(Size, Math.Round(ball.Angle));
            moving |= ball.Moving;
        }
        if (_bowl is Bowl bowl)
        {
            bool before = bowl.Moving;
            bowl.Step(dt, Array.Empty<Platform>());         // the bowl always stands on the floor
            _bowlWindow!.Place(Size, Math.Round(bowl.Food, 2));
            moving |= bowl.Moving;
            if (before && !bowl.Moving) BowlMoved?.Invoke(bowl.X);
        }
        if (_box is CardBox box)
        {
            bool before = box.Moving;
            box.Step(dt, Array.Empty<Platform>());
            _boxWindow!.Place(Size, 0);
            moving |= box.Moving;
            if (before && !box.Moving) BoxMoved?.Invoke(box.X);
        }
        return moving;
    }

    // ---------------------------------------------------------------- living wallpaper

    /// <summary>The world in the wallpaper; it lives only while the wallpaper is on.</summary>
    public Scene Scene { get; } = new();
    public RealWeather Weather { get; } = new();
    Backdrop? _backdrop;
    bool _backdropCovered;
    double _lastScene, _nextScene;
    List<Ledges.Win> _windows = new();

    public bool HasBackdrop
    {
        get => _backdrop is not null;
        set
        {
            if (value == HasBackdrop) return;
            if (value) { _backdrop = new Backdrop(Scene); _backdropCovered = false; _backdrop.Attach(); return; }
            _backdrop!.Dispose();
            _backdrop = null;
            _nextLedgeCheck = 0;            // the branches are gone at once
            ShareScene();
        }
    }

    bool SeesDesktop(double x, double y) => !_windows.Exists(w => x > w.Left && x < w.Right && y > w.Top && y < w.Bottom);

    /// <summary>What the cats notice in the wallpaper, unless a window hides it.</summary>
    void ShareScene()
    {
        bool on = _backdrop is { Alive: true } && !_backdropCovered;
        foreach (var w in _cats)
        {
            bool inScene = _backdrop is not null && w.Cat.World == AreaOfScene;
            if (on && inScene) { Scene.Tell(w.Cat, SeesDesktop); continue; }
            double? house = inScene ? Scene.PlaceX(Scene.DoorX) : null;
            Scene.Forget(w.Cat);
            w.Cat.HouseX = house;           // behind a window the house still stands, and a cat may be asleep in it
        }
    }

    Bounds AreaOfScene;
    bool _mouseWas, _clickBegan;
    Native.POINT _pressed;
    double _pressedAt;

    /// <summary>A short click on the bare desktop goes to the wallpaper as well. The mouse is only looked at:
    /// the desktop gets the click as usual.</summary>
    void WatchClicks(double now, Native.POINT c)
    {
        bool down = _backdrop is { Alive: true } && !_backdropCovered && Native.MouseDown;
        if (down == _mouseWas) return;
        _mouseWas = down;
        if (down)
        {
            _clickBegan = Native.IsDesktopAt(c) && (Icons is null || !System.Linq.Enumerable.Any(Icons.Icons,
                i => Math.Abs(c.X - i.CenterX) < i.Size && c.Y > i.Top - 6 && c.Y < i.Top + i.Size * 1.9));
            (_pressed, _pressedAt) = (c, now);
        }
        else if (_clickBegan && now - _pressedAt < 0.5 && Math.Abs(c.X - _pressed.X) + Math.Abs(c.Y - _pressed.Y) < 8)
            Scene.Click(c.X, c.Y, _cats.FindAll(q => q.Visible).ConvertAll(q => q.Cat));
    }

    /// <summary>In front of the wallpaper the cats and their things are lit by its sky and fire and cast shadows;
    /// on a window they look as usual.</summary>
    void LightEverything(double dt)
    {
        bool on = _backdrop is { Alive: true } && !_backdropCovered;
        double k = Math.Min(1, dt * 5);
        (Brush Light, double Shadow) At(double x, double y, Bounds world, bool stands, double shadow)
        {
            bool here = on && world == AreaOfScene && SeesDesktop(x, y - 25);
            double dark = shadow + ((here && stands ? Scene.ShadowDepth : 0) - shadow) * k;
            return (here ? Scene.LightAt(x, y) : Canvas.White, dark < 0.02 ? 0 : Math.Round(dark, 2));
        }
        foreach (var w in _cats)
            (w.Light, w.Shadow) = At(w.Cat.X, w.Cat.Y, w.Cat.World, w.Cat.State is not (CatState.Air or CatState.Dragged), w.Shadow);
        foreach (var w in new[] { _ballWindow, _bowlWindow, _boxWindow })
            if (w is not null) (w.Light, w.Shadow) = At(w.Thing.X, w.Thing.Y, w.Thing.World, w.Thing.Resting && !w.Thing.Held, w.Shadow);
    }

    /// <summary>About 30 pictures a second while the desktop is seen, none while windows cover it.
    /// Returns the wanted interval in milliseconds.</summary>
    int StepScene(double now)
    {
        if (_backdrop is null || _backdropCovered) return 500;
        if (now < _nextScene) return 33;
        double dt = Math.Min(now - _lastScene, 0.1);
        _lastScene = now;
        _nextScene = now + 0.027;
        if (Scene.WeatherChoice == DesktopCat.Weather.Real) Weather.Refresh(Scene.Town);
        Scene.Report = Weather.For(Scene.Town);
        Scene.AtHome = _cats.FindAll(q => q.Cat.State == CatState.Home && !_hiddenByUser).ConvertAll(q => q.Cat);
        Scene.Step(dt, DateTime.Now, _cats.FindAll(q => q.Visible).ConvertAll(q => q.Cat));
        ShareScene();
        if (_backdrop.Alive) _backdrop.Paint();
        return 33;
    }

    void RefreshBackdrop()
    {
        if (_backdrop is null || Forms.Screen.PrimaryScreen is not { } screen) return;
        _backdrop.Attach();                 // also after a restart of Explorer or a new resolution
        var a = screen.WorkingArea;
        AreaOfScene = new Bounds(a.Left, a.Right, a.Top, a.Bottom);
        _backdropCovered = Native.IsFullscreenOn(screen.Bounds)
            || Native.AppWindows().Exists(w => w.Frame.Left <= a.Left && w.Frame.Top <= a.Top && w.Frame.Right >= a.Right && w.Frame.Bottom >= a.Bottom);
        if (_backdropCovered) ShareScene();
    }

    static Bounds AreaAt(double x, double y, out bool covered)
    {
        var screen = Forms.Screen.FromPoint(new System.Drawing.Point((int)x, (int)y - 5));
        var a = screen.WorkingArea;
        covered = Native.IsFullscreenOn(screen.Bounds);
        return new Bounds(a.Left, a.Right, a.Top, a.Bottom);
    }

    public bool HiddenByUser
    {
        get => _hiddenByUser;
        set { _hiddenByUser = value; UpdateVisibility(); }
    }

    // ---------------------------------------------------------------- frame loop

    /// <summary>60 times a second while something moves, less often while everyone is calm or hidden.</summary>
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
        int wait = StepScene(now);
        bool purring = false;
        if (!_hiddenByUser)
        {
            UpdateLedges(now);
            Native.GetCursorPos(out var c);
            bool toys = (_ballWindow?.Visible ?? false) || (_bowlWindow?.Visible ?? false) || (_boxWindow?.Visible ?? false);
            LightEverything(dt);
            WatchClicks(now, c);
            if (toys && StepToys(Math.Min(dt, 0.05))) wait = 16;
            foreach (var w in _cats)
            {
                if (w.Cat.State == CatState.Home)
                {
                    w.Live(now, c);
                    if (w.Cat.State == CatState.Home) { w.Visible = false; continue; }
                    w.Visible = _started && !w.Covered;
                }
                if (!w.Visible) continue;
                wait = Math.Min(wait, w.Frame(now, Size, now < _ridingUntil, c));
                purring |= w.Cat.Purring;
            }
            foreach (var w in new[] { _ballWindow, _bowlWindow, _boxWindow }) w?.Feel(c.X, c.Y);
            ShowToys();              // after the cats' own pictures, so that the box never blinks
            KeepOrder();
        }
        Sounds?.UpdatePurr(purring, Math.Min(dt, 0.5));
        _frames!.Interval = wait;
    }

    CatWindow? _above;

    /// <summary>The cat that sleeps with its head on the other one must lie above it.</summary>
    void KeepOrder()
    {
        var above = _cats.Find(q => q.Cat.LeansOnFriend);
        if (above is not null && above != _above) Native.BringToFront(above.Handle);
        _above = above;
    }

    /// <summary>The windows under the cats and the ball are followed every frame; all windows are
    /// rescanned a few times a second, or more often in flight.</summary>
    void UpdateLedges(double now)
    {
        bool rescan = now > _nextLedgeCheck;
        void Follow(long id)
        {
            if (id <= 0 || !Native.TryGetFrame((IntPtr)id, out var r) || (_supportFrames.TryGetValue(id, out var old) && old.Equals(r))) return;
            _supportFrames[id] = r;
            _ridingUntil = now + 0.5;
            rescan = true;
        }
        foreach (var w in _cats) Follow(w.Cat.Support);
        if (_ball is not null) Follow(_ball.Support);
        if (!rescan) return;
        if (_supportFrames.Count > 50) _supportFrames.Clear();
        _nextLedgeCheck = now + (_cats.Exists(q => q.Cat.State == CatState.Air) ? 0.05 : _cats.TrueForAll(q => q.Cat.IsCalm) ? 0.4 : 0.2);

        var windows = new List<Ledges.Win>();
        foreach (var (h, f) in Native.AppWindows()) windows.Add(new(h, f.Left, f.Top, f.Right, f.Bottom));
        _windows = windows;
        var icons = Icons is { Enabled: true } ? Ledges.VisibleIcons(Icons.Icons, windows) : new List<DesktopIcon>();
        var solid = new List<Ledges.Win>(windows);
        solid.AddRange(Ledges.IconRows(icons));      // icons lie below all windows
        if (_backdrop is { Alive: true }) solid.AddRange(Scene.Perches());
        foreach (var w in _cats)
        {
            var cat = w.Cat;
            if (cat != First && cat.World == First.World && cat.Scale == First.Scale) cat.Platforms = First.Platforms;
            else
            {
                var ledges = Ledges.Find(solid, cat.World, headroom: 100 * cat.Scale, minWidth: 110 * cat.Scale);
                if (!ClimbWindows) ledges.RemoveAll(q => q.Id > 0);
                cat.Platforms = ledges;
            }
            cat.Icons = icons;
        }
    }

    void RefreshWorld()
    {
        double hour = DateTime.Now.TimeOfDay.TotalHours;
        double idle = Native.IdleSeconds();
        bool away = idle > 300;
        if (Presence.Look(DateTime.UtcNow, idle) is double hours) foreach (var w in _cats) w.Cat.Welcome(hours);
        foreach (var w in _cats)
        {
            w.Cat.World = AreaAt(w.Cat.X, w.Cat.Y, out bool covered);
            w.Covered = covered;
            w.Cat.Hour = hour;
            w.Cat.UserAway = away;
            w.Cat.PartyHat = Scene.SameDay(Scene.Birthday, DateTime.Now);
        }
        if (_ball is not null) _ball.World = AreaAt(_ball.X, _ball.Y, out _ballCovered);
        if (_bowl is not null) _bowl.World = AreaAt(_bowl.X, _bowl.Y, out _bowlCovered);
        if (_box is not null) _box.World = AreaAt(_box.X, _box.Y, out _boxCovered);
        RefreshBackdrop();
        UpdateVisibility();
    }

    void UpdateVisibility()
    {
        foreach (var w in _cats) w.Visible = _started && !_hiddenByUser && !w.Covered && w.Cat.State != CatState.Home;
        ShowToys();
    }
}
