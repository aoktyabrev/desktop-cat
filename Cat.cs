using System;
using System.Collections.Generic;

namespace DesktopCat;

public enum CatState
{
    Idle, Walk, Run, Sit, Groom, Stretch, Sleep, Stalk, Wiggle, Crouch, Air, Land, Bat, Paw, Chase, Kick, Eat,
    Scratch, Lounge, Belly, Spin, Box, Petted, Dragged,
    Rub,                                // against the cursor of a friend
    Cuddle, Lick, Spar, Tag,            // with the other cat
    Home                                // on the way to the house in the wallpaper or in it
}

public enum ParticleKind { Heart, Zed, Text, Spark, Claw }

public sealed class Particle
{
    public ParticleKind Kind;
    public double X, Y, VX, VY, Age, Life = 1.6, Size = 1;
    public string Text = "";
}

/// <summary>Walkable area in physical pixels.</summary>
public readonly record struct Bounds(double Left, double Right, double Top, double Floor);

/// <summary>Visible piece of a window's top edge the cat can stand on. WindowLeft lets the cat
/// ride along when the window is moved.</summary>
public readonly record struct Platform(long Id, double Left, double Right, double Top, double WindowLeft);

/// <summary>Behaviour and physics. Knows nothing about drawing or real windows.</summary>
public sealed partial class Cat
{
    const double ScruffY = -76;          // where the "hand" holds the cat, model units
    const double Gravity = 1900;
    const double ClawRate = 13;          // speed of sharpening the claws, rad/s
    const double PawRate = 9;            // speed of tapping an icon, rad/s
    const double StanceShare = 0.6;      // part of the step cycle when a paw is on the ground

    readonly Random _rnd;

    public Coat Coat = Coat.All[0];
    public Temper Temper = Temper.All[0];
    public double X, Y, VX, VY;
    public double Scale = 1.3;           // physical pixels per model unit
    public Bounds World;
    public bool HuntCursor = true;
    public IReadOnlyList<Platform> Platforms = Array.Empty<Platform>();
    public double JumpWeight = 3;        // how eager the cat is to climb windows

    public IReadOnlyList<DesktopIcon> Icons = Array.Empty<DesktopIcon>();

    /// <summary>The cat has hit an icon: its id and the direction of the blow.</summary>
    public event Action<long>? IconHit;

    public event Action<CatSound>? Sounded;

    // Things on the desktop, null when put away
    public Ball? Ball;
    public Bowl? Bowl;
    public CardBox? Box;

    // Living wallpaper: something small in the air to hunt, a fire to lie by, snow or rain
    public const long PreyId = long.MaxValue;
    public DesktopIcon? Prey;
    public double? FireX;
    public bool BadWeather;

    // The outside world: local time of day and whether anyone is at the computer
    public double Hour = 12;
    public bool UserAway
    {
        get => _userAway;
        set
        {
            if (_userAway && !value) _greet = true;
            _userAway = value;
        }
    }
    public bool Purring => (State == CatState.Petted && _petIdle < 1.2) || State == CatState.Rub || (State is CatState.Sleep or CatState.Box or CatState.Belly && _petMeter >= 130 && _petIdle < 3);

    /// <summary>What the cat stands on: a window (positive), a row of icons (negative) or the floor (0).</summary>
    public long Support { get; private set; }

    public CatState State { get; private set; } = CatState.Air;
    public Pose Pose { get; private set; } = Pose.Fall.Clone();
    /// <summary>Which way the body looks: 1 right, 0 straight at the user, -1 left. The head turns first.</summary>
    public double Facing { get; private set; } = 1;
    public double HeadFacing { get; private set; } = 1;
    double _turn = 1, _headTurn = 1;
    public double LookX { get; private set; }
    public double LookY { get; private set; }
    public double Pupil { get; private set; } = 0.5;    // 0 slit..1 round
    public double DragAngle { get; private set; }
    public double Time { get; private set; }
    public List<Particle> Particles { get; } = new();

    // Needs, 0..1
    public double Energy { get; private set; } = 0.8;
    public double Boredom { get; private set; } = 0.4;
    public double Lonely { get; private set; } = 0.3;
    public double Hunger { get; private set; } = 0.35;

    /// <summary>Barely moves: a lower frame rate is enough. The first moments of a state are still
    /// animated in full, because the pose is changing.</summary>
    public bool IsCalm => _t > 0.7 && State is (CatState.Idle or CatState.Sit or CatState.Groom or CatState.Sleep
                          or CatState.Lounge or CatState.Belly or CatState.Box or CatState.Cuddle);

    /// <summary>Quick movement that needs the full frame rate.</summary>
    public bool IsFast => State is CatState.Run or CatState.Stalk or CatState.Wiggle or CatState.Air or CatState.Land or CatState.Bat or CatState.Dragged
                          or CatState.Chase or CatState.Kick or CatState.Spin or CatState.Spar or CatState.Tag
                          || Math.Abs(Facing) < 0.99;

    /// <summary>True while the cat chases the cursor: it must not steal the user's clicks.</summary>
    public bool IgnoresMouse => State is CatState.Stalk or CatState.Wiggle or CatState.Bat or CatState.Paw or CatState.Kick
                                || (State == CatState.Air && _pouncing);

    readonly Pose _base = Pose.Fall.Clone();
    int _dir = 1;
    double _t, _dur, _targetX, _gait, _gaitAmount;
    double _cx, _cy, _cursorSpeed, _excitement, _huntCooldown = 5, _petMeter, _petIdle, _emit;
    double _blinkIn = 2, _blink, _dragVX, _dragVY, _dragAngV;
    int _pounces;
    bool _pouncing, _begging, _cursorKnown;

    // Planned jump: destination window (0 = floor) and landing point relative to its left edge
    bool _planned;
    long _jumpId, _ignoreId;
    double _jumpOffset, _jumpX, _jumpY, _supportLeft;
    Platform _ground;

    long _toyId;                 // icon the cat plays with, 0 = none
    int _swipes;

    long _throwSeen;
    double _ballFun;             // seconds left in the current game with the ball
    bool _eatPlan, _firePlan, _preySeen, _userAway, _greet;
    int _hop;                    // jump on the level ground: 1 into the box, 2 out of it
    int _spinDir, _strokes;
    double _bellyRub;
    bool Napping => Asleep || (State == CatState.Box && _t > 8);

    bool Night => Hour is >= 23 or < 6;
    bool Morning => Hour is >= 6 and < 9;
    bool Nap => Hour is >= 13 and < 15;
    bool Evening => Hour is >= 18 and < 21;

    /// <summary>In the air, reaching for an icon.</summary>
    public bool Swatting { get; private set; }

    public Cat(int? seed = null) => _rnd = seed is int s ? new Random(s) : new Random();

    double R(double a, double b) => a + _rnd.NextDouble() * (b - a);
    static double Clamp01(double v) => Math.Clamp(v, 0, 1);

    // ---------------------------------------------------------------- commands

    public void Call()
    {
        if (State is CatState.Dragged or CatState.Air) return;
        if (State == CatState.Home) { _begging = true; ComeOut(); return; }
        _begging = true;
        _planned = false;
        _visit = Visit.None;
        if (State == CatState.Box) { HopOut(); return; }
        bool here = Support == 0 || (_cx > _ground.Left && _cx < _ground.Right && Math.Abs(_cy - Y) < 250 * Scale);
        if (here) GoTo(CursorSpot, run: Math.Abs(_cx - X) > 350 * Scale);
        else PlanJumpDown();
    }

    public void Play()
    {
        if (State is CatState.Dragged or CatState.Air) return;
        if (State == CatState.Home) { ComeOut(); return; }
        _sneak = false;
        Energy = Math.Max(Energy, 0.4);
        _huntCooldown = 0;
        _pounces = 0;
        Enter(CatState.Stalk, 7);
    }

    /// <summary>Answers to its new name.</summary>
    public void Introduce(string name)
    {
        if (name != "" && State != CatState.Home) Say(name + "!");
    }

    public void OfferFood()
    {
        if (State is CatState.Dragged or CatState.Air) return;
        Hunger = Math.Max(Hunger, 0.7);
        if (State == CatState.Home) { ComeOut(); return; }
        if (State == CatState.Box) HopOut();
        else if (State == CatState.Sleep) Enter(CatState.Stretch, 1.2); else Enter(CatState.Idle, 0.3);
    }

