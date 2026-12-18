using System.Globalization;

namespace OrbitWheel.Core;

/// <summary>A rectangle in image pixels (doubles while editing).</summary>
public readonly record struct PixelRect(double X, double Y, double Width, double Height)
{
    public double Right => X + Width;
    public double Bottom => Y + Height;
    public double CenterX => X + Width / 2;
    public double CenterY => Y + Height / 2;
}

/// <summary>Which part of the crop frame is being dragged.</summary>
public enum CropHandle
{
    Move,
    N,
    S,
    E,
    W,
    NE,
    NW,
    SE,
    SW,
}

/// <summary>
/// The crop chosen in the editor, in pixels of the upright image (after EXIF rotation). Its text form
/// "x,y,width,height" travels to ImageMagick as the action's preset value.
/// </summary>
public readonly record struct CropSpec(int X, int Y, int Width, int Height)
{
    public const int MaxSide = 65535;

    public override string ToString() => string.Create(CultureInfo.InvariantCulture, $"{X},{Y},{Width},{Height}");

    /// <summary>Parses "x,y,width,height". Anything else is refused, so nothing unexpected reaches the engine.</summary>
    public static CropSpec Parse(string? value)
    {
        var parts = (value ?? "").Split(',');
        if (parts.Length == 4 &&
            int.TryParse(parts[0], NumberStyles.None, CultureInfo.InvariantCulture, out var x) &&
            int.TryParse(parts[1], NumberStyles.None, CultureInfo.InvariantCulture, out var y) &&
            int.TryParse(parts[2], NumberStyles.None, CultureInfo.InvariantCulture, out var w) &&
            int.TryParse(parts[3], NumberStyles.None, CultureInfo.InvariantCulture, out var h) &&
            w is >= 1 and <= MaxSide && h is >= 1 and <= MaxSide && x <= MaxSide && y <= MaxSide)
        {
            return new CropSpec(x, y, w, h);
        }

        throw new OrbException(OrbErrorCode.UnsupportedPair, "The crop must look like x,y,width,height in pixels.");
    }

    /// <summary>Rounds an edited rectangle to whole pixels inside the image.</summary>
    public static CropSpec From(PixelRect r, int imageWidth, int imageHeight)
    {
        var x = (int)Math.Clamp(Math.Round(r.X, MidpointRounding.AwayFromZero), 0, imageWidth - 1);
        var y = (int)Math.Clamp(Math.Round(r.Y, MidpointRounding.AwayFromZero), 0, imageHeight - 1);
        var w = (int)Math.Clamp(Math.Round(r.Width, MidpointRounding.AwayFromZero), 1, imageWidth - x);
        var h = (int)Math.Clamp(Math.Round(r.Height, MidpointRounding.AwayFromZero), 1, imageHeight - y);
        return new CropSpec(x, y, w, h);
    }
}

/// <summary>Geometry for the crop editor: shapes and dragging, kept inside the image.</summary>
public static class CropMath
{
    /// <summary>Shape choices shown in the editor. Ratio is width / height; null is free, 0 is the image's own shape.</summary>
    public static readonly IReadOnlyList<(string Label, double? Ratio)> Shapes =
    [
        ("Free", null), ("Original", 0), ("1:1", 1), ("4:3", 4 / 3.0), ("3:4", 3 / 4.0), ("16:9", 16 / 9.0), ("9:16", 9 / 16.0),
    ];

    /// <summary>The largest rectangle of <paramref name="ratio"/> that fits the image, centered near (cx, cy).</summary>
    public static PixelRect Fit(double ratio, double imageWidth, double imageHeight, double cx, double cy)
    {
        var w = imageWidth;
        var h = w / ratio;
        if (h > imageHeight)
        {
            h = imageHeight;
            w = h * ratio;
        }

        var x = Math.Clamp(cx - w / 2, 0, imageWidth - w);
        var y = Math.Clamp(cy - h / 2, 0, imageHeight - h);
        return new PixelRect(x, y, w, h);
    }

    /// <summary>A rectangle resized to <paramref name="width"/> × <paramref name="height"/> around its center, kept inside the image.</summary>
    public static PixelRect Resize(PixelRect r, double width, double height, double imageWidth, double imageHeight)
    {
        width = Math.Clamp(width, 1, imageWidth);
        height = Math.Clamp(height, 1, imageHeight);
        return new PixelRect(Math.Clamp(r.CenterX - width / 2, 0, imageWidth - width), Math.Clamp(r.CenterY - height / 2, 0, imageHeight - height), width, height);
    }

