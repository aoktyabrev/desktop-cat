using System;
using System.Collections.Generic;
using System.Threading;

namespace DesktopCat;

/// <summary>Desktop icon as the cat sees it; Left/Top/Size describe the picture in screen pixels.</summary>
public readonly record struct DesktopIcon(long Id, double Left, double Top, double Size)
{
    public double CenterX => Left + Size / 2;
    public double CenterY => Top + Size / 2;
}

/// <summary>Watches where the desktop icons are; it never moves them. Explorer is asked on a separate
/// thread: a busy Explorer must not freeze the cat.</summary>
public sealed class DesktopIcons : IDisposable
{
    readonly ManualResetEvent _stop = new(false);
    readonly Dictionary<string, long> _ids = new();
    volatile IReadOnlyList<DesktopIcon> _icons = Array.Empty<DesktopIcon>();
    volatile bool _enabled = true;

    public IReadOnlyList<DesktopIcon> Icons => _icons;
    public bool Enabled { get => _enabled; set => _enabled = value; }

    public DesktopIcons()
    {
        var t = new Thread(Work) { IsBackground = true, Name = "Desktop icons" };
        t.SetApartmentState(ApartmentState.STA);
        t.Start();
    }

    public void Dispose() => _stop.Set();

    void Work()
    {
        ShellDesktop? desktop = null;
        do
        {
            try
            {
                desktop ??= ShellDesktop.Connect();
                if (desktop is not null) Scan(desktop);
            }
            catch (Exception e) when (e is System.Runtime.InteropServices.COMException or InvalidCastException or ArgumentException)
            {
                desktop = null;     // Explorer restarted or the list changed midway: reconnect on the next round
                _icons = Array.Empty<DesktopIcon>();
            }
        }
        while (!_stop.WaitOne(1500));
    }

    void Scan(ShellDesktop desktop)
    {
        if (!_enabled || !desktop.IconsVisible) { _icons = Array.Empty<DesktopIcon>(); return; }
        double size = desktop.IconSize * desktop.DpiScale;
        var origin = desktop.Origin;
        var list = new List<DesktopIcon>();
        int n = desktop.Count;
        for (int i = 0; i < n; i++)
        {
            var (name, p) = desktop.Item(i);
            if (!_ids.TryGetValue(name, out long id)) _ids[name] = id = _ids.Count + 1;
            list.Add(new DesktopIcon(id, p.X + origin.X, p.Y + origin.Y, size));
        }
        _icons = list;
    }
}