    public void ToggleSleep()
    {
        if (State is CatState.Dragged or CatState.Air) return;
        if (State == CatState.Home) { ComeOut(); return; }
        if (State == CatState.Sleep) { Energy = Math.Max(Energy, 0.6); Enter(CatState.Stretch, 1.8); }
        else Enter(CatState.Sleep, R(60, 120));
    }

    public void Poke()
    {
        if (State is CatState.Dragged or CatState.Air or CatState.Home) return;
        if (State == CatState.Sleep) { Enter(CatState.Stretch, 1.8); return; }
        bool chirp = _rnd.Next(3) == 0;
        Say(chirp ? "Мр?" : "Мяу!");
        Sounded?.Invoke(chirp ? CatSound.Chirp : CatSound.Meow);
        Jump(0, -330 * Scale, pounce: false);
    }

    public void BeginDrag()
    {
        _dragVX = _dragVY = _dragAngV = 0;
        _begging = false;
        Enter(CatState.Dragged, double.MaxValue);
    }

    public void EndDrag()
    {
        if (State != CatState.Dragged) return;
        double max = 1500 * Scale;
        Jump(Math.Clamp(_dragVX, -max, max), Math.Clamp(_dragVY, -max, max), pounce: false);
    }

    /// <summary>Freezes the cat in a finished pose, for the icon and the pose sheet.</summary>
    public void PoseForPicture(CatState s, int frames = 125)
    {
        X = Y = 0;
        World = new Bounds(-1e6, 1e6, -1e6, 0);
        Scale = 1;
        _pouncing = s == CatState.Air;
        State = s;
        _dir = 1;
        VX = s switch { CatState.Run => 330, CatState.Walk => 62, CatState.Stalk => 95, CatState.Air or CatState.Tag => 300, _ => 0 };
        _cx = 1e5; _cy = -5e4;
        for (int i = 0; i < frames; i++)
        {
            Time += 1 / 60.0;
            _t += 1 / 60.0;
            _blinkIn = 1;
            UpdatePose(1 / 60.0);
        }
        LookX = 4; LookY = 0;
    }

    // ---------------------------------------------------------------- update

    public void Step(double dt, double cursorX, double cursorY)
    {
        if (dt <= 0) return;
        Time += dt;
        _t += dt;

        double moved = _cursorKnown ? Math.Sqrt(Sq(cursorX - _cx) + Sq(cursorY - _cy)) : 0;
        double cvx = _cursorKnown ? (cursorX - _cx) / dt : 0, cvy = _cursorKnown ? (cursorY - _cy) / dt : 0;
        _cx = cursorX; _cy = cursorY; _cursorKnown = true;
        _cursorSpeed += (moved / dt - _cursorSpeed) * Math.Min(1, dt * 8);

        UpdateNeeds(dt);
        UpdatePetting(dt, moved);
        UpdateHuntInterest(dt);
        UpdateFright(dt);
        NoticeThings(dt);
        UpdateFriendship(dt);
        UpdateState(dt, cvx, cvy);
        UpdatePose(dt);
        HoldGift(dt);
        UpdateParticles(dt);
    }

    static double Sq(double v) => v * v;

    void UpdateNeeds(double dt)
    {
        double effort = State is CatState.Run or CatState.Air or CatState.Bat or CatState.Stalk or CatState.Chase or CatState.Spar or CatState.Tag ? 4 : 1;
        Energy = Clamp01(Energy + (Napping ? dt / 100 : -dt * effort * Temper.Tiring / 600));
        if (!Napping) Boredom = Clamp01(Boredom + dt * Temper.Playful / 180);
        if (Bowl is not null && State != CatState.Eat) Hunger = Clamp01(Hunger + dt / 2700);
        Lonely = Clamp01(Lonely + (State == CatState.Petted ? -dt / 8 : State is CatState.Cuddle or CatState.Lick ? -dt / 20 : dt * Temper.Tender / 300));
    }

    bool CursorOverCat()
    {
        double dx = (_cx - X) / Scale * _dir, dy = (_cy - Y) / Scale;
        double top = State is CatState.Sleep or CatState.Lounge or CatState.Belly ? -50 : -98;
        return dx > -50 && dx < 62 && dy > top && dy < 6;
    }

    void UpdatePetting(double dt, double moved)
    {
        if (State is CatState.Dragged or CatState.Air or CatState.Land or CatState.Home || IgnoresMouse) { _petMeter = 0; return; }

        bool stroking = CursorOverCat() && moved > 0;
        _petMeter = Math.Max(0, _petMeter + (stroking ? moved / Scale : 0) - dt * 60);
        _petIdle = stroking ? 0 : _petIdle + dt;
        if (_petMeter < 130 && State != CatState.Petted) return;
        if (_petIdle < 0.6) GrowFond(dt / 1500);
        _petMeter = Math.Min(_petMeter, 260);

        if (State is CatState.Sleep or CatState.Box or CatState.Belly)
        {
            Lonely = Clamp01(Lonely - dt / 8);   // purrs without waking up
            if (State == CatState.Belly && _petIdle < 0.3 && (_bellyRub += dt) > Temper.BellyPatience)
            {
                Say("Цап!");                      // the belly was a trap
                Enter(CatState.Bat, 1.6);
                return;
            }
        }
        else if (State != CatState.Petted)
        {
            _begging = false;
            Enter(CatState.Petted, double.MaxValue);
            Say("Мур-р-р");
        }
        if (_petIdle < 0.6) Emit(dt, 0.45, ParticleKind.Heart);
    }

    void UpdateHuntInterest(double dt)
    {
        _huntCooldown -= dt;
        bool calm = State is CatState.Idle or CatState.Walk or CatState.Sit or CatState.Groom;
        bool reachable = Math.Abs(_cx - X) < 650 * Scale && _cy > Y - 230 * Scale && _cy < Y + 30 * Scale
                         && _cx > World.Left && _cx < World.Right;
        bool tempting = HuntCursor && calm && !_begging && _ballFun <= 0 && reachable && !CursorOverCat()
                        && _cursorSpeed > 350 * Scale && Energy > 0.15 && _huntCooldown <= 0;
        _excitement = Clamp01(_excitement + (tempting ? dt * (0.5 + 1.5 * Boredom) * Temper.Hunting : -dt * 0.4));
        if (_excitement >= 0.8)
        {
            _excitement = 0;
            _pounces = 0;
            Enter(CatState.Stalk, 6);
        }
    }

    double _brave;               // seconds until it can be frightened again

    /// <summary>A timid cat runs away when the cursor rushes at it; a slow hand may come and stroke it.</summary>
    void UpdateFright(double dt)
    {
        _brave -= dt;
        if (!Temper.Timid || _brave > 0 || _begging || _cursorSpeed < 900 * Scale || CursorOverCat()) return;
        if (State is not (CatState.Idle or CatState.Walk or CatState.Sit or CatState.Groom)) return;
        if (Math.Abs(_cx - X) > 260 * Scale || Math.Abs(_cy - (Y - 40 * Scale)) > 200 * Scale) return;
        int away = _cx < X ? 1 : -1;
        double room = away > 0 ? MaxX - X : X - MinX;
        if (room < 120 * Scale) return;              // cornered, stays and hopes for the best
        _brave = R(15, 40);
        _excitement = 0;
        Say("Ой!");
        GoTo(X + away * Math.Min(room, R(300, 600) * Scale), run: true);
    }

    void Enter(CatState s, double duration)
    {
        State = s;
        _t = 0;
        _dur = duration;
        DropScenePlans(s);
        if (s != CatState.Air) _pouncing = false;
        Swatting = false;
        if (s is not (CatState.Walk or CatState.Run or CatState.Crouch)) _planned = false;
        if (s is not (CatState.Walk or CatState.Crouch or CatState.Air or CatState.Paw)) _toyId = 0;
        if (s is not (CatState.Air or CatState.Dragged)) { VX = 0; VY = 0; }
        if (s != CatState.Walk) { _eatPlan = _firePlan = _company = false; _gift = Gift.None; }
        if (s is not (CatState.Walk or CatState.Run or CatState.Idle or CatState.Crouch or CatState.Air or CatState.Land)) _visit = Visit.None;
        if (s is not (CatState.Walk or CatState.Crouch or CatState.Air)) _hop = 0;
    }

    void Jump(double vx, double vy, bool pounce)
    {
        Enter(CatState.Air, double.MaxValue);
        if (!pounce) _sneak = false;
        Support = 0;
        _ignoreId = 0;
        _toyId = 0;
        VX = vx; VY = vy;
        _pouncing = pounce;
        if (Math.Abs(vx) > 40) _dir = Math.Sign(vx);
    }

