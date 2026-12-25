using System;

namespace DesktopCat;

/// <summary>Small transparent window that travels with one cat.</summary>
public sealed class CatWindow(Cat cat, string title) : Overlay(title)
{
    // Window size and the ground point inside it, model units
    const double ModelW = 320, ModelH = 262, OriginX = 160, OriginY = 205;

    public Cat Cat { get; } = cat;
    public event Action? MenuRequested;

    /// <summary>A fullscreen program occupies the monitor where the cat is.</summary>
    public bool Covered { get; set; }

    /// <summary>Light of the wallpaper around the cat, and how dark its shadow is.</summary>
    public Brush Light { get; set; } = Canvas.White;
    public double Shadow { get; set; }

    double _last, _next;
    Native.POINT _pressPoint;

    /// <summary>One frame, if it is time for it: a calm cat is drawn less often than a running one.
    /// Returns the wanted interval in milliseconds.</summary>
    internal int Frame(double now, double size, bool riding, Native.POINT cursor)
    {
        int wait = riding || Cat.IsFast ? 16 : !Cat.IsCalm ? 22 : Cat.State == CatState.Sleep ? 66 : 33;
        if (now < _next && !riding) return wait;
        double dt = now - _last;
        _last = now;
        Cat.Step(Math.Min(dt, Cat.IsCalm ? 0.1 : 0.05), cursor.X, cursor.Y);
        SetSolid(!Cat.IgnoresMouse && CatPainter.Touches(Cat, new Point((cursor.X - Cat.X) / Cat.Scale, (cursor.Y - Cat.Y) / Cat.Scale)));
        Place(size);
        wait = riding || Cat.IsFast ? 16 : !Cat.IsCalm ? 22 : Cat.State == CatState.Sleep ? 66 : 33;
        _next = now + (wait - 6) / 1000.0;
        return wait;
    }

    /// <summary>The cat is in the wallpaper: it lives on without a picture of its own.</summary>
    internal void Live(double now, Native.POINT cursor)
    {
        double dt = now - _last;
        _last = now;
        _next = 0;
        if (dt > 0) Cat.Step(Math.Min(dt, 0.1), cursor.X, cursor.Y);
    }

    public void Place(double size)
    {
        double k = Cat.Scale = size * Dpi;
        double left = Cat.X - OriginX * k, top = Cat.Y - OriginY * k;
        int ix = (int)Math.Floor(left), iy = (int)Math.Floor(top);
        Present(ix, iy, (int)Math.Ceiling(ModelW * k) + 1, (int)Math.Ceiling(ModelH * k) + 1, dc =>
        {
            dc.PushTranslate(Cat.X - ix, Cat.Y - iy);      // keeps slow walking smooth between whole pixels
            dc.PushScale(k, k);
            if (Shadow > 0.02) ToyPainter.DrawShadow(dc, Cat.State is CatState.Sleep or CatState.Belly or CatState.Lounge ? 46 : Cat.State == CatState.Box ? 52 : 38, Shadow);
            dc.Light = Light;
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
