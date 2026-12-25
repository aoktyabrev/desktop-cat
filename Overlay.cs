using System;
using System.Runtime.InteropServices;
using Forms = System.Windows.Forms;

namespace DesktopCat;

/// <summary>Transparent topmost window without a frame that never takes the focus. It lets the mouse
/// through to whatever is below, except while the cursor is over the thing in the picture.</summary>
public abstract class Overlay : Forms.NativeWindow, IDisposable
{
    const int WS_POPUP = unchecked((int)0x80000000);
    const int WS_EX_TOPMOST = 8, WS_EX_TOOLWINDOW = 0x80, WS_EX_LAYERED = 0x80000, WS_EX_NOACTIVATE = 0x08000000,
        WS_EX_TRANSPARENT = 0x20, WS_EX_NOREDIRECTIONBITMAP = 0x200000;

    Canvas? _canvas;
    bool _visible;

    protected Overlay(string title)
    {
        CreateHandle(new Forms.CreateParams
        {
            Caption = title, Style = WS_POPUP, X = 0, Y = 0, Width = 1, Height = 1,
            ExStyle = WS_EX_TOPMOST | WS_EX_TOOLWINDOW | WS_EX_LAYERED | WS_EX_NOACTIVATE | WS_EX_TRANSPARENT | WS_EX_NOREDIRECTIONBITMAP
        });
        SetLayeredWindowAttributes(Handle, 0, 255, 2);
    }

    bool _solid;

    /// <summary>Does the cursor touch the thing? Then the window takes the mouse.</summary>
    protected void SetSolid(bool on)
    {
        on |= _pressed;
        if (on != _solid) Native.SetClickThrough(Handle, !(_solid = on));
    }

    protected double Dpi => GetDpiForWindow(Handle) / 96.0;

    public bool Visible
    {
        get => _visible;
        set { if (value != _visible) ShowWindow(Handle, (_visible = value) ? 4 : 0); }     // 4: without activation
    }

    /// <summary>Draws a new picture and shows it at the given place.</summary>
    protected void Present(int x, int y, int width, int height, Action<Canvas> paint)
    {
        if (_canvas is null || _canvas.Width != width || _canvas.Height != height)
        {
            _canvas?.Dispose();
            _canvas = new Canvas(Handle, width, height);
            Native.Resize(Handle, width, height);
        }
        _canvas.Paint(paint);
        Native.Move(Handle, x, y);
    }

    protected abstract void MouseDown();
    protected abstract void MouseMove();
    /// <summary>The button was released (true) or the capture was taken away (false).</summary>
    protected abstract void MouseUp(bool released);
    protected virtual void RightClick() { }
    protected virtual Forms.Cursor Cursor => Forms.Cursors.Arrow;

    bool _pressed;

    protected override void WndProc(ref Forms.Message m)
    {
        switch (m.Msg)
        {
            case 0x0021: m.Result = 3; return;                                      // WM_MOUSEACTIVATE: do not activate
            case 0x0020: SetCursor(Cursor.Handle); m.Result = 1; return;            // WM_SETCURSOR
            case 0x0201 or 0x0203: SetCapture(Handle); _pressed = true; MouseDown(); return;   // also the second press of a double click
            case 0x0200: if (_pressed) MouseMove(); return;
            case 0x0202: if (_pressed) { _pressed = false; ReleaseCapture(); MouseUp(true); } return;
            case 0x0215: if (_pressed) { _pressed = false; MouseUp(false); } return;           // WM_CAPTURECHANGED
            case 0x0205: RightClick(); return;
        }
        base.WndProc(ref m);
    }

    public virtual void Dispose()
    {
        DestroyHandle();
        _canvas?.Dispose();
        _canvas = null;
    }

    [DllImport("user32.dll")] static extern uint GetDpiForWindow(IntPtr h);
    [DllImport("user32.dll")] static extern bool ShowWindow(IntPtr h, int how);
    [DllImport("user32.dll")] static extern IntPtr SetCapture(IntPtr h);
    [DllImport("user32.dll")] static extern bool ReleaseCapture();
    [DllImport("user32.dll")] static extern IntPtr SetCursor(IntPtr c);
    [DllImport("user32.dll")] static extern bool SetLayeredWindowAttributes(IntPtr h, int key, byte alpha, int flags);
}
