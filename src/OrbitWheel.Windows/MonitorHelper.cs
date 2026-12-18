using static OrbitWheel.Windows.NativeMethods;

namespace OrbitWheel.Windows;

/// <summary>Work area and DPI of the monitor under a point, in physical pixels.</summary>
public readonly record struct MonitorArea(int Left, int Top, int Right, int Bottom, double Scale);

public static class MonitorHelper
{
    private const uint MONITOR_DEFAULTTONEAREST = 2;

    public static MonitorArea ForPoint(ScreenPoint p)
    {
        var monitor = MonitorFromPoint(new POINT { X = p.X, Y = p.Y }, MONITOR_DEFAULTTONEAREST);
        var info = new MONITORINFO { cbSize = System.Runtime.InteropServices.Marshal.SizeOf<MONITORINFO>() };
        GetMonitorInfo(monitor, ref info);
        var scale = GetDpiForMonitor(monitor, 0, out var dpiX, out _) == 0 ? dpiX / 96.0 : 1.0;
        return new MonitorArea(info.rcWork.Left, info.rcWork.Top, info.rcWork.Right, info.rcWork.Bottom, scale);
    }

    public static ScreenPoint CursorPosition()
    {
        GetCursorPos(out var p);
        return new ScreenPoint(p.X, p.Y);
    }

    /// <summary>Top-left position that keeps a box of the given pixel size, centered on the point, inside the work area.</summary>
    public static ScreenPoint ClampCentered(ScreenPoint center, int width, int height, MonitorArea area)
    {
        var x = Math.Clamp(center.X - width / 2, area.Left, Math.Max(area.Left, area.Right - width));
        var y = Math.Clamp(center.Y - height / 2, area.Top, Math.Max(area.Top, area.Bottom - height));
        return new ScreenPoint(x, y);
    }
}
