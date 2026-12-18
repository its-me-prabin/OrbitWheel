using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using OrbitWheel.Infrastructure;

namespace OrbitWheel.App;

/// <summary>First-run guide (FR-032): privacy promise, practice drag, fallbacks, engine health check, start at sign-in.</summary>
public sealed class OnboardingWindow : Window
{
    private readonly AppServices _services;
    private readonly CheckBox _startAtSignIn = new() { Content = "Start Orbit Wheel when I sign in", Margin = new Thickness(0, 12, 0, 0) };

    public OnboardingWindow(AppServices services, App app)
    {
        _services = services;
        Title = "Welcome to Orbit Wheel";
        Width = 560;
        SizeToContent = SizeToContent.Height;
        ResizeMode = ResizeMode.NoResize;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        Icon = Imaging.TrayImageSource();
        OrbitStyle.Apply(this);

        var p = new StackPanel { Margin = new Thickness(20) };
        p.Children.Add(Heading("1. Your files stay on this PC"));
        p.Children.Add(Text("Orbit Wheel converts and edits files with programs on your computer. Nothing is uploaded, and your originals are never changed."));

        p.Children.Add(Heading("2. Try it"));
        p.Children.Add(Text($"Drag the card below a little, then tap {services.Settings.TriggerKey} once. The wheel opens under the pointer. Release on an action, or release on the middle to cancel."));
        var sample = new Border
        {
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(6),
            Padding = new Thickness(12),
            Margin = new Thickness(0, 8, 0, 0),
            Cursor = Cursors.Hand,
            Child = new TextBlock { Text = "Orbit Wheel sample.txt  (drag me)" },
        };
        OrbitStyle.Use(sample, Border.BackgroundProperty, "Orbit.Surface");
        OrbitStyle.Use(sample, Border.BorderBrushProperty, "Orbit.Border");
        sample.MouseMove += (_, e) =>
        {
            if (e.LeftButton != MouseButtonState.Pressed) return;
            var file = CreateSample();
            var data = new DataObject(DataFormats.FileDrop, new[] { file });
            DragDrop.DoDragDrop(sample, data, DragDropEffects.Copy);
        };
        p.Children.Add(sample);
        p.Children.Add(Text("If the wheel doesn't appear, choose another trigger key in Settings > Trigger."));

        p.Children.Add(Heading("3. When dragging doesn't work"));
        p.Children.Add(Text("Right-click a file and choose Orbit Wheel actions (on Windows 11, under Show more options), use Send to > Orbit Wheel, click the tray icon to open the drop window, or press Win+Shift+O in File Explorer."));

        p.Children.Add(Heading("4. Engines"));
        foreach (var engine in services.Engines.Engines.Values.OrderBy(e => e.DisplayName))
        {
            var status = engine.Status switch { EngineStatus.Ready => "Ready", EngineStatus.Missing => "Missing", _ => "Disabled" };
            p.Children.Add(Text($"{engine.DisplayName}: {status}. {engine.Reason}"));
        }

        p.Children.Add(Text("Actions that need a missing engine are hidden. See Settings > Engines for how to add one."));

        _startAtSignIn.IsChecked = services.Settings.StartAtSignIn;
        p.Children.Add(_startAtSignIn);

        var done = new Button { Content = "Done", IsDefault = true, MinWidth = 100, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 16, 0, 0) };
        done.Click += (_, _) =>
        {
            services.Settings.OnboardingCompleted = true;
            services.Settings.StartAtSignIn = _startAtSignIn.IsChecked == true;
            services.SaveSettings();
            app.ApplySettings();
            Close();
        };
        p.Children.Add(done);
        Content = p;
    }

    private static TextBlock Heading(string text) => new() { Text = text, FontSize = 15, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 14, 0, 4) };

    private static TextBlock Text(string text) => new() { Text = text, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 2, 0, 2) };

    private static string CreateSample()
    {
        var path = Path.Combine(AppPaths.WorkDirectory, "Orbit Wheel sample.txt");
        if (!File.Exists(path))
        {
            File.WriteAllText(path, "This is a sample file for practicing the Orbit Wheel gesture.\n");
        }

        return path;
    }
}
