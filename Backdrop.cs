using System;
using System.Runtime.InteropServices;
using Forms = System.Windows.Forms;

namespace DesktopCat;

/// <summary>Window with the living wallpaper on the main monitor. It is a child of the desktop and lies between
/// the user's own wallpaper and the icons; the user's wallpaper is never changed and shows again when this closes.</summary>
public sealed class Backdrop : Forms.NativeWindow, IDisposable
{
    const int WS_CHILD = 0x40000000, WS_DISABLED = 0x08000000;
    const int WS_EX_LAYERED = 0x80000, WS_EX_TRANSPARENT = 0x20, WS_EX_NOACTIVATE = 0x08000000, WS_EX_NOREDIRECTIONBITMAP = 0x200000;
    const uint SWP_NOACTIVATE = 0x10;

    readonly Scene _scene;
    Canvas? _canvas;

    public Backdrop(Scene scene) => _scene = scene;

    /// <summary>False when the desktop is not there yet or Explorer has just restarted and taken the window with it.</summary>
    public bool Alive => Handle != IntPtr.Zero && IsWindow(Handle);

    /// <summary>Puts the window behind the icons and fits it to the monitor. Safe to call again at any time.</summary>
    public bool Attach()
    {
        var screen = Forms.Screen.PrimaryScreen;
        if (screen is null) return false;
        _scene.Resize(screen.Bounds.Width, screen.Bounds.Height, screen.WorkingArea.Bottom);
        if (Alive && _canvas is not null && _canvas.Width == screen.Bounds.Width && _canvas.Height == screen.Bounds.Height) return true;
        Close();

        IntPtr desktop = FindWindow("Progman", null);
        if (desktop == IntPtr.Zero) return false;
        // Asks Explorer to separate the wallpaper from the icons; harmless when that is already done
        SendMessageTimeout(desktop, 0x052C, 0xD, 1, 0, 1000, out _);
        IntPtr icons = FindWindowEx(desktop, IntPtr.Zero, "SHELLDLL_DefView", null), parent = desktop;
        if (icons == IntPtr.Zero)
        {
            // Windows 10 and early 11: the icons sit in one WorkerW, the free one is right below it
            IntPtr host = IntPtr.Zero;
            while ((host = FindWindowEx(IntPtr.Zero, host, "WorkerW", null)) != IntPtr.Zero)
                if (FindWindowEx(host, IntPtr.Zero, "SHELLDLL_DefView", null) != IntPtr.Zero) break;
            parent = host == IntPtr.Zero ? IntPtr.Zero : FindWindowEx(IntPtr.Zero, host, "WorkerW", null);
            if (parent == IntPtr.Zero) return false;
        }
        try
        {
            CreateHandle(new Forms.CreateParams
            {
                Caption = "Живые обои", Style = WS_CHILD | WS_DISABLED, Parent = parent, X = 0, Y = 0, Width = 1, Height = 1,
                ExStyle = WS_EX_LAYERED | WS_EX_TRANSPARENT | WS_EX_NOACTIVATE | WS_EX_NOREDIRECTIONBITMAP
            });
        }
        catch (System.ComponentModel.Win32Exception) { return false; }
        SetLayeredWindowAttributes(Handle, 0, 255, 2);
        var corner = new Native.POINT { X = screen.Bounds.Left, Y = screen.Bounds.Top };
        MapWindowPoints(IntPtr.Zero, parent, ref corner, 1);
        _canvas = new Canvas(Handle, screen.Bounds.Width, screen.Bounds.Height);
        // Directly below the icons, above everything else in the desktop
        SetWindowPos(Handle, icons, corner.X, corner.Y, _canvas.Width, _canvas.Height, SWP_NOACTIVATE);
        Paint();
        ShowWindow(Handle, 4);
        return true;
    }

    public void Paint() => _canvas?.Paint(dc => ScenePainter.Draw(dc, _scene));

    void Close()
    {
        _canvas?.Dispose();
        _canvas = null;
        if (Handle != IntPtr.Zero) { if (IsWindow(Handle)) DestroyHandle(); else ReleaseHandle(); }
    }

    public void Dispose() => Close();

    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern IntPtr FindWindow(string cls, string? title);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern IntPtr FindWindowEx(IntPtr parent, IntPtr after, string cls, string? title);
    [DllImport("user32.dll")] static extern IntPtr SendMessageTimeout(IntPtr h, uint m, nint w, nint l, uint flags, uint ms, out nint result);
    [DllImport("user32.dll")] static extern bool IsWindow(IntPtr h);
    [DllImport("user32.dll")] static extern bool ShowWindow(IntPtr h, int how);
    [DllImport("user32.dll")] static extern int MapWindowPoints(IntPtr from, IntPtr to, ref Native.POINT p, uint count);
    [DllImport("user32.dll")] static extern bool SetWindowPos(IntPtr h, IntPtr after, int x, int y, int w, int hh, uint flags);
    [DllImport("user32.dll")] static extern bool SetLayeredWindowAttributes(IntPtr h, int key, byte alpha, int flags);
}
