using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using OrbitWheel.Core;
using OrbitWheel.Engines;
using OrbitWheel.Windows;

namespace OrbitWheel.App;

/// <summary>
/// Small card at the release point (PRD: Feedback and results): progress while jobs run,
/// then "Saved photo.webp" with Open, Show in folder and Copy path. Fades after 4 s on success.
/// </summary>
public sealed class ResultCard : Window
{
    private readonly IReadOnlyList<Job> _jobs;
    private readonly TextBlock _title = new() { FontWeight = FontWeights.SemiBold, TextTrimming = TextTrimming.CharacterEllipsis };
    private readonly TextBlock _detail = new() { TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 2, 0, 0) };
    private readonly ProgressBar _progress = new() { Height = 4, Margin = new Thickness(0, 8, 0, 0), Minimum = 0, Maximum = 1 };
    private readonly StackPanel _buttons = new() { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 10, 0, 0) };
    private readonly DispatcherTimer _closeTimer = new();
    private readonly Theme _theme;
    private readonly ScreenPoint _anchor;
    private bool _finishedOnce;

    public ResultCard(IReadOnlyList<Job> jobs, ScreenPoint anchor)
    {
        _theme = jobs.Count > 0 ? ThemeFor(jobs[0]) : OrbitStyle.AppTheme();
        _jobs = jobs;
        _anchor = anchor;
        WindowStyle = WindowStyle.None;
        AllowsTransparency = true;
        Background = Brushes.Transparent;
        ShowInTaskbar = false;
        ShowActivated = false;
        Topmost = true;
        ResizeMode = ResizeMode.NoResize;
        Width = 340;
        SizeToContent = SizeToContent.Height;

        _title.Foreground = _theme.Text;
        _detail.Foreground = _theme.TextQuiet;
        _progress.Foreground = _theme.Accent;

        var close = new Button { Content = "", FontFamily = new FontFamily("Segoe Fluent Icons, Segoe MDL2 Assets"), Width = 24, Height = 24, Background = Brushes.Transparent, BorderThickness = new Thickness(0), Foreground = _theme.TextQuiet, ToolTip = "Close" };
        close.Click += (_, _) => Close();
        var header = new DockPanel();
        DockPanel.SetDock(close, Dock.Right);
        header.Children.Add(close);
        header.Children.Add(_title);

        var stack = new StackPanel();
        stack.Children.Add(header);
        stack.Children.Add(_detail);
        stack.Children.Add(_progress);
        stack.Children.Add(_buttons);

        Content = new Border
        {
            Background = _theme.Hub,
            BorderBrush = _theme.Divider,
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(8),
            Padding = new Thickness(14, 10, 10, 12),
            Margin = new Thickness(8),
            Child = stack,
            Effect = new System.Windows.Media.Effects.DropShadowEffect { BlurRadius = 12, Opacity = 0.25, ShadowDepth = 2 },
        };

        _closeTimer.Tick += (_, _) =>
        {
            if (IsMouseOver) return;
            _closeTimer.Stop();
            Close();
        };

        foreach (var job in jobs) job.PropertyChanged += OnJobChanged;
        Closed += (_, _) =>
        {
            foreach (var job in jobs) job.PropertyChanged -= OnJobChanged;
        };

        SourceInitialized += (_, _) => Interop.MakeNonActivating(new WindowInteropHelper(this).Handle);
        Loaded += (_, _) => Place();
        Refresh();
    }

    /// <summary>A card that only shows a message, such as "This app didn't share a file".</summary>
    public static void ShowMessage(string title, string detail, ScreenPoint anchor, (string Label, Action Run)? button = null)
    {
        var card = new ResultCard([], anchor);
        card._title.Text = title;
        card._detail.Text = detail;
        card._progress.Visibility = Visibility.Collapsed;
        card._buttons.Children.Clear();
        if (button is { } b) card._buttons.Children.Add(card.MakeButton(b.Label, () => { b.Run(); card.Close(); }));
        card._closeTimer.Interval = TimeSpan.FromSeconds(8);
        card._closeTimer.Start();
        card.Show();
    }

    private void OnJobChanged(object? sender, PropertyChangedEventArgs e) =>
        Dispatcher.BeginInvoke(Refresh);

    private void Refresh()
    {
        if (_jobs.Count == 0) return;

        var done = _jobs.Count(j => j.IsFinished);
        var failed = _jobs.Where(j => j.Status == JobStatus.Failed).ToList();
        var succeeded = _jobs.Where(j => j.Status == JobStatus.Succeeded).ToList();
        var canceled = _jobs.Count(j => j.Status == JobStatus.Canceled);
        var single = _jobs.Count == 1 ? _jobs[0] : null;
        _buttons.Children.Clear();

        if (done < _jobs.Count)
        {
            _title.Text = single is not null ? $"{single.ActionLabel}: {single.Title}" : $"{single?.ActionLabel ?? _jobs[0].ActionLabel}: {done} of {_jobs.Count} done";
            _detail.Text = _jobs[0].FidelityNote ?? "Your original files are not changed.";
            _progress.Visibility = Visibility.Visible;
            var running = _jobs.Where(j => !j.IsFinished).ToList();
            var known = running.All(j => j.Progress >= 0);
            _progress.IsIndeterminate = !known && single is not null;
            _progress.Value = single is not null ? Math.Max(0, single.Progress) : (double)done / _jobs.Count;
            _buttons.Children.Add(MakeButton("Cancel", () => { foreach (var j in running) j.Cancel(); }));
            return;
        }

        _progress.Visibility = Visibility.Collapsed;
        var firstFinish = !_finishedOnce;
        _finishedOnce = true;
        if (failed.Count == 0 && succeeded.Count > 0)
        {
            if (firstFinish) OrbitBurst.Celebrate(_anchor, AccentFor(succeeded[0]));
            var first = succeeded[0].OutputPath!;
            _title.Text = succeeded.Count == 1 ? $"Saved {Path.GetFileName(first)}" : $"{succeeded.Count} files saved";
            _detail.Text = succeeded[0].FidelityNote ?? (canceled > 0 ? $"{canceled} canceled." : Path.GetDirectoryName(first));
            if (succeeded.Count == 1) _buttons.Children.Add(MakeButton("Open", () => ShellActions.OpenFile(first)));
            _buttons.Children.Add(MakeButton("Show in folder", () => ShellActions.ShowInFolder(first)));
            _buttons.Children.Add(MakeButton("Copy path", () => Clipboard.SetText(string.Join(Environment.NewLine, succeeded.Select(j => j.OutputPath)))));
            _closeTimer.Interval = TimeSpan.FromSeconds(4);
        }
        else if (failed.Count > 0)
        {
            if (firstFinish) Sounds.Failure();
            var error = failed[0].Error ?? OrbError.From(OrbErrorCode.Unexpected);
            _title.Text = _jobs.Count == 1 ? error.Message : $"{succeeded.Count} saved, {failed.Count} failed";
            _detail.Text = $"{error.NextStep} ({error.CodeText})";
            _buttons.Children.Add(MakeButton("Details", () => ((App)Application.Current).ShowJobs()));
            if (succeeded.Count > 0) _buttons.Children.Add(MakeButton("Show in folder", () => ShellActions.ShowInFolder(succeeded[0].OutputPath!)));
            _closeTimer.Interval = TimeSpan.FromSeconds(10);
        }
        else
        {
            _title.Text = "Canceled";
            _detail.Text = "Your original file is unchanged.";
            _closeTimer.Interval = TimeSpan.FromSeconds(3);
        }

        _closeTimer.Start();
    }

    /// <summary>The wheel's color for the job's files, so the burst matches the wheel it came from.</summary>
    private static System.Windows.Media.Color AccentFor(Job job) => ThemeFor(job).AccentColor;

    /// <summary>The theme of the wheel the job came from: its file type's color, or the Create gradient.</summary>
    private static Theme ThemeFor(Job job)
    {
        var category = FileClassifier.Identify(job.Inputs[0]).Category;
        return Theme.For(category == FileCategory.Unknown ? null : category, job.Action.Wheel, AppServices.Current.Settings.ColorByFileType);
    }

    private Button MakeButton(string label, Action action)
    {
        var b = new Button
        {
            Content = label,
            Margin = new Thickness(0, 0, 6, 0),
            Padding = new Thickness(10, 3, 10, 3),
            Background = Brushes.Transparent,
            Foreground = _theme.Text,
            BorderBrush = _theme.Divider,
        };
        b.Click += (_, _) => action();
        return b;
    }

    /// <summary>Below the release point, kept on the same monitor's work area.</summary>
    private void Place()
    {
        var hwnd = new WindowInteropHelper(this).Handle;
        if (!Interop.GetWindowRect(hwnd, out var r)) return;
        var w = r.Right - r.Left;
        var h = r.Bottom - r.Top;
        var area = MonitorHelper.ForPoint(_anchor);
        var below = new ScreenPoint(_anchor.X, _anchor.Y + (int)(110 * area.Scale) + h / 2);
        var pos = MonitorHelper.ClampCentered(below, w, h, area);
        Interop.SetWindowPos(hwnd, Interop.HWND_TOPMOST, pos.X, pos.Y, 0, 0, Interop.SWP_NOSIZE | Interop.SWP_NOACTIVATE);
    }
}