    /// <summary>
    /// The frame after dragging <paramref name="handle"/> by (dx, dy) from <paramref name="start"/>.
    /// With a ratio, corners keep the opposite corner fixed and edges grow around the frame's middle.
    /// The result always stays inside the image and at least <paramref name="min"/> pixels across.
    /// </summary>
    public static PixelRect Drag(PixelRect start, CropHandle handle, double dx, double dy, double? ratio, double imageWidth, double imageHeight, double min = 16)
    {
        min = Math.Min(min, Math.Min(imageWidth, imageHeight));
        if (handle == CropHandle.Move)
        {
            return start with
            {
                X = Math.Clamp(start.X + dx, 0, imageWidth - start.Width),
                Y = Math.Clamp(start.Y + dy, 0, imageHeight - start.Height),
            };
        }

        var west = handle is CropHandle.W or CropHandle.NW or CropHandle.SW;
        var east = handle is CropHandle.E or CropHandle.NE or CropHandle.SE;
        var north = handle is CropHandle.N or CropHandle.NE or CropHandle.NW;
        var south = handle is CropHandle.S or CropHandle.SE or CropHandle.SW;

        if (ratio is not { } r || r <= 0)
        {
            var l = start.X;
            var t = start.Y;
            var right = start.Right;
            var b = start.Bottom;
            if (west) l = Math.Clamp(l + dx, 0, right - min);
            if (east) right = Math.Clamp(right + dx, l + min, imageWidth);
            if (north) t = Math.Clamp(t + dy, 0, b - min);
            if (south) b = Math.Clamp(b + dy, t + min, imageHeight);
            return new PixelRect(l, t, right - l, b - t);
        }

        var minW = Math.Max(min, min * r);
        if ((west || east) && (north || south))
        {
            // Corner: the opposite corner stays put.
            var anchorX = west ? start.Right : start.X;
            var anchorY = north ? start.Bottom : start.Y;
            var w = Math.Abs((west ? start.X + dx : start.Right + dx) - anchorX);
            var h = Math.Abs((north ? start.Y + dy : start.Bottom + dy) - anchorY);
            w = Math.Max(w, h * r);
            var availW = west ? anchorX : imageWidth - anchorX;
            var availH = north ? anchorY : imageHeight - anchorY;
            w = Math.Min(w, Math.Min(availW, availH * r));
            w = Math.Max(w, Math.Min(minW, Math.Min(availW, availH * r)));
            h = w / r;
            return new PixelRect(west ? anchorX - w : anchorX, north ? anchorY - h : anchorY, w, h);
        }

        if (west || east)
        {
            // Side edge: width follows the mouse, height follows the ratio around the middle.
            var anchorX = west ? start.Right : start.X;
            var w = Math.Abs((west ? start.X + dx : start.Right + dx) - anchorX);
            var availW = west ? anchorX : imageWidth - anchorX;
            var maxH = 2 * Math.Min(start.CenterY, imageHeight - start.CenterY);
            w = Math.Clamp(w, Math.Min(minW, Math.Min(availW, maxH * r)), Math.Min(availW, maxH * r));
            var h = w / r;
            return new PixelRect(west ? anchorX - w : anchorX, start.CenterY - h / 2, w, h);
        }

        {
            // Top or bottom edge.
            var anchorY = north ? start.Bottom : start.Y;
            var h = Math.Abs((north ? start.Y + dy : start.Bottom + dy) - anchorY);
            var availH = north ? anchorY : imageHeight - anchorY;
            var maxW = 2 * Math.Min(start.CenterX, imageWidth - start.CenterX);
            var minH = minW / r;
            h = Math.Clamp(h, Math.Min(minH, Math.Min(availH, maxW / r)), Math.Min(availH, maxW / r));
            var w = h * r;
            return new PixelRect(start.CenterX - w / 2, north ? anchorY - h : anchorY, w, h);
        }
    }
}

public enum BackgroundKind
{
    /// <summary>A heavily blurred copy of the picture itself.</summary>
    Blur,
    Gradient,
    Solid,
    /// <summary>Transparent: only the rounded picture and its shadow.</summary>
    None,
}

/// <summary>One background choice. Colors are #RRGGBB; gradients run from the top left to the bottom right.</summary>
public sealed record BackgroundStyle(string Id, string Label, BackgroundKind Kind, params string[] Colors);

/// <summary>Where everything goes on the output canvas, in output pixels.</summary>
public readonly record struct BackgroundLayout(
    int Width, int Height, double ImageX, double ImageY, double ImageWidth, double ImageHeight,
    double CornerRadius, double ShadowBlur, double ShadowOffset);

/// <summary>
/// The background chosen in the editor. Sizes are proportional to the picture, so the preview and the
/// full-size result are the same picture at different scales. Text form, carried as the preset value:
/// "bg=blur;pad=8;r=4;sh=40;ar=auto".
/// </summary>
public sealed record BackgroundSpec(string Background, int Padding, int Corners, int Shadow, string Ratio)
{
    public const int MaxPadding = 25;
    public const int MaxCorners = 25;
    public const int MaxShadow = 100;

    /// <summary>The longest side of the result. Larger layouts are scaled down to it.</summary>
    public const int MaxOutputSide = 5000;

