using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using OrbitWheel.Core;

namespace OrbitWheel.App;

/// <summary>
/// Draws a picture on a background with rounded corners and a shadow (the Background action). The
/// editor's preview and the saved result both come from <see cref="Compose"/>, so they always match.
/// Every size is proportional to the picture, and the shadow and blurred-photo background are computed
/// at a fixed small size, so a small preview is the full result at a smaller scale.
/// </summary>
public static class BackgroundComposer
{
    /// <summary>The shadow mask and blurred backdrop are computed at this size, then stretched smoothly.</summary>
    private const int EffectSize = 256;

    private const double ShadowOpacity = 0.42;

    public static BitmapSource Compose(BitmapSource image, BackgroundSpec spec, int maxSide = BackgroundSpec.MaxOutputSide)
    {
        var src = image.Format == PixelFormats.Pbgra32 ? image : new FormatConvertedBitmap(image, PixelFormats.Pbgra32, null, 0);
        var layout = spec.Layout(src.PixelWidth, src.PixelHeight, maxSide);
        var canvas = new Rect(0, 0, layout.Width, layout.Height);
        var picture = new Rect(layout.ImageX, layout.ImageY, layout.ImageWidth, layout.ImageHeight);

        var visual = new DrawingVisual();
        RenderOptions.SetBitmapScalingMode(visual, BitmapScalingMode.HighQuality);
        using (var dc = visual.RenderOpen())
        {
            DrawBackground(dc, spec.Style, src, canvas);

            if (layout.ShadowBlur >= 0.5)
            {
                dc.DrawImage(ShadowMask(layout, spec.Shadow), canvas);
            }

            dc.PushClip(new RectangleGeometry(picture, layout.CornerRadius, layout.CornerRadius));
            dc.DrawImage(src, picture);
            dc.Pop();
        }

        var bitmap = new RenderTargetBitmap(layout.Width, layout.Height, 96, 96, PixelFormats.Pbgra32);
        bitmap.Render(visual);
        bitmap.Freeze();
        return bitmap;
    }

    /// <summary>What a swatch shows in the editor.</summary>
    public static Brush SwatchBrush(BackgroundStyle style, BitmapSource? picture)
    {
        Brush brush = style.Kind switch
        {
            BackgroundKind.Solid => new SolidColorBrush(Parse(style.Colors[0])),
            BackgroundKind.Gradient => Gradient(style, new Point(0, 0), new Point(1, 1), BrushMappingMode.RelativeToBoundingBox),
            BackgroundKind.Blur when picture is not null => new ImageBrush(BlurredBackdrop(picture)) { Stretch = Stretch.UniformToFill },
            _ => Checkerboard(6),
        };
        brush.Freeze();
        return brush;
    }

    /// <summary>A gray checkerboard, the usual sign for transparency.</summary>
    public static Brush Checkerboard(double cell)
    {
        var squares = new GeometryGroup();
        squares.Children.Add(new RectangleGeometry(new Rect(0, 0, cell, cell)));
        squares.Children.Add(new RectangleGeometry(new Rect(cell, cell, cell, cell)));
        var drawing = new DrawingGroup();
        drawing.Children.Add(new GeometryDrawing(Brushes.White, null, new RectangleGeometry(new Rect(0, 0, cell * 2, cell * 2))));
        drawing.Children.Add(new GeometryDrawing(new SolidColorBrush(Color.FromRgb(0xD9, 0xD9, 0xD9)), null, squares));
        var brush = new DrawingBrush(drawing)
        {
            TileMode = TileMode.Tile,
            Viewport = new Rect(0, 0, cell * 2, cell * 2),
            ViewportUnits = BrushMappingMode.Absolute,
        };
        brush.Freeze();
        return brush;
    }

    /// <summary>The picture shrunk, blurred and slightly color-boosted: a soft backdrop made from itself.</summary>
    public static BitmapSource BlurredBackdrop(BitmapSource picture)
    {
        var shrink = Math.Min(1.0, EffectSize / (double)Math.Max(picture.PixelWidth, picture.PixelHeight));
        BitmapSource small = shrink < 1 ? new TransformedBitmap(picture, new ScaleTransform(shrink, shrink)) : picture;
        var bgr = new FormatConvertedBitmap(small, PixelFormats.Bgr32, null, 0);
        var pixels = new int[bgr.PixelWidth * bgr.PixelHeight];
        bgr.CopyPixels(pixels, bgr.PixelWidth * 4, 0);

        var (blurred, w, h) = GlassMath.Blur(pixels, bgr.PixelWidth, bgr.PixelHeight, targetSize: 64, radius: 3, passes: 3);
        GlassMath.Saturate(blurred, 1.2);
        var result = BitmapSource.Create(w, h, 96, 96, PixelFormats.Bgr32, null, blurred, w * 4);
        result.Freeze();
        return result;
    }

