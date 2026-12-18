using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using OrbitWheel.Core;

namespace OrbitWheel.App;

/// <summary>What the glass wheel is made of: the blurred background and the tints and inks that sit on it.</summary>
public sealed record GlassMaterial(BitmapSource Backdrop, Brush Tint, Brush HubTint, Brush Text, Brush TextQuiet, bool Dark, double TintOpacity);

/// <summary>
/// Frosted glass for the wheel. Just before the wheel appears, the screen pixels under it are copied,
/// blurred and tinted, and drawn inside the sectors. The copy is kept only in memory while the wheel is
/// open, is never saved, and leaves the computer by no route.
/// </summary>
internal static partial class Glass
{
    private static readonly (byte R, byte G, byte B) DarkTint = (0x16, 0x16, 0x1A);
    private static readonly (byte R, byte G, byte B) LightTint = (0xF7, 0xF7, 0xF9);
    private static readonly Color DarkText = Color.FromRgb(0xF7, 0xF7, 0xF7);
    private static readonly Color DarkQuiet = Color.FromRgb(0xD4, 0xD4, 0xD4);
    private static readonly Color LightText = Color.FromRgb(0x10, 0x10, 0x12);
    private static readonly Color LightQuiet = Color.FromRgb(0x3A, 0x3A, 0x3E);

    /// <summary>
    /// Glass for a window that is positioned but not yet shown: reads the screen under its rectangle.
    /// Null if the screen can't be read (for example on the secure desktop).
    /// </summary>
    public static GlassMaterial? CaptureBehind(IntPtr hwnd, bool dark)
    {
        if (!Interop.GetWindowRect(hwnd, out var r)) return null;
        var width = r.Right - r.Left;
        var height = r.Bottom - r.Top;
        if (width <= 0 || height <= 0) return null;

        var screen = GetDC(IntPtr.Zero);
        if (screen == IntPtr.Zero) return null;
        var memory = CreateCompatibleDC(screen);
        var bitmap = CreateCompatibleBitmap(screen, width, height);
        try
        {
            if (memory == IntPtr.Zero || bitmap == IntPtr.Zero) return null;
            var old = SelectObject(memory, bitmap);
            var copied = BitBlt(memory, 0, 0, width, height, screen, r.Left, r.Top, SRCCOPY);
            SelectObject(memory, old);
            if (!copied) return null;

            var source = System.Windows.Interop.Imaging.CreateBitmapSourceFromHBitmap(bitmap, IntPtr.Zero, Int32Rect.Empty, BitmapSizeOptions.FromEmptyOptions());
            return From(source, dark);
        }
        finally
        {
            if (bitmap != IntPtr.Zero) DeleteObject(bitmap);
            if (memory != IntPtr.Zero) DeleteDC(memory);
            ReleaseDC(IntPtr.Zero, screen);
        }
    }

    /// <summary>Glass made from any picture (the screen, or a test background for --snapshot-wheel).</summary>
    public static GlassMaterial From(BitmapSource source, bool dark)
    {
        var bgr = new FormatConvertedBitmap(source, PixelFormats.Bgr32, null, 0);
        var w = bgr.PixelWidth;
        var h = bgr.PixelHeight;
        var pixels = new int[w * h];
        bgr.CopyPixels(pixels, w * 4, 0);

        var (blurred, bw, bh) = GlassMath.Blur(pixels, w, h);
        GlassMath.Saturate(blurred, 1.45);

        var tint = dark ? DarkTint : LightTint;
        var quiet = dark ? DarkQuiet : LightQuiet;
        var opacity = GlassMath.TintOpacity(blurred, tint, (quiet.R, quiet.G, quiet.B));
        var hubOpacity = Math.Min(GlassMath.MaxTint, opacity + 0.12);

        var backdrop = BitmapSource.Create(bw, bh, 96, 96, PixelFormats.Bgr32, null, blurred, bw * 4);
        backdrop.Freeze();
        var tintColor = Color.FromRgb(tint.R, tint.G, tint.B);
        return new GlassMaterial(
            backdrop,
            Frozen(new SolidColorBrush(tintColor) { Opacity = opacity }),
            Frozen(new SolidColorBrush(tintColor) { Opacity = hubOpacity }),
            Frozen(new SolidColorBrush(dark ? DarkText : LightText)),
            Frozen(new SolidColorBrush(quiet)),
            dark,
            opacity);
    }

    private static Brush Frozen(Brush b)
    {
        b.Freeze();
        return b;
    }

    private const int SRCCOPY = 0x00CC0020;

    [LibraryImport("user32.dll")]
    private static partial IntPtr GetDC(IntPtr hWnd);

    [LibraryImport("user32.dll")]
    private static partial int ReleaseDC(IntPtr hWnd, IntPtr hdc);

    [LibraryImport("gdi32.dll")]
    private static partial IntPtr CreateCompatibleDC(IntPtr hdc);

    [LibraryImport("gdi32.dll")]
    private static partial IntPtr CreateCompatibleBitmap(IntPtr hdc, int width, int height);

    [LibraryImport("gdi32.dll")]
    private static partial IntPtr SelectObject(IntPtr hdc, IntPtr obj);

    [LibraryImport("gdi32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool BitBlt(IntPtr dest, int x, int y, int width, int height, IntPtr src, int srcX, int srcY, int rop);

    [LibraryImport("gdi32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool DeleteDC(IntPtr hdc);

    [LibraryImport("gdi32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool DeleteObject(IntPtr obj);
}
