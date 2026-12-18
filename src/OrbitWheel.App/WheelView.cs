using System.Globalization;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Media;
using OrbitWheel.Core;

namespace OrbitWheel.App;

public enum WheelItemKind
{
    Action,
    Preset,
    More,
    Back,
}

/// <summary>One sector of the wheel.</summary>
public sealed record WheelItem(WheelItemKind Kind, string Label, string Glyph, ActionDescriptor? Action = null, Preset? Preset = null, string? Tag = null)
{
    public bool IsRunnable => Kind is WheelItemKind.Action or WheelItemKind.Preset;
}

/// <summary>
/// Draws the radial wheel: up to 8 sectors around a hub (PRD: Wheel layout). Only drawn pixels are
/// hit-testable, so a drop on the transparent area outside the ring falls through to the app below.
/// <para>
/// Look and feel: sectors fly out from the hub when the wheel opens or changes (<see cref="Reveal"/>),
/// the hub can show the file's thumbnail, and dots under the hub show which wheel is open.
/// </para>
/// </summary>
public sealed class WheelView : FrameworkElement
{
    /// <summary>0 = collapsed into the hub, 1 = fully open. Animated by the overlay.</summary>
    public static readonly DependencyProperty RevealProperty = DependencyProperty.Register(
        nameof(Reveal), typeof(double), typeof(WheelView), new FrameworkPropertyMetadata(1.0, FrameworkPropertyMetadataOptions.AffectsRender));

    public double Reveal
    {
        get => (double)GetValue(RevealProperty);
        set => SetValue(RevealProperty, value);
    }

    /// <summary>The file's thumbnail, drawn inside the hub behind a dark scrim.</summary>
    public ImageSource? HubImage
    {
        get => _hubImage;
        set
        {
            _hubImage = value;
            InvalidateVisual();
        }
    }

    /// <summary>Which wheel is open (0-based) and how many there are, drawn as dots under the hub text.</summary>
    public (int Index, int Count) WheelPosition
    {
        get => _wheelPosition;
        set
        {
            _wheelPosition = value;
            InvalidateVisual();
        }
    }

    /// <summary>Frosted glass made from what is behind the wheel; null draws the solid wheel.</summary>
    public GlassMaterial? Glass
    {
        get => _glass;
        set
        {
            _glass = value;
            InvalidateVisual();
        }
    }

    private ImageSource? _hubImage;
    private GlassMaterial? _glass;
    private (int Index, int Count) _wheelPosition = (0, 0);

    public const double Size = 320;
    public const double OuterRadius = 150;
    private const double InnerRadius = 58;
    public const double HubRadius = 54;

    private static readonly Typeface LabelFace = new(new FontFamily("Segoe UI Variable Text, Segoe UI"), FontStyles.Normal, FontWeights.SemiBold, FontStretches.Normal);
    private static readonly Typeface TagFace = new(new FontFamily("Segoe UI Variable Text, Segoe UI"), FontStyles.Normal, FontWeights.Normal, FontStretches.Normal);
    private static readonly Typeface GlyphFace = new(new FontFamily("Segoe Fluent Icons, Segoe MDL2 Assets"), FontStyles.Normal, FontWeights.Normal, FontStretches.Normal);

    private IReadOnlyList<WheelItem> _items = [];
    private int _hovered = -1;
    private string _hubTitle = "";
    private string _hubSubtitle = "";
    private string _hubHint = "";

    public WheelView()
    {
        Width = Size;
        Height = Size;
        AllowDrop = true;
        AutomationProperties.SetName(this, "Orbit Wheel");
    }

    public Theme Theme { get; set; } = Theme.Current();

    public IReadOnlyList<WheelItem> Items
    {
        get => _items;
        set
        {
            _items = value;
            _hovered = -1;
            InvalidateVisual();
        }
    }

    public int Hovered
    {
        get => _hovered;
        set
        {
            if (_hovered == value) return;
            _hovered = value;
            var item = HoveredItem;
            AutomationProperties.SetName(this, item is null ? "Orbit Wheel" : $"Orbit Wheel, {item.Label}");
            InvalidateVisual();
        }
    }

    public WheelItem? HoveredItem => _hovered >= 0 && _hovered < _items.Count ? _items[_hovered] : null;

