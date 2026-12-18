using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using Microsoft.Win32;
using OrbitWheel.Core;

namespace OrbitWheel.App;

/// <summary>
/// Keyboard-accessible action list (FR-023) and drop window (FR-020): the same catalog as the wheel,
/// with type-to-filter. Files arrive from the context menu, Send to, the hotkey, a drop, or Browse.
/// </summary>
public sealed class ActionListWindow : Window
{
    private sealed record Entry(ActionDescriptor Action, Preset? Preset, string Text)
    {
        public override string ToString() => Text;
    }

    private readonly AppServices _services;
    private readonly ActionRunner _runner;
    private readonly string _entryPoint;
    private readonly TextBlock _header = new() { FontSize = 15, FontWeight = FontWeights.SemiBold, TextTrimming = TextTrimming.CharacterEllipsis };
    private readonly TextBlock _notice = new() { TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 4, 0, 0) };
    private readonly TextBox _filter = new() { Padding = new Thickness(6, 4, 6, 4), Margin = new Thickness(0, 10, 0, 8) };
    private readonly ListBox _list = new();
    private readonly Border _dropZone;
    private List<Entry> _entries = [];
    private string[] _files = [];

    public ActionListWindow(AppServices services, ActionRunner runner, string entryPoint)
    {
        _services = services;
        _runner = runner;
        _entryPoint = entryPoint;
        Title = "Orbit Wheel";
        Width = 460;
        Height = 560;
        MinWidth = 360;
        MinHeight = 380;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        AllowDrop = true;
        Icon = Imaging.TrayImageSource();
        OrbitStyle.Apply(this);

        var browse = new Button { Content = "Choose files…", Padding = new Thickness(10, 3, 10, 3), HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 8, 0, 0) };
        browse.Click += (_, _) => Browse();

        var key = services.Settings.TriggerKey;
        var press = services.Settings.TriggerMode == TriggerMode.Tap ? "tap" : "hold";
        var empty = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(8) };
        empty.Children.Add(new TextBlock
        {
            Text = "Drop files here",
            FontSize = 18,
            FontWeight = FontWeights.SemiBold,
            HorizontalAlignment = HorizontalAlignment.Center,
        });
        empty.Children.Add(new TextBlock
        {
            Text = "or use Choose files. Their actions appear in a list you can use with the keyboard.",
            TextWrapping = TextWrapping.Wrap,
            TextAlignment = TextAlignment.Center,
            Tag = "quiet",
            Margin = new Thickness(0, 4, 0, 0),
        });
        empty.Children.Add(new Separator { Margin = new Thickness(24, 18, 24, 14) });
        empty.Children.Add(new TextBlock
        {
            Text = "To open the wheel",
            FontWeight = FontWeights.SemiBold,
            HorizontalAlignment = HorizontalAlignment.Center,
        });
        empty.Children.Add(new TextBlock
        {
            Text = $"Start dragging a file in File Explorer or on the desktop, and {press} {key} while you drag. "
                + "The wheel opens under the pointer. Release the file on an action.",
            TextWrapping = TextWrapping.Wrap,
            TextAlignment = TextAlignment.Center,
            Margin = new Thickness(0, 4, 0, 0),
        });
        empty.Children.Add(new TextBlock
        {
            Text = "Orbit Wheel keeps running in the tray (by the clock) after you close this window.",
            TextWrapping = TextWrapping.Wrap,
            TextAlignment = TextAlignment.Center,
            Tag = "quiet",
            Margin = new Thickness(0, 10, 0, 0),
        });

        foreach (var quiet in empty.Children.OfType<TextBlock>().Where(t => Equals(t.Tag, "quiet")))
        {
            quiet.Foreground = SystemColors.GrayTextBrush;
            OrbitStyle.Use(quiet, TextBlock.ForegroundProperty, "Orbit.TextQuiet");
        }

        _dropZone = new Border
        {
            BorderThickness = new Thickness(1.5),
            BorderBrush = SystemColors.GrayTextBrush,
            CornerRadius = new CornerRadius(8),
            Padding = new Thickness(16),
            Child = empty,
        };
        OrbitStyle.Use(_dropZone, Border.BorderBrushProperty, "Orbit.Border");
        OrbitStyle.Use(_dropZone, Border.BackgroundProperty, "Orbit.Surface");

        System.Windows.Automation.AutomationProperties.SetName(_filter, "Filter actions");
        System.Windows.Automation.AutomationProperties.SetName(_list, "Actions");
        _filter.TextChanged += (_, _) => ApplyFilter();
        _filter.PreviewKeyDown += OnFilterKey;
        _list.MouseDoubleClick += (_, _) => RunSelected();
        _list.KeyDown += (_, e) =>
        {
            if (e.Key == Key.Enter) RunSelected();
        };

        var top = new StackPanel();
        top.Children.Add(_header);
        top.Children.Add(_notice);
        top.Children.Add(browse);
        top.Children.Add(_filter);

        var grid = new Grid { Margin = new Thickness(16) };
        grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        grid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        Grid.SetRow(top, 0);
        Grid.SetRow(_list, 1);
        Grid.SetRow(_dropZone, 1);
        grid.Children.Add(top);
        grid.Children.Add(_list);
        grid.Children.Add(_dropZone);
        Content = grid;

        PreviewKeyDown += (_, e) =>
        {
            if (e.Key == Key.Escape) Close();
        };
        DragOver += (_, e) =>
        {
            e.Effects = e.Data.GetDataPresent(DataFormats.FileDrop) ? DragDropEffects.Copy : DragDropEffects.None;
            e.Handled = true;
        };
        Drop += (_, e) =>
        {
            if (e.Data.GetData(DataFormats.FileDrop) is string[] { Length: > 0 } paths) SetFiles(paths);
        };
        Loaded += (_, _) =>
        {
            Activate();
            _filter.Focus();
        };

        SetFiles([]);
    }

    public void SetFiles(IReadOnlyList<string> files)
    {
        _files = files.Where(f => File.Exists(f) || Directory.Exists(f)).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
        var hasFiles = _files.Length > 0;
        _dropZone.Visibility = hasFiles ? Visibility.Collapsed : Visibility.Visible;
        _list.Visibility = hasFiles ? Visibility.Visible : Visibility.Collapsed;
        _filter.Visibility = hasFiles ? Visibility.Visible : Visibility.Collapsed;
        _header.Text = !hasFiles ? "Orbit Wheel is running" : _files.Length == 1 ? Path.GetFileName(_files[0].TrimEnd('\\')) : $"{_files.Length} files";

        var identities = _files.Select(AppServices.IdentifyForUi).ToList();
        var result = _services.Catalog.ResolveAll(identities, _services.Settings.HiddenActions);
        _notice.Text = hasFiles ? result.Notice switch
        {
            CatalogNotice.UntrustedFiles => "A file's contents don't match its extension, or it is a cloud file that is not downloaded, so only file actions are shown.",
            CatalogNotice.MixedCategories => "These files are different types, so only actions that work for all of them are shown.",
            _ => "",
        } : "";
        _notice.Visibility = string.IsNullOrEmpty(_notice.Text) ? Visibility.Collapsed : Visibility.Visible;

        _entries = [];
        foreach (var action in result.Actions)
        {
            var group = action.Wheel switch
            {
                WheelKind.Conversion => $"Convert to {action.Label}",
                WheelKind.FileTools => action.Label,
                _ => action.Label,
            };

            if (action.Presets.Length == 0)
            {
                _entries.Add(new(action, null, group));
            }
            else
            {
                foreach (var p in action.Presets) _entries.Add(new(action, p, $"{group} · {p.Label}"));
            }
        }

        ApplyFilter();
        Activate();
        _filter.Focus();
    }

    private void ApplyFilter()
    {
        var q = _filter.Text.Trim();
        _list.ItemsSource = string.IsNullOrEmpty(q)
            ? _entries
            : _entries.Where(e => e.Text.Contains(q, StringComparison.CurrentCultureIgnoreCase)).ToList();
        if (_list.Items.Count > 0) _list.SelectedIndex = 0;
    }

    private void OnFilterKey(object sender, KeyEventArgs e)
    {
        switch (e.Key)
        {
            case Key.Down:
                _list.SelectedIndex = Math.Min(_list.Items.Count - 1, _list.SelectedIndex + 1);
                _list.ScrollIntoView(_list.SelectedItem);
                e.Handled = true;
                break;
            case Key.Up:
                _list.SelectedIndex = Math.Max(0, _list.SelectedIndex - 1);
                _list.ScrollIntoView(_list.SelectedItem);
                e.Handled = true;
                break;
            case Key.Enter:
                RunSelected();
                e.Handled = true;
                break;
        }
    }

    private void RunSelected()
    {
        if (_list.SelectedItem is not Entry entry || _files.Length == 0) return;
        Close();
        _runner.Run(entry.Action, _files, entry.Preset, null, _entryPoint);
    }

    private void Browse()
    {
        var dialog = new OpenFileDialog { Multiselect = true, Title = "Choose files for Orbit Wheel" };
        if (dialog.ShowDialog(this) == true) SetFiles(dialog.FileNames);
    }
}