    double Margin => 62 * Scale;
    double WallLeft => World.Left + Margin;
    double WallRight => Math.Max(WallLeft, World.Right - Margin);

    // Hard limits: on an icon in the outer column the cat may hang over the screen edge a little
    double EdgeLeft => World.Left + 22 * Scale;
    double EdgeRight => Math.Max(EdgeLeft, World.Right - 22 * Scale);
    double Inset(Platform p) => Math.Min(38 * Scale, (p.Right - p.Left) / 2);

    // Where the cat may walk on its current support
    double MinX => Support == 0 ? WallLeft : Math.Clamp(_ground.Left + Inset(_ground), EdgeLeft, EdgeRight);
    double MaxX => Support == 0 ? WallRight : Math.Max(MinX, Math.Min(_ground.Right - Inset(_ground), EdgeRight));

    // ---------------------------------------------------------------- windows

    /// <summary>Keeps the cat on its support, moving with it. False when there is nothing underfoot.</summary>
    bool StayOnSupport()
    {
        if (Support == 0)
        {
            // The taskbar moved, the resolution changed or the cat is on another monitor now
            if (World.Floor > Y + 2) return false;
            Y = World.Floor;
            X = Math.Clamp(X, EdgeLeft, EdgeRight);
            return true;
        }
        double slack = 14 * Scale;
        foreach (var p in Platforms)
        {
            if (p.Id != Support) continue;
            double dx = p.WindowLeft - _supportLeft, dy = p.Top - Y;
            if (Math.Abs(dx) + Math.Abs(dy) > 250 * Scale) return false;   // yanked from under the paws
            if (X + dx < p.Left - slack || X + dx > p.Right + slack) continue;
            X += dx;
            Y = p.Top;
            _targetX += dx;
            _supportLeft = p.WindowLeft;
            _ground = p;
            return X >= World.Left && X <= World.Right;
        }
        return false;
    }

    bool TryLand(double previousY)
    {
        if (VY < 0) return false;
        double slack = 14 * Scale;
        Platform? best = null;
        foreach (var p in Platforms)
        {
            if (p.Id == _ignoreId || X < p.Left - slack || X > p.Right + slack) continue;
            if (previousY > p.Top + 1 || Y < p.Top) continue;
            if (best is null || p.Top < best.Value.Top) best = p;
        }
        if (best is Platform hit && hit.Top < World.Floor)
        {
            Support = hit.Id;
            _supportLeft = hit.WindowLeft;
            _ground = hit;
            Y = hit.Top;
            return true;
        }
        if (Y < World.Floor) return false;
        Support = 0;
        Y = World.Floor;
        return true;
    }

    List<Platform> Reachable()
    {
        double up = Math.Max(700 * Scale, 900);
        var list = new List<Platform>();
        foreach (var p in Platforms)
        {
            if (p.Id == Support || Y - p.Top > up || Math.Abs(p.Top - Y) < 5) continue;
            if (Math.Min(p.Right, EdgeRight) - Math.Max(p.Left, EdgeLeft) < (p.Id > 0 ? 76 * Scale : 10)) continue;
            list.Add(p);
        }
        return list;
    }

    void PlanJumpTo(Platform p)
    {
        double lo = Math.Max(p.Left + Inset(p), EdgeLeft), hi = Math.Max(lo, Math.Min(p.Right - Inset(p), EdgeRight));
        double landing = Math.Clamp(X + R(-300, 300) * Scale, lo, hi);
        PlanJump(p.Id, landing, landing - p.WindowLeft);
    }

    void PlanJumpDown()
    {
        // Prefers to step off the nearest side; in the middle of a wide window hops down in front of it
        int side = X - _ground.Left < _ground.Right - X ? -1 : 1;
        double edge = side < 0 ? _ground.Left : _ground.Right;
        double landing = edge + side * R(50, 140) * Scale;
        if (landing < WallLeft || landing > WallRight || Math.Abs(edge - X) > 450 * Scale)
            landing = Math.Clamp(X + side * R(60, 160) * Scale, WallLeft, WallRight);
        PlanJump(0, landing, landing);
    }

    void PlanJump(long id, double landing, double offset)
    {
        double away = Math.Abs(landing - X);
        double run = R(60, 200) * Scale;
        double from = away < 260 * Scale ? X : landing - Math.Sign(landing - X) * run;
        GoTo(from, run: false);
        _planned = true;
        _jumpId = id;
        _jumpOffset = offset;
    }

    /// <summary>Finds where the planned landing point is right now: the window may have moved.</summary>
    bool AimJump()
    {
        if (_hop != 0)
        {
            _jumpY = Y;
            _jumpX = _hop == 1 ? Box?.X ?? X : _jumpOffset;
            return _hop == 2 || (BoxReady && Math.Abs(_jumpX - X) < 200 * Scale);
        }
        if (_toyId != 0)
        {
            if (FindIcon(_toyId) is not DesktopIcon toy) return false;
            _jumpX = toy.CenterX;
            _jumpY = toy.CenterY;
            return Math.Abs(_jumpX - X) < 60 * Scale && Y - _jumpY > SwatReach * Scale;
        }
        if (_jumpId == 0)
        {
            _jumpX = _jumpOffset;
            _jumpY = World.Floor;
            return Support != 0;
        }
        foreach (var p in Platforms)
        {
            if (p.Id != _jumpId) continue;
            double x = p.WindowLeft + _jumpOffset;
            if (x < p.Left || x > p.Right || x < EdgeLeft - 1 || x > EdgeRight + 1) continue;
            _jumpX = x;
            _jumpY = p.Top;
            return Math.Abs(x - X) < 700 * Scale && Y - p.Top < Math.Max(800 * Scale, 1000);
        }
        return false;
    }

    void Leap()
    {
        if (_toyId != 0)
        {
            // Straight up, so that the raised paw meets the icon at the highest point
            long toy = _toyId;
            double rise = Y - _jumpY - PawHeight * Scale;
            Jump(0, -Math.Sqrt(2 * Gravity * Scale * rise), pounce: false);
            _toyId = toy;
            Swatting = true;
            return;
        }
        double g = Gravity * Scale, height = Y - _jumpY;
        double apex = Math.Max(height, 0) + 40 * Scale;
        double vy = Math.Sqrt(2 * g * apex);
        double time = vy / g + Math.Sqrt(2 * (apex - height) / g);
        long from = height < 0 ? Support : 0;
        Jump((_jumpX - X) / time, -vy, pounce: false);
        _ignoreId = from;       // jumping down must not end on the same window
        Energy = Clamp01(Energy - 0.01);
    }

    // ---------------------------------------------------------------- ball and bowl

    void NoticeThings(double dt)
    {
        if (_ballFun > 0)
        {
            _ballFun -= dt;
            if (Ball is null) _ballFun = 0;
            if (_ballFun <= 0) Boredom = Clamp01(Boredom - 0.5);
        }
        // Something flew by: the current rest ends sooner
        if (Prey is not null && !_preySeen && State is CatState.Idle or CatState.Sit or CatState.Groom or CatState.Lounge) _dur = Math.Min(_dur, _t + R(0.5, 3));
        _preySeen = Prey is not null;
        NoticeScene();
        bool thrown = Ball is not null && Ball.Throw > _throwSeen;
        if (thrown) _throwSeen = Ball!.Throw;
        if (thrown && Energy > 0.12
            && State is CatState.Idle or CatState.Walk or CatState.Run or CatState.Sit or CatState.Groom or CatState.Stretch or CatState.Chase
                or CatState.Scratch or CatState.Lounge or CatState.Belly or CatState.Box or CatState.Cuddle or CatState.Lick or CatState.Spar or CatState.Tag)
        {
            _ballFun = Math.Max(_ballFun, R(15, 30));
            _begging = false;
            if (State == CatState.Box) HopOut(); else Enter(CatState.Idle, 0.25);
        }
        if (_greet && State == CatState.Sleep) Enter(CatState.Stretch, 1.8);
    }

    /// <summary>Takes the next step towards the ball. False when it cannot be reached.</summary>
    bool FollowBall()
    {
        if (Ball is not Ball b || b.X < World.Left || b.X > World.Right) return false;
        if (b.Held || !b.Resting) { Enter(CatState.Idle, 0.3); return true; }     // watches it fly
        if (b.Support == Support) { Enter(CatState.Chase, 8); return true; }
        if (b.Support == 0) { PlanJumpDown(); return true; }
        foreach (var p in Reachable())
        {
            if (p.Id != b.Support || b.X < p.Left || b.X > p.Right) continue;
            double lo = Math.Max(p.Left + Inset(p), EdgeLeft), hi = Math.Max(lo, Math.Min(p.Right - Inset(p), EdgeRight));
            double landing = Math.Clamp(b.X + (X < b.X ? -60 : 60) * Scale, lo, hi);
            PlanJump(p.Id, landing, landing - p.WindowLeft);
            return true;
        }
        return false;
    }

