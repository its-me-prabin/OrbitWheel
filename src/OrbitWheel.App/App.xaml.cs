using System.Windows;
using System.Windows.Threading;
using OrbitWheel.Core;
using OrbitWheel.Infrastructure;
using OrbitWheel.Windows;

namespace OrbitWheel.App;

/// <summary>
/// Tray application entry point (FR-001). Command line:
///   --open [files…]   open the action list for files (context menu, Send to)
///   --drop            open the drop window
///   --settings        open Settings
///   --tray            start in the tray only (start at sign-in)
///   --unregister      remove Explorer integration and exit (uninstall)
///   --render-pdf …    render PDF pages to images and exit (run by the job coordinator, not by users)
///   --compose-background <spec> <in.png> <out.png>
///                     draw a picture on a background and exit (run by the job coordinator, not by users)
///   --snapshot-wheel <out.png> <Conversion|FileTools|Create|Actions> <hovered> <reveal 0-1> [--backdrop=<image>] [--light|--dark] <files…>
///                     render the wheel to a PNG without showing it (design review), then exit; --backdrop
///                     shows the glass over that picture
/// </summary>
public partial class App : Application
{
    private SingleInstance? _instance;
    private AppServices _services = null!;
    private TrayIcon _tray = null!;
    private ActionRunner _runner = null!;
    private OverlayWindow _overlay = null!;
    private InputMonitor _input = null!;
    private HotKey? _hotKey;
    private ActionListWindow? _actionList;
    private JobsWindow? _jobsWindow;
    private SettingsWindow? _settingsWindow;
    private OnboardingWindow? _onboarding;
    private DispatcherTimer? _pauseTimer;
    private readonly List<string> _pendingOpen = [];
    private readonly DispatcherTimer _openDebounce = new() { Interval = TimeSpan.FromMilliseconds(400) };

    private bool _renderMode;

    public bool HotKeyRegistered => _hotKey?.Registered == true;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        if (e.Args.Length > 0 && e.Args[0].Equals("--render-pdf", StringComparison.OrdinalIgnoreCase))
        {
            // Engine mode: no tray, no hooks, no single-instance check. Runs inside the job's limits.
            _renderMode = true;
            var code = PdfPageRenderer.Run(e.Args.Skip(1).ToArray());
            Shutdown(code);
            return;
        }

        if (e.Args.Length > 0 && e.Args[0].Equals("--compose-background", StringComparison.OrdinalIgnoreCase))
        {
            _renderMode = true;
            Shutdown(BackgroundComposer.Run(e.Args.Skip(1).ToArray()));
            return;
        }

        if (e.Args.Length == 4 && (e.Args[0].Equals("--snapshot-editor", StringComparison.OrdinalIgnoreCase) || e.Args[0].Equals("--snapshot-window", StringComparison.OrdinalIgnoreCase)))
        {
            // Design review: "--snapshot-editor <crop|background> <picture> <out.png>".
            _renderMode = true;
            RunEditorSnapshot(e.Args[1], e.Args[2], e.Args[3]);
            return;
        }

        if (e.Args.Length > 4 && e.Args[0].Equals("--snapshot-wheel", StringComparison.OrdinalIgnoreCase))
        {
            _renderMode = true;
            RunSnapshot(e.Args);
            return;
        }

        if (e.Args.Length > 0 && e.Args[0].Equals("--unregister", StringComparison.OrdinalIgnoreCase))
        {
            // Used by the uninstaller: remove the context menu, Send to and start-at-sign-in entries.
            ShellIntegration.RemoveAll(AppServices.ExePath);
            Shutdown();
            return;
        }

        _instance = new SingleInstance();
        if (!_instance.IsFirst)
        {
            _instance.Forward(e.Args);
            Shutdown();
            return;
        }

        DispatcherUnhandledException += (_, args) =>
        {
            Log.Error("Unhandled UI exception", args.Exception);
            args.Handled = true;
        };

        _services = new AppServices();
        OrbitStyle.Install(this);
        Log.Info("Orbit Wheel started");
        _tray = new TrayIcon(this);
        _runner = new ActionRunner(_services, _tray);

        _overlay = new OverlayWindow();
        _overlay.ActionDropped += (action, files, preset, anchor) => _runner.Run(action, files, preset, anchor, "wheel");
        _overlay.NoFileShared += anchor =>
        {
            _services.Stats.Increment("fallback.no-file-path");
            ResultCard.ShowMessage("This app didn't share a file",
                "Open the drop window, or right-click the file in File Explorer.", anchor,
                ("Open drop window", () => ShowActionList([], "drop-window")));
        };

