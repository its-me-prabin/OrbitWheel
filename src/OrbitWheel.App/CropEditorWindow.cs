using System.Globalization;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using Path = System.Windows.Shapes.Path;
using OrbitWheel.Core;
using OrbitWheel.Infrastructure;

namespace OrbitWheel.App;

/// <summary>
/// Crop: drag the frame, its edges or its corners, pick a shape, or type the size in pixels.
/// Coordinates are kept in pixels of the full upright picture; the preview is a scaled copy.
/// </summary>
public sealed class CropEditorWindow : Window
{
    private const double MaxViewWidth = 760;
    private const double MaxViewHeight = 500;
    private const double Grip = 9;

    private readonly Action<CropSpec> _apply;
    private readonly Canvas _canvas = new() { ClipToBounds = false, Background = Brushes.Transparent, Focusable = true };
    private readonly Image _image = new() { Stretch = Stretch.Fill };
    private readonly Path _shade = new() { Fill = new SolidColorBrush(Color.FromArgb(0x99, 0, 0, 0)), IsHitTestVisible = false };
    private readonly Rectangle _frame = new() { Stroke = Brushes.White, StrokeThickness = 1.5, IsHitTestVisible = false };
    private readonly Path _thirds = new() { Stroke = new SolidColorBrush(Color.FromArgb(0x80, 0xFF, 0xFF, 0xFF)), StrokeThickness = 0.75, IsHitTestVisible = false };
    private readonly List<Rectangle> _grips = [];
    private readonly TextBox _widthBox = new() { Width = 64, VerticalContentAlignment = VerticalAlignment.Center };
    private readonly TextBox _heightBox = new() { Width = 64, VerticalContentAlignment = VerticalAlignment.Center };
    private readonly TextBlock _status = new() { Foreground = Brushes.White, Margin = new Thickness(0, 8, 0, 0), HorizontalAlignment = HorizontalAlignment.Center };
    private readonly List<ToggleButton> _shapeButtons = [];
    private readonly Button _cropButton;

    private int _fullWidth;
    private int _fullHeight;
    private double _scale = 1;
    private PixelRect _rect;
    private double? _ratio;

    private CropHandle? _dragging;
    private Point _dragStart;
    private PixelRect _rectAtDragStart;

