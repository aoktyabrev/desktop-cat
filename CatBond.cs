using System;

namespace DesktopCat;

/// <summary>Affection for the user. It only grows, from strokes and meals: nobody is punished for a holiday.
/// A cat that is fond of the user comes by itself, rubs against the cursor, brings the ball and misses them.</summary>
public sealed partial class Cat
{
    const double Fond = 0.2;             // from here on the cat shows its affection
    const double LongHours = 2;          // an absence worth a warm welcome

    /// <summary>0 a stranger .. 1 the best friend. Saved between runs.</summary>
    public double Bond;

    /// <summary>One to five hearts for the menu.</summary>
    public string Hearts
    {
        get { int n = Math.Min(5, 1 + (int)(Bond * 5)); return new string('♥', n) + new string('♡', 5 - n); }
    }

    enum Gift { None, Fetch, Carry }

    Gift _gift;
    Ball? _carried;
    bool _company;               // comes without asking for anything
    double _missed;              // hours without the user, until the welcome

    /// <summary>The more there is, the slower it grows: some weeks of ordinary care to five hearts.</summary>
    void GrowFond(double share) => Bond = Clamp01(Bond + (1 - Bond) * share);

    /// <summary>The user is back after so many hours.</summary>
    public void Welcome(double hours)
    {
        _greet = true;
        if (Bond >= Fond && hours >= LongHours) _missed = hours;
    }

    bool CursorNear => Math.Abs(_cx - X) < 110 * Scale && _cy > Y - 150 * Scale && _cy < Y + 40 * Scale;

    double CompanyWish => Bond < Fond || Night || UserAway ? 0 : 0.7 * Bond * Temper.Tender;

    void KeepCompany()
    {
        GoTo(CursorSpot, run: false);
        _company = true;
    }

    /// <summary>The cat has come to the user.</summary>
    void ArriveToUser()
    {
        bool asked = _begging;
        _begging = _company = false;
        Lonely = Clamp01(Lonely - 0.3);
        if (_missed > 0)
        {
            _missed = 0;
            Say("Наконец-то!");
            Sounded?.Invoke(CatSound.Meow);
            for (int i = 0; i < 3; i++) Emit(1, 0, ParticleKind.Heart);
        }
        else if (asked)
        {
            Say(Hunger > 0.6 && Bowl is { Food: <= 0.05 } ? "Кушать!" : "Мяу?");
            Sounded?.Invoke(CatSound.Ask);
        }
        else Emit(1, 0, ParticleKind.Heart);
        if (Bond >= Fond && CursorNear) Enter(CatState.Rub, R(4, 8)); else Enter(CatState.Sit, R(5, 9));
    }

    /// <summary>Walks to and fro along the cursor, pressing against it.</summary>
    void UpdateRub(double dt)
    {
        if (_t > _dur || !CursorNear) { Enter(CatState.Sit, R(3, 7)); return; }
        Lonely = Clamp01(Lonely - dt / 20);
        Emit(dt, 1.2, ParticleKind.Heart);
        if ((X - _cx) * _dir > 42 * Scale) _dir = -_dir;
        VX = _dir * 48 * Scale * Math.Clamp((1 + Facing * _dir) / 2, 0.12, 1);
        if (!Advance(dt)) _dir = -_dir;
    }

    // ---------------------------------------------------------------- a gift

    double GiftWish => Bond < 0.35 || Night || UserAway || Energy < 0.25 || Math.Abs(_cx - X) > 3000 * Scale
        || Ball is not { Held: false, Resting: true } b || b.Support != Support || b.X < MinX || b.X > MaxX
        || Math.Abs(CursorSpot - b.X) < 200 * Scale || _cx < World.Left || _cx > World.Right || _cy < World.Top ? 0 : 1.3 * Bond * Temper.Playful;

    void GoFetch()
    {
        double x = Ball!.X;
        GoTo(x + (X < x ? -30 : 30) * Scale, run: false);
        _gift = Gift.Fetch;
    }

    void ContinueGift()
    {
        if (_gift == Gift.Fetch)
        {
            if (Ball is not { Held: false, Resting: true } b || b.Support != Support || Math.Abs(b.X - X) > 60 * Scale) { Enter(CatState.Sit, R(1, 3)); return; }
            GoTo(CursorSpot, run: false);
            _gift = Gift.Carry;
            _carried = b;
            b.Carry(b.X, b.Y);
            return;
        }
        LetGo();
        Boredom = Clamp01(Boredom - 0.2);
        Say("Мяу!");
        Sounded?.Invoke(CatSound.Chirp);
        Emit(1, 0, ParticleKind.Heart);
        Enter(CatState.Sit, R(5, 9));                  // waits for the throw
    }

    /// <summary>Drops what it has in its mouth.</summary>
    public void LetGo()
    {
        _carried?.Drop();
        _carried = null;
    }

    /// <summary>The ball hangs in the mouth until the cat thinks of something else or the user takes it.</summary>
    void HoldGift(double dt)
    {
        if (_carried is not Ball b) return;
        if (_gift != Gift.Carry || Ball != b) { LetGo(); return; }
        if (!b.Carried) { _carried = null; Enter(CatState.Sit, R(2, 4)); return; }
        double k = 1 - Math.Exp(-dt * 14);
        double mx = X + (Pose[P.HeadX] + 15) * HeadFacing * Scale, my = Y + (Pose[P.HeadY] + 31) * Scale;
        b.Carry(b.X + (mx - b.X) * k, b.Y + (my - b.Y) * k);
    }
}

/// <summary>Tells when the user has come back. Works through sleep of the computer and restarts of the program.</summary>
public sealed class Presence(DateTime? last)
{
    /// <summary>The last time (UTC) the user touched the mouse or the keyboard.</summary>
    public DateTime? Last { get; private set; } = last;

    /// <summary>Hours of absence at the moment of return, otherwise null.</summary>
    public double? Look(DateTime now, double idleSeconds)
    {
        var there = now.AddSeconds(-idleSeconds);
        double hours = Last is DateTime l ? (there - l).TotalHours : 0;
        Last = there;
        return hours > 5 / 60.0 ? hours : null;
    }
}