    public static readonly BackgroundSpec Default = new("blur", 8, 4, 40, "auto");

    public static readonly IReadOnlyList<BackgroundStyle> Styles =
    [
        new("blur", "Blurred photo", BackgroundKind.Blur),
        new("sunrise", "Sunrise", BackgroundKind.Gradient, "#FF7E5F", "#FEB47B"),
        new("ember", "Ember", BackgroundKind.Gradient, "#F43F5E", "#F59E0B"),
        new("orchid", "Orchid", BackgroundKind.Gradient, "#8E2DE2", "#F15BB5"),
        new("ocean", "Ocean", BackgroundKind.Gradient, "#1D4ED8", "#22D3EE"),
        new("forest", "Forest", BackgroundKind.Gradient, "#134E5E", "#71B280"),
        new("pastel", "Pastel", BackgroundKind.Gradient, "#FBD3E9", "#BBD2F8"),
        new("night", "Night", BackgroundKind.Gradient, "#141E30", "#243B55"),
        new("white", "White", BackgroundKind.Solid, "#FFFFFF"),
        new("mist", "Mist", BackgroundKind.Solid, "#EEF1F5"),
        new("graphite", "Graphite", BackgroundKind.Solid, "#1F2328"),
        new("black", "Black", BackgroundKind.Solid, "#000000"),
        new("none", "Transparent", BackgroundKind.None),
    ];

    public static readonly IReadOnlyList<string> Ratios = ["auto", "1:1", "4:5", "16:9", "9:16"];

    public BackgroundStyle Style => Styles.First(s => s.Id == Background);

    public override string ToString() => string.Create(CultureInfo.InvariantCulture, $"bg={Background};pad={Padding};r={Corners};sh={Shadow};ar={Ratio}");

    /// <summary>Parses the text form. Unknown keys, styles or out-of-range numbers are refused.</summary>
    public static BackgroundSpec Parse(string? value)
    {
        var spec = Default;
        foreach (var part in (value ?? "").Split(';', StringSplitOptions.RemoveEmptyEntries))
        {
            var kv = part.Split('=', 2);
            if (kv.Length != 2) Fail();
            var (key, v) = (kv[0].Trim(), kv[1].Trim());
            spec = key switch
            {
                "bg" when Styles.Any(s => s.Id == v) => spec with { Background = v },
                "ar" when Ratios.Contains(v) => spec with { Ratio = v },
                "pad" => spec with { Padding = Number(v, MaxPadding) },
                "r" => spec with { Corners = Number(v, MaxCorners) },
                "sh" => spec with { Shadow = Number(v, MaxShadow) },
                _ => Fail(),
            };
        }

        return spec;

        static int Number(string v, int max) =>
            int.TryParse(v, NumberStyles.None, CultureInfo.InvariantCulture, out var n) && n <= max
                ? n
                : throw new OrbException(OrbErrorCode.UnsupportedPair, "Unknown background settings.");

        static BackgroundSpec Fail() => throw new OrbException(OrbErrorCode.UnsupportedPair, "Unknown background settings.");
    }

    /// <summary>Width / height for a ratio name, or null for auto.</summary>
    public static double? RatioValue(string ratio)
    {
        var parts = ratio.Split(':');
        return parts.Length == 2 && double.TryParse(parts[0], CultureInfo.InvariantCulture, out var a) && double.TryParse(parts[1], CultureInfo.InvariantCulture, out var b) && b > 0
            ? a / b
            : null;
    }

    /// <summary>Lays out a picture of the given size: canvas, picture position, corners and shadow.</summary>
    public BackgroundLayout Layout(int imageWidth, int imageHeight, int maxSide = MaxOutputSide)
    {
        if (imageWidth <= 0 || imageHeight <= 0) throw new ArgumentOutOfRangeException(nameof(imageWidth), "Image has no size.");
        double longSide = Math.Max(imageWidth, imageHeight);
        double shortSide = Math.Min(imageWidth, imageHeight);

        var pad = Padding / 100.0 * longSide;
        var cw = imageWidth + 2 * pad;
        var ch = imageHeight + 2 * pad;
        if (RatioValue(Ratio) is { } r)
        {
            if (cw / ch < r) cw = ch * r;
            else ch = cw / r;
        }

        var scale = Math.Min(1, maxSide / Math.Max(cw, ch));
        var width = Math.Max(1, (int)Math.Round(cw * scale));
        var height = Math.Max(1, (int)Math.Round(ch * scale));
        var iw = imageWidth * scale;
        var ih = imageHeight * scale;
        var blur = Shadow / 100.0 * 0.06 * longSide * scale;
        return new BackgroundLayout(width, height, (width - iw) / 2, (height - ih) / 2, iw, ih,
            Corners / 100.0 * shortSide * scale, blur, blur * 0.4);
    }
}
