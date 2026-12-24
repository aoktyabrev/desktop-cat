using System;
using System.Collections.Generic;
using System.Linq;

namespace DesktopCat;

/// <summary>Turns window rectangles into places to stand.</summary>
public static class Ledges
{
    public readonly record struct Win(long Id, double Left, double Top, double Right, double Bottom, double MinWidth = 0);

    /// <summary>Visible parts of the top edges. Windows go from topmost to bottommost;
    /// headroom keeps the cat inside the screen (so maximized windows do not count).</summary>
    public static List<Platform> Find(IReadOnlyList<Win> windows, Bounds area, double headroom, double minWidth)
    {
        var result = new List<Platform>();
        for (int i = 0; i < windows.Count; i++)
        {
            var w = windows[i];
            if (w.Top < area.Top + headroom || w.Top > area.Floor - 30) continue;
            var parts = new List<(double L, double R)> { (Math.Max(w.Left, area.Left), Math.Min(w.Right, area.Right)) };
            for (int j = 0; j < i && parts.Count > 0; j++)
            {
                var c = windows[j];
                if (c.Top > w.Top || c.Bottom <= w.Top) continue;   // does not cover this edge
                var rest = new List<(double, double)>();
                foreach (var (l, r) in parts)
                {
                    if (c.Right <= l || c.Left >= r) { rest.Add((l, r)); continue; }
                    if (c.Left > l) rest.Add((l, c.Left));
                    if (c.Right < r) rest.Add((c.Right, r));
                }
                parts = rest;
            }
            foreach (var (l, r) in parts)
                if (r - l >= (w.MinWidth > 0 ? w.MinWidth : minWidth)) result.Add(new Platform(w.Id, l, r, w.Top, w.Left));
        }
        return result;
    }

    /// <summary>Neighbouring icons of one row make a single ledge. Icon ledges have negative ids.</summary>
    public static List<Win> IconRows(IReadOnlyList<DesktopIcon> icons)
    {
        var rows = new List<Win>();
        foreach (var i in icons.OrderBy(q => q.Top).ThenBy(q => q.Left))
        {
            double pad = i.Size * 0.25;
            if (rows.Count > 0 && Math.Abs(rows[^1].Top - i.Top) < 2 && i.Left - rows[^1].Right < i.Size * 1.5)
                rows[^1] = rows[^1] with { Right = i.Left + i.Size + pad };
            else
                rows.Add(new Win(-i.Id, i.Left - pad, i.Top, i.Left + i.Size + pad, i.Top + i.Size, i.Size));
        }
        return rows;
    }

    /// <summary>Icons that no window covers.</summary>
    public static List<DesktopIcon> VisibleIcons(IReadOnlyList<DesktopIcon> icons, IReadOnlyList<Win> windows) =>
        icons.Where(i => !windows.Any(w => w.Left < i.Left + i.Size && w.Right > i.Left && w.Top < i.Top + i.Size && w.Bottom > i.Top)).ToList();
}
