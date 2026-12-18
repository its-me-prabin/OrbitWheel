using System.Globalization;
using Windows.Data.Pdf;
using Windows.Storage;

namespace OrbitWheel.App;

/// <summary>
/// "OrbitWheel.exe --render-pdf &lt;input.pdf&gt; &lt;output folder&gt; &lt;png|jpg&gt; &lt;dpi&gt;"
/// Renders every page with Windows' built-in PDF renderer (Windows.Data.Pdf). The job coordinator runs
/// this in a child process inside a Job Object, like any other engine, so a malformed PDF can only crash
/// the child. Prints "page N/M" to stdout after each page; errors go to stderr.
/// Exit codes: 0 done, 1 bad arguments, 2 password-protected, 3 unreadable PDF or render failure,
/// 4 encryption Windows can't open (AES-256; the adapter retries on a copy decrypted by QPDF).
/// </summary>
internal static class PdfPageRenderer
{
    private const int MaxPixelsPerSide = 16_000;
    private const int MaxPages = 2_000;

    public static int Run(string[] args)
    {
        if (args.Length != 4 ||
            !File.Exists(args[0]) ||
            !Directory.Exists(args[1]) ||
            args[2] is not ("png" or "jpg") ||
            !int.TryParse(args[3], NumberStyles.None, CultureInfo.InvariantCulture, out var dpi) ||
            dpi is < 36 or > 600)
        {
            Console.Error.WriteLine("usage: --render-pdf <input.pdf> <existing output folder> <png|jpg> <dpi 36-600>");
            return 1;
        }

        try
        {
            // WinRT async calls complete on the thread pool; run off the UI thread so blocking can't deadlock.
            return Task.Run(() => RenderAsync(args[0], args[1], args[2], dpi)).GetAwaiter().GetResult();
        }
        catch (Exception ex) when (ex.HResult == unchecked((int)0x8007052B))
        {
            // ERROR_WRONG_PASSWORD
            Console.Error.WriteLine("The PDF is password-protected.");
            return 2;
        }
        catch (Exception ex) when (ex.HResult == unchecked((int)0x80048040))
        {
            // Windows can't open AES-256 encrypted PDFs, even those that need no password to open.
            Console.Error.WriteLine("The PDF uses encryption Windows can't open.");
            return 4;
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine($"Could not render the PDF (0x{ex.HResult:X8}): {ex.Message.Trim()}");
            return 3;
        }
    }

    private static async Task<int> RenderAsync(string input, string outDir, string format, int dpi)
    {
        var file = await StorageFile.GetFileFromPathAsync(Path.GetFullPath(input));
        var document = await PdfDocument.LoadFromFileAsync(file);
        var count = document.PageCount;
        if (count == 0)
        {
            Console.Error.WriteLine("The PDF has no pages.");
            return 3;
        }

        if (count > MaxPages)
        {
            Console.Error.WriteLine($"The PDF has {count} pages; the limit is {MaxPages}.");
            return 3;
        }

        var encoder = format == "png"
            ? global::Windows.Graphics.Imaging.BitmapEncoder.PngEncoderId
            : global::Windows.Graphics.Imaging.BitmapEncoder.JpegEncoderId;
        var digits = Math.Max(2, count.ToString(CultureInfo.InvariantCulture).Length);
        var baseName = Path.GetFileNameWithoutExtension(input);
        // Page sizes are in device-independent pixels (1/96 inch). Windows also scales the requested
        // destination size by the display scale (125% gives images 1.25x too large), so undo that.
        var scale = dpi / 96.0;
        var displayScale = Interop.GetDpiForSystem() / 96.0;

        for (uint i = 0; i < count; i++)
        {
            using var page = document.GetPage(i);
            var width = (uint)Math.Clamp(Math.Round(page.Size.Width * scale), 1, MaxPixelsPerSide);
            var height = (uint)Math.Clamp(Math.Round(page.Size.Height * scale), 1, MaxPixelsPerSide);
            var options = new PdfPageRenderOptions
            {
                DestinationWidth = (uint)Math.Max(1, Math.Round(width / displayScale)),
                DestinationHeight = (uint)Math.Max(1, Math.Round(height / displayScale)),
                BitmapEncoderId = encoder,
            };

            var number = (i + 1).ToString(CultureInfo.InvariantCulture).PadLeft(digits, '0');
            var path = Path.Combine(outDir, $"{baseName} p{number}.{format}");
            await using (var stream = new FileStream(path, FileMode.CreateNew, FileAccess.ReadWrite))
            {
                await page.RenderToStreamAsync(stream.AsRandomAccessStream(), options);
            }

            Console.Out.WriteLine($"page {i + 1}/{count}");
            Console.Out.Flush();
        }

        return 0;
    }
}
