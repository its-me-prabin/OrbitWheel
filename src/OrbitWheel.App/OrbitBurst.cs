using System.Media;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using OrbitWheel.Windows;

namespace OrbitWheel.App;

/// <summary>
/// A short celebration where the file was dropped when a job succeeds: a ring ripples out and a few
/// "satellites" fly off in the file-type colors. Click-through, never activates, gone in 0.7 s.
/// Skipped when animations are off in Settings or in Windows.
/// </summary>
public sealed class OrbitBurst : Window
{
    private const double Box = 220;

    private static readonly Color[] Satellites =
    [
        Color.FromRgb(0x0E, 0x8A, 0x88), Color.FromRgb(0x7A, 0x3F, 0xD1), Color.FromRgb(0xD9, 0x48, 0x0F),
        Color.FromRgb(0x25, 0x63, 0xEB), Color.FromRgb(0xC8, 0x1E, 0x1E), Color.FromRgb(0x15, 0x80, 0x3D),
    ];

    private readonly ScreenPoint _anchor;
    private readonly BurstVisual _visual;

    private OrbitBurst(ScreenPoint anchor, Color accent)
    {
        _anchor = anchor;
        _visual = new BurstVisual(accent);
        WindowStyle = WindowStyle.None;
        AllowsTransparency = true;
        Background = Brushes.Transparent;
        ShowInTaskbar = false;
        ShowActivated = false;
        Topmost = true;
        ResizeMode = ResizeMode.NoResize;
        Width = Box;
        Height = Box;
        IsHitTestVisible = false;
        Content = _visual;
        SourceInitialized += (_, _) => Interop.MakeClickThrough(new WindowInteropHelper(this).Handle);
        Loaded += (_, _) => Place();
    }

    /// <summary>Plays the burst and the success sound, each only if enabled.</summary>
    public static void Celebrate(ScreenPoint anchor, Color accent)
    {
        var settings = AppServices.Current.Settings;
        if (settings.Sounds) Sounds.Success();
        if (!settings.Animations || !SystemParameters.ClientAreaAnimation) return;

        var burst = new OrbitBurst(anchor, accent);
        burst.Show();
        var animation = new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(700)) { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut } };
        animation.Completed += (_, _) => burst.Close();
        burst._visual.BeginAnimation(BurstVisual.ProgressProperty, animation);
    }

    private void Place()
    {
        var hwnd = new WindowInteropHelper(this).Handle;
        if (!Interop.GetWindowRect(hwnd, out var r)) return;
        var w = r.Right - r.Left;
        var h = r.Bottom - r.Top;
        Interop.SetWindowPos(hwnd, Interop.HWND_TOPMOST, _anchor.X - w / 2, _anchor.Y - h / 2, 0, 0, Interop.SWP_NOSIZE | Interop.SWP_NOACTIVATE);
    }

    private sealed class BurstVisual(Color accent) : FrameworkElement
    {
        public static readonly DependencyProperty ProgressProperty = DependencyProperty.Register(
            "Progress", typeof(double), typeof(BurstVisual), new FrameworkPropertyMetadata(0.0, FrameworkPropertyMetadataOptions.AffectsRender));

        protected override void OnRender(DrawingContext dc)
        {
            var t = (double)GetValue(ProgressProperty);
            var c = new Point(Box / 2, Box / 2);
            var fade = (byte)(255 * (1 - t));

            // Ripple ring.
            var ring = new SolidColorBrush(Color.FromArgb((byte)(fade * 0.8), accent.R, accent.G, accent.B));
            dc.DrawEllipse(null, new Pen(ring, 3 * (1 - t) + 1), c, 12 + 80 * t, 12 + 80 * t);

            // Satellites fly outward on a slight spiral, shrinking as they go.
            for (var i = 0; i < 10; i++)
            {
                var color = Satellites[i % Satellites.Length];
                var angle = (i * 36 + 50 * t) * Math.PI / 180;
                var distance = 18 + 88 * t * (0.75 + 0.25 * ((i * 7) % 4) / 3.0);
                var p = new Point(c.X + distance * Math.Cos(angle), c.Y + distance * Math.Sin(angle));
                var size = 4.5 * (1 - t) + 1;
                dc.DrawEllipse(new SolidColorBrush(Color.FromArgb(fade, color.R, color.G, color.B)), null, p, size, size);
            }

            // A check mark that pops in and fades.
            if (t < 0.85)
            {
                var pop = Math.Min(1, t * 4);
                var check = new Pen(new SolidColorBrush(Color.FromArgb(fade, accent.R, accent.G, accent.B)), 3.2) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round, LineJoin = PenLineJoin.Round };
                dc.PushTransform(new ScaleTransform(pop, pop, c.X, c.Y));
                dc.DrawGeometry(null, check, Geometry.Parse($"M {c.X - 9},{c.Y} L {c.X - 3},{c.Y + 6} L {c.X + 10},{c.Y - 7}"));
                dc.Pop();
            }
        }
    }
}

/// <summary>Optional result sounds (Settings > Wheel > Sounds), using sounds that ship with Windows.</summary>
internal static class Sounds
{
    private static readonly string SuccessWav = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "Media", "Windows Notify System Generic.wav");

    public static void Success()
    {
        try
        {
            if (File.Exists(SuccessWav)) new SoundPlayer(SuccessWav).Play();
            else SystemSounds.Asterisk.Play();
        }
        catch (Exception ex) when (ex is InvalidOperationException or IOException or TimeoutException)
        {
        }
    }

    public static void Failure()
    {
        if (AppServices.Current.Settings.Sounds) SystemSounds.Hand.Play();
    }
}
