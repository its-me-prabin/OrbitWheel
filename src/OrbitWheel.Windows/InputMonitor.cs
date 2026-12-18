using System.Runtime.InteropServices;
using OrbitWheel.Core;
using static OrbitWheel.Windows.NativeMethods;

namespace OrbitWheel.Windows;

/// <summary>A screen point in physical pixels.</summary>
public readonly record struct ScreenPoint(int X, int Y);

/// <summary>
/// Observes global mouse and keyboard input with low-level hooks on a dedicated thread (PRD: Drag-and-drop approach).
/// It never blocks or changes input: every callback passes the event on and returns quickly.
/// Detects a left-button drag past the system threshold and a tap (or hold) of the trigger key during it.
/// </summary>
public sealed class InputMonitor : IDisposable
{
    private readonly Action<Action> _post;
    private readonly HookProc _mouseProc;
    private readonly HookProc _keyboardProc;
    private Thread? _thread;
    private uint _threadId;
    private IntPtr _mouseHook;
    private IntPtr _keyboardHook;

    // Gesture state, touched only on the hook thread.
    private readonly TriggerDetector _detector = new();
    private int _dragX;
    private int _dragY;

    /// <param name="post">Marshals callbacks to the UI thread (for example Dispatcher.BeginInvoke).</param>
    public InputMonitor(Action<Action> post)
    {
        _post = post;
        _mouseProc = MouseCallback;
        _keyboardProc = KeyboardCallback;
    }

    public TriggerKey TriggerKey
    {
        get => _detector.Key;
        set => _detector.Key = value;
    }

    public TriggerMode TriggerMode
    {
        get => _detector.Mode;
        set => _detector.Mode = value;
    }

    public int TapMaxMilliseconds
    {
        get => _detector.TapMaxMilliseconds;
        set => _detector.TapMaxMilliseconds = value;
    }

    public bool Paused
    {
        get => _detector.Paused;
        set => _detector.Paused = value;
    }

    /// <summary>The trigger was tapped (or pressed, in hold mode) during a drag, at this cursor position.</summary>
    public event Action<ScreenPoint>? TriggerDuringDrag;

    /// <summary>The left button was released after a drag.</summary>
    public event Action<ScreenPoint>? DragEnded;

    /// <summary>Escape was pressed.</summary>
    public event Action? EscapePressed;

    public bool IsDragging => _detector.IsDragging;

    public void Start()
    {
        if (_thread is not null) return;
        using var ready = new ManualResetEventSlim();
        _thread = new Thread(() => HookThread(ready)) { IsBackground = true, Name = "OrbitWheel input hooks" };
        _thread.SetApartmentState(ApartmentState.STA);
        _thread.Start();
        ready.Wait(TimeSpan.FromSeconds(5));
    }

    public void Dispose()
    {
        if (_thread is null) return;
        PostThreadMessage(_threadId, WM_QUIT, IntPtr.Zero, IntPtr.Zero);
        _thread.Join(TimeSpan.FromSeconds(2));
        _thread = null;
    }

    private void HookThread(ManualResetEventSlim ready)
    {
        _threadId = GetCurrentThreadId();
        var module = GetModuleHandle(null);
        _mouseHook = SetWindowsHookEx(WH_MOUSE_LL, _mouseProc, module, 0);
        _keyboardHook = SetWindowsHookEx(WH_KEYBOARD_LL, _keyboardProc, module, 0);
        ready.Set();

        while (GetMessage(out _, IntPtr.Zero, 0, 0) > 0)
        {
        }

        if (_mouseHook != IntPtr.Zero) UnhookWindowsHookEx(_mouseHook);
        if (_keyboardHook != IntPtr.Zero) UnhookWindowsHookEx(_keyboardHook);
    }

    private IntPtr MouseCallback(int nCode, IntPtr wParam, IntPtr lParam)
    {
        if (nCode >= 0)
        {
            var msg = (int)wParam;
            var data = Marshal.PtrToStructure<MSLLHOOKSTRUCT>(lParam);
            var signal = TriggerSignal.None;
            switch (msg)
            {
                case WM_LBUTTONDOWN:
                    signal = _detector.LeftButtonDown(data.pt.X, data.pt.Y);
                    break;
                case WM_MOUSEMOVE:
                    _dragX = data.pt.X;
                    _dragY = data.pt.Y;
                    signal = _detector.MouseMove(data.pt.X, data.pt.Y, GetSystemMetrics(SM_CXDRAG), GetSystemMetrics(SM_CYDRAG));
                    break;
                case WM_LBUTTONUP:
                    _dragX = data.pt.X;
                    _dragY = data.pt.Y;
                    signal = _detector.LeftButtonUp();
                    break;
            }

            Raise(signal);
        }

        return CallNextHookEx(_mouseHook, nCode, wParam, lParam);
    }

    private IntPtr KeyboardCallback(int nCode, IntPtr wParam, IntPtr lParam)
    {
        if (nCode >= 0)
        {
            var msg = (int)wParam;
            var data = Marshal.PtrToStructure<KBDLLHOOKSTRUCT>(lParam);
            var isDown = msg is WM_KEYDOWN or WM_SYSKEYDOWN;
            var isUp = msg is WM_KEYUP or WM_SYSKEYUP;
            var injected = (data.flags & LLKHF_INJECTED) != 0;

            if (data.vkCode == 0x1B && isDown)
            {
                _post(() => EscapePressed?.Invoke());
            }

            if (isDown) Raise(_detector.KeyDown(data.vkCode, data.time, injected));
            else if (isUp) Raise(_detector.KeyUp(data.vkCode, data.time, injected));
        }

        return CallNextHookEx(_keyboardHook, nCode, wParam, lParam);
    }

    private void Raise(TriggerSignal signal)
    {
        var p = new ScreenPoint(_dragX, _dragY);
        switch (signal)
        {
            case TriggerSignal.Trigger:
                _post(() => TriggerDuringDrag?.Invoke(p));
                break;
            case TriggerSignal.DragEnded:
                _post(() => DragEnded?.Invoke(p));
                break;
        }
    }
}
