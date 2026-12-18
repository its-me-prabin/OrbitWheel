using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using OrbitWheel.Core;
using OrbitWheel.Infrastructure;

namespace OrbitWheel.App;

/// <summary>
/// Background: choose a backdrop, padding, corner rounding, shadow and shape, with a live preview.
/// The preview uses the same composer as the saved result, on a smaller copy of the picture.
/// </summary>
public sealed class BackgroundEditorWindow : Window
{
    private const double ViewWidth = 600;
    private const double ViewHeight = 460;

    private readonly Action<BackgroundSpec> _apply;
    private readonly Image _preview = new() { Stretch = Stretch.Uniform, MaxWidth = ViewWidth - 40, MaxHeight = ViewHeight - 40 };
    private readonly TextBlock _status = new() { Foreground = Brushes.Gray, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, Text = "Loading…" };
    private readonly ListBox _swatches = new() { BorderThickness = new Thickness(0), Background = Brushes.Transparent };
    private readonly Slider _padding = MakeSlider(BackgroundSpec.MaxPadding);
    private readonly Slider _corners = MakeSlider(BackgroundSpec.MaxCorners);
    private readonly Slider _shadow = MakeSlider(BackgroundSpec.MaxShadow);
    private readonly TextBlock _paddingLabel = new();
    private readonly TextBlock _cornersLabel = new();
    private readonly TextBlock _shadowLabel = new();
    private readonly List<ToggleButton> _ratioButtons = [];
    private readonly Button _saveButton;

    private BitmapSource? _picture;
    private BackgroundSpec _spec;
    private bool _composeQueued;
    private bool _loading = true;

    private BackgroundEditorWindow(string path, int fileCount, BackgroundSpec start, Action<BackgroundSpec> apply)
    {
        _apply = apply;
        _spec = start;
        Title = fileCount > 1 ? $"Background - {fileCount} pictures" : $"Background - {System.IO.Path.GetFileName(path)}";
        SizeToContent = SizeToContent.WidthAndHeight;
        ResizeMode = ResizeMode.NoResize;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        Topmost = true;
        OrbitStyle.Apply(this, () => Theme.For(FileCategory.Image, WheelKind.Create, AppServices.Current.Settings.ColorByFileType));
        UseLayoutRounding = true;

        var stage = new Border
        {
            Width = ViewWidth,
            Height = ViewHeight,
            Background = BackgroundComposer.Checkerboard(10),
            Child = new Grid { Children = { _status, _preview } },
        };

        // Swatches.
        var panel = new FrameworkElementFactory(typeof(WrapPanel));
        panel.SetValue(WrapPanel.WidthProperty, 236.0);
        _swatches.ItemsPanel = new ItemsPanelTemplate(panel);
        ScrollViewer.SetHorizontalScrollBarVisibility(_swatches, ScrollBarVisibility.Disabled);
        AutomationProperties.SetName(_swatches, "Background");
        _swatches.SelectionChanged += (_, _) =>
        {
            if (_swatches.SelectedItem is ListBoxItem { Tag: string id }) Update(_spec with { Background = id });
        };
        BuildSwatches(null);

        _padding.Value = _spec.Padding;
        _corners.Value = _spec.Corners;
        _shadow.Value = _spec.Shadow;
        _padding.ValueChanged += (_, e) => Update(_spec with { Padding = (int)e.NewValue });
        _corners.ValueChanged += (_, e) => Update(_spec with { Corners = (int)e.NewValue });
        _shadow.ValueChanged += (_, e) => Update(_spec with { Shadow = (int)e.NewValue });
        AutomationProperties.SetName(_padding, "Padding");
        AutomationProperties.SetName(_corners, "Corners");
        AutomationProperties.SetName(_shadow, "Shadow");

        var ratios = new WrapPanel();
        foreach (var ratio in BackgroundSpec.Ratios)
        {
            var b = new ToggleButton { Content = ratio == "auto" ? "Auto" : ratio, Tag = ratio, Padding = new Thickness(8, 3, 8, 3), Margin = new Thickness(0, 0, 6, 6), MinWidth = 40 };
            b.Click += (_, _) => Update(_spec with { Ratio = (string)b.Tag });
            _ratioButtons.Add(b);
            ratios.Children.Add(b);
        }

        var reset = new Button { Content = "Reset", Padding = new Thickness(14, 4, 14, 4) };
        reset.Click += (_, _) => SetControls(BackgroundSpec.Default);
        var cancel = new Button { Content = "Cancel", Padding = new Thickness(14, 4, 14, 4), Margin = new Thickness(8, 0, 0, 0) };
        cancel.Click += (_, _) => Close();
        PreviewKeyDown += (_, e) =>
        {
            if (e.Key == System.Windows.Input.Key.Escape) Close();
        };
        _saveButton = new Button { Content = fileCount > 1 ? $"Save {fileCount}" : "Save", Padding = new Thickness(18, 4, 18, 4), Margin = new Thickness(8, 0, 0, 0), IsDefault = true, IsEnabled = false };
        _saveButton.Click += (_, _) =>
        {
            var spec = _spec;
            Close();
            _apply(spec);
        };

        var side = new StackPanel
        {
            Width = 252,
            Margin = new Thickness(16, 12, 16, 12),
            Children =
            {
                Heading("Background"),
                _swatches,
                Row(_paddingLabel, _padding),
                Row(_cornersLabel, _corners),
                Row(_shadowLabel, _shadow),
                Heading("Shape"),
                ratios,
            },
        };
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(16, 0, 16, 14), Children = { reset, cancel, _saveButton } };
        var right = new DockPanel { Children = { Docked(buttons, Dock.Bottom), side } };