    public void SetHub(string title, string subtitle, string hint)
    {
        _hubTitle = title;
        _hubSubtitle = subtitle;
        _hubHint = hint;
        InvalidateVisual();
    }

    /// <summary>Returns the sector index at a point, -1 for the hub, or -2 outside the ring.</summary>
    public int HitTestSector(Point p)
    {
        var c = Size / 2;
        var dx = p.X - c;
        var dy = p.Y - c;
        var r = Math.Sqrt(dx * dx + dy * dy);
        if (r < InnerRadius) return -1;
        if (r > OuterRadius || _items.Count == 0) return -2;

        var n = _items.Count;
        var step = 360.0 / n;
        // Angle measured clockwise from the top; sector 0 is centered at the top.
        var angle = (Math.Atan2(dy, dx) * 180 / Math.PI + 90 + step / 2 + 720) % 360;
        return Math.Min(n - 1, (int)(angle / step));
    }

    protected override void OnRender(DrawingContext dc)
    {
        var c = new Point(Size / 2, Size / 2);
        var t = Theme;
        var dpi = VisualTreeHelper.GetDpi(this).PixelsPerDip;
        var n = _items.Count;
        var glass = t.IsHighContrast ? null : _glass;
        var text = glass?.Text ?? t.Text;
        var quiet = glass?.TextQuiet ?? t.TextQuiet;
        var whole = new Rect(0, 0, Size, Size);

        var reveal = Math.Clamp(Reveal, 0, 1);
        if (n > 0)
        {
            var step = 360.0 / n;
            // Sectors leave the hub one after another, overshoot a little and settle (back-ease).
            var stagger = n > 1 ? 0.35 / (n - 1) : 0;
            for (var i = 0; i < n; i++)
            {
                var local = Math.Clamp((reveal - i * stagger) / 0.65, 0, 1);
                if (local <= 0) continue;
                var grow = BackEaseOut(local);
                var pushed = 0;
                dc.PushOpacity(Math.Min(1, local * 1.6)); pushed++;

                Transform? motion = null;
                if (local < 1)
                {
                    var scale = 0.55 + 0.45 * grow;
                    motion = new TransformGroup { Children = { new ScaleTransform(scale, scale, c.X, c.Y), new RotateTransform(-24 * (1 - grow), c.X, c.Y) } };
                }

                var start = -90 - step / 2 + i * step;
                var hovered = i == _hovered;
                var item = _items[i];
                var accent = hovered && item.Kind != WheelItemKind.Back && item.Kind != WheelItemKind.More;
                var sector = Sector(c, InnerRadius, OuterRadius, start, start + step);

                if (glass is not null)
                {
                    // The background stays still while the glass sector moves over it.
                    var clip = sector;
                    if (motion is not null)
                    {
                        clip = sector.Clone();
                        clip.Transform = motion;
                    }

                    dc.PushClip(clip);
                    dc.DrawImage(glass.Backdrop, whole);
                    dc.Pop();
                }

                if (motion is not null)
                {
                    dc.PushTransform(motion); pushed++;
                }

                if (glass is null)
                {
                    var fill = accent ? t.SurfaceHover : hovered ? t.Divider : t.Surface;
                    dc.DrawGeometry(fill, new Pen(t.Divider, 1), sector);
                }
                else
                {
                    dc.DrawGeometry(accent ? t.SurfaceHover : glass.Tint, null, sector);
                    if (!accent)
                    {
                        if (hovered) dc.DrawGeometry(glass.Dark ? HoverLiftDark : HoverLiftLight, null, sector);
                        dc.DrawGeometry(Sheen, null, sector);
                    }

                    dc.DrawGeometry(null, glass.Dark ? SeparatorDark : SeparatorLight, sector);
                    DrawRim(dc, c, InnerRadius, OuterRadius, start, start + step);
                }

                var mid = (start + step / 2) * Math.PI / 180;
                var labelRadius = (InnerRadius + OuterRadius) / 2 + 4;
                var center = new Point(c.X + Math.Cos(mid) * labelRadius, c.Y + Math.Sin(mid) * labelRadius);
                var ink = hovered && item.IsRunnable ? t.TextOnAccent : text;
                var maxWidth = Math.Min(96, 2 * Math.PI * labelRadius / n - 8);

                var glyph = new FormattedText(item.Glyph, CultureInfo.CurrentUICulture, FlowDirection.LeftToRight, GlyphFace, 18, ink, dpi);
                var label = new FormattedText(item.Label, CultureInfo.CurrentUICulture, FlowDirection.LeftToRight, LabelFace, 12, ink, dpi)
                {
                    MaxTextWidth = maxWidth,
                    MaxLineCount = 1,
                    Trimming = TextTrimming.CharacterEllipsis,
                    TextAlignment = TextAlignment.Center,
                };
                FormattedText? tag = item.Tag is null ? null : new FormattedText(item.Tag, CultureInfo.CurrentUICulture, FlowDirection.LeftToRight, TagFace, 10.5, hovered && item.IsRunnable ? t.TextOnAccent : quiet, dpi)
                {
                    MaxTextWidth = maxWidth,
                    MaxLineCount = 1,
                    Trimming = TextTrimming.CharacterEllipsis,
                    TextAlignment = TextAlignment.Center,
                };

                var total = glyph.Height + 2 + label.Height + (tag?.Height ?? 0);
                var y = center.Y - total / 2;
                dc.DrawText(glyph, new Point(center.X - glyph.Width / 2, y));
                y += glyph.Height + 2;
                dc.DrawText(label, new Point(center.X - maxWidth / 2, y));
                if (tag is not null)
                {
                    dc.DrawText(tag, new Point(center.X - maxWidth / 2, y + label.Height));
                }

                for (var k = 0; k < pushed; k++) dc.Pop();
            }
        }

        // Hub: always drawn so the drag lands on the wheel as soon as it appears.
        var hubScale = 0.85 + 0.15 * BackEaseOut(Math.Clamp(reveal / 0.5, 0, 1));
        if (glass is not null)
        {
            // The hub and the gap around it are one piece of glass, so no bare background shows between.
            var disc = InnerRadius * hubScale;
            dc.PushClip(new EllipseGeometry(c, disc, disc));
            dc.DrawImage(glass.Backdrop, whole);
            dc.DrawEllipse(glass.Tint, null, c, disc, disc);
            dc.Pop();
        }

        dc.PushTransform(new ScaleTransform(hubScale, hubScale, c.X, c.Y));
        if (glass is null)
        {
            dc.DrawEllipse(t.Hub, new Pen(t.Divider, 1), c, HubRadius, HubRadius);
        }
        else
        {
            dc.DrawEllipse(glass.HubTint, null, c, HubRadius, HubRadius);
            dc.DrawEllipse(Sheen, null, c, HubRadius, HubRadius);
            dc.DrawEllipse(null, glass.Dark ? EdgeDark : EdgeLight, c, HubRadius + 0.5, HubRadius + 0.5);
            dc.DrawEllipse(null, RimTop, c, HubRadius - 0.75, HubRadius - 0.75);
        }

        // The file's thumbnail fills the hub under a scrim, so white text stays readable on any picture.
        var onImage = _hubImage is not null && !t.IsHighContrast;
        if (onImage)
        {
            var hub = new EllipseGeometry(c, HubRadius - 1, HubRadius - 1);
            dc.PushClip(hub);
            var img = _hubImage!;
            var fill = Math.Max(HubRadius * 2 / img.Width, HubRadius * 2 / img.Height);
            var w = img.Width * fill;
            var h = img.Height * fill;
            dc.DrawImage(img, new Rect(c.X - w / 2, c.Y - h / 2, w, h));
            dc.DrawEllipse(ScrimBrush, null, c, HubRadius, HubRadius);
            dc.Pop();
            dc.DrawEllipse(null, new Pen(new SolidColorBrush(t.AccentColor), 2), c, HubRadius - 1, HubRadius - 1);
        }

        var hubText = onImage ? Brushes.White : text;
        var hubQuiet = onImage ? QuietOnImage : quiet;
        var hovering = HoveredItem;
        var hubLines = new[]
        {
            (hovering?.Label ?? _hubTitle, 13.0, LabelFace, hubText),
            (hovering is null ? _hubSubtitle : (hovering.Action?.FidelityNote ?? _hubSubtitle), 10.5, TagFace, hubQuiet),
            (hovering is null ? _hubHint : "", 10.0, TagFace, hubQuiet),
        };

        var texts = hubLines
            .Where(l => !string.IsNullOrEmpty(l.Item1))
            .Select(l => new FormattedText(l.Item1, CultureInfo.CurrentUICulture, FlowDirection.LeftToRight, l.Item3, l.Item2, l.Item4, dpi)
            {
                MaxTextWidth = HubRadius * 2 - 14,
                MaxLineCount = 2,
                Trimming = TextTrimming.CharacterEllipsis,
                TextAlignment = TextAlignment.Center,
            })
            .ToList();
        var height = texts.Sum(f => f.Height);
        var ty = c.Y - height / 2 - (_wheelPosition.Count > 1 ? 4 : 0);
        foreach (var f in texts)
        {
            dc.DrawText(f, new Point(c.X - (HubRadius * 2 - 14) / 2, ty));
            ty += f.Height;
        }

        // Which wheel is open: one dot per wheel, the current one filled with the accent.
        if (_wheelPosition.Count > 1)
        {
            const double gap = 9;
            var x0 = c.X - gap * (_wheelPosition.Count - 1) / 2;
            var dotY = c.Y + HubRadius - 11;
            for (var k = 0; k < _wheelPosition.Count; k++)
            {
                var current = k == _wheelPosition.Index;
                var brush = current ? (onImage ? Brushes.White : new SolidColorBrush(t.AccentColor))
                          : onImage ? QuietOnImage
                          : glass is not null ? (glass.Dark ? DotDark : DotLight)
                          : t.Divider;
                dc.DrawEllipse(brush, null, new Point(x0 + k * gap, dotY), current ? 3 : 2.2, current ? 3 : 2.2);
            }
        }

        dc.Pop();
    }

