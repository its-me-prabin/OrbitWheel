using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace OrbitWheel.App;

/// <summary>
/// The thumbnail File Explorer shows for a file (photo, video frame, PDF page), from Windows' thumbnail
/// cache. Only real thumbnails are returned, never generic file icons. Runs on its own STA thread with a
/// time limit, so a slow thumbnail never holds up the wheel.
/// </summary>
internal static class ShellThumbnail
{
    public static Task<ImageSource?> GetAsync(string path, int size, TimeSpan timeout)
    {
        var done = new TaskCompletionSource<ImageSource?>(TaskCreationOptions.RunContinuationsAsynchronously);
        var thread = new Thread(() =>
        {
            try
            {
                done.TrySetResult(Get(path, size));
            }
            catch (Exception ex) when (ex is COMException or ArgumentException or InvalidCastException or FileNotFoundException)
            {
                done.TrySetResult(null);
            }
        })
        {
            IsBackground = true,
            Name = "OrbitWheel thumbnail",
        };
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        return done.Task.WaitAsync(timeout).ContinueWith(t => t.IsCompletedSuccessfully ? t.Result : null, TaskScheduler.Default);
    }

    private static ImageSource? Get(string path, int size)
    {
        var iid = typeof(IShellItemImageFactory).GUID;
        if (SHCreateItemFromParsingName(path, IntPtr.Zero, ref iid, out var item) != 0 || item is null) return null;

        try
        {
            var hr = item.GetImage(new NativeSize { Width = size, Height = size }, SIIGBF.ThumbnailOnly | SIIGBF.BiggerSizeOk, out var hbitmap);
            if (hr != 0 || hbitmap == IntPtr.Zero) return null;

            try
            {
                var source = System.Windows.Interop.Imaging.CreateBitmapSourceFromHBitmap(hbitmap, IntPtr.Zero, Int32Rect.Empty, BitmapSizeOptions.FromEmptyOptions());
                source.Freeze();
                return source;
            }
            finally
            {
                DeleteObject(hbitmap);
            }
        }
        finally
        {
            Marshal.ReleaseComObject(item);
        }
    }

    [Flags]
    private enum SIIGBF
    {
        BiggerSizeOk = 0x1,
        ThumbnailOnly = 0x8,
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct NativeSize
    {
        public int Width;
        public int Height;
    }

    [ComImport]
    [Guid("bcc18b79-ba16-442f-80c4-8a59c30c463b")]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IShellItemImageFactory
    {
        [PreserveSig]
        int GetImage(NativeSize size, SIIGBF flags, out IntPtr phbm);
    }

#pragma warning disable SYSLIB1054 // COM interface marshalling needs the built-in marshaller.
    [DllImport("shell32.dll", CharSet = CharSet.Unicode, PreserveSig = true)]
    private static extern int SHCreateItemFromParsingName(string path, IntPtr bindContext, ref Guid riid, [MarshalAs(UnmanagedType.Interface)] out IShellItemImageFactory? item);

    [DllImport("gdi32.dll")]
    private static extern bool DeleteObject(IntPtr hObject);
#pragma warning restore SYSLIB1054
}
