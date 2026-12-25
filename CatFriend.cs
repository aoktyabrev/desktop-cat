using System;

namespace DesktopCat;

/// <summary>What one cat wants from the other.</summary>
public enum Visit { None, Cuddle, Play, Nap }

/// <summary>Life of two cats together. A visitor walks up to its friend and starts a common state
/// for both; each of them leaves it by itself as soon as the other one is gone.</summary>
public sealed partial class Cat
{
    // Distances between two cats, model units
    const double CuddleGap = 76, SparGap = 84, NapGap = 50, TogetherLimit = 130;

    public Cat? Friend { get; private set; }

    Visit _visit;
    double _visitTime;
    int _rounds;                 // bouts left in the current game
    bool _leads;                 // decides how the bout ends
    int _blows;

    public void Befriend(Cat other)
    {
        Part();
        other.Part();
        Friend = other;
        other.Friend = this;
    }

    public void Part()
    {
        if (Friend is Cat f) { f.Friend = null; f._visit = Visit.None; }
        Friend = null;
        _visit = Visit.None;
    }

    double GapToFriend => Math.Abs(Friend!.X - X);
    bool SamePlace => Friend is Cat f && f.Support == Support && f.World == World && Math.Abs(f.Y - Y) < 3;

    /// <summary>The friend takes part in the common state and is close enough.</summary>
    bool Together => SamePlace && Friend!.State is CatState.Cuddle or CatState.Lick or CatState.Spar && GapToFriend < TogetherLimit * Scale;

    /// <summary>Sleeps with its head on the friend, so it must be drawn above.</summary>
    public bool LeansOnFriend => State == CatState.Sleep && SamePlace && Friend!.State == CatState.Sleep
                                 && GapToFriend < 70 * Scale && Math.Sign(Friend.X - X) == _dir;

    /// <summary>When both come to the cursor, they stop on its two sides.</summary>
    double CursorSpot => Friend is Cat f && f.World == World ? _cx + (X < f.X ? -45 : 45) * Scale : _cx;

    bool Crowded => SamePlace && GapToFriend < 45 * Scale && Friend!.State is not (CatState.Walk or CatState.Home);

    bool BoxTaken => Friend is Cat f && f.World == World && (f.State == CatState.Box || f._hop == 1);

    bool Welcomes(Visit v) => v == Visit.Nap
        ? State == CatState.Sleep
        : State is CatState.Idle or CatState.Walk or CatState.Sit or CatState.Groom or CatState.Lounge or CatState.Belly
          && !_begging && !_eatPlan && !_planned && !_greet && _ballFun <= 0;

    void GoVisit(Visit v)
    {
        _visit = v;
        _visitTime = 25;
        if (FollowFriend()) return;
        _visit = Visit.None;
        Enter(CatState.Sit, 2);
    }

    /// <summary>Takes the next step towards the friend. False when it is out of reach or busy.</summary>
    bool FollowFriend()
    {
        if (Friend is not Cat f || f.World != World || !f.Welcomes(_visit)) return false;
        if (f.Support != Support) return JumpAfter(f);

        double gap = (_visit == Visit.Nap ? NapGap : _visit == Visit.Play ? SparGap : CuddleGap) * Scale;
        // To sleep it lies down behind the friend's back, otherwise comes from its own side
        int side = _visit == Visit.Nap ? -f._dir : X < f.X ? -1 : 1;
        bool Fits(double x) => x >= MinX && x <= MaxX;
        if (!Fits(f.X + side * gap)) side = -side;
        double spot = f.X + side * gap;
        if (!Fits(spot)) return false;
        if (Math.Abs(spot - X) < 5 * Scale) Meet(f); else GoTo(spot, run: _visit == Visit.Play && Math.Abs(spot - X) > 250 * Scale);
        return true;
    }

    bool JumpAfter(Cat f)
    {
        if (f.Support == 0) { PlanJumpDown(); return true; }
        foreach (var p in Reachable())
        {
            if (p.Id != f.Support || f.X < p.Left || f.X > p.Right) continue;
            double lo = Math.Max(p.Left + Inset(p), EdgeLeft), hi = Math.Max(lo, Math.Min(p.Right - Inset(p), EdgeRight));
            double landing = Math.Clamp(f.X + (X < f.X ? -110 : 110) * Scale, lo, hi);
            PlanJump(p.Id, landing, landing - p.WindowLeft);
            return true;
        }
        return false;
    }

    void Meet(Cat f)
    {
        Visit v = _visit;
        _visit = Visit.None;
        switch (v)
        {
            case Visit.Nap:
                _dir = f._dir;
                f._dur = Math.Max(f._dur, f._t + 40);
                Enter(CatState.Sleep, R(45, 120) * (Night ? 3 : 1));
                break;
            case Visit.Play:
                StartBout(f, _rnd.Next(1, 4));
                break;
            default:
                double time = R(4, 9);
                bool lick = _rnd.NextDouble() < 0.45;
                Face(f);
                Enter(lick ? CatState.Lick : CatState.Cuddle, time);
                f.Enter(CatState.Cuddle, time);
                if (_rnd.Next(3) == 0) { Say("Мр?"); Sounded?.Invoke(CatSound.Chirp); }
                break;
        }
    }