    void KickBall(Ball b)
    {
        double wall = 70 * Scale;
        int to = b.X - World.Left < wall ? 1 : World.Right - b.X < wall ? -1 : _dir;    // never stuck in a corner
        b.Kick(to * R(200, 620) * Scale, -R(90, 480) * Scale);
        Boredom = Clamp01(Boredom - 0.04);
    }

    bool FoodReady => Bowl is { Held: false, Resting: true, Support: 0 } b && b.Food > 0.05 && b.X > World.Left && b.X < World.Right;

    void GoEat()
    {
        if (Support != 0) { PlanJumpDown(); return; }      // hunger brings it back here after landing
        double x = Bowl!.X, stand = 42 * Scale;
        bool fromLeft = x - stand < EdgeLeft ? false : x + stand > EdgeRight || X < x;
        // The other side when the friend is eating here
        if (Friend is { State: CatState.Eat } f && f.X < x == fromLeft && x - stand >= EdgeLeft && x + stand <= EdgeRight) fromLeft = !fromLeft;
        GoTo(x + (fromLeft ? -stand : stand), run: false);
        _targetX = Math.Clamp(x + (fromLeft ? -stand : stand), EdgeLeft, EdgeRight);
        _eatPlan = true;
    }

    // ---------------------------------------------------------------- fire and prey

    /// <summary>The cat may run past the fire but does not stop in it.</summary>
    double OutOfFire(double x) =>
        FireX is double f && Support == 0 && Math.Abs(x - f) < 75 * Scale ? f + (x < f ? -80 : 80) * Scale : x;

    bool ByFire => FireX is double x && Support == 0 && Math.Abs(x - X) < 150 * Scale;

    void GoToFire()
    {
        double x = FireX!.Value, stand = 88 * Scale;
        bool left = X < x;
        if (Friend is Cat f && f.Support == 0 && Math.Abs(f.X - x) < 150 * Scale) left = f.X > x;     // the free side
        GoTo(x + (left ? -stand : stand), run: false);
        _firePlan = true;
    }

    void WarmUp()
    {
        if (FireX is not double x) { Enter(CatState.Idle, 1); return; }
        _dir = x < X ? -1 : 1;
        Lonely = Clamp01(Lonely - 0.1);
        if (Night || Energy < 0.5) Enter(CatState.Sleep, R(60, 140));
        else if (_rnd.Next(3) == 0) { _bellyRub = 0; Enter(CatState.Belly, R(8, 16)); }
        else Enter(CatState.Sit, R(12, 28));
    }

    /// <summary>Is the prey where a jump from this place can reach it?</summary>
    bool PreyInReach => Prey is DesktopIcon p && (Y - p.CenterY) / Scale is > SwatReach + 5 and < 450
                        && p.CenterX > MinX && p.CenterX < MaxX;

    // ---------------------------------------------------------------- box

    bool BoxReady => Support == 0 && Friend is not { State: CatState.Box } && Box is { Held: false, Resting: true, Support: 0 } b
                     && b.X > World.Left && b.X < World.Right && Math.Abs(b.Y - Y) < 3;

    void GoToBox()
    {
        double side = Box!.X - X > 0 ? -1 : 1, from = Box.X + side * 85 * Scale;
        if (from < WallLeft || from > WallRight) from = Box.X - side * 85 * Scale;
        GoTo(from, run: false);
        _planned = true;
        _hop = 1;
    }

    void HopOut()
    {
        double side = X - World.Left < 140 * Scale ? 1 : World.Right - X < 140 * Scale ? -1 : _dir;
        _hop = 2;
        _jumpOffset = X + side * 95 * Scale;
        _toyId = 0;
        AimJump();
        Leap();
    }

    // ---------------------------------------------------------------- icons

    const double PawHeight = 80;    // raised paw in the swatting pose, model units
    const double SwatReach = 100;   // lowest icon worth jumping for

    DesktopIcon? FindIcon(long id)
    {
        if (id == PreyId) return Prey;
        if (id == SnowballId) return Snowball;
        foreach (var i in Icons) if (i.Id == id) return i;
        return null;
    }

    /// <summary>Icons the cat can touch with a paw without getting up.</summary>
    List<DesktopIcon> IconsAtPaw()
    {
        var list = new List<DesktopIcon>();
        foreach (var i in Icons)
        {
            double dx = Math.Abs(i.CenterX - X) / Scale, dy = (i.CenterY - Y) / Scale;
            if (dx is > 24 and < 66 && dy is > -85 and < 34) list.Add(i);
        }
        return list;
    }

    List<DesktopIcon> IconsToSwat()
    {
        var list = new List<DesktopIcon>();
        foreach (var i in Icons)
        {
            double up = (Y - i.CenterY) / Scale;
            if (up > SwatReach + 5 && up < 650 && i.CenterX > MinX - 25 * Scale && i.CenterX < MaxX + 25 * Scale
                && i.CenterX > World.Left && i.CenterX < World.Right && i.CenterY > World.Top) list.Add(i);
        }
        return list;
    }

    void PlayWithPaw(DesktopIcon icon)
    {
        Enter(CatState.Paw, R(1.6, 3.2));
        _toyId = icon.Id;
        _swipes = 0;
        _dir = icon.CenterX < X ? -1 : 1;
        Boredom = Clamp01(Boredom - 0.2);
    }

    void PlanSwat(DesktopIcon icon)
    {
        int side = icon.CenterX > X ? -1 : 1;       // stops on the near side of the icon
        GoTo(icon.CenterX + side * 36 * Scale, run: false);
        _planned = true;
        _toyId = icon.Id;
        Boredom = Clamp01(Boredom - 0.2);
    }

    void Hit(DesktopIcon icon, bool push)
    {
        for (int i = 0; i < 5; i++)
        {
            double a = R(0, 2 * Math.PI);
            Particles.Add(new Particle
            {
                Kind = ParticleKind.Spark, Life = 0.35, Size = R(0.7, 1.2),
                X = (icon.CenterX - X) / Scale + Math.Cos(a) * 9, Y = (icon.CenterY - Y) / Scale + Math.Sin(a) * 9,
                VX = Math.Cos(a) * 55, VY = Math.Sin(a) * 55
            });
        }
        if (push) IconHit?.Invoke(icon.Id);
    }

    /// <summary>Walks towards the cursor side but never past the edge. False when stuck at it.</summary>
    bool Advance(double dt)
    {
        double x = X + VX * dt;
        x = VX > 0 ? Math.Min(x, Math.Max(X, MaxX)) : Math.Max(x, Math.Min(X, MinX));
        bool moved = Math.Abs(x - X) > 0.001;
        X = x;
        return moved;
    }

    void GoTo(double x, bool run)
    {
        _targetX = Math.Clamp(OutOfFire(x), MinX, MaxX);
        _eatPlan = _firePlan = _homePlan = _company = false;
        _gift = Gift.None;
        _catchAt = 0;
        _hop = 0;
        Enter(run ? CatState.Run : CatState.Walk, 40);
    }

    void EndHunt()
    {
        _huntCooldown = R(15, 40);
        Boredom = Clamp01(Boredom - 0.5);
        Enter(CatState.Sit, R(3, 7));
    }

