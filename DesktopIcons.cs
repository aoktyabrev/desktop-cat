using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Threading;

namespace DesktopCat;

/// <summary>Desktop icon as the cat sees it; Left/Top/Size describe the picture in screen pixels.</summary>
public readonly record struct DesktopIcon(long Id, double Left, double Top, double Size)
{
    public double CenterX => Left + Size / 2;
    public double CenterY => Top + Size / 2;
}

/// <summary>Where to push an icon so that it stays on the screen and never covers another one.</summary>
public static class IconGrid
{
    public static (int X, int Y)? PushTarget(IReadOnlyList<(int X, int Y)> all, int index, int dir,
        (int X, int Y) spacing, bool snap, (int L, int T, int R, int B) area)
    {
        var (x, y) = all[index];
        int sx = snap ? spacing.X : spacing.X / 4, sy = snap ? spacing.Y : spacing.Y / 8;
        foreach (var (tx, ty) in new[] { (x + dir * sx, y), (x + dir * sx, y + sy), (x, y + sy), (x + dir * sx, y - sy) })
        {
            if (tx < area.L || ty < area.T || tx + spacing.X * 3 / 4 > area.R || ty + spacing.Y > area.B) continue;
            bool free = true;
            for (int i = 0; i < all.Count && free; i++)
                free = i == index || Math.Abs(all[i].X - tx) >= spacing.X * 0.9 || Math.Abs(all[i].Y - ty) >= spacing.Y * 0.9;
            if (free) return (tx, ty);
        }
        return null;
    }
}

/// <summary>Moves icons and remembers their original places on disk, so they can be put back
/// even after a crash or a restart. Not thread-safe.</summary>
sealed class IconKeeper
{
    public sealed record Moved(int FromX, int FromY, int ToX, int ToY);

    const int MaxMoved = 6;     // a playful cat, not a disaster

    readonly ShellDesktop _desktop;
    readonly string _file;
    readonly Dictionary<string, Moved> _moved = new();

    public IconKeeper(ShellDesktop desktop, string file)
    {
        _desktop = desktop;
        _file = file;
        if (!File.Exists(file)) return;
        try { _moved = JsonSerializer.Deserialize<Dictionary<string, Moved>>(File.ReadAllText(file)) ?? new(); }
        catch (JsonException) { File.Copy(file, file + ".bad", true); }
    }

    public int MovedCount => _moved.Count;

    public List<(string Name, Native.POINT Position)> Read()
    {
        var list = new List<(string, Native.POINT)>();
        int n = _desktop.Count;
        for (int i = 0; i < n; i++) list.Add(_desktop.Item(i));
        return list;
    }

    public bool Push(string name, int dir, Func<Native.POINT, System.Drawing.Rectangle> areaAt)
    {
        var flags = _desktop.Flags;
        if (flags.HasFlag(ShellDesktop.FolderFlags.AutoArrange)) return false;
        var items = Read();
        int index = items.FindIndex(q => q.Name == name);
        if (index < 0) return false;
        var at = items[index].Position;

        // Moved by the user since then: the place they chose is the right one now
        if (_moved.TryGetValue(name, out var old) && (old.ToX != at.X || old.ToY != at.Y)) { _moved.Remove(name); old = null; }
        if (old is null && _moved.Count >= MaxMoved) return false;

        var origin = _desktop.Origin;
        var area = areaAt(new Native.POINT { X = at.X + origin.X, Y = at.Y + origin.Y });
        var spacing = _desktop.Spacing;
        var target = IconGrid.PushTarget(items.Select(q => (q.Position.X, q.Position.Y)).ToList(), index, dir, (spacing.X, spacing.Y),
            flags.HasFlag(ShellDesktop.FolderFlags.SnapToGrid),
            (area.Left - origin.X, area.Top - origin.Y, area.Right - origin.X, area.Bottom - origin.Y));
        if (target is not (int x, int y)) return false;

        int fromX = old?.FromX ?? at.X, fromY = old?.FromY ?? at.Y;
        _moved[name] = new Moved(fromX, fromY, x, y);
        Save();                                     // first the record, then the move
        _desktop.Move(new[] { index }, new[] { new Native.POINT { X = x, Y = y } });

        var real = _desktop.Item(index);            // Explorer may have adjusted the position
        if (real.Name == name) _moved[name] = new Moved(fromX, fromY, real.Position.X, real.Position.Y);
        if (fromX == real.Position.X && fromY == real.Position.Y) _moved.Remove(name);
        Save();
        return true;
    }

