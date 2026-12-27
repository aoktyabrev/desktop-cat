using System;
using System.Collections.Generic;

namespace DesktopCat;

/// <summary>A thing that falls, stands on the floor or a window and can be carried with the mouse.
/// X and Y are the point where it touches the ground, in physical pixels.</summary>
public abstract class Thing
{
    const double Gravity = 1900;

    public double X, Y, VX, VY;
    public double Scale = 1.3;
    public Bounds World;
    /// <summary>In somebody's hand or mouth.</summary>
    public bool Held => InHand || Carried;
    public bool InHand { get; private set; }
    public bool Carried { get; private set; }
    /// <summary>Window underneath, 0 for the floor or the air.</summary>
    public long Support { get; private set; }
    public bool Resting { get; private set; }

    double _supportLeft, _gripX, _gripY, _holdX, _holdY;

    protected abstract double Radius { get; }          // model units
    protected abstract double Bounciness { get; }
    protected virtual void Moved(double dx) { }
    protected virtual double Friction => 0;            // model units per second squared, while rolling

    public void Grab(double cursorX, double cursorY)
    {
        InHand = true;
        Carried = false;                // the user takes it from the cat
        Lift();
        _gripX = X - cursorX;
        _gripY = Y - cursorY;
        _holdX = X;
        _holdY = Y;
        VX = VY = 0;
    }

    public void MoveHand(double cursorX, double cursorY) { _holdX = cursorX + _gripX; _holdY = cursorY + _gripY; }

    public virtual void Release()
    {
        InHand = false;
        double max = 1800 * Scale;
        VX = Math.Clamp(VX, -max, max);
        VY = Math.Clamp(VY, -max, max);
    }

    /// <summary>A cat has it in its mouth and moves it itself.</summary>
    public void Carry(double x, double y)
    {
        if (InHand) return;
        if (!Carried) Lift();
        Carried = true;
        double r = Radius * Scale, old = X;
        X = Math.Clamp(x, World.Left + r, Math.Max(World.Left + r, World.Right - r));
        Y = Math.Min(y, World.Floor);
        VX = VY = 0;
        Moved((X - old) * 0.15);        // hangs and turns a little
    }

    public void Drop() => Carried = false;

    public void Kick(double vx, double vy)
    {
        if (Held) return;
        Lift();
        VX = vx;
        VY = vy;
    }

    void Lift() { Support = 0; Resting = false; }

    public void Step(double dt, IReadOnlyList<Platform> platforms)
    {
        if (dt <= 0 || Carried) return;
        double r = Radius * Scale, left = World.Left + r, right = Math.Max(World.Left + r, World.Right - r);
        double oldX = X;
        if (InHand)
        {
            double nx = Math.Clamp(_holdX, left, right), ny = Math.Min(_holdY, World.Floor), k = Math.Min(1, dt * 14);
            VX += ((nx - X) / dt - VX) * k;
            VY += ((ny - Y) / dt - VY) * k;
            X = nx;
            Y = ny;
            Moved(X - oldX);
            return;
        }

        if (Resting && !StayPut(platforms)) Lift();
        if (Resting)
        {
            double slow = Friction * Scale * dt + Math.Abs(VX) * 0.8 * dt;
            VX = Math.Abs(VX) <= slow ? 0 : VX - Math.Sign(VX) * slow;
            X += VX * dt;
        }
        else
        {
            double previousY = Y;
            VY += Gravity * Scale * dt;
            X += VX * dt;
            Y += VY * dt;
            if (VY >= 0) Land(previousY, platforms);
        }
        if (X < left) { X = left; VX = Math.Abs(VX) * 0.6; }
        if (X > right) { X = right; VX = -Math.Abs(VX) * 0.6; }
        Moved(X - oldX);
    }

    bool StayPut(IReadOnlyList<Platform> platforms)
    {
        if (Support == 0)
        {
            if (World.Floor > Y + 2) return false;
            Y = World.Floor;
            return true;
        }
        foreach (var p in platforms)
        {
            if (p.Id != Support) continue;
            double dx = p.WindowLeft - _supportLeft;
            if (Math.Abs(dx) + Math.Abs(p.Top - Y) > 250 * Scale || X + dx < p.Left || X + dx > p.Right) continue;
            X += dx;
            Y = p.Top;
            _supportLeft = p.WindowLeft;
            return true;
        }
        return false;
    }

    void Land(double previousY, IReadOnlyList<Platform> platforms)
    {
        Platform? hit = null;
        foreach (var p in platforms)
            if (p.Id > 0 && X >= p.Left && X <= p.Right && previousY <= p.Top + 1 && Y >= p.Top && (hit is null || p.Top < hit.Value.Top)) hit = p;
        double ground = hit?.Top ?? World.Floor;
        if (hit is not null && ground >= World.Floor) { hit = null; ground = World.Floor; }
        if (Y < ground) return;
        Y = ground;
        if (VY * Bounciness > 70 * Scale) { VY = -VY * Bounciness; VX *= 0.85; return; }
        VY = 0;
        Resting = true;
        Support = hit?.Id ?? 0;
        _supportLeft = hit?.WindowLeft ?? 0;
    }
}

/// <summary>A ball of yarn.</summary>
public sealed class Ball : Thing
{
    public const double R = 13;
    static long _throws;

    protected override double Radius => R;
    protected override double Bounciness => 0.55;
    protected override double Friction => 35;
    public double Angle { get; private set; }          // degrees
    public bool Moving => Held || !Resting || VX != 0;

    protected override void Moved(double dx) => Angle = (Angle + dx / (R * Scale) * 180 / Math.PI) % 360;

    public override void Release()
    {
        base.Release();
        if (Math.Abs(VX) + Math.Abs(VY) > 150 * Scale) Throw = System.Threading.Interlocked.Increment(ref _throws);
    }

    /// <summary>Grows with every throw by the user; each cat remembers the last one it has seen.</summary>
    public long Throw { get; private set; }
}

/// <summary>Cardboard box: every cat's favourite place.</summary>
public sealed class CardBox : Thing
{
    protected override double Radius => 44;
    protected override double Bounciness => 0.1;
    protected override double Friction => 900;
    public bool Moving => Held || !Resting || VX != 0;
}

/// <summary>Food bowl.</summary>
public sealed class Bowl : Thing
{
    protected override double Radius => 22;
    protected override double Bounciness => 0.15;
    protected override double Friction => 900;
    public double Food { get; private set; } = 1;      // 0..1
    public bool Moving => Held || !Resting || VX != 0;

    public void Fill() => Food = 1;
    public void Eat(double amount) => Food = Math.Max(0, Food - amount);
}
