using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using OrbitWheel.Core;
using OrbitWheel.Windows;

namespace OrbitWheel.App;

/// <summary>
/// The topmost, non-activating window that shows the wheel under the cursor during a drag and
/// receives the OLE file drop (PRD: Drag-and-drop approach, steps 2 to 5).
/// </summary>
public sealed class OverlayWindow : Window
{
    private const int MaxSectors = 8;
    private readonly WheelView _wheel = new();
    private readonly OrbitMoon _moon = new();
    private int _thumbnailRequest;
    private readonly DispatcherTimer _dwell = new() { Interval = TimeSpan.FromMilliseconds(550) };
    private readonly DispatcherTimer _hideAfterRelease = new() { Interval = TimeSpan.FromMilliseconds(350) };
    private IntPtr _hwnd;

    private WheelKind _kind;
    private string[]? _files;
    private IReadOnlyList<FileIdentity> _identities = [];
    private bool _noFilePayload;
    private int _page;
    private ActionDescriptor? _presetPageFor;
    private int _dwellIndex = -1;
    private ScreenPoint _anchor;

    public OverlayWindow()
    {
        WindowStyle = WindowStyle.None;
        AllowsTransparency = true;
        Background = System.Windows.Media.Brushes.Transparent;
        ResizeMode = ResizeMode.NoResize;
        ShowInTaskbar = false;
        ShowActivated = false;
        Topmost = true;
        SizeToContent = SizeToContent.WidthAndHeight;
        var layers = new Grid();
        layers.Children.Add(_wheel);
        layers.Children.Add(_moon);
        Content = layers;
        Title = "Orbit Wheel";

        _wheel.DragEnter += OnDragEnter;
        _wheel.DragOver += OnDragOver;
        _wheel.DragLeave += (_, _) => _wheel.Hovered = -1;
        _wheel.Drop += OnDrop;
        _dwell.Tick += OnDwell;
        _hideAfterRelease.Tick += (_, _) =>
        {
            _hideAfterRelease.Stop();
            if (IsVisible) Dismiss(showNoFileNotice: _noFilePayload);
        };

        SourceInitialized += (_, _) =>
        {
            _hwnd = new WindowInteropHelper(this).Handle;
            Interop.MakeNonActivating(_hwnd);
        };
    }

    /// <summary>Raised when a file is dropped on a runnable sector.</summary>
    public event Action<ActionDescriptor, string[], Preset?, ScreenPoint>? ActionDropped;

    /// <summary>Raised when the drag ended over the wheel without a usable file path.</summary>
    public event Action<ScreenPoint>? NoFileShared;

    public bool IsShowing => IsVisible;

    public void ShowAt(ScreenPoint point, WheelKind kind)
    {
        _hideAfterRelease.Stop();
        _anchor = point;
        _kind = kind;
        _files = null;
        _identities = [];
        _noFilePayload = false;
        _page = 0;
        _presetPageFor = null;
        _wheel.HubImage = null;
        _thumbnailRequest++;
        Rebuild();

        var helper = new WindowInteropHelper(this);
        helper.EnsureHandle();
        Interop.SetWindowPos(helper.Handle, Interop.HWND_TOPMOST, point.X, point.Y, 0, 0, Interop.SWP_NOSIZE | Interop.SWP_NOACTIVATE);

        // Glass: move to the final spot, then read the screen there before the wheel covers it.
        Center();
        _wheel.Glass = UseGlass ? Glass.CaptureBehind(helper.Handle, Theme.IsDarkMode()) : null;

        PlayReveal(from: 0, milliseconds: 380);
        if (Animate)
        {
            _moon.Visibility = Visibility.Visible;
            _moon.BeginAnimation(OrbitMoon.AngleProperty, new DoubleAnimation(0, 360, TimeSpan.FromSeconds(5)) { RepeatBehavior = RepeatBehavior.Forever });
        }
        else
        {
            _moon.BeginAnimation(OrbitMoon.AngleProperty, null);
            _moon.Visibility = Visibility.Collapsed;
        }

        Show();
        Center();
        Dispatcher.BeginInvoke(DispatcherPriority.Loaded, Center);
    }

