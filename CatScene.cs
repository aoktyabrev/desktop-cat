using System;

namespace DesktopCat;

/// <summary>What the cat does with the living wallpaper besides the fire and the prey in the air: hunts guests,
/// catches snowballs, looks at wonders and goes to sleep in the house.</summary>
public sealed partial class Cat
{
    public const long SnowballId = long.MaxValue - 1;
    /// <summary>Height at which the paw meets a snowball, and the time of the jump up to it.</summary>
    public const double CatchHeight = 130;
    static readonly double CatchRise = Math.Sqrt(2 * (CatchHeight - PawHeight) / Gravity);

    public Quarry? Quarry;
    public Point? Wonder;               // an owl or fireworks: worth looking at
    public DesktopIcon? Snowball;
    public double? HouseX;              // null: there is no house
    public double PathSide = 430;       // how far to the side of the house the path begins
    public bool HouseSeen;              // no window hides the door
    public bool Party;                  // not a night for sleeping
    public bool PartyHat;

    bool _sneak, _homePlan, _wondered, _quarrySeen;
    double _catchAt, _homeFor;
    int _catchSide;

    /// <summary>What the cat stalks: a guest of the wallpaper or the cursor.</summary>
    (double X, double Y) Aim => _sneak && Quarry is Quarry q ? (q.X, q.Y - 12 * Scale) : (_cx, _cy);

    bool QuarryInReach => Quarry is Quarry q && Support == 0 && Math.Abs(q.Y - Y) < 45 * Scale && Math.Abs(q.X - X) < 1100 * Scale && q.X > MinX && q.X < MaxX;

    /// <summary>Resets the plans that the new state does not continue.</summary>
    void DropScenePlans(CatState s)
    {
        if (s is not (CatState.Stalk or CatState.Wiggle or CatState.Air or CatState.Land)) _sneak = false;
        if (s is not (CatState.Walk or CatState.Run or CatState.Crouch)) _catchAt = 0;
        if (s != CatState.Walk) _homePlan = false;
    }

    void NoticeScene()
    {
        bool resting = State is CatState.Idle or CatState.Sit or CatState.Groom or CatState.Lounge or CatState.Belly;
        if ((Quarry is not null && !_quarrySeen || Wonder is not null && !_wondered) && resting) _dur = Math.Min(_dur, _t + R(0.4, 2));
        _quarrySeen = Quarry is not null;
        if (Wonder is null) _wondered = false;
    }

    // ---------------------------------------------------------------- hunting guests

    void GoSneak()
    {
        _pounces = 0;
        Enter(CatState.Stalk, 16);
        _sneak = true;
    }

    /// <summary>True when the hunt for a guest took another turn and the usual stalking must not go on.</summary>
    bool SneakEnds()
    {
        if (!_sneak) return false;
        if (Quarry is not Quarry q) { LoseQuarry(); return true; }
        if (!q.Flees) return false;
        double to = q.X + Math.Sign(q.X - X) * R(150, 500) * Scale;
        Boredom = Clamp01(Boredom - 0.3);
        GoTo(to, run: true);
        return true;
    }

    void LoseQuarry()
    {
        Boredom = Clamp01(Boredom - 0.35);
        Enter(CatState.Sit, R(3, 6));
        Say(_rnd.Next(2) == 0 ? "?" : "Мр?");
    }

    // ---------------------------------------------------------------- snowballs

    public bool CanCatch => Support == 0 && Energy > 0.1 && _catchAt <= 0 && !_begging && State is CatState.Idle or CatState.Walk or CatState.Run or CatState.Sit or CatState.Groom
        or CatState.Stretch or CatState.Belly or CatState.Chase or CatState.Spin;

    /// <summary>A snowball will come down here in so many seconds. Returns the place where the cat will wait, null when it does not play.</summary>
    public double? CatchSnow(double x, int side, double seconds)
    {
        if (!CanCatch) return null;
        GoTo(x, run: true);
        _catchAt = Time + seconds + (_rnd.NextDouble() < 0.2 ? 0.25 : 0);       // now and then it is too late
        _catchSide = side;
        return _targetX;
    }