    private CropEditorWindow(string path, Action<CropSpec> apply)
    {
        _apply = apply;
        Title = $"Crop - {System.IO.Path.GetFileName(path)}";
        SizeToContent = SizeToContent.WidthAndHeight;
        ResizeMode = ResizeMode.NoResize;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        Topmost = true;
        OrbitStyle.Apply(this, () => Theme.For(FileCategory.Image, WheelKind.FileTools, AppServices.Current.Settings.ColorByFileType));
        UseLayoutRounding = true;

        _canvas.Children.Add(_image);
        _canvas.Children.Add(_shade);
        _canvas.Children.Add(_thirds);
        _canvas.Children.Add(_frame);
        for (var i = 0; i < 8; i++)
        {
            var grip = new Rectangle { Width = Grip, Height = Grip, Fill = Brushes.White, Stroke = new SolidColorBrush(Color.FromArgb(0x99, 0, 0, 0)), StrokeThickness = 1, IsHitTestVisible = false };
            _grips.Add(grip);
            _canvas.Children.Add(grip);
        }

        AutomationProperties.SetName(_canvas, "Crop frame. Arrow keys move it; Shift with arrow keys resizes it.");
        _canvas.MouseLeftButtonDown += OnMouseDown;
        _canvas.MouseMove += OnMouseMove;
        _canvas.MouseLeftButtonUp += (_, _) => EndDrag();
        _canvas.LostMouseCapture += (_, _) => EndDrag();
        _canvas.KeyDown += OnCanvasKey;

        var stage = new Border
        {
            Background = new SolidColorBrush(Color.FromRgb(0x1E, 0x1E, 0x1E)),
            Padding = new Thickness(18),
            Child = new StackPanel { Children = { _canvas, _status } },
        };
        _status.Text = "Loading…";

        // Shapes.
        var shapes = new WrapPanel { Margin = new Thickness(0, 0, 0, 10) };
        foreach (var (label, ratio) in CropMath.Shapes)
        {
            var b = new ToggleButton { Content = label, Padding = new Thickness(10, 3, 10, 3), Margin = new Thickness(0, 0, 6, 0), Tag = ratio, MinWidth = 44 };
            b.Click += (_, _) => ChooseShape(b);
            _shapeButtons.Add(b);
            shapes.Children.Add(b);
        }

        _shapeButtons[0].IsChecked = true;

        // Size in pixels.
        foreach (var box in new[] { _widthBox, _heightBox })
        {
            box.KeyDown += (_, e) =>
            {
                if (e.Key == Key.Enter)
                {
                    ApplyTypedSize(box);
                    e.Handled = true;
                }
            };
            box.LostKeyboardFocus += (_, _) => ApplyTypedSize(box);
        }

        AutomationProperties.SetName(_widthBox, "Width in pixels");
        AutomationProperties.SetName(_heightBox, "Height in pixels");
        var size = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            VerticalAlignment = VerticalAlignment.Center,
            Children =
            {
                new TextBlock { Text = "W", VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 6, 0) },
                _widthBox,
                new TextBlock { Text = "H", VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(12, 0, 6, 0) },
                _heightBox,
                new TextBlock { Text = "px", VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(6, 0, 0, 0), Foreground = Brushes.Gray },
            },
        };

        var reset = new Button { Content = "Reset", Padding = new Thickness(14, 4, 14, 4) };
        reset.Click += (_, _) =>
        {
            ChooseShape(_shapeButtons[0]);
            SetRect(new PixelRect(0, 0, _fullWidth, _fullHeight));
        };
        var cancel = new Button { Content = "Cancel", Padding = new Thickness(14, 4, 14, 4), Margin = new Thickness(8, 0, 0, 0) };
        cancel.Click += (_, _) => Close();
        PreviewKeyDown += (_, e) =>
        {
            if (e.Key == System.Windows.Input.Key.Escape) Close();
        };
        _cropButton = new Button { Content = "Crop", Padding = new Thickness(18, 4, 18, 4), Margin = new Thickness(8, 0, 0, 0), IsDefault = true, IsEnabled = false };
        _cropButton.Click += (_, _) =>
        {
            var spec = CropSpec.From(_rect, _fullWidth, _fullHeight);
            Close();
            _apply(spec);
        };

        var bar = new DockPanel { LastChildFill = false, Margin = new Thickness(0, 4, 0, 0) };
        DockPanel.SetDock(size, Dock.Left);
        bar.Children.Add(size);
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, Children = { reset, cancel, _cropButton } };
        DockPanel.SetDock(buttons, Dock.Right);
        bar.Children.Add(buttons);

        Content = new DockPanel
        {
            Children =
            {
                Docked(new StackPanel { Margin = new Thickness(16, 12, 16, 14), Children = { shapes, bar } }, Dock.Bottom),
                stage,
            },
        };
    }

    private static UIElement Docked(UIElement e, Dock dock)
    {
        DockPanel.SetDock(e, dock);
        return e;
    }

    /// <summary>Opens the editor for <paramref name="path"/>; <paramref name="apply"/> runs if the user crops.</summary>
    public static void Open(string path, Action<CropSpec> apply)
    {
        var window = new CropEditorWindow(path, apply);
        window._canvas.Width = 360;
        window._canvas.Height = 240;
        window.Show();
        window.Activate();
        _ = window.LoadAsync(path);
    }

    /// <summary>Design review (--snapshot-editor): draws the loaded editor to a PNG without showing it.</summary>
    internal static async Task SnapshotAsync(string path, string pngPath)
    {
        var window = new CropEditorWindow(path, _ => { });
        await window.LoadAsync(path);
        window.ChooseShape(window._shapeButtons[2]);
        window.SetRect(CropMath.Drag(window._rect, CropHandle.NW, window._fullWidth * 0.08, window._fullHeight * 0.08, window._ratio, window._fullWidth, window._fullHeight));
        await window.Dispatcher.InvokeAsync(() => { }, System.Windows.Threading.DispatcherPriority.ApplicationIdle);
        EditorSnapshot.Save((FrameworkElement)window.Content, pngPath, window.Background);
    }

    private async Task LoadAsync(string path)
    {
        try
        {
            var (preview, width, height) = await EditorImage.LoadAsync(path, 1600);
            _fullWidth = width;
            _fullHeight = height;
            _scale = Math.Min(MaxViewWidth / width, MaxViewHeight / height);
            _canvas.Width = Math.Round(width * _scale);
            _canvas.Height = Math.Round(height * _scale);
            _image.Source = preview;
            _image.Width = _canvas.Width;
            _image.Height = _canvas.Height;
            _cropButton.IsEnabled = true;
            SetRect(new PixelRect(0, 0, width, height));
            _canvas.Focus();
        }
        catch (OrbException ex)
        {
            _status.Text = $"{ex.Error.Message} ({ex.Error.CodeText})";
            Log.Warn($"Crop preview failed: {ex.Error.CodeText}");
        }
    }

    private void ChooseShape(ToggleButton chosen)
    {
        foreach (var b in _shapeButtons) b.IsChecked = b == chosen;
        var ratio = (double?)chosen.Tag;
        _ratio = ratio == 0 ? (double)_fullWidth / Math.Max(1, _fullHeight) : ratio;
        if (_ratio is { } r && _fullWidth > 0)
        {
            SetRect(CropMath.Fit(r, _fullWidth, _fullHeight, _rect.CenterX, _rect.CenterY));
        }
    }

    private void ApplyTypedSize(TextBox changed)
    {
        if (_fullWidth == 0) return;
        if (!int.TryParse(changed.Text, NumberStyles.None, CultureInfo.CurrentCulture, out var value) || value < 1)
        {
            UpdateSizeBoxes(force: true);
            return;
        }

        double w = changed == _widthBox ? value : _rect.Width;
        double h = changed == _heightBox ? value : _rect.Height;
        if (_ratio is { } r)
        {
            if (changed == _widthBox) h = w / r;
            else w = h * r;

            // Keep the shape when the typed size doesn't fit.
            var fit = Math.Min(1, Math.Min(_fullWidth / w, _fullHeight / h));
            w *= fit;
            h *= fit;
        }

        SetRect(CropMath.Resize(_rect, w, h, _fullWidth, _fullHeight));
        UpdateSizeBoxes(force: true);
    }

    private void SetRect(PixelRect rect)
    {
        _rect = rect;
        var x = rect.X * _scale;
        var y = rect.Y * _scale;
        var w = rect.Width * _scale;
        var h = rect.Height * _scale;

        Canvas.SetLeft(_frame, x);
        Canvas.SetTop(_frame, y);
        _frame.Width = w;
        _frame.Height = h;

        var shade = new GeometryGroup { FillRule = FillRule.EvenOdd };
        shade.Children.Add(new RectangleGeometry(new Rect(0, 0, _canvas.Width, _canvas.Height)));
        shade.Children.Add(new RectangleGeometry(new Rect(x, y, w, h)));
        _shade.Data = shade;

        var thirds = new GeometryGroup();
        for (var i = 1; i <= 2; i++)
        {
            thirds.Children.Add(new LineGeometry(new Point(x + w * i / 3, y), new Point(x + w * i / 3, y + h)));
            thirds.Children.Add(new LineGeometry(new Point(x, y + h * i / 3), new Point(x + w, y + h * i / 3)));
        }

        _thirds.Data = thirds;

        Point[] points =
        [
            new(x, y), new(x + w / 2, y), new(x + w, y), new(x + w, y + h / 2),
            new(x + w, y + h), new(x + w / 2, y + h), new(x, y + h), new(x, y + h / 2),
        ];
        for (var i = 0; i < 8; i++)
        {
            Canvas.SetLeft(_grips[i], points[i].X - Grip / 2);
            Canvas.SetTop(_grips[i], points[i].Y - Grip / 2);
        }

        var spec = CropSpec.From(rect, Math.Max(1, _fullWidth), Math.Max(1, _fullHeight));
        _status.Text = $"{spec.Width} × {spec.Height} px";
        UpdateSizeBoxes(force: false);
    }

    private void UpdateSizeBoxes(bool force)
    {
        var spec = CropSpec.From(_rect, Math.Max(1, _fullWidth), Math.Max(1, _fullHeight));
        if (force || !_widthBox.IsKeyboardFocused) _widthBox.Text = spec.Width.ToString(CultureInfo.CurrentCulture);
        if (force || !_heightBox.IsKeyboardFocused) _heightBox.Text = spec.Height.ToString(CultureInfo.CurrentCulture);
    }

    /// <summary>Which handle is under a point of the canvas, if any.</summary>
    private CropHandle? HandleAt(Point p)
    {
        var x = _rect.X * _scale;
        var y = _rect.Y * _scale;
        var r = _rect.Right * _scale;
        var b = _rect.Bottom * _scale;
        const double reach = 10;
        bool Near(double a, double v) => Math.Abs(a - v) <= reach;
        var inX = p.X >= x - reach && p.X <= r + reach;
        var inY = p.Y >= y - reach && p.Y <= b + reach;

        if (Near(p.X, x) && Near(p.Y, y)) return CropHandle.NW;
        if (Near(p.X, r) && Near(p.Y, y)) return CropHandle.NE;
        if (Near(p.X, x) && Near(p.Y, b)) return CropHandle.SW;
        if (Near(p.X, r) && Near(p.Y, b)) return CropHandle.SE;
        if (Near(p.Y, y) && inX) return CropHandle.N;
        if (Near(p.Y, b) && inX) return CropHandle.S;
        if (Near(p.X, x) && inY) return CropHandle.W;
        if (Near(p.X, r) && inY) return CropHandle.E;
        if (p.X > x && p.X < r && p.Y > y && p.Y < b) return CropHandle.Move;
        return null;
    }

    private static Cursor CursorFor(CropHandle? h) => h switch
    {
        CropHandle.NW or CropHandle.SE => Cursors.SizeNWSE,
        CropHandle.NE or CropHandle.SW => Cursors.SizeNESW,
        CropHandle.N or CropHandle.S => Cursors.SizeNS,
        CropHandle.E or CropHandle.W => Cursors.SizeWE,
        CropHandle.Move => Cursors.SizeAll,
        _ => Cursors.Arrow,
    };

    private void OnMouseDown(object sender, MouseButtonEventArgs e)
    {
        if (_fullWidth == 0) return;
        _canvas.Focus();
        var p = e.GetPosition(_canvas);
        _dragging = HandleAt(p);
        if (_dragging is null) return;
        _dragStart = p;
        _rectAtDragStart = _rect;
        _canvas.CaptureMouse();
        e.Handled = true;
    }

    private void OnMouseMove(object sender, MouseEventArgs e)
    {
        var p = e.GetPosition(_canvas);
        if (_dragging is not { } handle)
        {
            _canvas.Cursor = CursorFor(HandleAt(p));
            return;
        }

        var dx = (p.X - _dragStart.X) / _scale;
        var dy = (p.Y - _dragStart.Y) / _scale;
        SetRect(CropMath.Drag(_rectAtDragStart, handle, dx, dy, _ratio, _fullWidth, _fullHeight));
    }

    private void EndDrag()
    {
        if (_dragging is null) return;
        _dragging = null;
        if (_canvas.IsMouseCaptured) _canvas.ReleaseMouseCapture();
    }

    /// <summary>Keyboard: arrows move the frame by 1% of the picture; with Shift they resize it from the bottom right.</summary>
    private void OnCanvasKey(object sender, KeyEventArgs e)
    {
        if (_fullWidth == 0) return;
        var step = Math.Max(1, Math.Max(_fullWidth, _fullHeight) / 100.0);
        var (dx, dy) = e.Key switch
        {
            Key.Left => (-step, 0.0),
            Key.Right => (step, 0.0),
            Key.Up => (0.0, -step),
            Key.Down => (0.0, step),
            _ => (0.0, 0.0),
        };
        if (dx == 0 && dy == 0) return;
        var resize = Keyboard.Modifiers.HasFlag(ModifierKeys.Shift);
        SetRect(CropMath.Drag(_rect, resize ? CropHandle.SE : CropHandle.Move, dx, dy, _ratio, _fullWidth, _fullHeight));
        e.Handled = true;
    }
}
