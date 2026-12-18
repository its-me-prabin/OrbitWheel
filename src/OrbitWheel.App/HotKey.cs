using System.Windows.Interop;

namespace OrbitWheel.App;

/// <summary>A global hotkey on a hidden message window (default Win+Shift+O opens the keyboard action list).</summary>
public sealed class HotKey : IDisposable
{
    private const int Id = 0x4F57;
    private readonly HwndSource _source;
    private readonly Action _onPressed;

    public HotKey(uint modifiers, uint key, Action onPressed)
    {
        _onPressed = onPressed;
        // A hidden, message-only window that can never become the active window. HwndSourceParameters
        // defaults to WS_VISIBLE; left that way Windows could activate it at startup, and keystrokes
        // would go to it instead of the app the user is typing in.
        const int WS_EX_NOACTIVATE = 0x08000000;
        const int WS_EX_TOOLWINDOW = 0x00000080;
        _source = new HwndSource(new HwndSourceParameters("OrbitWheelHotKey")
        {
            ParentWindow = new IntPtr(-3), // HWND_MESSAGE
            WindowStyle = 0,
            ExtendedWindowStyle = WS_EX_NOACTIVATE | WS_EX_TOOLWINDOW,
            Width = 0,
            Height = 0,
        });
        _source.AddHook(WndProc);
        Registered = Interop.RegisterHotKey(_source.Handle, Id, modifiers | Interop.MOD_NOREPEAT, key);
    }

    /// <summary>False when another app already owns the combination (shown in Settings as a conflict).</summary>
    public bool Registered { get; }

    private IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (msg == Interop.WM_HOTKEY && wParam.ToInt32() == Id)
        {
            handled = true;
            _onPressed();
        }

        return IntPtr.Zero;
    }

    public void Dispose()
    {
        Interop.UnregisterHotKey(_source.Handle, Id);
        _source.RemoveHook(WndProc);
        _source.Dispose();
    }
}
