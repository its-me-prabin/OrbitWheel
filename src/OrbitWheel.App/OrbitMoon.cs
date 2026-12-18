using System.Windows;
using System.Windows.Media;

namespace OrbitWheel.App;

/// <summary>
/// A small moon that circles the wheel while it is open, with a short fading trail. Drawn on its own
/// layer that ignores the mouse, so it never takes part in the drop.
/// </summary>
public sealed class OrbitMoon : FrameworkElement
{
    public static readonly DependencyProperty AngleProperty = DependencyProperty.Register(
        nameof(Angle), typeof(double), typeof(OrbitMoon), new FrameworkPropertyMetadata(0.0, FrameworkPropertyMetadataOptions.AffectsRender));

    public OrbitMoon()
    {
        Width = WheelView.Size;
        Height = WheelView.Size;
        IsHitTestVisible = false;
    }

    public double Angle
    {
        get => (double)GetValue(AngleProperty);
        set => SetValue(AngleProperty, value);
    }

    public Color Color { get; set; } = Colors.SteelBlue;

    protected override void OnRender(DrawingContext dc)
    {
        var c = WheelView.Size / 2;
        const double radius = WheelView.OuterRadius + 4;
        for (var k = 5; k >= 0; k--)
        {
            // Trail: smaller and fainter dots behind the moon.
            var a = (Angle - k * 4 - 90) * Math.PI / 180;
            var p = new Point(c + radius * Math.Cos(a), c + radius * Math.Sin(a));
            var alpha = (byte)(k == 0 ? 255 : 150 - k * 22);
            var size = k == 0 ? 4.2 : 3.2 - k * 0.35;
            dc.DrawEllipse(new SolidColorBrush(Color.FromArgb(alpha, Color.R, Color.G, Color.B)), null, p, size, size);
        }
    }
}
