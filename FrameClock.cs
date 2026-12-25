using System;
using System.Runtime.InteropServices;
using System.Threading;
using Forms = System.Windows.Forms;

namespace DesktopCat;

/// <summary>Calls the UI thread at a steady pace.</summary>
public sealed class FrameClock : IDisposable
{
    /// <summary>Invisible receiver of the ticks on the UI thread.</summary>
    sealed class Post : Forms.NativeWindow
    {
        const int WM_APP = 0x8000;
        readonly IntPtr _handle;
        public required Action Tick;
        public Post() { CreateHandle(new Forms.CreateParams { Parent = new IntPtr(-3) }); _handle = Handle; }     // message-only
        public void Send() => PostMessage(_handle, WM_APP, IntPtr.Zero, IntPtr.Zero);
        protected override void WndProc(ref Forms.Message m) { if (m.Msg == WM_APP) Tick(); else base.WndProc(ref m); }
        [DllImport("user32.dll")] static extern bool PostMessage(IntPtr h, int m, IntPtr w, IntPtr l);
    }

    readonly Post _post;
    readonly Action _tick;
    readonly AutoResetEvent _hurry = new(false);
    volatile int _interval = 16;
    volatile bool _stopped;
    int _pending;

    public FrameClock(Action tick)
    {
        _tick = tick;
        _post = new Post { Tick = () => { Interlocked.Exchange(ref _pending, 0); if (!_stopped) _tick(); } };
        new Thread(Run) { IsBackground = true, Name = "Frame clock" }.Start();
    }

    /// <summary>Milliseconds between ticks; a shorter interval takes effect at once.</summary>
    public int Interval
    {
        get => _interval;
        set
        {
            if (value == _interval) return;
            bool sooner = value < _interval;
            _interval = value;
            if (sooner) _hurry.Set();
        }
    }

    public void Dispose() { _stopped = true; _hurry.Set(); _post.DestroyHandle(); }

    void Run()
    {
        // High resolution timer (Windows 10 1803+): precise without speeding up the system clock
        IntPtr timer = CreateWaitableTimerEx(IntPtr.Zero, null, 2, 0x1F0003);
        while (!_stopped)
        {
            int ms = _interval;
            long due = -(ms == 16 ? 166_667L : ms * 10_000L);
            if (timer != IntPtr.Zero && ms <= 33 && SetWaitableTimer(timer, ref due, 0, IntPtr.Zero, IntPtr.Zero, false)) WaitForSingleObject(timer, 1000);
            else _hurry.WaitOne(ms);
            if (_stopped || Interlocked.Exchange(ref _pending, 1) == 1) continue;   // the UI is busy: skip a frame
            _post.Send();
        }
        if (timer != IntPtr.Zero) CloseHandle(timer);
    }

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] static extern IntPtr CreateWaitableTimerEx(IntPtr attributes, string? name, uint flags, uint access);
    [DllImport("kernel32.dll")] static extern bool SetWaitableTimer(IntPtr h, ref long due, int period, IntPtr routine, IntPtr arg, bool resume);
    [DllImport("kernel32.dll")] static extern uint WaitForSingleObject(IntPtr h, uint ms);
    [DllImport("kernel32.dll")] static extern bool CloseHandle(IntPtr h);
}