    /// <summary>
    /// Renders the wheel for files to a PNG without showing anything on screen (design review:
    /// --snapshot-wheel). <paramref name="reveal"/> freezes the opening animation at that point.
    /// </summary>
    public async Task SnapshotAsync(string pngPath, WheelKind kind, string[] files, int hovered, double reveal, double moonAngle, BitmapSource? backdrop = null)
    {
        _kind = kind;
        _page = 0;
        _presetPageFor = null;
        _noFilePayload = false;
        _files = files.Length > 0 ? files : null;
        _identities = files.Select(AppServices.IdentifyForUi).ToList();
        Rebuild();
        _wheel.Hovered = hovered;
        _wheel.Reveal = reveal;
        if (AppServices.Current.Settings.HubPreview && files.Length == 1 && _identities[0].IsTrusted)
        {
            _wheel.HubImage = await ShellThumbnail.GetAsync(_identities[0].Path, 160, TimeSpan.FromSeconds(5));
        }

        // A test background stands in for the screen: cropped to the wheel and turned into glass.
        BitmapSource? behind = null;
        if (backdrop is not null)
        {
            var side = Math.Min(backdrop.PixelWidth, backdrop.PixelHeight);
            behind = new CroppedBitmap(backdrop, new Int32Rect((backdrop.PixelWidth - side) / 2, (backdrop.PixelHeight - side) / 2, side, side));
            _wheel.Glass = AppServices.Current.Settings.Glass ? Glass.From(behind, Theme.IsDarkMode()) : null;
        }

        _moon.Angle = moonAngle;
        var root = (FrameworkElement)Content;
        root.Measure(new Size(WheelView.Size, WheelView.Size));
        root.Arrange(new Rect(0, 0, WheelView.Size, WheelView.Size));
        root.UpdateLayout();

        // Render at 2x on the theme's own background so the PNG shows what the eye would see.
        var bitmap = new RenderTargetBitmap((int)WheelView.Size * 2, (int)WheelView.Size * 2, 192, 192, PixelFormats.Pbgra32);
        var background = new DrawingVisual();
        using (var dc = background.RenderOpen())
        {
            var square = new Rect(0, 0, WheelView.Size, WheelView.Size);
            if (behind is not null) dc.DrawImage(behind, square);
            else dc.DrawRectangle(_wheel.Theme.IsDark ? new SolidColorBrush(Color.FromRgb(0x20, 0x20, 0x20)) : new SolidColorBrush(Color.FromRgb(0xE8, 0xE8, 0xE8)), null, square);
        }

        // Render the wheel itself at 1:1 (a VisualBrush would stretch it to its drawn bounds).
        bitmap.Render(background);
        bitmap.Render(root);
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(bitmap));
        await using var file = File.Create(pngPath);
        encoder.Save(file);
    }

    /// <summary>Shows the wheel for files without a drag (design review and screenshots: --preview-wheel).</summary>
    public void ShowPreview(ScreenPoint point, WheelKind kind, string[] files, int hovered)
    {
        ShowAt(point, kind);
        _files = files;
        _identities = files.Select(AppServices.IdentifyForUi).ToList();
        LoadThumbnail();
        Rebuild();
        _wheel.Hovered = hovered;
    }

    public void CycleWheel()
    {
        _kind = _kind.Next();
        _page = 0;
        _presetPageFor = null;
        Rebuild();
        PlayReveal(from: 0.15, milliseconds: 300);
    }

    /// <summary>Glass is on in Settings, and Windows isn't in high contrast or with transparency effects off.</summary>
    private static bool UseGlass => AppServices.Current.Settings.Glass && !SystemParameters.HighContrast && TransparencyEffectsOn();

    private static bool TransparencyEffectsOn()
    {
        using var key = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize");
        return key?.GetValue("EnableTransparency") is not int v || v != 0;
    }

    /// <summary>Animations are on in Settings and in Windows (Settings > Accessibility > Visual effects).</summary>
    private static bool Animate => AppServices.Current.Settings.Animations && SystemParameters.ClientAreaAnimation;

    /// <summary>Sectors fly out of the hub. Without animations the wheel simply appears.</summary>
    private void PlayReveal(double from, int milliseconds)
    {
        if (!Animate)
        {
            _wheel.BeginAnimation(WheelView.RevealProperty, null);
            _wheel.Reveal = 1;
            return;
        }

        _wheel.BeginAnimation(WheelView.RevealProperty, new DoubleAnimation(from, 1, TimeSpan.FromMilliseconds(milliseconds)));
    }

    /// <summary>Loads the Explorer thumbnail of a single dragged file into the hub, if it arrives quickly.</summary>
    private async void LoadThumbnail()
    {
        var request = ++_thumbnailRequest;
        _wheel.HubImage = null;
        if (!AppServices.Current.Settings.HubPreview || _files is not { Length: 1 } || _identities is not [{ IsTrusted: true } id]) return;

        var image = await ShellThumbnail.GetAsync(id.Path, 160, TimeSpan.FromMilliseconds(400));
        if (request == _thumbnailRequest && IsVisible) _wheel.HubImage = image;
    }

    /// <summary>The mouse button went up: hide shortly unless a drop arrives first.</summary>
    public void OnDragReleased() => _hideAfterRelease.Start();

    public void Dismiss(bool showNoFileNotice = false)
    {
        _dwell.Stop();
        _hideAfterRelease.Stop();
        _moon.BeginAnimation(OrbitMoon.AngleProperty, null);
        _thumbnailRequest++;
        _wheel.HubImage = null;
        _wheel.Glass = null;
        Hide();
        if (showNoFileNotice) NoFileShared?.Invoke(_anchor);
        _files = null;
        _identities = [];
        _noFilePayload = false;
    }

    private void Center()
    {
        if (_hwnd == IntPtr.Zero || !Interop.GetWindowRect(_hwnd, out var r)) return;
        var width = r.Right - r.Left;
        var height = r.Bottom - r.Top;
        var area = MonitorHelper.ForPoint(_anchor);
        var pos = MonitorHelper.ClampCentered(_anchor, width, height, area);
        Interop.SetWindowPos(_hwnd, Interop.HWND_TOPMOST, pos.X, pos.Y, 0, 0, Interop.SWP_NOSIZE | Interop.SWP_NOACTIVATE);
    }

    private void OnDragEnter(object sender, DragEventArgs e)
    {
        if (_files is null && !_noFilePayload)
        {
            if (e.Data.GetDataPresent(DataFormats.FileDrop) && e.Data.GetData(DataFormats.FileDrop) is string[] { Length: > 0 } paths)
            {
                _files = paths;
                _identities = paths.Select(AppServices.IdentifyForUi).ToList();
                LoadThumbnail();
            }
            else
            {
                _noFilePayload = true;
            }

            Rebuild();
        }

        OnDragOver(sender, e);
    }

    private void OnDragOver(object sender, DragEventArgs e)
    {
        var index = _wheel.HitTestSector(e.GetPosition(_wheel));
        _wheel.Hovered = index >= 0 ? index : -1;
        var item = _wheel.HoveredItem;

        if (item is not null && item.Kind is WheelItemKind.More or WheelItemKind.Back ||
            item?.Kind == WheelItemKind.Action && item.Action!.Presets.Length > 1)
        {
            if (_dwellIndex != index)
            {
                _dwellIndex = index;
                _dwell.Stop();
                _dwell.Start();
            }
        }
        else
        {
            _dwellIndex = -1;
            _dwell.Stop();
        }

        // Copy, never Move: the source app must never delete its file because of a drop here.
        e.Effects = item?.IsRunnable == true && _files is not null ? DragDropEffects.Copy : DragDropEffects.None;
        e.Handled = true;
    }

    private void OnDwell(object? sender, EventArgs e)
    {
        _dwell.Stop();
        var item = _wheel.HoveredItem;
        if (item is null) return;

        switch (item.Kind)
        {
            case WheelItemKind.More:
                _page++;
                Rebuild();
                break;
            case WheelItemKind.Back when _presetPageFor is not null:
                _presetPageFor = null;
                Rebuild();
                break;
            case WheelItemKind.Back:
                _page = Math.Max(0, _page - 1);
                Rebuild();
                break;
            case WheelItemKind.Action when item.Action!.Presets.Length > 1:
                // Hovering an action with options opens its presets (FR-028).
                _presetPageFor = item.Action;
                Rebuild();
                break;
        }

        _dwellIndex = -1;
    }

    private void OnDrop(object sender, DragEventArgs e)
    {
        _hideAfterRelease.Stop();
        var item = _wheel.HoveredItem ?? (_wheel.HitTestSector(e.GetPosition(_wheel)) is var i and >= 0 && i < _wheel.Items.Count ? _wheel.Items[i] : null);
        var files = _files;
        e.Handled = true;

        if (item is { IsRunnable: true } && files is not null)
        {
            e.Effects = DragDropEffects.Copy;
            Dismiss();
            ActionDropped?.Invoke(item.Action!, files, item.Preset, _anchor);
        }
        else
        {
            e.Effects = DragDropEffects.None;
            Dismiss(showNoFileNotice: files is null);
        }
    }

    private void Rebuild()
    {
        var services = AppServices.Current;
        var kindName = _kind.DisplayName();

        // The wheel takes the color of the dragged files' type when they all share one.
        var categories = _identities.Select(i => i.Category).Distinct().ToList();
        FileCategory? category = categories is [var only] && only != FileCategory.Unknown ? only : null;
        _wheel.Theme = Theme.For(category, _kind, services.Settings.ColorByFileType);
        _moon.Color = _wheel.Theme.AccentColor;
        _moon.InvalidateVisual();
        _wheel.WheelPosition = ((int)_kind, WheelKindExtensions.WheelCount);

        if (_noFilePayload)
        {
            _wheel.Items = [];
            _wheel.SetHub(kindName, "This app didn't share a file", "Release to cancel");
            return;
        }

        if (_files is null)
        {
            _wheel.Items = [];
            _wheel.SetHub(kindName, "Move onto the wheel", "Tap: next wheel");
            return;
        }

        var subtitle = _files.Length == 1 ? Path.GetFileName(_files[0]) : $"{_files.Length} files";

        if (_presetPageFor is not null)
        {
            var presetItems = new List<WheelItem> { new(WheelItemKind.Back, "Back", "") };
            presetItems.AddRange(_presetPageFor.Presets.Take(MaxSectors - 1)
                .Select(p => new WheelItem(WheelItemKind.Preset, p.Label, _presetPageFor.Glyph, _presetPageFor, p, _presetPageFor.Label)));
            _wheel.Items = presetItems;
            _wheel.SetHub(_presetPageFor.Label, subtitle, "Drop on an option");
            return;
        }

        var result = services.Catalog.Resolve(_identities, _kind, services.Settings.HiddenActions);
        var settings = services.Settings;
        var all = result.Actions.Select(a =>
        {
            string? tag = null;
            if (a.Presets.Length > 0)
            {
                var last = settings.LastPreset.GetValueOrDefault(a.Id);
                tag = (a.Presets.FirstOrDefault(p => p.Id == last && !p.NeedsInput) ?? a.Presets[0]).Label;
            }

            return new WheelItem(WheelItemKind.Action, a.Label, a.Glyph, a, null, tag);
        }).ToList();

        var items = Paginate(all, _page);
        _wheel.Items = items;

        var hint = result.Notice switch
        {
            CatalogNotice.UntrustedFiles => "Contents don't match the file type",
            CatalogNotice.MixedCategories when _kind != WheelKind.Actions => "Mixed file types",
            _ when items.Count == 0 => "Nothing here: tap for next wheel",
            _ => "",
        };
        _wheel.SetHub(kindName, subtitle, hint);
    }

    /// <summary>Up to 8 sectors: 7 actions plus More, and Back on later pages.</summary>
    private static List<WheelItem> Paginate(List<WheelItem> all, int page)
    {
        if (all.Count <= MaxSectors) return all;

        var pages = new List<List<WheelItem>>();
        var index = 0;
        while (index < all.Count)
        {
            var current = new List<WheelItem>();
            if (pages.Count > 0) current.Add(new(WheelItemKind.Back, "Back", ""));
            var room = MaxSectors - current.Count;
            var remaining = all.Count - index;
            if (remaining > room) room--; // leave space for More
            current.AddRange(all.Skip(index).Take(room));
            index += room;
            if (index < all.Count) current.Add(new(WheelItemKind.More, "More", ""));
            pages.Add(current);
        }

        return pages[Math.Clamp(page, 0, pages.Count - 1)];
    }
}