        Content = new DockPanel { Children = { Docked(stage, Dock.Left), right } };
        UpdateLabels();
        SelectRatioButton();
    }

    /// <summary>Opens the editor; <paramref name="apply"/> runs with the chosen settings if the user saves.</summary>
    public static void Open(string path, int fileCount, BackgroundSpec start, Action<BackgroundSpec> apply)
    {
        var window = new BackgroundEditorWindow(path, fileCount, start, apply);
        window.Show();
        window.Activate();
        _ = window.LoadAsync(path);
    }

    /// <summary>Design review (--snapshot-editor): draws the loaded editor to a PNG without showing it.</summary>
    internal static async Task SnapshotAsync(string path, string pngPath)
    {
        var window = new BackgroundEditorWindow(path, 1, BackgroundSpec.Parse("bg=ocean;pad=10;r=4;sh=60;ar=auto"), _ => { });
        await window.LoadAsync(path);
        
        await window.Dispatcher.InvokeAsync(() => { }, System.Windows.Threading.DispatcherPriority.ApplicationIdle);
        EditorSnapshot.Save((FrameworkElement)window.Content, pngPath, window.Background);
    }

    private async Task LoadAsync(string path)
    {
        try
        {
            var (preview, _, _) = await EditorImage.LoadAsync(path, 900);
            _picture = preview;
            _loading = false;
            _status.Text = "";
            _saveButton.IsEnabled = true;
            BuildSwatches(preview);
            QueueCompose();
        }
        catch (OrbException ex)
        {
            _status.Text = $"{ex.Error.Message} ({ex.Error.CodeText})";
            Log.Warn($"Background preview failed: {ex.Error.CodeText}");
        }
    }

    private void BuildSwatches(BitmapSource? picture)
    {
        _loading = true;
        _swatches.Items.Clear();
        foreach (var style in BackgroundSpec.Styles)
        {
            var swatch = new Border
            {
                Width = 30,
                Height = 30,
                CornerRadius = new CornerRadius(7),
                Background = BackgroundComposer.SwatchBrush(style, picture),
                BorderBrush = new SolidColorBrush(Color.FromArgb(0x30, 0, 0, 0)),
                BorderThickness = new Thickness(1),
            };
            OrbitStyle.Use(swatch, Border.BorderBrushProperty, "Orbit.Scroll");
            var item = new ListBoxItem { Content = swatch, Tag = style.Id, Padding = new Thickness(3), Margin = new Thickness(1), ToolTip = style.Label };
            AutomationProperties.SetName(item, style.Label);
            _swatches.Items.Add(item);
            if (style.Id == _spec.Background) _swatches.SelectedItem = item;
        }

        _loading = _picture is null;
    }

    private void SetControls(BackgroundSpec spec)
    {
        _spec = spec;
        _padding.Value = spec.Padding;
        _corners.Value = spec.Corners;
        _shadow.Value = spec.Shadow;
        _swatches.SelectedItem = _swatches.Items.Cast<ListBoxItem>().FirstOrDefault(i => (string)i.Tag == spec.Background);
        SelectRatioButton();
        UpdateLabels();
        QueueCompose();
    }

    private void Update(BackgroundSpec spec)
    {
        _spec = spec;
        SelectRatioButton();
        UpdateLabels();
        if (!_loading) QueueCompose();
    }

    private void SelectRatioButton()
    {
        foreach (var b in _ratioButtons) b.IsChecked = (string)b.Tag == _spec.Ratio;
    }

    private void UpdateLabels()
    {
        _paddingLabel.Text = $"Padding  {_spec.Padding}%";
        _cornersLabel.Text = $"Corners  {_spec.Corners}%";
        _shadowLabel.Text = _spec.Shadow == 0 ? "Shadow  off" : $"Shadow  {_spec.Shadow}";
    }

    /// <summary>Redraws once the current burst of slider changes has been handled.</summary>
    private void QueueCompose()
    {
        if (_composeQueued || _picture is null) return;
        _composeQueued = true;
        Dispatcher.BeginInvoke(DispatcherPriority.Background, () =>
        {
            _composeQueued = false;
            if (_picture is null) return;
            _preview.Source = BackgroundComposer.Compose(_picture, _spec, maxSide: 1100);
        });
    }

    private static Slider MakeSlider(int max) => new()
    {
        Minimum = 0,
        Maximum = max,
        IsSnapToTickEnabled = true,
        TickFrequency = 1,
        SmallChange = 1,
        LargeChange = Math.Max(1, max / 10),
        Margin = new Thickness(0, 2, 0, 4),
    };

    private static TextBlock Heading(string text) => new() { Text = text, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 8, 0, 6) };

    private static StackPanel Row(TextBlock label, Slider slider)
    {
        label.Margin = new Thickness(0, 8, 0, 0);
        return new StackPanel { Children = { label, slider } };
    }

    private static UIElement Docked(UIElement e, Dock dock)
    {
        DockPanel.SetDock(e, dock);
        return e;
    }
}