    void UpdateState(double dt, double cvx, double cvy)
    {
        if (State is not (CatState.Air or CatState.Dragged))
        {
            if (!StayOnSupport()) { Jump(0, 0, pounce: false); return; }
        }

        double dx = Aim.X - X, aimY = Aim.Y;
        switch (State)
        {
            case CatState.Home: UpdateHome(dt); break;

            case CatState.Idle:
            case CatState.Sit:
            case CatState.Groom:
            case CatState.Stretch:
                if (_t > _dur) ChooseNext();
                break;

            case CatState.Sleep:
                if (_petMeter < 130) Emit(dt, 1.7, ParticleKind.Zed);
                if (!UserAway && (_t > _dur || (_t > 20 && Energy >= 1 && !Night))) Enter(CatState.Stretch, 1.8);
                break;

            case CatState.Box:
                if (!BoxReady || Math.Abs(Box!.X - X) > 30 * Scale) { Enter(CatState.Idle, 1); break; }
                if (Napping && _petMeter < 130) Emit(dt, 1.9, ParticleKind.Zed);
                if (_greet || (!UserAway && _t > _dur)) HopOut();
                break;

            case CatState.Lounge:
                if (Support <= 0 || (!UserAway && _t > _dur)) ChooseNext();
                break;

            case CatState.Belly:
                if (_t > _dur) Enter(CatState.Stretch, 1.8);
                break;

            case CatState.Cuddle:
            case CatState.Lick:
            case CatState.Spar:
            case CatState.Tag:
                UpdateTogether(dt);
                break;

            case CatState.Scratch:
            {
                if (_t > _dur) { Enter(CatState.Idle, R(0.5, 1.5)); break; }
                int strokes = (int)(_t * ClawRate / Math.PI);
                if (strokes == _strokes || _t < 0.5) break;
                _strokes = strokes;
                Particles.Add(new Particle { Kind = ParticleKind.Claw, Life = 2.2, Size = R(0.7, 1.1), X = _dir * (42 + R(-7, 7)), Y = R(0, 3) });
                break;
            }

            case CatState.Spin:
            {
                if (_t > _dur)
                {
                    Boredom = Clamp01(Boredom - 0.3);
                    Say("?");                   // where did it go
                    Enter(CatState.Sit, R(3, 6));
                    break;
                }
                _dir = (int)(_t / 0.3) % 2 == 0 ? _spinDir : -_spinDir;
                VX = _dir * 45 * Scale;
                Advance(dt);
                break;
            }

            case CatState.Walk:
            case CatState.Run:
            {
                if (_planned && _toyId == PreyId)
                {
                    if (!PreyInReach) { Enter(CatState.Idle, R(0.5, 1.5)); break; }
                    double flyX = Prey!.Value.CenterX;           // it does not wait in one place
                    if (Math.Abs(flyX - X) > 52 * Scale) _targetX = Math.Clamp(flyX + (flyX > X ? -36 : 36) * Scale, MinX, MaxX);
                    else _targetX = X;
                }
                double speed = (State == CatState.Run ? 330 : 62) * Scale;
                double left = _targetX - X;
                if (_catchAt > 0 && Time > _catchAt) { Enter(CatState.Idle, 0.4); break; }      // too far, it has fallen
                if (Math.Abs(left) <= speed * dt + 1 || _t > _dur)
                {
                    if (_catchAt > 0) { double at = _catchAt; Enter(CatState.Crouch, 9); _catchAt = at; }
                    else if (_homePlan) EnterPath();
                    else if (_planned) Enter(CatState.Crouch, _ballFun > 0 ? 0.35 : R(0.5, 0.9));
                    else if (_eatPlan)
                    {
                        if (FoodReady) Enter(CatState.Eat, R(6, 10)); else Enter(CatState.Sit, 2);
                    }
                    else if (_firePlan) WarmUp();
                    else if (_gift != Gift.None) ContinueGift();
                    else if (_begging || _company) ArriveToUser();
                    else if (_visit == Visit.None || !FollowFriend()) { _visit = Visit.None; Enter(CatState.Idle, R(0.6, 2.5)); }
                    break;
                }
                _dir = Math.Sign(left);
                speed *= Math.Clamp((1 + Facing * _dir) / 2, State == CatState.Run ? 0.5 : 0.12, 1);     // turns round almost on the spot
                VX = _dir * speed;
                X += VX * dt;
                break;
            }

            case CatState.Stalk:
            {
                if (SneakEnds()) break;
                if (Math.Abs(dx) > 8 * Scale) _dir = Math.Sign(dx);
                bool tooHigh = aimY < Y - 330 * Scale;
                if (_t > _dur || (tooHigh && _t > 2)) { EndHunt(); break; }
                if (Math.Abs(dx) > 150 * Scale)
                {
                    VX = _dir * (_sneak ? Math.Abs(dx) > 480 * Scale ? 170 : 70 : Math.Abs(dx) > 350 * Scale ? 230 : 95) * Scale;
                    // At the edge of a window: jump off after the prey
                    if (!Advance(dt) && !tooHigh) Enter(CatState.Wiggle, R(0.6, 1.1));
                }
                else if (!tooHigh) Enter(CatState.Wiggle, R(0.6, 1.1));
                else VX = 0;
                break;
            }

            case CatState.Wiggle:
                if (SneakEnds()) break;
                if (Math.Abs(dx) > 8 * Scale) _dir = Math.Sign(dx);
                if (_t > _dur) Pounce();
                break;

            case CatState.Crouch:
                if (_catchAt > 0) { WaitForSnow(); break; }
                if (!_planned || !AimJump()) { Enter(CatState.Idle, R(0.5, 1.5)); break; }
                if (Math.Abs(_jumpX - X) > 5 * Scale) _dir = Math.Sign(_jumpX - X);
                if (_t > _dur) Leap();
                break;

            case CatState.Air:
            {
                double previousY = Y;
                VY += Gravity * Scale * dt;
                X += VX * dt;
                Y += VY * dt;
                if (_toyId != 0 && VY >= 0)
                {
                    if (FindIcon(_toyId) is DesktopIcon swatted && (_toyId != SnowballId || Math.Abs(swatted.CenterX - X) < 70 * Scale && Math.Abs(Y - swatted.CenterY - 80 * Scale) < 60 * Scale))
                        Hit(swatted, push: true);
                    _toyId = 0;
                }
                if (Swatting && VY > 420 * Scale) Swatting = false;
                if (X < EdgeLeft) { X = EdgeLeft; VX = Math.Abs(VX) * 0.3; }
                if (X > EdgeRight) { X = EdgeRight; VX = -Math.Abs(VX) * 0.3; }
                if (TryLand(previousY))
                {
                    bool pounced = _pouncing;
                    if (_hop == 1 && BoxReady && Math.Abs(Box!.X - X) < 25 * Scale)
                    {
                        X = Box.X;
                        Enter(CatState.Box, R(20, 60) * (Night || Nap ? 2.5 : 1));
                        break;
                    }
                    Enter(CatState.Land, pounced ? 0.18 : 0.3);
                    _pouncing = pounced;
                }
                break;
            }

            case CatState.Land:
                if (_t <= _dur) break;
                if (_sneak) { if (!SneakEnds()) LoseQuarry(); break; }
                if (!_pouncing)
                {
                    if (_begging) GoTo(CursorSpot, run: Math.Abs(_cx - X) > 350 * Scale);
                    else Enter(CatState.Idle, R(0.8, 2));
                    break;
                }
                if (CanBat()) Enter(CatState.Bat, R(2, 4));
                else if (_pounces < 4) Enter(CatState.Stalk, 5);
                else EndHunt();
                break;

            case CatState.Bat:
                if (Math.Abs(dx) > 12 * Scale) _dir = Math.Sign(dx);
                if (_t > _dur) EndHunt();
                else if (!CanBat())
                {
                    if (_pounces < 4) Enter(CatState.Stalk, 5); else EndHunt();
                }
                break;

            case CatState.Chase:
            {
                if (Ball is not Ball b || b.Held || _t > _dur || b.Support != Support && b.Resting || _ballFun <= 0)
                {
                    Enter(CatState.Idle, 0.3);
                    break;
                }
                double gap = b.X - X;
                if (Math.Abs(gap) > 6 * Scale) _dir = Math.Sign(gap);
                bool near = Math.Abs(gap) < 38 * Scale, stuck = false;
                if (!near)
                {
                    VX = _dir * (Math.Abs(gap) > 130 * Scale ? 310 : 120) * Scale;
                    stuck = !Advance(dt);
                }
                if (near || (stuck && Math.Abs(gap) < 75 * Scale))
                {
                    if (Y - b.Y < 70 * Scale) Enter(CatState.Kick, R(0.22, 0.45)); else VX = 0;
                }
                else if (stuck) VX = 0;
                break;
            }

            case CatState.Kick:
                if (_t <= _dur) break;
                if (Ball is Ball prey && !prey.Held && Math.Abs(prey.X - X) < 85 * Scale && Math.Abs(prey.Y - Y) < 75 * Scale) KickBall(prey);
                Enter(CatState.Idle, R(0.15, 0.7));
                break;

            case CatState.Eat:
                if (!FoodReady || Math.Abs(Bowl!.X - X) > 75 * Scale) { Enter(CatState.Sit, R(1, 3)); break; }
                _dir = Bowl.X < X ? -1 : 1;
                Bowl.Eat(dt / 30);
                Hunger = Clamp01(Hunger - dt / 9);
                if (_t < _dur && Hunger > 0) break;
                for (int i = 0; i < 2; i++) Emit(1, 0, ParticleKind.Heart);
                GrowFond(0.005);
                Enter(CatState.Groom, R(3, 6));             // washes up after the meal
                break;

            case CatState.Paw:
            {
                if (_t > _dur || FindIcon(_toyId) is not DesktopIcon toy || Math.Abs(toy.CenterX - X) > 80 * Scale)
                {
                    Enter(CatState.Sit, R(2, 5));
                    break;
                }
                int swipes = (int)((_t * PawRate + 1) / (2 * Math.PI));
                if (swipes == _swipes) break;
                _swipes = swipes;
                Hit(toy, push: swipes == 2);        // one real push per game, the rest are just pats
                break;
            }

            case CatState.Rub: UpdateRub(dt); break;

            case CatState.Petted:
                if (_petIdle > 1.6) Enter(CatState.Sit, R(3, 6));
                break;

            case CatState.Dragged:
            {
                double k = 1 - Math.Exp(-dt * 25);
                X += (_cx - X) * k;
                Y += (_cy - ScruffY * Scale - Y) * k;
                _dragVX += (cvx - _dragVX) * Math.Min(1, dt * 12);
                _dragVY += (cvy - _dragVY) * Math.Min(1, dt * 12);
                break;
            }
        }
    }

