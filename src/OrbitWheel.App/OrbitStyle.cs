using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using Microsoft.Win32;
using OrbitWheel.Core;

namespace OrbitWheel.App;

/// <summary>
/// Gives every window the wheel's look (Themes/Orbit.xaml): its light or dark colors, its accent, rounded
/// controls and a matching title bar. Follows Windows when light/dark mode changes. In high contrast the
/// theme is left out so Windows' own accessible colors apply.
/// </summary>
public static partial class OrbitStyle
{
    private static readonly FontFamily UiFont = new("Segoe UI Variable Text, Segoe UI");
    private static ResourceDictionary? _styles;

    /// <summary>The theme's colors for one mode, matching the wheel (see <see cref="Theme"/>).</summary>
    private sealed record Palette(
        Color Window, Color Surface, Color Control, Color ControlHover, Color Border, Color Input,
        Color Text, Color TextQuiet, Color Scroll, Color Overlay, Color Warning);

    private static readonly Palette Dark = new(
        C(0x1C, 0x1C, 0x1E), C(0x26, 0x26, 0x28), C(0x2F, 0x2F, 0x33), C(0x3A, 0x3A, 0x3F), C(0x44, 0x44, 0x48), C(0x23, 0x23, 0x26),
        C(0xF3, 0xF3, 0xF3), C(0xB8, 0xB8, 0xB8), C(0x5A, 0x5A, 0x60), C(0xFF, 0xFF, 0xFF), C(0xFF, 0xB4, 0x54));

    private static readonly Palette Light = new(
        C(0xF3, 0xF3, 0xF5), C(0xFF, 0xFF, 0xFF), C(0xFF, 0xFF, 0xFF), C(0xEE, 0xEE, 0xF1), C(0xD6, 0xD6, 0xD9), C(0xFF, 0xFF, 0xFF),
        C(0x1A, 0x1A, 0x1A), C(0x5C, 0x5C, 0x5C), C(0xB5, 0xB5, 0xBB), C(0x00, 0x00, 0x00), C(0x9A, 0x46, 0x00));

    public static bool Enabled => _styles is not null && !SystemParameters.HighContrast;

    /// <summary>Loads the theme for the whole app and keeps it in step with Windows' light or dark mode.</summary>
    public static void Install(Application app)
    {
        if (SystemParameters.HighContrast) return;
        _styles = new ResourceDictionary { Source = new Uri("pack://application:,,,/OrbitWheel;component/Themes/Orbit.xaml", UriKind.Absolute) };
        app.Resources.MergedDictionaries.Add(_styles);
        Refresh(app);
        SystemEvents.UserPreferenceChanged += (_, e) =>
        {
            if (e.Category is UserPreferenceCategory.General or UserPreferenceCategory.Color or UserPreferenceCategory.VisualStyle)
            {
                app.Dispatcher.BeginInvoke(() => Refresh(app));
            }
        };
    }

    /// <summary>The app-wide accent: the Create wheel's colors, or the Windows accent when file-type colors are off.</summary>
    public static Theme AppTheme() =>
        Theme.For(null, WheelKind.Create, AppServices.Current?.Settings.ColorByFileType ?? true);

    /// <summary>Re-reads light/dark and the accent, then updates open windows' title bars.</summary>
    public static void Refresh(Application app)
    {
        if (_styles is null) return;
        var dark = Theme.IsDarkMode();
        SetColors(app.Resources, dark ? Dark : Light);
        SetAccent(app.Resources, AppTheme());
        foreach (Window w in app.Windows)
        {
            if (w.Tag is not StyledTag tag) continue;
            if (tag.Accent is not null) SetAccent(w.Resources, tag.Accent());
            TitleBar(w);
        }
    }

    private sealed record StyledTag(Func<Theme>? Accent);

