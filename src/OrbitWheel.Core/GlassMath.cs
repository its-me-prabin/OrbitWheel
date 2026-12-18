namespace OrbitWheel.Core;

/// <summary>
/// Pixel math for the glass wheel: blur what is behind the wheel, lift its color a little, and find the
/// lightest tint that keeps text readable. Pixels are 32-bit 0xAARRGGBB values (WPF's Bgr32 layout in
/// memory); alpha is ignored.
/// </summary>
public static class GlassMath
{
    /// <summary>Glass is always at least this frosted, so the wheel reads as a surface.</summary>
    public const double MinTint = 0.40;

    /// <summary>Never fully opaque: some of the background always shows through.</summary>
    public const double MaxTint = 0.94;

    /// <summary>WCAG AA for normal text.</summary>
    public const double MinContrast = 4.5;

    /// <summary>
    /// Shrinks the image by averaging blocks to about <paramref name="targetSize"/> pixels across, then
    /// box-blurs it <paramref name="passes"/> times, which approaches a Gaussian blur. Drawn stretched back
    /// to full size, the result is a smooth frosted-glass blur at a tiny fraction of the cost.
    /// </summary>
    public static (int[] Pixels, int Width, int Height) Blur(int[] source, int width, int height, int targetSize = 96, int radius = 4, int passes = 3)
    {
        ArgumentNullException.ThrowIfNull(source);
        if (width <= 0 || height <= 0 || source.Length < width * height) throw new ArgumentException("Pixel buffer does not match its size.", nameof(source));

        var factor = Math.Max(1, Math.Max(width, height) / Math.Max(1, targetSize));
        var w = Math.Max(1, width / factor);
        var h = Math.Max(1, height / factor);
        var r = new double[w * h];
        var g = new double[w * h];
        var b = new double[w * h];

        for (var y = 0; y < h; y++)
        {
            for (var x = 0; x < w; x++)
            {
                double sr = 0, sg = 0, sb = 0;
                var count = 0;
                for (var yy = y * factor; yy < Math.Min(height, (y + 1) * factor); yy++)
                {
                    for (var xx = x * factor; xx < Math.Min(width, (x + 1) * factor); xx++)
                    {
                        var p = source[yy * width + xx];
                        sr += (p >> 16) & 0xFF;
                        sg += (p >> 8) & 0xFF;
                        sb += p & 0xFF;
                        count++;
                    }
                }

                var i = y * w + x;
                r[i] = sr / count;
                g[i] = sg / count;
                b[i] = sb / count;
            }
        }

        for (var pass = 0; pass < passes; pass++)
        {
            foreach (var channel in new[] { r, g, b })
            {
                BoxBlur(channel, w, h, radius, horizontal: true);
                BoxBlur(channel, w, h, radius, horizontal: false);
            }
        }

        var result = new int[w * h];
        for (var i = 0; i < result.Length; i++)
        {
            result[i] = unchecked((int)0xFF000000) | (Byte(r[i]) << 16) | (Byte(g[i]) << 8) | Byte(b[i]);
        }

        return (result, w, h);
    }

    /// <summary>Moves each pixel's color away from its gray by <paramref name="amount"/> (1 = unchanged).</summary>
    public static void Saturate(int[] pixels, double amount)
    {
        ArgumentNullException.ThrowIfNull(pixels);
        for (var i = 0; i < pixels.Length; i++)
        {
            var p = pixels[i];
            double r = (p >> 16) & 0xFF, g = (p >> 8) & 0xFF, b = p & 0xFF;
            var gray = 0.299 * r + 0.587 * g + 0.114 * b;
            pixels[i] = unchecked((int)0xFF000000) | (Byte(gray + (r - gray) * amount) << 16) | (Byte(gray + (g - gray) * amount) << 8) | Byte(gray + (b - gray) * amount);
        }
    }

    /// <summary>
    /// The lightest tint opacity, between <see cref="MinTint"/> and <see cref="MaxTint"/>, at which
    /// <paramref name="text"/> keeps <see cref="MinContrast"/> over every pixel once the tint is laid on top.
    /// A dark tint for light text, or a light tint for dark text.
    /// </summary>
    public static double TintOpacity(int[] pixels, (byte R, byte G, byte B) tint, (byte R, byte G, byte B) text)
    {
        ArgumentNullException.ThrowIfNull(pixels);
        var textLuminance = Luminance(text.R, text.G, text.B);

        // Only distinct colors matter; a blurred image has few.
        var distinct = pixels.Select(p => p & 0xFFFFFF).Distinct().ToArray();

        bool Readable(double a)
        {
            foreach (var p in distinct)
            {
                var r = a * tint.R + (1 - a) * ((p >> 16) & 0xFF);
                var g = a * tint.G + (1 - a) * ((p >> 8) & 0xFF);
                var b = a * tint.B + (1 - a) * (p & 0xFF);
                if (Contrast(textLuminance, Luminance(r, g, b)) < MinContrast) return false;
            }

            return true;
        }

        if (Readable(MinTint)) return MinTint;
        if (!Readable(MaxTint)) return MaxTint;

        double lo = MinTint, hi = MaxTint;
        for (var i = 0; i < 14; i++)
        {
            var mid = (lo + hi) / 2;
            if (Readable(mid)) hi = mid;
            else lo = mid;
        }

        return hi;
    }

    /// <summary>WCAG relative luminance of an sRGB color given as 0-255 channels.</summary>
    public static double Luminance(double r, double g, double b)
    {
        static double Lin(double v)
        {
            var s = Math.Clamp(v / 255.0, 0, 1);
            return s <= 0.03928 ? s / 12.92 : Math.Pow((s + 0.055) / 1.055, 2.4);
        }

        return 0.2126 * Lin(r) + 0.7152 * Lin(g) + 0.0722 * Lin(b);
    }

    /// <summary>WCAG contrast ratio between two relative luminances.</summary>
    public static double Contrast(double l1, double l2) => (Math.Max(l1, l2) + 0.05) / (Math.Min(l1, l2) + 0.05);

    private static int Byte(double v) => (int)Math.Clamp(Math.Round(v), 0, 255);

    private static void BoxBlur(double[] channel, int w, int h, int radius, bool horizontal)
    {
        var lines = horizontal ? h : w;
        var length = horizontal ? w : h;
        var line = new double[length];
        for (var l = 0; l < lines; l++)
        {
            for (var k = 0; k < length; k++) line[k] = channel[horizontal ? l * w + k : k * w + l];

            // Running sum with the edge pixels repeated, so the borders don't darken.
            var sum = 0.0;
            for (var k = -radius; k <= radius; k++) sum += line[Math.Clamp(k, 0, length - 1)];
            for (var k = 0; k < length; k++)
            {
                channel[horizontal ? l * w + k : k * w + l] = sum / (2 * radius + 1);
                sum += line[Math.Min(length - 1, k + radius + 1)] - line[Math.Max(0, k - radius)];
            }
        }
    }
}