    void Face(Cat f)
    {
        _dir = f.X < X ? -1 : 1;
        f._dir = -_dir;
    }

    void StartBout(Cat f, int rounds)
    {
        double time = R(2.2, 4.2);
        Face(f);
        foreach (var c in new[] { this, f })
        {
            c.Enter(CatState.Spar, time);
            c._blows = 0;
            c._leads = c == this;
            c._rounds = rounds;
        }
        if (_rnd.Next(3) == 0) f.Say("Пф!");
    }

    /// <summary>One of the two runs away and the other goes after it, or the game is over.</summary>
    void EndBout(Cat f)
    {
        Boredom = Clamp01(Boredom - 0.25);
        f.Boredom = Clamp01(f.Boredom - 0.25);
        if (_rounds <= 0 || Energy < 0.15 || f.Energy < 0.15)
        {
            Enter(CatState.Sit, R(2, 5));
            f.Enter(CatState.Groom, R(3, 5));
            return;
        }
        var (runs, hunts) = _rnd.Next(2) == 0 ? (this, f) : (f, this);
        hunts._rounds = _rounds - 1;
        runs.Flee(hunts);
        hunts.Enter(CatState.Tag, R(5, 8));
    }

    void Flee(Cat from)
    {
        int away = X < from.X ? -1 : 1;
        double room = away < 0 ? X - MinX : MaxX - X;
        if (room < 150 * Scale) away = -away;           // cornered: dashes past the other one
        GoTo(X + away * R(300, 750) * Scale, run: true);
    }

    void UpdateFriendship(double dt)
    {
        if (_visit == Visit.None) return;
        _visitTime -= dt;
        if (_visitTime <= 0 || Friend is null) { _visit = Visit.None; return; }
        // The friend notices the guest and waits for it
        if (_visit == Visit.Nap || !SamePlace || GapToFriend > 170 * Scale || !Friend.Welcomes(_visit)) return;
        var f = Friend;
        if (f._visit != Visit.None && f._visitTime < _visitTime) return;      // it is coming here itself
        if (f.State == CatState.Walk) { f.Enter(CatState.Sit, R(3, 5)); f._dir = X < f.X ? -1 : 1; }
        else f._dur = Math.Max(f._dur, f._t + 1.5);
    }

    void UpdateTogether(double dt)
    {
        switch (State)
        {
            case CatState.Cuddle:
            case CatState.Lick:
                if (_t > _dur || !Together) { Enter(CatState.Sit, R(2, 5)); break; }
                Emit(dt, 1.1, ParticleKind.Heart);
                break;

            case CatState.Spar:
            {
                if (!Together) { Enter(CatState.Sit, R(1, 3)); break; }
                if (_t > _dur && _leads) { EndBout(Friend!); break; }
                int blows = (int)((_t * SparRate + SparPhase) / (2 * Math.PI));
                if (blows == _blows) break;
                _blows = blows;
                Particles.Add(new Particle
                {
                    Kind = ParticleKind.Spark, Life = 0.35, Size = R(0.6, 1), X = _dir * SparGap / 2 + R(-6, 6), Y = -50 + R(-12, 12),
                    VX = _dir * R(10, 50), VY = R(-60, -10)
                });
                break;
            }

            case CatState.Tag:
            {
                if (!SamePlace || _t > _dur || Friend!.State is not (CatState.Run or CatState.Idle or CatState.Sit or CatState.Walk or CatState.Groom))
                {
                    Enter(CatState.Idle, R(0.5, 1.5));
                    break;
                }
                double gap = Friend.X - X;
                if (Math.Abs(gap) > 4 * Scale) _dir = Math.Sign(gap);
                if (_t < 0.35) { VX = 0; break; }           // a fair head start
                if (_t > 1 && Math.Abs(gap) < (SparGap + 8) * Scale && Math.Abs(gap) > 40 * Scale) { StartBout(Friend, _rounds); break; }
                VX = _dir * 300 * Scale * (Math.Abs(gap) < 40 * Scale ? -1 : 1);     // too close for a bout: backs off
                if (!Advance(dt)) VX = 0;
                break;
            }
        }
    }

    const double SparRate = 11;          // speed of the blows, rad/s
    double SparPhase => _leads ? 0 : Math.PI;

    void AnimateTogether(Pose p)
    {
        switch (State)
        {
            case CatState.Cuddle:
                p[P.HeadX] += Math.Sin(_t * 2.2) * 2;
                p[P.HeadY] += Math.Cos(_t * 2.2) * 1.5;
                p[P.HeadTilt] += Math.Sin(_t * 2.2) * 6;
                break;
            case CatState.Lick:
            {
                double lick = Math.Sin(Time * 9);
                p[P.HeadY] += lick * 3;
                p[P.HeadTilt] += lick * 5;
                break;
            }
            case CatState.Spar:
            {
                // Blows in turn; the one who waits leans back
                double a = _t * SparRate + SparPhase, swipe = Math.Sin(a);
                p[P.FrontNearX] += swipe * 9;
                p[P.FrontNearY] -= Math.Cos(a) * 11;
                p[P.HeadX] += swipe * 2.5 - 2;
                p[P.HeadTilt] -= swipe * 4;
                p[P.ChestX] += swipe * 1.5;
                break;
            }
        }
    }
}