    /// <summary>
    /// Styles a window like the wheel. <paramref name="accent"/> gives it the color of the wheel it came
    /// from (the editors); otherwise it uses the app's accent.
    /// </summary>
    public static void Apply(Window w, Func<Theme>? accent = null)
    {
        if (!Enabled) return;
        w.SetResourceReference(Window.BackgroundProperty, "Orbit.Window");
        w.SetResourceReference(Window.ForegroundProperty, "Orbit.Text");
        w.FontFamily = UiFont;
        w.FontSize = 13;
        w.Tag = new StyledTag(accent);
        if (accent is not null) SetAccent(w.Resources, accent());
        w.SourceInitialized += (_, _) => TitleBar(w);
    }

    /// <summary>Sets a brush from the theme on any element (for text drawn outside the standard controls).</summary>
    public static void Use(FrameworkElement e, DependencyProperty property, string key)
    {
        if (Enabled) e.SetResourceReference(property, key);
    }

    private static void SetColors(ResourceDictionary r, Palette p)
    {
        r["Orbit.Window"] = Brush(p.Window);
        r["Orbit.Surface"] = Brush(p.Surface);
        r["Orbit.Control"] = Brush(p.Control);
        r["Orbit.ControlHover"] = Brush(p.ControlHover);
        r["Orbit.Border"] = Brush(p.Border);
        r["Orbit.Input"] = Brush(p.Input);
        r["Orbit.Text"] = Brush(p.Text);
        r["Orbit.TextQuiet"] = Brush(p.TextQuiet);
        r["Orbit.Scroll"] = Brush(p.Scroll);
        r["Orbit.Overlay"] = Brush(p.Overlay);
        r["Orbit.Warning"] = Brush(p.Warning);
    }

    private static void SetAccent(ResourceDictionary r, Theme theme)
    {
        var c = theme.AccentColor;
        r["Orbit.Accent"] = Brush(c);
        r["Orbit.AccentFill"] = theme.SurfaceHover;
        r["Orbit.AccentSoft"] = Brush(Color.FromArgb(0x40, c.R, c.G, c.B));
        r["Orbit.OnAccent"] = Brush(Colors.White);
    }

    /// <summary>A title bar that matches the window: dark in dark mode, colored like the window (Windows 11).</summary>
    private static void TitleBar(Window w)
    {
        var hwnd = new WindowInteropHelper(w).Handle;
        if (hwnd == IntPtr.Zero) return;
        var dark = Theme.IsDarkMode();
        var p = dark ? Dark : Light;
        var on = dark ? 1 : 0;
        DwmSetWindowAttribute(hwnd, DWMWA_USE_IMMERSIVE_DARK_MODE, ref on, sizeof(int));
        var caption = ColorRef(p.Window);
        DwmSetWindowAttribute(hwnd, DWMWA_CAPTION_COLOR, ref caption, sizeof(int));
        var text = ColorRef(p.Text);
        DwmSetWindowAttribute(hwnd, DWMWA_TEXT_COLOR, ref text, sizeof(int));
    }

    private static int ColorRef(Color c) => c.R | (c.G << 8) | (c.B << 16);

    private static SolidColorBrush Brush(Color c)
    {
        var b = new SolidColorBrush(c);
        b.Freeze();
        return b;
    }

    private static Color C(byte r, byte g, byte b) => Color.FromRgb(r, g, b);

    /// <summary>The theme's colors for WinForms (the tray menu).</summary>
    public static (System.Drawing.Color Back, System.Drawing.Color Hover, System.Drawing.Color Border, System.Drawing.Color Text, System.Drawing.Color Quiet) MenuColors()
    {
        var p = Theme.IsDarkMode() ? Dark : Light;
        static System.Drawing.Color D(Color c) => System.Drawing.Color.FromArgb(c.R, c.G, c.B);
        return (D(p.Surface), D(p.ControlHover), D(p.Border), D(p.Text), D(p.TextQuiet));
    }

    private const int DWMWA_USE_IMMERSIVE_DARK_MODE = 20;
    private const int DWMWA_CAPTION_COLOR = 35;
    private const int DWMWA_TEXT_COLOR = 36;

    // Fails harmlessly (returns an error) on Windows versions without these attributes.
    [LibraryImport("dwmapi.dll")]
    private static partial int DwmSetWindowAttribute(IntPtr hwnd, int attribute, ref int value, int size);
}