    /// <summary>Puts back everything the cat has moved. Icons the user has moved since are left alone.</summary>
    public void Restore()
    {
        for (int attempt = 0; attempt < 2 && _moved.Count > 0; attempt++)
        {
            var items = Read();
            var indexes = new List<int>();
            var points = new List<Native.POINT>();
            for (int i = 0; i < items.Count; i++)
            {
                if (!_moved.TryGetValue(items[i].Name, out var m)) continue;
                var p = items[i].Position;
                if (p.X != m.ToX || p.Y != m.ToY) { _moved.Remove(items[i].Name); continue; }
                indexes.Add(i);
                points.Add(new Native.POINT { X = m.FromX, Y = m.FromY });
            }
            if (indexes.Count > 0) _desktop.Move(indexes.ToArray(), points.ToArray());

            var now = Read();
            foreach (var (name, m) in _moved.ToList())
            {
                int i = now.FindIndex(q => q.Name == name);
                if (i < 0 || (now[i].Position.X == m.FromX && now[i].Position.Y == m.FromY)) _moved.Remove(name);
                else _moved[name] = m with { ToX = now[i].Position.X, ToY = now[i].Position.Y };
            }
            Save();
        }
    }

    void Save()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(_file)!);
        string tmp = _file + ".tmp";
        File.WriteAllText(tmp, JsonSerializer.Serialize(_moved));
        File.Move(tmp, _file, true);
    }
}

/// <summary>Talks to Explorer on its own thread: a busy Explorer must not freeze the cat.</summary>
public sealed class DesktopIcons : IDisposable
{
    readonly BlockingCollection<Action<IconKeeper>> _jobs = new();
    readonly Dictionary<string, long> _ids = new();
    readonly Dictionary<long, string> _names = new();
    volatile IReadOnlyList<DesktopIcon> _icons = Array.Empty<DesktopIcon>();
    volatile bool _enabled = true, _autoArrange;
    volatile int _movedCount;

    public IReadOnlyList<DesktopIcon> Icons => _icons;
    public bool AutoArrange => _autoArrange;
    public int MovedCount => _movedCount;
    public bool Enabled { get => _enabled; set => _enabled = value; }

    public DesktopIcons()
    {
        var t = new Thread(Work) { IsBackground = true, Name = "Desktop icons" };
        t.SetApartmentState(ApartmentState.STA);
        t.Start();
    }

    public void Push(long id, int dir) => _jobs.Add(k =>
    {
        if (!Native.UserIsBusyWithIcons() && _names.TryGetValue(id, out var name))
            k.Push(name, dir, p => System.Windows.Forms.Screen.FromPoint(new System.Drawing.Point(p.X, p.Y)).WorkingArea);
    });

    public void Restore() => _jobs.Add(k => k.Restore());

    public void Dispose() => _jobs.CompleteAdding();

    void Work()
    {
        string file = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "DesktopCat", "moved-icons.json");
        ShellDesktop? desktop = null;
        IconKeeper? keeper = null;
        while (!_jobs.IsCompleted)
        {
            bool got = false;
            Action<IconKeeper>? job = null;
            try { got = _jobs.TryTake(out job, 1500); }
            catch (InvalidOperationException) { return; }
            try
            {
                if (desktop is null)
                {
                    desktop = ShellDesktop.Connect();
                    if (desktop is null) continue;
                    keeper = new IconKeeper(desktop, file);
                }
                if (got) job!(keeper!);
                _movedCount = keeper!.MovedCount;
                Scan(desktop, keeper);
            }
            catch (Exception e) when (e is System.Runtime.InteropServices.COMException or InvalidCastException
                or ArgumentException or IOException or UnauthorizedAccessException)
            {
                desktop = null;     // Explorer restarted or the list changed midway: reconnect on the next round
                _icons = Array.Empty<DesktopIcon>();
            }
        }
    }

    void Scan(ShellDesktop desktop, IconKeeper keeper)
    {
        if (!_enabled || !desktop.IconsVisible) { _icons = Array.Empty<DesktopIcon>(); return; }
        _autoArrange = desktop.Flags.HasFlag(ShellDesktop.FolderFlags.AutoArrange);
        double size = desktop.IconSize * desktop.DpiScale;
        var origin = desktop.Origin;
        var list = new List<DesktopIcon>();
        foreach (var (name, p) in keeper.Read())
        {
            if (!_ids.TryGetValue(name, out long id))
            {
                id = _ids.Count + 1;
                _ids[name] = id;
                _names[id] = name;
            }
            list.Add(new DesktopIcon(id, p.X + origin.X, p.Y + origin.Y, size));
        }
        _icons = list;
    }
}
