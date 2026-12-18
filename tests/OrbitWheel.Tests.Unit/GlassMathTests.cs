using OrbitWheel.Core;

namespace OrbitWheel.Tests.Unit;

public sealed class GlassMathTests
{
    private static readonly (byte, byte, byte) DarkTint = (0x16, 0x16, 0x1A);
    private static readonly (byte, byte, byte) LightTint = (0xF7, 0xF7, 0xF9);
    private static readonly (byte R, byte G, byte B) LightQuietText = (0xD4, 0xD4, 0xD4);
    private static readonly (byte R, byte G, byte B) DarkQuietText = (0x3A, 0x3A, 0x3E);

    private static int[] Solid(int rgb, int count = 64 * 64) => Enumerable.Repeat(unchecked((int)0xFF000000) | rgb, count).ToArray();

    private static double ContrastAfterTint(int pixel, (byte R, byte G, byte B) tint, double a, (byte R, byte G, byte B) text)
    {
        var r = a * tint.R + (1 - a) * ((pixel >> 16) & 0xFF);
        var g = a * tint.G + (1 - a) * ((pixel >> 8) & 0xFF);
        var b = a * tint.B + (1 - a) * (pixel & 0xFF);
        return GlassMath.Contrast(GlassMath.Luminance(text.R, text.G, text.B), GlassMath.Luminance(r, g, b));
    }

    [Fact]
    public void Over_a_dark_desktop_the_glass_stays_as_clear_as_allowed()
    {
        Assert.Equal(GlassMath.MinTint, GlassMath.TintOpacity(Solid(0x101820), DarkTint, LightQuietText));
    }

    [Theory]
    [InlineData(0xFFFFFF)]
    [InlineData(0xFFD400)]
    [InlineData(0x40C0FF)]
    public void Over_a_bright_window_light_text_still_has_4_5_to_1(int background)
    {
        var a = GlassMath.TintOpacity(Solid(background), DarkTint, LightQuietText);
        Assert.True(a > GlassMath.MinTint);
        Assert.True(ContrastAfterTint(unchecked((int)0xFF000000) | background, DarkTint, a, LightQuietText) >= GlassMath.MinContrast);
    }

    [Fact]
    public void Light_glass_over_a_dark_photo_keeps_dark_text_readable()
    {
        var a = GlassMath.TintOpacity(Solid(0x000000), LightTint, DarkQuietText);
        Assert.True(ContrastAfterTint(unchecked((int)0xFF000000), LightTint, a, DarkQuietText) >= GlassMath.MinContrast);
        Assert.True(a < GlassMath.MaxTint);
    }

    [Fact]
    public void The_worst_pixel_decides_the_tint()
    {
        var mixed = Solid(0x101010);
        mixed[100] = unchecked((int)0xFFFFFFFF);
        Assert.Equal(GlassMath.TintOpacity(Solid(0xFFFFFF), DarkTint, LightQuietText), GlassMath.TintOpacity(mixed, DarkTint, LightQuietText), 3);
    }

    [Fact]
    public void Blur_shrinks_to_about_96_pixels_and_keeps_a_flat_color_exact()
    {
        var (pixels, w, h) = GlassMath.Blur(Solid(0x3366CC, 400 * 400), 400, 400);
        Assert.Equal((100, 100), (w, h));
        Assert.All(pixels, p => Assert.Equal(0x3366CC, p & 0xFFFFFF));
    }

    [Fact]
    public void Blur_smooths_a_hard_edge()
    {
        const int size = 200;
        var half = new int[size * size];
        for (var y = 0; y < size; y++)
        for (var x = 0; x < size; x++)
            half[y * size + x] = x < size / 2 ? unchecked((int)0xFF000000) : unchecked((int)0xFFFFFFFF);

        var (pixels, w, _) = GlassMath.Blur(half, size, size);
        var row = Enumerable.Range(0, w).Select(x => pixels[w * 10 + x] & 0xFF).ToArray();
        Assert.Equal(0, row[0]);
        Assert.Equal(255, row[^1]);
        Assert.InRange(row[w / 2], 60, 200); // a gradient across the edge, not a step
        Assert.True(row.Zip(row.Skip(1)).All(p => p.Second >= p.First), "brightness only rises across the edge");
    }

    [Fact]
    public void Saturate_leaves_grays_alone_and_strengthens_colors()
    {
        int[] px = [unchecked((int)0xFF808080), unchecked((int)0xFF806060)];
        GlassMath.Saturate(px, 1.5);
        Assert.Equal(0x808080, px[0] & 0xFFFFFF);
        var r = (px[1] >> 16) & 0xFF;
        var g = (px[1] >> 8) & 0xFF;
        Assert.True(r - g > 0x20);
    }

    [Fact]
    public void Blur_rejects_a_buffer_smaller_than_its_size()
    {
        Assert.Throws<ArgumentException>(() => GlassMath.Blur(new int[10], 10, 10));
    }
}