    // ---- Glass details: light comes from the top left. ----

    /// <summary>A soft highlight across the upper left of the glass.</summary>
    private static readonly Brush Sheen = Frozen(new LinearGradientBrush(
        [new GradientStop(Color.FromArgb(0x30, 0xFF, 0xFF, 0xFF), 0), new GradientStop(Color.FromArgb(0x0C, 0xFF, 0xFF, 0xFF), 0.45), new GradientStop(Color.FromArgb(0x00, 0xFF, 0xFF, 0xFF), 0.7)],
        new Point(0, 0), new Point(Size, Size)) { MappingMode = BrushMappingMode.Absolute });

    /// <summary>The bright edge of the glass, strongest at the top.</summary>
    private static readonly Pen RimTop = FrozenPen(new LinearGradientBrush(
        [new GradientStop(Color.FromArgb(0xB0, 0xFF, 0xFF, 0xFF), 0), new GradientStop(Color.FromArgb(0x30, 0xFF, 0xFF, 0xFF), 0.5), new GradientStop(Color.FromArgb(0x50, 0xFF, 0xFF, 0xFF), 1)],
        new Point(0, Size / 2 - OuterRadius), new Point(0, Size / 2 + OuterRadius)) { MappingMode = BrushMappingMode.Absolute }, 1.5);