    bool CanBat() => Math.Abs(_cx - X) < 75 * Scale && _cy > Y - 115 * Scale && _cy < Y + 20 * Scale;

    void Pounce()
    {
        _pounces++;
        const double T = 0.42;
        double dx = Math.Clamp(Aim.X - X - _dir * 30 * Scale, -260 * Scale, 260 * Scale);
        double dy = Math.Clamp(Aim.Y + 40 * Scale - Y, -200 * Scale, -25 * Scale);
        Jump(dx / T, (dy - 0.5 * Gravity * Scale * T * T) / T, pounce: true);
    }

    void ChooseNext()
    {
        CatState prev = State;
        if (_greet)
        {
            _greet = false;
            Call();
            if (_missed > 0 && State == CatState.Walk) State = CatState.Run;       // cannot wait
            return;
        }
        // Closer than the place it runs to by more than the last step of the run, or it would never get out
        if (FireX is double hot && Support == 0 && Math.Abs(X - hot) < 50 * Scale) { GoTo(X, run: true); return; }
        if (_ballFun > 0)
        {
            if (FollowBall()) return;
            _ballFun = 0;
        }
        if (_visit != Visit.None)
        {
            if (FollowFriend()) return;
            _visit = Visit.None;
        }
        if (UserAway && _rnd.NextDouble() < 0.6) { Enter(CatState.Sleep, 60); return; }
        if (Hunger > 0.6 && FoodReady && _rnd.NextDouble() < 0.7) { GoEat(); return; }
        var reachable = Reachable();
        var windows = reachable.FindAll(q => q.Id > 0);
        var rows = reachable.FindAll(q => q.Id < 0);
        var atPaw = IconsAtPaw();
        var toSwat = IconsToSwat();
        double mood = Night ? 0.25 : Morning || Evening ? 1.6 : Nap ? 0.5 : 1;
        double sleepy = Night ? 6 : Nap ? 3 : 1;
        double lively = Energy > 0.2 ? (0.5 + Boredom) * mood : 0;
        bool hungry = Hunger > 0.6 && Bowl is { Food: <= 0.05 };
        double room = MaxX - MinX > 20 * Scale ? 1 : 0;      // nowhere to walk on a single icon
        var pal = Friend is Cat q0 && q0.World == World ? q0 : null;
        bool palFree = pal is not null && pal.Welcomes(Visit.Cuddle);
        var options = new (double w, Action go)[]
        {
            ((Energy < 0.25 ? 12 : Energy < 0.5 ? 1.5 : 0.25) * sleepy * Temper.Sleepy, () => Enter(CatState.Sleep, R(45, 120) * (Night ? 3 : 1))),
            (Ball is not null && Energy > 0.3 ? 3 * Boredom * mood * Temper.Playful : 0, () => { _ballFun = R(15, 35); if (!FollowBall()) { _ballFun = 0; Enter(CatState.Sit, 2); } }),
            (3 * room, () => GoTo(R(MinX, MaxX), run: false)),
            (3 * room, () => GoTo(X + (_rnd.Next(2) * 2 - 1) * R(120, 400) * Scale, run: false)),
            (prev == CatState.Sit ? 0.3 : 3, () => Enter(CatState.Sit, R(4, 12))),
            (prev == CatState.Groom ? 0 : prev == CatState.Sit ? 4 : 1, () => Enter(CatState.Groom, R(3, 7))),
            (prev == CatState.Stretch ? 0 : Morning ? 1.5 : 0.6, () => Enter(CatState.Stretch, 1.8)),
            // up onto a window, from one window to another, or back down
            (windows.Count > 0 && Energy > 0.2 ? JumpWeight * Temper.Climbing * (Support == 0 ? 1 : 0.4) : 0,
                () => PlanJumpTo(windows[_rnd.Next(windows.Count)])),
            (rows.Count > 0 && Energy > 0.2 ? JumpWeight * Temper.Climbing * (Support == 0 ? 0.7 : 0.4) : 0,
                () => PlanJumpTo(rows[_rnd.Next(rows.Count)])),
            // icons are toys
            (atPaw.Count > 0 ? 5 * lively * Temper.Mischief : 0, () => PlayWithPaw(atPaw[_rnd.Next(atPaw.Count)])),
            (toSwat.Count > 0 ? 2 * lively * Temper.Mischief : 0, () => PlanSwat(toSwat[_rnd.Next(toSwat.Count)])),
            (Support == 0 ? 0 : Support <= Scene.BranchId ? 5 : 1, PlanJumpDown),       // a tree is climbed for a while, not to live there
            // window habits; the tail must not hang over the window's buttons
            (Support > 0 ? 1.5 * mood * Temper.Mischief : 0, () => { _strokes = 0; Enter(CatState.Scratch, R(2, 4)); }),
            (Support > 0 && _ground.Right - X > 190 * Scale && X - _ground.Left > 30 * Scale ? 3 * Temper.Sleepy : 0, () => Enter(CatState.Lounge, R(12, 35))),
            (Support == 0 || _ground.Right - _ground.Left > 130 * Scale ? Temper.Sleepy : 0, () => { _bellyRub = 0; Enter(CatState.Belly, R(6, 14)); }),
            (Energy > 0.35 ? 1.5 * Boredom * mood * room * Temper.Playful : 0, () => { _spinDir = _dir; Enter(CatState.Spin, R(2.2, 4)); }),
            (BoxReady && !BoxTaken ? (sleepy > 1 ? 4 : 2) * (BadWeather ? 1.6 : 1) * Temper.Hiding : 0, GoToBox),
            // the living wallpaper
            (PreyInReach && Energy > 0.15 ? 14 * (0.5 + Boredom) * (Night ? 0.5 : 1) * Temper.Playful : 0, () => PlanSwat(Prey!.Value)),
            (FireX is double fire && fire > World.Left && fire < World.Right && Support == 0 && !ByFire ? Night || Evening ? 5 : 1.5 : 0, GoToFire),
            (QuarryInReach && Energy > 0.15 ? Quarry!.Value.Flees ? 6 : 16 * (0.5 + Boredom) : 0, GoSneak),
            (Wonder is not null && !_wondered ? 30 : 0, () => { _wondered = true; Enter(CatState.Sit, R(6, 12)); if (_rnd.Next(2) == 0) Say("Мр?"); }),
            (HomeWish, GoHome),
            // sudden dash across the desktop
            (Energy > 0.4 ? 2.5 * Boredom * room * mood * Temper.Playful : 0, () => { Boredom = Clamp01(Boredom - 0.4); GoTo(R(MinX, MaxX), run: true); }),
            // the other cat: caresses, a mock fight with a chase, a nap side by side
            (palFree ? (1.2 + 2 * Lonely) * Temper.Tender : 0, () => GoVisit(Visit.Cuddle)),
            (palFree && Energy > 0.3 && pal!.Energy > 0.25 ? 4 * Boredom * mood * Temper.Mischief : 0, () => GoVisit(Visit.Play)),
            (pal is { State: CatState.Sleep } && Energy < 0.85 ? (Energy < 0.5 ? 6 : 1.5) * sleepy : 0, () => GoVisit(Visit.Nap)),
            (Crowded ? 12 * room : 0, () => GoTo(X + (X < Friend!.X ? -1 : 1) * R(90, 220) * Scale, run: false)),
            (CompanyWish, KeepCompany),
            (GiftWish, GoFetch),
            // comes to the cursor to ask for attention
            (Night || UserAway ? 0 : (Lonely > 0.4 ? 4 * Lonely * Temper.Tender : 0) + (hungry ? 4 : 0), () => { _begging = true; GoTo(CursorSpot, run: false); }),
        };
        double total = 0;
        foreach (var o in options) total += o.w;
        double pick = _rnd.NextDouble() * total;
        foreach (var o in options)
        {
            pick -= o.w;
            if (pick > 0) continue;
            o.go();
            return;
        }
        Enter(CatState.Sit, 3);
    }

