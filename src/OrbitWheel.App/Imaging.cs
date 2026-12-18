using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace OrbitWheel.App;

internal static class Imaging
{
    private static ImageSource? _cached;

    public static ImageSource TrayImageSource()
    {
        if (_cached is not null) return _cached;
        using var icon = TrayIcon.CreateIcon(32);
        _cached = Imaging2.CreateBitmapSourceFromHIcon(icon.Handle, System.Windows.Int32Rect.Empty, BitmapSizeOptions.FromEmptyOptions());
        _cached.Freeze();
        return _cached;
    }

    private static class Imaging2
    {
        public static System.Windows.Media.Imaging.BitmapSource CreateBitmapSourceFromHIcon(IntPtr h, System.Windows.Int32Rect r, BitmapSizeOptions o) =>
            System.Windows.Interop.Imaging.CreateBitmapSourceFromHIcon(h, r, o);
    }
}