    void WaitForSnow()
    {
        _dir = _catchSide;
        if (Time < _catchAt - CatchRise) return;
        Boredom = Clamp01(Boredom - 0.15);
        Jump(0, -Math.Sqrt(2 * Gravity * Scale * (CatchHeight - PawHeight) * Scale), pounce: false);
        _toyId = SnowballId;
        Swatting = true;
    }

    /// <summary>A snowball has hit the cat.</summary>
    public void Splat()
    {
        if (State is CatState.Dragged or CatState.Air or CatState.Home) return;
        Enter(CatState.Groom, R(2.5, 4));
        Say("Мяу!");
        Sounded?.Invoke(CatSound.Chirp);
    }

    // ---------------------------------------------------------------- the house

    /// <summary>0 in front, 1 at the door.</summary>
    public double HomeWay { get; private set; }
    public bool Inside => State == CatState.Home && HomeWay >= 1;
    public bool Asleep => State == CatState.Sleep || Inside;
    /// <summary>Seconds spent in the present state.</summary>
    public double StateTime => _t;
    bool _homeBack;
    const double PathTime = 8;          // seconds from the front to the door

    double HomeWish => !HouseSeen || HouseX is null || Support != 0 || Party ? 0 : Night ? 8 : Hour >= 21.5 ? 4 : BadWeather ? 0.7 : 0.1;

    /// <summary>Sends the cat to the house, for the menu.</summary>
    public void SendHome()
    {
        if (HouseX is null || State is CatState.Dragged or CatState.Air or CatState.Home) return;
        if (State == CatState.Box) { HopOut(); return; }
        if (Support != 0) { PlanJumpDown(); return; }
        GoHome();
    }

    void GoHome()
    {
        double door = HouseX!.Value, side = X < door ? -1 : 1;
        GoTo(door + side * PathSide, run: false);
        _homePlan = true;
    }

    void EnterPath()
    {
        if (HouseX is not double door) { Enter(CatState.Idle, 1); return; }
        Enter(CatState.Home, double.MaxValue);
        HomeWay = 0;
        _homeBack = false;
        _homeFor = Night || Hour >= 21.5 ? double.MaxValue : R(90, 240);
        _dir = door < X ? -1 : 1;
    }

    /// <summary>Calls the cat out of the house.</summary>
    public void ComeOut()
    {
        if (State != CatState.Home || _homeBack) return;
        _homeBack = true;
        if (HomeWay >= 1) HomeWay = 0.999;
        _t = 0;
    }

    void UpdateHome(double dt)
    {
        if (HouseX is not double door) { HomeWay = 0; Enter(CatState.Idle, 1); return; }     // the wallpaper is off
        if (Inside)
        {
            VX = 0;
            _dir = 1;
            bool slept = _homeFor < double.MaxValue ? _t > _homeFor : Hour > 6.3 && Hour < 21;
            if (slept || Party) ComeOut();
            return;
        }
        int side = door < X ? -1 : 1;
        _dir = _homeBack ? -side : side;
        VX = _dir * 300 * Scale;
        HomeWay = Math.Clamp(HomeWay + (_homeBack ? -dt : dt) / PathTime, 0, 1);
        if (HomeWay >= 1) { _t = 0; Energy = Math.Max(Energy, 0.3); }
        if (HomeWay > 0 || !_homeBack) return;
        if (_begging) GoTo(CursorSpot, run: Math.Abs(_cx - X) > 350 * Scale); else Enter(CatState.Stretch, 1.8);
    }

    /// <summary>Says something festive.</summary>
    public void Wish(string text)
    {
        if (State is CatState.Dragged or CatState.Home) return;
        if (State is CatState.Sleep) Enter(CatState.Stretch, 1.8);
        Say(text);
        foreach (var q in Particles) if (q.Kind == ParticleKind.Text) q.Life = 5;
        for (int i = 0; i < 3; i++) Emit(1, 0, ParticleKind.Heart);
        Sounded?.Invoke(CatSound.Meow);
    }
}
