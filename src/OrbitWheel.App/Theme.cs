using System.Windows;
using System.Windows.Media;
using Microsoft.Win32;
using OrbitWheel.Core;

namespace OrbitWheel.App;

/// <summary>Wheel and card colors that follow Windows light, dark and high-contrast modes (PRD: Wheel layout, Theme).</summary>
public sealed class Theme
{
    public required Brush Surface { get; init; }
    public required Brush SurfaceHover { get; init; }
    public required Brush Hub { get; init; }
    public required Brush Text { get; init; }
    public required Brush TextQuiet { get; init; }
    public required Brush TextOnAccent { get; init; }
    public required Brush Accent { get; init; }
    public required Brush Divider { get; init; }
    public required Brush Disabled { get; init; }
    public bool IsDark { get; init; }
    public bool IsHighContrast { get; init; }

    /// <summary>The solid color behind <see cref="Accent"/>, for effects that need a Color.</summary>
    public Color AccentColor { get; init; }

    /// <summary>
    /// Theme for a wheel: the accent follows the dragged files' type when <paramref name="category"/> is given,
    /// and the Create wheel gets a warm gradient. High contrast always uses system colors.
    /// </summary>
    public static Theme For(FileCategory? category, WheelKind kind, bool colorByFileType)
    {
        if (SystemParameters.HighContrast) return Current();
        var color = colorByFileType && category is { } c && CategoryColors.TryGetValue(c, out var hex) ? Readable(hex) : SystemAccentColor();
        Brush hover = new SolidColorBrush(color);
        if (kind == WheelKind.Create && colorByFileType)
        {
            hover = new LinearGradientBrush(Readable(Color.FromRgb(0xA3, 0x1A, 0x6E)), Readable(Color.FromRgb(0xD9, 0x5A, 0x16)), 45);
            color = Readable(Color.FromRgb(0xB8, 0x32, 0x4A));
        }

        hover.Freeze();
        return Build(IsDarkMode(), color, hover);
    }

    /// <summary>File type colors (before contrast adjustment).</summary>
    public static readonly IReadOnlyDictionary<FileCategory, Color> CategoryColors = new Dictionary<FileCategory, Color>
    {
        [FileCategory.Image] = Color.FromRgb(0x0E, 0x8A, 0x88),
        [FileCategory.Video] = Color.FromRgb(0x7A, 0x3F, 0xD1),
        [FileCategory.Audio] = Color.FromRgb(0xD9, 0x48, 0x0F),
        [FileCategory.Document] = Color.FromRgb(0x25, 0x63, 0xEB),
        [FileCategory.Spreadsheet] = Color.FromRgb(0x15, 0x80, 0x3D),
        [FileCategory.Presentation] = Color.FromRgb(0xC2, 0x41, 0x0C),
        [FileCategory.Pdf] = Color.FromRgb(0xC8, 0x1E, 0x1E),
        [FileCategory.Archive] = Color.FromRgb(0x47, 0x55, 0x69),
    };

    public static Theme Current()
    {
        if (SystemParameters.HighContrast)
        {
            return new Theme
            {
                Surface = SystemColors.WindowBrush,
                SurfaceHover = SystemColors.HighlightBrush,
                Hub = SystemColors.WindowBrush,
                Text = SystemColors.WindowTextBrush,
                TextQuiet = SystemColors.WindowTextBrush,
                TextOnAccent = SystemColors.HighlightTextBrush,
                Accent = SystemColors.HighlightBrush,
                Divider = SystemColors.WindowTextBrush,
                Disabled = SystemColors.GrayTextBrush,
                IsHighContrast = true,
                AccentColor = SystemColors.HighlightColor,
            };
        }

        var color = SystemAccentColor();
        var brush = new SolidColorBrush(color);
        brush.Freeze();
        return Build(IsDarkMode(), color, brush);
    }

    private static Theme Build(bool dark, Color accentColor, Brush hover)
    {
        var accent = new SolidColorBrush(accentColor);
        accent.Freeze();
        return dark
            ? new Theme
            {
                IsDark = true,
                AccentColor = accentColor,
                Surface = Freeze(Color.FromArgb(0xF2, 0x26, 0x26, 0x28)),
                SurfaceHover = hover,
                Hub = Freeze(Color.FromArgb(0xFA, 0x1C, 0x1C, 0x1E)),
                Text = Freeze(Color.FromRgb(0xF3, 0xF3, 0xF3)),
                TextQuiet = Freeze(Color.FromRgb(0xB8, 0xB8, 0xB8)),
                TextOnAccent = Brushes.White,
                Accent = accent,
                Divider = Freeze(Color.FromRgb(0x44, 0x44, 0x48)),
                Disabled = Freeze(Color.FromRgb(0x80, 0x80, 0x80)),
            }
            : new Theme
            {
                AccentColor = accentColor,
                Surface = Freeze(Color.FromArgb(0xF5, 0xFA, 0xFA, 0xFA)),
                SurfaceHover = hover,
                Hub = Freeze(Color.FromArgb(0xFC, 0xFF, 0xFF, 0xFF)),
                Text = Freeze(Color.FromRgb(0x1A, 0x1A, 0x1A)),
                TextQuiet = Freeze(Color.FromRgb(0x5C, 0x5C, 0x5C)),
                TextOnAccent = Brushes.White,
                Accent = accent,
                Divider = Freeze(Color.FromRgb(0xD6, 0xD6, 0xD6)),
                Disabled = Freeze(Color.FromRgb(0x9A, 0x9A, 0x9A)),
            };
    }

    private static SolidColorBrush Freeze(Color c)
    {
        var b = new SolidColorBrush(c);
        b.Freeze();
        return b;
    }

    /// <summary>Forces light or dark for --snapshot-wheel; null follows Windows.</summary>
    public static bool? ForceDark { get; set; }

    public static bool IsDarkMode()
    {
        if (ForceDark is { } forced) return forced;
        using var key = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize");
        return key?.GetValue("AppsUseLightTheme") is int v && v == 0;
    }

    /// <summary>Windows accent color, darkened if needed so white text on it keeps at least 4.5:1 contrast.</summary>
    private static Color SystemAccentColor()
    {
        var color = Color.FromRgb(0x00, 0x67, 0xC0);
        using var key = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\DWM");
        if (key?.GetValue("AccentColor") is int abgr)
        {
            color = Color.FromRgb((byte)(abgr & 0xFF), (byte)((abgr >> 8) & 0xFF), (byte)((abgr >> 16) & 0xFF));
        }

        return Readable(color);
    }

    /// <summary>Darkens a color until white text on it has at least 4.5:1 contrast (WCAG AA).</summary>
    public static Color Readable(Color color)
    {
        while (ContrastWithWhite(color) < 4.5)
        {
            color = Color.FromRgb((byte)(color.R * 0.9), (byte)(color.G * 0.9), (byte)(color.B * 0.9));
        }

        return color;
    }

    public static double ContrastWithWhite(Color c) => ContrastWithWhiteCore(c);

    private static double ContrastWithWhiteCore(Color c)
    {
        static double Lin(byte v)
        {
            var s = v / 255.0;
            return s <= 0.03928 ? s / 12.92 : Math.Pow((s + 0.055) / 1.055, 2.4);
        }

        var l = 0.2126 * Lin(c.R) + 0.7152 * Lin(c.G) + 0.0722 * Lin(c.B);
        return 1.05 / (l + 0.05);
    }
}
