using System.Windows;
using System.Windows.Controls;
using Microsoft.Win32;
using OrbitWheel.Core;
using OrbitWheel.Infrastructure;
using OrbitWheel.Windows;

namespace OrbitWheel.App;

/// <summary>Settings (PRD: Settings pages): General, Trigger, Wheel, Output, Engines, Privacy, Stats, About.</summary>
public sealed class SettingsWindow : Window
{
    private readonly AppServices _services;
    private readonly App _app;
    private readonly OrbitSettings _s;

    private readonly CheckBox _startAtSignIn = new() { Content = "Start Orbit Wheel when I sign in" };
    private readonly CheckBox _contextMenu = new() { Content = "Add \"Orbit Wheel actions\" to the File Explorer right-click menu" };
    private readonly CheckBox _sendTo = new() { Content = "Add Orbit Wheel to Send to" };
    private readonly ComboBox _parallel = new() { Width = 80, HorizontalAlignment = HorizontalAlignment.Left };
    private readonly TextBox _fallback = new() { Width = 360 };
    private readonly ComboBox _triggerKey = new() { Width = 140, HorizontalAlignment = HorizontalAlignment.Left };
    private readonly ComboBox _triggerMode = new() { Width = 320, HorizontalAlignment = HorizontalAlignment.Left };
    private readonly TextBlock _triggerWarning = new() { TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 6, 0, 0) };
    private readonly List<CheckBox> _wheelActions = [];
    private readonly CheckBox _colorByType = new() { Content = "Color the wheel by file type (images teal, video purple, audio orange…)" };
    private readonly CheckBox _animations = new() { Content = "Animations: sectors fly out, a moon orbits, a burst on success" };
    private readonly CheckBox _hubPreview = new() { Content = "Show the file's thumbnail in the middle of the wheel" };
    private readonly CheckBox _glass = new() { Content = "Glass: the wheel blurs and tints what's behind it" };
    private readonly CheckBox _sounds = new() { Content = "Play a sound when a job finishes" };
    private readonly TextBox _memory = new() { Width = 80 };
    private readonly TextBox _timeLimit = new() { Width = 80 };
    private readonly TextBox _retention = new() { Width = 80 };
    private readonly StackPanel _engines = new();
    private readonly ListBox _stats = new() { Height = 260 };

    public SettingsWindow(AppServices services, App app)
    {
        _services = services;
        _app = app;
        _s = services.Settings;
        Title = "Orbit Wheel settings";
        Width = 640;
        Height = 560;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        Icon = Imaging.TrayImageSource();
        OrbitStyle.Apply(this);
        OrbitStyle.Use(_triggerWarning, TextBlock.ForegroundProperty, "Orbit.Warning");

        var tabs = new TabControl();
        tabs.Items.Add(Tab("General", General()));
        tabs.Items.Add(Tab("Trigger", Trigger()));
        tabs.Items.Add(Tab("Wheel", Wheel()));
        tabs.Items.Add(Tab("Output", Output()));
        tabs.Items.Add(Tab("Engines", EnginesPage()));
        tabs.Items.Add(Tab("Privacy", Privacy()));
        tabs.Items.Add(Tab("Stats", StatsPage()));
        tabs.Items.Add(Tab("About", About()));

        var save = new Button { Content = "Save", IsDefault = true, MinWidth = 90, Margin = new Thickness(0, 0, 8, 0) };
        var cancel = new Button { Content = "Cancel", MinWidth = 90 };
        cancel.Click += (_, _) => Close();
        PreviewKeyDown += (_, e) =>
        {
            if (e.Key == System.Windows.Input.Key.Escape) Close();
        };
        save.Click += (_, _) => Save();
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 10, 0, 0) };
        buttons.Children.Add(save);
        buttons.Children.Add(cancel);

        var dock = new DockPanel { Margin = new Thickness(12) };
        DockPanel.SetDock(buttons, Dock.Bottom);
        dock.Children.Add(buttons);
        dock.Children.Add(tabs);
        Content = dock;
    }

    private static TabItem Tab(string header, UIElement content) =>
        new() { Header = header, Content = new ScrollViewer { Content = content, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Padding = new Thickness(12) } };

    private static TextBlock Label(string text, bool heading = false) => new()
    {
        Text = text,
        TextWrapping = TextWrapping.Wrap,
        Margin = new Thickness(0, heading ? 12 : 8, 0, 4),
        FontWeight = heading ? FontWeights.SemiBold : FontWeights.Normal,
    };

    private UIElement General()
    {
        var p = new StackPanel();
        _startAtSignIn.IsChecked = _s.StartAtSignIn;
        _contextMenu.IsChecked = _s.ContextMenuEnabled;
        _sendTo.IsChecked = _s.SendToEnabled;
        for (var i = 1; i <= 8; i++) _parallel.Items.Add(i);
        _parallel.SelectedItem = _s.MaxParallelJobs;
        p.Children.Add(_startAtSignIn);
        p.Children.Add(Spaced(_contextMenu));
        p.Children.Add(Spaced(_sendTo));
        p.Children.Add(Label("Jobs that run at the same time"));
        p.Children.Add(_parallel);
        p.Children.Add(Label("On Windows 11 the right-click entry appears under \"Show more options\"."));
        var onboarding = new Button { Content = "Show the first-run guide again", HorizontalAlignment = HorizontalAlignment.Left, Padding = new Thickness(10, 3, 10, 3), Margin = new Thickness(0, 12, 0, 0) };
        onboarding.Click += (_, _) => _app.ShowOnboarding();
        p.Children.Add(onboarding);
        return p;
    }

    private UIElement Trigger()
    {
        var p = new StackPanel();
        foreach (var k in Enum.GetValues<TriggerKey>()) _triggerKey.Items.Add(k);
        _triggerKey.SelectedItem = _s.TriggerKey;
        _triggerMode.Items.Add("Tap the key during a drag (recommended)");
        _triggerMode.Items.Add("Hold the key while dragging");
        _triggerMode.SelectedIndex = _s.TriggerMode == TriggerMode.Tap ? 0 : 1;
        _triggerMode.SelectionChanged += (_, _) => UpdateTriggerWarning();
        _triggerKey.SelectionChanged += (_, _) => UpdateTriggerWarning();

        p.Children.Add(Label("Trigger key"));
        p.Children.Add(_triggerKey);
        p.Children.Add(Label("How the key opens the wheel"));
        p.Children.Add(_triggerMode);
        p.Children.Add(_triggerWarning);
        p.Children.Add(Label("Tap once to open the Convert wheel, then again for File tools, Create and Actions. Escape cancels the drag.", heading: false));
        p.Children.Add(Label(_app.HotKeyRegistered
            ? "Keyboard action list: Win+Shift+O"
            : "Keyboard action list: Win+Shift+O is used by another app. Use the tray menu instead."));
        UpdateTriggerWarning();
        return p;
    }

    private void UpdateTriggerWarning()
    {
        var hold = _triggerMode.SelectedIndex == 1;
        var key = (TriggerKey?)_triggerKey.SelectedItem ?? TriggerKey.Shift;
        _triggerWarning.Text = hold && key is TriggerKey.Shift or TriggerKey.Ctrl or TriggerKey.Alt
            ? $"Holding {key} during a File Explorer drag also changes what the drop does (move, copy or shortcut). If you release outside the wheel, Explorer will act on that."
            : "";
    }

    private UIElement Wheel()
    {
        var p = new StackPanel();
        p.Children.Add(Label("Look and feel", heading: true));
        _colorByType.IsChecked = _s.ColorByFileType;
        _animations.IsChecked = _s.Animations;
        _hubPreview.IsChecked = _s.HubPreview;
        _sounds.IsChecked = _s.Sounds;
        _glass.IsChecked = _s.Glass;
        foreach (var cb in new[] { _glass, _colorByType, _animations, _hubPreview, _sounds })
        {
            cb.Margin = new Thickness(0, 2, 0, 2);
            p.Children.Add(cb);
        }

        if (!SystemParameters.ClientAreaAnimation)
        {
            p.Children.Add(Label("Animations are off in Windows (Settings > Accessibility > Visual effects), so the wheel won't animate."));
        }

        p.Children.Add(Label("Actions", heading: true));
        p.Children.Add(Label("Untick actions to hide them from the wheel and the action list."));
        foreach (var group in _services.Catalog.All.GroupBy(a => a.Wheel).OrderBy(g => g.Key))
        {
            p.Children.Add(Label(group.Key.DisplayName(), heading: true));
            foreach (var action in group.DistinctBy(a => a.Id))
            {
                var cats = action.Categories.Length == 0 ? "any file" : string.Join(", ", action.Categories);
                var cb = new CheckBox { Content = $"{action.Label}  ({cats})", Tag = action.Id, IsChecked = !_s.HiddenActions.Contains(action.Id), Margin = new Thickness(0, 2, 0, 2) };
                _wheelActions.Add(cb);
                p.Children.Add(cb);
            }
        }

        return p;
    }

    private UIElement Output()
    {
        var p = new StackPanel();
        p.Children.Add(Label("Results are saved next to the original. If that folder can't be written to, they go here:"));
        _fallback.Text = _s.FallbackFolder;
        var browse = new Button { Content = "Browse…", Margin = new Thickness(8, 0, 0, 0), Padding = new Thickness(10, 2, 10, 2) };
        browse.Click += (_, _) =>
        {
            var dialog = new OpenFolderDialog { InitialDirectory = _fallback.Text };
            if (dialog.ShowDialog(this) == true) _fallback.Text = dialog.FolderName;
        };
        var row = new StackPanel { Orientation = Orientation.Horizontal };
        row.Children.Add(_fallback);
        row.Children.Add(browse);
        p.Children.Add(row);
        p.Children.Add(Label("Naming", heading: true));
        p.Children.Add(Label("Format change: photo.png becomes photo.webp.\nSame format: photo (resized).png.\nIf the name is taken: photo (2).webp. Existing files are never overwritten."));
        p.Children.Add(Label("Engine limits", heading: true));
        p.Children.Add(Row("Memory limit per job (MB)", _memory, _s.EngineMemoryLimitMb));
        p.Children.Add(Row("Time limit per job (minutes)", _timeLimit, _s.EngineTimeLimitMinutes));
        return p;
    }

    private UIElement EnginesPage()
    {
        var p = new StackPanel();
        p.Children.Add(Label("Orbit Wheel looks for each engine in Settings, then in its tools folder, then in a system install. Nothing is downloaded."));
        p.Children.Add(_engines);
        var refresh = new Button { Content = "Check again", HorizontalAlignment = HorizontalAlignment.Left, Padding = new Thickness(10, 3, 10, 3), Margin = new Thickness(0, 10, 0, 0) };
        refresh.Click += (_, _) =>
        {
            _services.Engines.Refresh();
            FillEngines();
        };
        p.Children.Add(refresh);
        var tools = new Button { Content = "Open tools folder", HorizontalAlignment = HorizontalAlignment.Left, Padding = new Thickness(10, 3, 10, 3), Margin = new Thickness(0, 6, 0, 0) };
        tools.Click += (_, _) => ShellActions.OpenFolder(AppPaths.Ensure(AppPaths.ToolsDirectory));
        p.Children.Add(tools);
        FillEngines();
        return p;
    }

    private void FillEngines()
    {
        _engines.Children.Clear();
        foreach (var engine in _services.Engines.Engines.Values.OrderBy(e => e.DisplayName))
        {
            var status = engine.Status switch
            {
                EngineStatus.Ready => "Ready",
                EngineStatus.Missing => "Missing",
                _ => "Disabled",
            };
            var text = new TextBlock
            {
                TextWrapping = TextWrapping.Wrap,
                Text = $"{engine.DisplayName}: {status}. {engine.Reason}{(engine.ExecutablePath is null ? "" : $"\n{engine.ExecutablePath}")}",
            };
            var row = new DockPanel { Margin = new Thickness(0, 6, 0, 6) };
            if (engine.Source != EngineSource.BuiltIn)
            {
                var set = new Button { Content = "Set path…", Padding = new Thickness(8, 2, 8, 2), Margin = new Thickness(8, 0, 0, 0), VerticalAlignment = VerticalAlignment.Top };
                var id = engine.Id;
                set.Click += (_, _) =>
                {
                    var dialog = new OpenFileDialog { Filter = "Programs (*.exe;*.com)|*.exe;*.com", Title = $"Locate {engine.DisplayName}" };
                    if (dialog.ShowDialog(this) != true) return;
                    _s.EnginePaths[id] = dialog.FileName;
                    _services.SaveSettings();
                    _services.Engines.Refresh();
                    FillEngines();
                };
                DockPanel.SetDock(set, Dock.Right);
                row.Children.Add(set);
            }

            row.Children.Add(text);
            _engines.Children.Add(row);
        }
    }

    private UIElement Privacy()
    {
        var p = new StackPanel();
        p.Children.Add(Label("Orbit Wheel works offline. It never uploads files, checks for updates, or sends usage data."));
        p.Children.Add(Label("Diagnostic logs", heading: true));
        p.Children.Add(Label("Logs stay on this PC, are capped at 10 MB a day, and replace file paths with their extension."));
        p.Children.Add(Row("Keep logs for (days)", _retention, _s.LogRetentionDays));
        var open = new Button { Content = "Open logs folder", HorizontalAlignment = HorizontalAlignment.Left, Padding = new Thickness(10, 3, 10, 3), Margin = new Thickness(0, 8, 0, 0) };
        open.Click += (_, _) => ShellActions.OpenFolder(AppPaths.LogDirectory);
        p.Children.Add(open);
        p.Children.Add(Label("Job history", heading: true));
        p.Children.Add(Label("The jobs panel only lists jobs from the current session. Nothing is kept after Orbit Wheel exits."));
        return p;
    }

    private UIElement StatsPage()
    {
        var p = new StackPanel();
        p.Children.Add(Label("Counts only: no file names, paths or contents. Shared only if you export them."));
        FillStats();
        p.Children.Add(_stats);
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 8, 0, 0) };
        var export = new Button { Content = "Export…", Padding = new Thickness(10, 3, 10, 3), Margin = new Thickness(0, 0, 8, 0) };
        export.Click += (_, _) =>
        {
            var dialog = new SaveFileDialog { FileName = "orbit-wheel-stats.json", Filter = "JSON (*.json)|*.json" };
            if (dialog.ShowDialog(this) == true) _services.Stats.Export(dialog.FileName);
        };
        var reset = new Button { Content = "Reset", Padding = new Thickness(10, 3, 10, 3) };
        reset.Click += (_, _) =>
        {
            _services.Stats.Reset();
            FillStats();
        };
        buttons.Children.Add(export);
        buttons.Children.Add(reset);
        p.Children.Add(buttons);
        return p;
    }

    private void FillStats() =>
        _stats.ItemsSource = _services.Stats.Snapshot().Select(kv => $"{kv.Key}: {kv.Value}").ToList();

    private UIElement About()
    {
        var p = new StackPanel();
        var version = typeof(App).Assembly.GetName().Version?.ToString(3) ?? "0.1.0";
        p.Children.Add(Label($"Orbit Wheel {version}", heading: true));
        p.Children.Add(Label("Offline file conversion and desktop action wheel for Windows."));
        p.Children.Add(Label("Released under the MIT License (LICENSE.txt)."));
        p.Children.Add(Label("Third-party engines (ImageMagick, FFmpeg, LibreOffice, Pandoc, QPDF) are separate programs with their own licenses. See licenses\\THIRD-PARTY-NOTICES.md."));
        return p;
    }

    private static UIElement Spaced(UIElement e)
    {
        if (e is FrameworkElement f) f.Margin = new Thickness(0, 6, 0, 0);
        return e;
    }

    private static UIElement Row(string label, TextBox box, int value)
    {
        box.Text = value.ToString();
        var row = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 4, 0, 0) };
        row.Children.Add(new TextBlock { Text = label, Width = 220, VerticalAlignment = VerticalAlignment.Center });
        row.Children.Add(box);
        return row;
    }

    private void Save()
    {
        _s.StartAtSignIn = _startAtSignIn.IsChecked == true;
        _s.ContextMenuEnabled = _contextMenu.IsChecked == true;
        _s.SendToEnabled = _sendTo.IsChecked == true;
        _s.MaxParallelJobs = (int)(_parallel.SelectedItem ?? 2);
        _s.TriggerKey = (TriggerKey)(_triggerKey.SelectedItem ?? TriggerKey.Shift);
        _s.TriggerMode = _triggerMode.SelectedIndex == 1 ? TriggerMode.Hold : TriggerMode.Tap;
        _s.FallbackFolder = _fallback.Text.Trim();
        if (int.TryParse(_memory.Text, out var mem)) _s.EngineMemoryLimitMb = mem;
        if (int.TryParse(_timeLimit.Text, out var minutes)) _s.EngineTimeLimitMinutes = minutes;
        if (int.TryParse(_retention.Text, out var days)) _s.LogRetentionDays = days;

        _s.ColorByFileType = _colorByType.IsChecked == true;
        _s.Animations = _animations.IsChecked == true;
        _s.HubPreview = _hubPreview.IsChecked == true;
        _s.Sounds = _sounds.IsChecked == true;
        _s.Glass = _glass.IsChecked == true;

        _s.HiddenActions.Clear();
        foreach (var cb in _wheelActions)
        {
            if (cb.IsChecked != true) _s.HiddenActions.Add((string)cb.Tag);
        }

        _services.SaveSettings();
        _app.ApplySettings();
        Close();
    }
}