        _input = new InputMonitor(action => Dispatcher.BeginInvoke(action));
        _input.TriggerDuringDrag += point =>
        {
            if (_overlay.IsShowing) _overlay.CycleWheel();
            else _overlay.ShowAt(point, WheelKind.Conversion);
        };
        _input.DragEnded += _ =>
        {
            if (_overlay.IsShowing) _overlay.OnDragReleased();
        };
        _input.EscapePressed += () =>
        {
            if (_overlay.IsShowing) _overlay.Dismiss();
        };

        ApplySettings();
        _input.Start();

        _hotKey = new HotKey(Interop.MOD_WIN | Interop.MOD_SHIFT, 0x4F, () =>
        {
            var selection = ExplorerSelection.GetForForegroundWindow();
            ShowActionList(selection, "hotkey");
        });

        _openDebounce.Tick += (_, _) =>
        {
            _openDebounce.Stop();
            var files = _pendingOpen.ToList();
            _pendingOpen.Clear();
            ShowActionList(files, "context-menu");
        };

        _instance.ArgumentsReceived += args => Dispatcher.BeginInvoke(() => HandleArguments(args, fromSecondLaunch: true));
        _instance.Listen();

        HandleArguments(e.Args, fromSecondLaunch: false);
        if (!_services.Settings.OnboardingCompleted)
        {
            ShowOnboarding();
        }
    }

    private async void RunEditorSnapshot(string editor, string picture, string png)
    {
        var code = 0;
        try
        {
            _services = new AppServices();
            // Design review in either mode: ORBIT_SNAPSHOT_THEME=light or dark.
            var forced = Environment.GetEnvironmentVariable("ORBIT_SNAPSHOT_THEME");
            if (forced is "light" or "dark") Theme.ForceDark = forced == "dark";
            OrbitStyle.Install(this);
            switch (editor.ToLowerInvariant())
            {
                case "crop":
                    await CropEditorWindow.SnapshotAsync(picture, png);
                    break;
                case "background":
                    await BackgroundEditorWindow.SnapshotAsync(picture, png);
                    break;
                default:
                    // Other windows for design review: settings, settings-wheel, jobs, actions, onboarding, info.
                    Window w = editor.ToLowerInvariant() switch
                    {
                        "settings" or "settings-wheel" or "settings-engines" or "settings-about" => new SettingsWindow(_services, this),
                        "jobs" => new JobsWindow(_services),
                        "onboarding" => new OnboardingWindow(_services, this),
                        "info" => InfoDialog.Create("Convert to PNG: photo.heic", "ORB-2001\n\nThe engine stopped with an error.\n\nWhat to do: try again, or see Settings > Engines."),
                        _ => new ActionListWindow(_services, new ActionRunner(_services, null!), "drop-window"),
                    };
                    var tab = editor.ToLowerInvariant() switch { "settings-wheel" => 2, "settings-engines" => 4, "settings-about" => 7, _ => -1 };
                    if (tab >= 0)
                    {
                        LogicalTreeHelper.GetChildren((DependencyObject)w.Content).OfType<System.Windows.Controls.TabControl>().First().SelectedIndex = tab;
                    }

                    await Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ApplicationIdle);
                    EditorSnapshot.SaveWindow(w, png);
                    break;
            }
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine(ex);
            code = 1;
        }

        Shutdown(code);
    }

    private async void RunSnapshot(string[] args)
    {
        var code = 0;
        try
        {
            _services = new AppServices();
            var kind = Enum.TryParse<WheelKind>(args[2], true, out var k) ? k : WheelKind.Conversion;
            var hovered = int.TryParse(args[3], out var h) ? h : -1;
            var reveal = double.TryParse(args[4], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var r) ? r : 1;
            var rest = args.Skip(5).ToList();
            if (rest.Remove("--light")) Theme.ForceDark = false;
            if (rest.Remove("--dark")) Theme.ForceDark = true;
            System.Windows.Media.Imaging.BitmapSource? backdrop = null;
            var backdropArg = rest.FirstOrDefault(a => a.StartsWith("--backdrop=", StringComparison.OrdinalIgnoreCase));
            if (backdropArg is not null)
            {
                rest.Remove(backdropArg);
                var image = new System.Windows.Media.Imaging.BitmapImage();
                image.BeginInit();
                image.CacheOption = System.Windows.Media.Imaging.BitmapCacheOption.OnLoad;
                image.UriSource = new Uri(Path.GetFullPath(backdropArg["--backdrop=".Length..]));
                image.EndInit();
                backdrop = image;
            }

            await new OverlayWindow().SnapshotAsync(args[1], kind, rest.ToArray(), hovered, reveal, moonAngle: 40, backdrop);
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine(ex);
            code = 1;
        }

        Shutdown(code);
    }

    protected override void OnExit(ExitEventArgs e)
    {
        _input?.Dispose();
        _hotKey?.Dispose();
        _tray?.Dispose();
        _instance?.Dispose();
        if (!_renderMode && _services is not null) Log.Info("Orbit Wheel exited");
        base.OnExit(e);
    }

    private void HandleArguments(string[] args, bool fromSecondLaunch)
    {
        if (args.Length == 0)
        {
            // Launched again from the Start menu: show the drop window so the user sees it is running.
            if (fromSecondLaunch) ShowActionList([], "drop-window");
            return;
        }

        switch (args[0].ToLowerInvariant())
        {
            case "--open":
                // Explorer may start one process per selected file; collect them briefly into one list.
                _pendingOpen.AddRange(args.Skip(1));
                _openDebounce.Stop();
                _openDebounce.Start();
                break;
            case "--drop":
                ShowActionList([], "drop-window");
                break;
            case "--settings":
                ShowSettings();
                break;
            case "--tray":
                break;
            case "--preview-wheel":
                // --preview-wheel <Conversion|FileTools|Actions> <hovered index> <files…>
                var kind = args.Length > 1 && Enum.TryParse<WheelKind>(args[1], true, out var k) ? k : WheelKind.Conversion;
                var hovered = args.Length > 2 && int.TryParse(args[2], out var h) ? h : -1;
                _overlay.ShowPreview(MonitorHelper.CursorPosition(), kind, args.Skip(3).ToArray(), hovered);
                break;
            default:
                // Files passed directly, for example by dropping them on the exe.
                _pendingOpen.AddRange(args.Where(a => File.Exists(a) || Directory.Exists(a)));
                _openDebounce.Stop();
                _openDebounce.Start();
                break;
        }
    }

    public void ApplySettings()
    {
        var s = _services.Settings;
        _input.TriggerKey = s.TriggerKey;
        _input.TriggerMode = s.TriggerMode;
        _input.TapMaxMilliseconds = s.TapMaxMilliseconds;
        Log.Configure(s.LogRetentionDays);

        try
        {
            ShellIntegration.SetContextMenu(s.ContextMenuEnabled, AppServices.ExePath);
            ShellIntegration.SetSendTo(s.SendToEnabled, AppServices.ExePath);
            ShellIntegration.SetStartAtSignIn(s.StartAtSignIn, AppServices.ExePath);
        }
        catch (Exception ex)
        {
            Log.Warn($"Shell integration update failed: {ex.Message}");
        }
    }

    public void ShowActionList(IReadOnlyList<string> files, string entryPoint)
    {
        if (_actionList is { IsLoaded: true })
        {
            _actionList.SetFiles(files);
            if (_actionList.WindowState == WindowState.Minimized) _actionList.WindowState = WindowState.Normal;
            _actionList.Activate();
            return;
        }

        _actionList = new ActionListWindow(_services, _runner, entryPoint);
        _actionList.Closed += (_, _) => _actionList = null;
        _actionList.Show();
        _actionList.SetFiles(files);
    }

    public void ShowJobs()
    {
        if (_jobsWindow is { IsLoaded: true })
        {
            _jobsWindow.Activate();
            return;
        }

        _jobsWindow = new JobsWindow(_services);
        _jobsWindow.Closed += (_, _) => _jobsWindow = null;
        _jobsWindow.Show();
    }

    public void ShowSettings()
    {
        if (_settingsWindow is { IsLoaded: true })
        {
            _settingsWindow.Activate();
            return;
        }

        _settingsWindow = new SettingsWindow(_services, this);
        _settingsWindow.Closed += (_, _) => _settingsWindow = null;
        _settingsWindow.Show();
    }

    public void ShowOnboarding()
    {
        if (_onboarding is { IsLoaded: true })
        {
            _onboarding.Activate();
            return;
        }

        _onboarding = new OnboardingWindow(_services, this);
        _onboarding.Closed += (_, _) => _onboarding = null;
        _onboarding.Show();
    }

    public void ShowHelp()
    {
        var guide = Path.Combine(AppContext.BaseDirectory, "docs", "USER-GUIDE.md");
        if (File.Exists(guide)) ShellActions.OpenFile(guide);
        else ShowOnboarding();
    }

    /// <summary>Pauses the wheel trigger; null pauses until restart.</summary>
    public void SetPaused(TimeSpan? duration)
    {
        _input.Paused = true;
        _tray.SetPausedState(true);
        _pauseTimer?.Stop();
        if (duration is { } d)
        {
            _pauseTimer = new DispatcherTimer { Interval = d };
            _pauseTimer.Tick += (_, _) => Resume();
            _pauseTimer.Start();
        }
    }

    public void Resume()
    {
        _pauseTimer?.Stop();
        _input.Paused = false;
        _tray.SetPausedState(false);
    }
}
