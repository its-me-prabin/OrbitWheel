using System.Collections.ObjectModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using OrbitWheel.Engines;

namespace OrbitWheel.App;

/// <summary>Tray jobs panel (FR-031): running and recent jobs with Open, Show in folder, Copy path, Cancel and Details.</summary>
public sealed class JobsWindow : Window
{
    private readonly AppServices _services;
    private readonly ObservableCollection<Job> _jobs = [];
    private readonly ListView _list = new();

    public JobsWindow(AppServices services)
    {
        _services = services;
        Title = "Orbit Wheel jobs";
        Width = 760;
        Height = 420;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        Icon = Imaging.TrayImageSource();
        OrbitStyle.Apply(this);

        var view = new GridView();
        view.Columns.Add(new GridViewColumn { Header = "File", Width = 220, DisplayMemberBinding = new Binding(nameof(Job.Title)) });
        view.Columns.Add(new GridViewColumn { Header = "Action", Width = 160, DisplayMemberBinding = new Binding(nameof(Job.ActionLabel)) });
        view.Columns.Add(new GridViewColumn { Header = "Status", Width = 150, DisplayMemberBinding = new Binding(nameof(Job.StatusText)) });
        view.Columns.Add(new GridViewColumn { Header = "Started", Width = 90, DisplayMemberBinding = new Binding(nameof(Job.Created)) { StringFormat = "HH:mm:ss" } });
        _list.View = view;
        _list.ItemsSource = _jobs;
        _list.SelectionMode = SelectionMode.Extended;

        var buttons = new WrapPanel { Margin = new Thickness(0, 10, 0, 0) };
        buttons.Children.Add(Button("Open", () => ForSelected(j => j.OutputPath is { } p && j.Status == JobStatus.Succeeded, j => ShellActions.OpenFile(j.OutputPath!))));
        buttons.Children.Add(Button("Show in folder", () => ForSelected(j => j.OutputPath is not null, j => ShellActions.ShowInFolder(j.OutputPath!))));
        buttons.Children.Add(Button("Copy path", () =>
        {
            var paths = Selected().Where(j => j.OutputPath is not null).Select(j => j.OutputPath!).ToList();
            if (paths.Count > 0) Clipboard.SetText(string.Join(Environment.NewLine, paths));
        }));
        buttons.Children.Add(Button("Cancel", () => ForSelected(j => !j.IsFinished, j => j.Cancel())));
        buttons.Children.Add(Button("Details", ShowDetails));
        buttons.Children.Add(Button("Clear finished", () =>
        {
            _services.Jobs.ClearFinished();
            Reload();
        }));

        var dock = new DockPanel { Margin = new Thickness(12) };
        DockPanel.SetDock(buttons, Dock.Bottom);
        dock.Children.Add(buttons);
        dock.Children.Add(_list);
        Content = dock;

        _services.Jobs.JobAdded += OnJobAdded;
        Closed += (_, _) => _services.Jobs.JobAdded -= OnJobAdded;
        Reload();
    }

    private void OnJobAdded(Job job) => Dispatcher.BeginInvoke(() => _jobs.Insert(0, job));

    private void Reload()
    {
        _jobs.Clear();
        foreach (var job in _services.Jobs.Jobs.Reverse()) _jobs.Add(job);
    }

    private IEnumerable<Job> Selected() => _list.SelectedItems.Cast<Job>().ToList();

    private void ForSelected(Func<Job, bool> filter, Action<Job> action)
    {
        foreach (var job in Selected().Where(filter)) action(job);
    }

    private void ShowDetails()
    {
        if (_list.SelectedItem is not Job job) return;
        var text = job.Error is { } e
            ? $"{e.CodeText}\n\n{e.Message}\n\nWhat to do: {e.NextStep}\n\n{e.Details}"
            : job.OutputPath is not null ? $"Saved to:\n{job.OutputPath}" : job.StatusText;
        InfoDialog.Show(this, $"{job.ActionLabel}: {job.Title}", text);
    }

    private static Button Button(string label, Action action)
    {
        var b = new Button { Content = label, Padding = new Thickness(10, 3, 10, 3), Margin = new Thickness(0, 0, 8, 0) };
        b.Click += (_, _) => action();
        return b;
    }
}
