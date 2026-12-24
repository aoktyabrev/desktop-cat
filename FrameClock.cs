using System;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Threading;

namespace DesktopCat;

/// <summary>Calls the UI thread at a steady pace. WPF's own Rendering event is not tied to the
/// monitor for transparent windows and may fire hundreds of times a second.</summary>
public sealed class FrameClock : IDisposable
{
    readonly Dispatcher _dispatcher = Dispatcher.CurrentDispatcher;
    readonly Action _tick;
    readonly AutoResetEvent _hurry = new(false);
    volatile int _interval = 16;
    volatile bool _stopped;
    int _pending;

    public FrameClock(Action tick)
    {
        _tick = tick;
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

    public void Dispose() { _stopped = true; _hurry.Set(); }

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
            _dispatcher.BeginInvoke(DispatcherPriority.Render, () => { Interlocked.Exchange(ref _pending, 0); if (!_stopped) _tick(); });
        }
        if (timer != IntPtr.Zero) CloseHandle(timer);
    }

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] static extern IntPtr CreateWaitableTimerEx(IntPtr attributes, string? name, uint flags, uint access);
    [DllImport("kernel32.dll")] static extern bool SetWaitableTimer(IntPtr h, ref long due, int period, IntPtr routine, IntPtr arg, bool resume);
    [DllImport("kernel32.dll")] static extern uint WaitForSingleObject(IntPtr h, uint ms);
    [DllImport("kernel32.dll")] static extern bool CloseHandle(IntPtr h);
}