    // ---------------------------------------------------------------- animation

    Pose TargetPose() => State switch
    {
        CatState.Idle or CatState.Walk => Pose.Stand,
        CatState.Run => Pose.Run,
        CatState.Sit => Pose.Sit,
        CatState.Groom => Pose.Groom,
        CatState.Stretch => Pose.Stretch,
        CatState.Sleep => Pose.Sleep,
        CatState.Stalk or CatState.Wiggle => Pose.Stalk,
        CatState.Crouch => Pose.Crouch,
        CatState.Chase or CatState.Tag => Math.Abs(VX) > 200 * Scale ? Pose.Run : Pose.Stand,
        CatState.Kick => Pose.Kick,
        CatState.Eat => Pose.Eat,
        CatState.Scratch => Pose.Scratch,
        CatState.Lounge => Pose.Lounge,
        CatState.Belly => Pose.Belly,
        CatState.Spin => Pose.Spin,
        CatState.Box => Napping ? Pose.BoxNap : Pose.BoxSit,
        CatState.Air when Swatting => Pose.Swat,
        CatState.Air => _pouncing || VY < -100 * Scale ? Pose.Leap : Pose.Fall,
        CatState.Land => Pose.Land,
        CatState.Bat or CatState.Paw => Pose.Bat,
        CatState.Petted => Pose.Petted,
        CatState.Rub => Pose.Rub,
        CatState.Cuddle => Pose.Cuddle,
        CatState.Lick => Pose.Lick,
        CatState.Spar => Pose.Spar,
        CatState.Dragged => Pose.Dangle,
        CatState.Home => Inside ? Pose.Sleep : Pose.Run,
        _ => Pose.Stand
    };

    void UpdatePose(double dt)
    {
        double rate = State switch
        {
            CatState.Air or CatState.Land => 20,
            CatState.Dragged or CatState.Bat or CatState.Paw or CatState.Run or CatState.Chase or CatState.Kick or CatState.Spar or CatState.Tag => 12,
            CatState.Spin => 14,
            CatState.Sleep or CatState.Stretch or CatState.Lounge => 3.5,
            _ => 7
        };
        _base.MoveTowards(TargetPose(), 1 - Math.Exp(-dt * rate));
        double turnTime = State is CatState.Idle or CatState.Walk or CatState.Sit or CatState.Crouch or CatState.Cuddle or CatState.Petted ? 0.45 : 0.24;
        double turnStep = dt * 2 / turnTime, headStep = turnStep * 1.25;
        _turn += Math.Clamp(_dir - _turn, -turnStep, turnStep);
        _headTurn += Math.Clamp(_dir - _headTurn, -headStep, headStep);
        Facing = Math.Sin(_turn * Math.PI / 2);
        HeadFacing = Math.Sin(_headTurn * Math.PI / 2);

        var p = _base.Clone();

        // Breathing
        double breath = State == CatState.Sleep ? Math.Sin(Time * 1.9) * 1.1 : Math.Sin(Time * 3.2) * 0.5;
        p[P.ChestR] += breath;
        p[P.HipR] += breath * 0.7;
        p[P.HeadY] -= breath * 0.6;

        AddGait(p, dt);
        AnimateTogether(p);

        switch (State)
        {
            case CatState.Groom:
            {
                double lick = Math.Sin(_t * 9);
                p[P.HeadY] += lick * 2.5;
                p[P.HeadTilt] += lick * 4;
                p[P.FrontNearY] -= lick * 2;
                break;
            }
            case CatState.Wiggle:
                p[P.HipX] += Math.Sin(_t * 26) * 2.6;
                p[P.HipY] -= 4;
                break;
            case CatState.Crouch:
                p[P.HipX] += Math.Sin(_t * 18) * 1.2;
                break;
            case CatState.Bat:
            {
                double swipe = Math.Sin(_t * 13);
                double px = Math.Clamp((_cx - X) / Scale * _dir, 18, 48);
                double py = Math.Clamp((_cy - Y) / Scale, -80, -6);
                p[P.FrontNearX] += (px - Pose.Bat[P.FrontNearX]) * 0.8 + swipe * 8;
                p[P.FrontNearY] += (py - Pose.Bat[P.FrontNearY]) * 0.8 - Math.Cos(_t * 13) * 7;
                break;
            }
            case CatState.Paw:
                if (FindIcon(_toyId) is DesktopIcon toy)
                {
                    // Raise, then tap: the paw touches the icon when the hit is counted
                    double tap = 0.5 + 0.5 * Math.Cos(_t * PawRate + 1);
                    double tx = Math.Clamp((toy.CenterX - X) / Scale * _dir - 6, 14, 52);
                    double ty = Math.Clamp((toy.CenterY - Y) / Scale, -80, 14);
                    p[P.FrontNearX] += tx - 6 * (1 - tap) - Pose.Bat[P.FrontNearX];
                    p[P.FrontNearY] += ty - 22 * (1 - tap) - Pose.Bat[P.FrontNearY];
                }
                break;
            case CatState.Kick:
                if (Ball is Ball b)
                {
                    // Raises the paw, then slaps at the end of the state
                    double hit = Clamp01((_t / _dur - 0.6) / 0.4);
                    p[P.FrontNearX] += Math.Clamp((b.X - X) / Scale * _dir - 8, 18, 48) - Pose.Kick[P.FrontNearX];
                    p[P.FrontNearY] += Math.Clamp((b.Y - Y) / Scale - 12, -70, -6) - 22 * (1 - hit) - Pose.Kick[P.FrontNearY];
                }
                break;
            case CatState.Scratch:
            {
                double a = Math.Sin(_t * ClawRate) * Clamp01(_t * 2);
                p[P.FrontNearX] += a * 8;
                p[P.FrontFarX] -= a * 8;
                p[P.FrontNearY] -= Math.Max(0, Math.Cos(_t * ClawRate)) * 5;
                p[P.FrontFarY] -= Math.Max(0, -Math.Cos(_t * ClawRate)) * 5;
                p[P.ChestY] += Math.Abs(a);
                break;
            }
            case CatState.Lounge:
                p[P.FrontNearX] += Math.Sin(_t * 1.7) * 3;
                break;
            case CatState.Belly:
                // Kneads the air and rolls from side to side
                p[P.FrontNearY] += Math.Sin(_t * 4) * 4;
                p[P.FrontFarY] -= Math.Sin(_t * 4) * 4;
                p[P.BackNearY] += Math.Sin(_t * 2.3) * 2.5;
                p[P.BackNearX] += Math.Sin(_t * 1.4) * 3;
                p[P.BackFarX] += Math.Sin(_t * 1.4 + 0.5) * 3;
                p[P.HeadTilt] += Math.Sin(_t * 1.4) * 8;
                break;
            case CatState.Box when !Napping:
                p[P.HeadY] += Math.Max(0, Math.Sin(_t * 0.9)) * 13;      // hides and peeks out
                break;
            case CatState.Eat:
                p[P.HeadY] += Math.Sin(_t * 11) * 1.3;
                p[P.HeadTilt] += Math.Sin(_t * 5.5) * 2;
                break;
            case CatState.Petted:
                // Pushes the head into the hand
                p[P.HeadX] += Math.Clamp(((_cx - X) / Scale * _dir - 16) * 0.15, -6, 6) + Math.Sin(_t * 3) * 1.5;
                p[P.HeadTilt] += Math.Sin(_t * 3) * 8;
                break;
            case CatState.Rub:
                p[P.HeadTilt] += Math.Sin(_t * 2.6) * 9;
                p[P.HeadY] += Math.Sin(_t * 2.6) * 3;
                break;
            case CatState.Air when Swatting:
                // The paw swings down over the icon around the highest point
                p[P.FrontNearX] += Math.Clamp(VY / Scale / 420, -1, 1) * 5;
                p[P.FrontNearY] += Math.Clamp(VY / Scale / 420, -1, 1) * 14;
                break;
            case CatState.Air:
                p[P.Rot] += Math.Clamp(VY / Scale / 22, -28, 22) * Math.Min(1, Math.Abs(VX) / (150 * Scale));
                break;
            case CatState.Dragged:
                p[P.BackNearX] += Math.Sin(Time * 5) * 4;
                p[P.BackFarX] -= Math.Sin(Time * 5 + 0.6) * 4;
                p[P.FrontNearY] += Math.Sin(Time * 4) * 2;
                break;
        }

        // Pendulum while held
        double pull = State == CatState.Dragged ? Math.Clamp(_dragVX / Scale / 25, -45, 45) : 0;
        _dragAngV += ((pull - DragAngle) * 90 - _dragAngV * 9) * dt;
        DragAngle += _dragAngV * dt;

        // Blinking
        _blinkIn -= dt;
        if (_blinkIn < 0) { _blinkIn = R(1.5, 6); _blink = 0.16; }
        if (_blink > 0) { _blink -= dt; p[P.Eye] *= 0.1; }

        UpdateGaze(p, dt);
        Pose = p;
    }