    /// <summary>The inner edge catches light at the bottom, like the inside of a lens.</summary>
    private static readonly Pen RimInner = FrozenPen(new LinearGradientBrush(
        [new GradientStop(Color.FromArgb(0x18, 0xFF, 0xFF, 0xFF), 0), new GradientStop(Color.FromArgb(0x70, 0xFF, 0xFF, 0xFF), 1)],
        new Point(0, Size / 2 - InnerRadius), new Point(0, Size / 2 + InnerRadius)) { MappingMode = BrushMappingMode.Absolute }, 1);

    /// <summary>A hairline just outside the glass, so it stands apart from light backgrounds.</summary>
    private static readonly Pen EdgeDark = FrozenPen(new SolidColorBrush(Color.FromArgb(0x66, 0, 0, 0)), 1);
    private static readonly Pen EdgeLight = FrozenPen(new SolidColorBrush(Color.FromArgb(0x2E, 0, 0, 0)), 1);
    private static readonly Pen SeparatorDark = FrozenPen(new SolidColorBrush(Color.FromArgb(0x26, 0xFF, 0xFF, 0xFF)), 1);
    private static readonly Pen SeparatorLight = FrozenPen(new SolidColorBrush(Color.FromArgb(0x1C, 0, 0, 0)), 1);
    private static readonly Brush HoverLiftDark = Frozen(new SolidColorBrush(Color.FromArgb(0x24, 0xFF, 0xFF, 0xFF)));
    private static readonly Brush HoverLiftLight = Frozen(new SolidColorBrush(Color.FromArgb(0x14, 0, 0, 0)));
    private static readonly Brush DotDark = Frozen(new SolidColorBrush(Color.FromArgb(0x80, 0xFF, 0xFF, 0xFF)));
    private static readonly Brush DotLight = Frozen(new SolidColorBrush(Color.FromArgb(0x70, 0, 0, 0)));