/// <summary>Renders an editor's content to a PNG, at 2x, for design review.</summary>
internal static class EditorSnapshot
{
    /// <summary>Any window, at its own size (client area), without showing it.</summary>
    public static void SaveWindow(Window w, string pngPath)
    {
        var width = double.IsNaN(w.Width) ? double.PositiveInfinity : w.Width - 16;
        var height = w.SizeToContent == SizeToContent.Manual && !double.IsNaN(w.Height) ? w.Height - 39 : double.PositiveInfinity;
        Save((FrameworkElement)w.Content, pngPath, w.Background, new Size(width, height));
    }

    public static void Save(FrameworkElement root, string pngPath, Brush? background, Size? available = null)
    {
        var room = available ?? new Size(double.PositiveInfinity, double.PositiveInfinity);
        root.Measure(room);
        var size = new Size(double.IsInfinity(room.Width) ? root.DesiredSize.Width : room.Width, double.IsInfinity(room.Height) ? root.DesiredSize.Height : room.Height);
        root.Arrange(new Rect(size));
        root.UpdateLayout();
        var bitmap = new RenderTargetBitmap((int)Math.Ceiling(size.Width * 2), (int)Math.Ceiling(size.Height * 2), 192, 192, PixelFormats.Pbgra32);
        var back = new DrawingVisual();
        using (var dc = back.RenderOpen()) dc.DrawRectangle(background ?? Brushes.White, null, new Rect(size));
        bitmap.Render(back);
        bitmap.Render(root);
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(bitmap));
        using var file = File.Create(pngPath);
        encoder.Save(file);
    }
}

/// <summary>Loads an upright preview of a picture for the editors, through ImageMagick inside the engine limits.</summary>
internal static class EditorImage
{
    public static async Task<(BitmapSource Preview, int Width, int Height)> LoadAsync(string path, int maxSide)
    {
        var services = AppServices.Current;
        Directory.CreateDirectory(AppPaths.WorkDirectory);
        var temp = Path.Combine(AppPaths.WorkDirectory, $"preview-{Guid.NewGuid():N}.png");
        try
        {
            var limits = new ProcessLimits(services.Settings.EngineMemoryLimitMb * 1024L * 1024L, TimeSpan.FromMinutes(2));
            var magick = new OrbitWheel.Engines.MagickAdapter(services.Engines.Resolve);
            var (width, height) = await magick.RenderPreviewAsync(path, temp, maxSide, limits, CancellationToken.None);

            var bitmap = new BitmapImage();
            bitmap.BeginInit();
            bitmap.CacheOption = BitmapCacheOption.OnLoad;
            bitmap.UriSource = new Uri(temp);
            bitmap.EndInit();
            bitmap.Freeze();
            return (bitmap, width, height);
        }
        finally
        {
            try
            {
                File.Delete(temp);
            }
            catch (IOException)
            {
            }
            catch (UnauthorizedAccessException)
            {
            }
        }
    }
}