    void UpdateGaze(Pose p, double dt)
    {
        double lx = 4, ly = 0;
        double hx = X + p[P.HeadX] * _dir * Scale, hy = Y + p[P.HeadY] * Scale;
        // Before a jump the cat measures the distance with its eyes
        double gx = _cx, gy = _cy;
        if (_catchAt > 0 && Snowball is DesktopIcon snow) { gx = snow.CenterX; gy = snow.CenterY; }
        else if (State == CatState.Crouch) { gx = _jumpX; gy = _jumpY; }
        else if (_toyId != 0 && FindIcon(_toyId) is DesktopIcon icon) { gx = icon.CenterX; gy = icon.CenterY; }
        else if (Friend is Cat pal && (_visit != Visit.None || State is CatState.Spar or CatState.Tag)) { gx = pal.X; gy = pal.Y - 65 * Scale; }
        else if (_ballFun > 0 && Ball is Ball yarn) { gx = yarn.X; gy = yarn.Y - Ball.R * Scale; }
        else if ((_sneak || _cursorSpeed < 30) && Quarry is Quarry guest) { gx = guest.X; gy = guest.Y - 15 * Scale; }
        else if (_cursorSpeed < 30 && Wonder is Point wonder) { gx = wonder.X; gy = wonder.Y; }
        else if (_cursorSpeed < 30 && Prey is DesktopIcon prey) { gx = prey.CenterX; gy = prey.CenterY; }
        else if (_cursorSpeed < 30 && ByFire) { gx = FireX!.Value; gy = Y - 25 * Scale; }
        double dx = (gx - hx) * _dir, dy = gy - hy, dist = Math.Sqrt(dx * dx + dy * dy);
        bool watches = State is not (CatState.Sleep or CatState.Groom or CatState.Stretch or CatState.Petted or CatState.Rub or CatState.Eat or CatState.Cuddle or CatState.Lick);
        if (watches && (dist < 1100 * Scale || Wonder is not null) && dist > 1)
        {
            double near = Math.Min(1, dist / (60 * Scale));
            lx = dx / dist * 6 * near;
            ly = dy / dist * 4 * near;
        }
        else if (State == CatState.Sleep) lx = 2;
        double k = 1 - Math.Exp(-dt * 9);
        LookX += (lx - LookX) * k;
        LookY += (ly - LookY) * k;
        double pupil = State is CatState.Stalk or CatState.Wiggle or CatState.Bat or CatState.Air or CatState.Dragged or CatState.Spar or CatState.Tag ? 1 : 0.45;
        Pupil += (pupil - Pupil) * k;
    }

    void AddGait(Pose p, double dt)
    {
        double speed = State == CatState.Spin ? 210 : State is CatState.Walk or CatState.Run or CatState.Stalk or CatState.Chase or CatState.Tag or CatState.Rub or CatState.Home ? Math.Abs(VX) / Scale : 0;
        _gaitAmount += ((speed > 1 ? 1 : 0) - _gaitAmount) * (1 - Math.Exp(-dt * 10));
        bool run = speed > 180;
        double stride = run ? 50 : State == CatState.Walk ? 30 : 24;
        // Cadence follows the ground speed, so paws do not slide
        _gait = (_gait + speed * dt * StanceShare / stride) % 1;
        if (_gaitAmount < 0.01) return;

        double a = _gaitAmount, lift = run ? 14 : 8.5;
        void Foot(P x, P y, double phase)
        {
            double f = (_gait + phase) % 1, ox, oy = 0;
            if (f < StanceShare) ox = 0.5 - f / StanceShare;
            else
            {
                double s = (f - StanceShare) / (1 - StanceShare);
                ox = -0.5 + s * s * (3 - 2 * s);
                oy = -Math.Sin(Math.Pow(s, 0.8) * Math.PI) * lift;      // up quickly, down softly
            }
            p[x] += ox * stride * a;
            p[y] += oy * a;
        }

        if (run)
        {
            Foot(P.BackNearX, P.BackNearY, 0);
            Foot(P.BackFarX, P.BackFarY, 0.1);
            Foot(P.FrontNearX, P.FrontNearY, 0.5);
            Foot(P.FrontFarX, P.FrontFarY, 0.6);
            double w = Math.Sin(_gait * 2 * Math.PI);
            // The back bends and straightens with every bound
            double flex = Math.Cos(_gait * 2 * Math.PI);
            p[P.HipX] += flex * 3.5 * a;
            p[P.ChestX] -= flex * 2.5 * a;
            p[P.HeadX] -= flex * 1.5 * a;
            p[P.HipY] += (w * 4.5 - 1) * a;
            p[P.ChestY] -= (w * 4.5 + 1) * a;
            p[P.HeadY] -= (Math.Sin(_gait * 2 * Math.PI - 0.5) * 3 + 1) * a;
            p[P.TailAngle] += Math.Sin(_gait * 2 * Math.PI - 1) * 9 * a;
        }
        else
        {
            Foot(P.BackNearX, P.BackNearY, 0);
            Foot(P.FrontNearX, P.FrontNearY, 0.75);
            Foot(P.BackFarX, P.BackFarY, 0.5);
            Foot(P.FrontFarX, P.FrontFarY, 0.25);
            double w = Math.Sin(_gait * 4 * Math.PI);
            // Hips and shoulders sink onto the paw in turn; the head follows a little later
            p[P.HipY] += w * 1.5 * a;
            p[P.ChestY] -= w * 1.5 * a;
            p[P.ChestX] += Math.Cos(_gait * 4 * Math.PI) * 0.7 * a;
            p[P.HeadY] -= Math.Sin(_gait * 4 * Math.PI - 0.9) * 1.6 * a;
            p[P.HeadX] += Math.Cos(_gait * 4 * Math.PI - 0.9) * 1.1 * a;
            p[P.HeadTilt] += Math.Sin(_gait * 2 * Math.PI) * 1.8 * a;
            p[P.TailAngle] += Math.Sin(_gait * 2 * Math.PI) * 4 * a;
        }
    }

    // ---------------------------------------------------------------- particles

    void Say(string text)
    {
        Particles.RemoveAll(q => q.Kind == ParticleKind.Text);
        Particles.Add(new Particle
        {
            Kind = ParticleKind.Text, Text = text, Life = 1.8,
            X = Pose[P.HeadX] * _dir, Y = Math.Min(Pose[P.HeadY], TargetPose()[P.HeadY]) - 36, VY = -9
        });
    }

    void Emit(double dt, double every, ParticleKind kind)
    {
        _emit += dt;
        if (_emit < every) return;
        _emit = 0;
        Particles.Add(new Particle
        {
            Kind = kind, Size = R(0.7, 1.15), Life = kind == ParticleKind.Zed ? 2.6 : 1.6,
            X = Pose[P.HeadX] * _dir + R(-12, 12), Y = Pose[P.HeadY] - 24,
            VX = kind == ParticleKind.Zed ? 7 * _dir : R(-8, 8), VY = kind == ParticleKind.Zed ? -15 : -28
        });
    }

    void UpdateParticles(double dt)
    {
        foreach (var q in Particles) { q.Age += dt; q.X += q.VX * dt; q.Y += q.VY * dt; }
        Particles.RemoveAll(q => q.Age >= q.Life);
    }
}