    private void DrawRim(DrawingContext dc, Point c, double r1, double r2, double startDeg, double endDeg)
    {
        var edge = _glass is { Dark: true } ? EdgeDark : EdgeLight;
        dc.DrawGeometry(null, edge, Arc(c, r2 + 0.5, startDeg, endDeg));
        dc.DrawGeometry(null, RimTop, Arc(c, r2 - 0.75, startDeg, endDeg));
        dc.DrawGeometry(null, RimInner, Arc(c, r1 + 0.5, startDeg, endDeg));
    }

    private static Geometry Arc(Point c, double r, double startDeg, double endDeg)
    {
        if (endDeg - startDeg >= 359.9) return new EllipseGeometry(c, r, r);
        static Point P(Point c, double r, double deg) =>
            new(c.X + r * Math.Cos(deg * Math.PI / 180), c.Y + r * Math.Sin(deg * Math.PI / 180));
        var g = new StreamGeometry();
        using (var ctx = g.Open())
        {
            ctx.BeginFigure(P(c, r, startDeg), isFilled: false, isClosed: false);
            ctx.ArcTo(P(c, r, endDeg), new Size(r, r), 0, endDeg - startDeg > 180, SweepDirection.Clockwise, true, false);
        }

        g.Freeze();
        return g;
    }

    private static Pen FrozenPen(Brush brush, double thickness)
    {
        brush.Freeze();
        var pen = new Pen(brush, thickness);
        pen.Freeze();
        return pen;
    }

    private static readonly Brush ScrimBrush = Frozen(new RadialGradientBrush(Color.FromArgb(0x99, 0, 0, 0), Color.FromArgb(0xC8, 0, 0, 0)));
    private static readonly Brush QuietOnImage = Frozen(new SolidColorBrush(Color.FromRgb(0xE6, 0xE6, 0xE6)));

    private static Brush Frozen(Brush b)
    {
        b.Freeze();
        return b;
    }

    /// <summary>Ease-out with a small overshoot, as if the sectors are flung out of the hub.</summary>
    private static double BackEaseOut(double t)
    {
        const double s = 1.4;
        t -= 1;
        return t * t * ((s + 1) * t + s) + 1;
    }

    private static Geometry Sector(Point c, double r1, double r2, double startDeg, double endDeg)
    {
        static Point P(Point c, double r, double deg) =>
            new(c.X + r * Math.Cos(deg * Math.PI / 180), c.Y + r * Math.Sin(deg * Math.PI / 180));

        var large = endDeg - startDeg > 180;
        if (endDeg - startDeg >= 359.9)
        {
            // A single item: a full ring.
            var ring = new GeometryGroup { FillRule = FillRule.EvenOdd };
            ring.Children.Add(new EllipseGeometry(c, r2, r2));
            ring.Children.Add(new EllipseGeometry(c, r1, r1));
            ring.Freeze();
            return ring;
        }

        var g = new StreamGeometry();
        using (var ctx = g.Open())
        {
            ctx.BeginFigure(P(c, r1, startDeg), isFilled: true, isClosed: true);
            ctx.LineTo(P(c, r2, startDeg), true, false);
            ctx.ArcTo(P(c, r2, endDeg), new Size(r2, r2), 0, large, SweepDirection.Clockwise, true, false);
            ctx.LineTo(P(c, r1, endDeg), true, false);
            ctx.ArcTo(P(c, r1, startDeg), new Size(r1, r1), 0, large, SweepDirection.Counterclockwise, true, false);
        }

        g.Freeze();
        return g;
    }
}