    private static void DrawBackground(DrawingContext dc, BackgroundStyle style, BitmapSource picture, Rect canvas)
    {
        switch (style.Kind)
        {
            case BackgroundKind.Solid:
                dc.DrawRectangle(new SolidColorBrush(Parse(style.Colors[0])), null, canvas);
                break;
            case BackgroundKind.Gradient:
                dc.DrawRectangle(Gradient(style, canvas.TopLeft, canvas.BottomRight, BrushMappingMode.Absolute), null, canvas);
                break;
            case BackgroundKind.Blur:
                // Fill the canvas with the blurred picture, cropped to the canvas shape.
                var backdrop = BlurredBackdrop(picture);
                var fill = Math.Max(canvas.Width / backdrop.PixelWidth, canvas.Height / backdrop.PixelHeight);
                var w = backdrop.PixelWidth * fill;
                var h = backdrop.PixelHeight * fill;
                dc.PushClip(new RectangleGeometry(canvas));
                dc.DrawImage(backdrop, new Rect((canvas.Width - w) / 2, (canvas.Height - h) / 2, w, h));
                dc.Pop();
                break;
            case BackgroundKind.None:
                break;
        }
    }

    private static LinearGradientBrush Gradient(BackgroundStyle style, Point start, Point end, BrushMappingMode mapping)
    {
        var stops = new GradientStopCollection();
        for (var i = 0; i < style.Colors.Length; i++)
        {
            stops.Add(new GradientStop(Parse(style.Colors[i]), style.Colors.Length == 1 ? 0 : i / (double)(style.Colors.Length - 1)));
        }

        return new LinearGradientBrush(stops, start, end) { MappingMode = mapping };
    }

    /// <summary>
    /// A soft shadow under the picture: its rounded shape, moved down a little and blurred. Computed on a
    /// small grid and stretched over the canvas, which is both fast and the same at every scale.
    /// </summary>
    private static BitmapSource ShadowMask(BackgroundLayout layout, int strength)
    {
        var k = Math.Max(layout.Width, layout.Height) / (double)EffectSize;
        var mw = Math.Max(1, (int)Math.Ceiling(layout.Width / k));
        var mh = Math.Max(1, (int)Math.Ceiling(layout.Height / k));
        var x0 = layout.ImageX / k;
        var y0 = (layout.ImageY + layout.ShadowOffset) / k;
        var x1 = x0 + layout.ImageWidth / k;
        var y1 = y0 + layout.ImageHeight / k;
        var radius = layout.CornerRadius / k;

        var mask = new int[mw * mh];
        for (var y = 0; y < mh; y++)
        {
            for (var x = 0; x < mw; x++)
            {
                var px = x + 0.5;
                var py = y + 0.5;
                if (px < x0 || px > x1 || py < y0 || py > y1) continue;

                // Outside a rounded corner?
                var cx = Math.Clamp(px, x0 + radius, x1 - radius);
                var cy = Math.Clamp(py, y0 + radius, y1 - radius);
                if ((px - cx) * (px - cx) + (py - cy) * (py - cy) > radius * radius) continue;
                mask[y * mw + x] = 0xFFFFFF;
            }
        }

        // The blur radius (in output pixels) is about twice the Gaussian sigma; three box passes of
        // radius r approximate a Gaussian with sigma close to r.
        var r = Math.Max(1, (int)Math.Round(layout.ShadowBlur / 2 / k));
        var (blurred, bw, bh) = GlassMath.Blur(mask, mw, mh, targetSize: Math.Max(mw, mh), radius: r, passes: 3);

        // Black with the blurred mask as alpha (premultiplied: color stays 0).
        var opacity = ShadowOpacity * (0.6 + 0.4 * strength / 100.0);
        var pixels = new int[blurred.Length];
        for (var i = 0; i < pixels.Length; i++)
        {
            var a = (int)Math.Round((blurred[i] & 0xFF) * opacity);
            pixels[i] = a << 24;
        }

        var bitmap = BitmapSource.Create(bw, bh, 96, 96, PixelFormats.Pbgra32, null, pixels, bw * 4);
        bitmap.Freeze();
        return bitmap;
    }

    private static Color Parse(string hex) => (Color)ColorConverter.ConvertFromString(hex);

    /// <summary>
    /// Engine mode: "OrbitWheel.exe --compose-background &lt;spec&gt; &lt;upright.png&gt; &lt;out.png&gt;".
    /// Exit codes: 0 done, 1 bad arguments, 3 failed.
    /// </summary>
    public static int Run(string[] args)
    {
        if (args.Length != 3) return 1;
        BackgroundSpec spec;
        try
        {
            spec = BackgroundSpec.Parse(args[0]);
        }
        catch (OrbException)
        {
            return 1;
        }

        try
        {
            BitmapSource picture;
            using (var input = File.OpenRead(args[1]))
            {
                var decoder = new PngBitmapDecoder(input, BitmapCreateOptions.PreservePixelFormat, BitmapCacheOption.OnLoad);
                picture = decoder.Frames[0];
            }

            var result = Compose(picture, spec);
            var encoder = new PngBitmapEncoder();
            encoder.Frames.Add(BitmapFrame.Create(result));
            using var output = File.Create(args[2]);
            encoder.Save(output);
            return 0;
        }
        catch (Exception ex) when (ex is IOException or NotSupportedException or FileFormatException or InvalidOperationException or ArgumentException or OutOfMemoryException or UnauthorizedAccessException)
        {
            Console.Error.WriteLine(ex.Message);
            return 3;
        }
    }
}
