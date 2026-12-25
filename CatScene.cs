using System;

namespace DesktopCat;

/// <summary>What the cat does with the living wallpaper besides the fire and the prey in the air: hunts guests,
/// catches snowballs and looks at wonders.</summary>
public sealed partial class Cat
{
    public const long SnowballId = long.MaxValue - 1;
    /// <summary>Height at which the paw meets a snowball, and the time of the jump up to it.</summary>
    public const double CatchHeight = 130;
    static readonly double CatchRise = Math.Sqrt(2 * (CatchHeight - PawHeight) / Gravity);

    public Quarry? Quarry;
    public Point? Wonder;               // an owl: worth looking at
    public DesktopIcon? Snowball;

    bool _sneak, _wondered, _quarrySeen;
    double _catchAt;
    int _catchSide;

    /// <summary>What the cat stalks: a guest of the wallpaper or the cursor.</summary>
    (double X, double Y) Aim => _sneak && Quarry is Quarry q ? (q.X, q.Y - 12 * Scale) : (_cx, _cy);

    bool QuarryInReach => Quarry is Quarry q && Support == 0 && Math.Abs(q.Y - Y) < 45 * Scale && Math.Abs(q.X - X) < 1100 * Scale && q.X > MinX && q.X < MaxX;

    /// <summary>Resets the plans that the new state does not continue.</summary>
    void DropScenePlans(CatState s)
    {
        if (s is not (CatState.Stalk or CatState.Wiggle or CatState.Air or CatState.Land)) _sneak = false;
        if (s is not (CatState.Walk or CatState.Run or CatState.Crouch)) _catchAt = 0;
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
        if (State is CatState.Dragged or CatState.Air) return;
        Enter(CatState.Groom, R(2.5, 4));
        Say("Мяу!");
        Sounded?.Invoke(CatSound.Chirp);
    }

    /// <summary>Seconds spent in the present state.</summary>
    public double StateTime => _t;
}
