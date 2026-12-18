using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace OrbitWheel.App;

/// <summary>A small text prompt for options such as a page range, a custom size or a new name.</summary>
public sealed class PromptDialog : Window
{
    private readonly TextBox _input;

    private PromptDialog(string title, string prompt, string initial)
    {
        Title = title;
        Width = 380;
        SizeToContent = SizeToContent.Height;
        ResizeMode = ResizeMode.NoResize;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        Topmost = true;
        OrbitStyle.Apply(this);

        _input = new TextBox { Text = initial, Margin = new Thickness(0, 8, 0, 12), Padding = new Thickness(4) };
        var ok = new Button { Content = "OK", IsDefault = true, MinWidth = 80, Margin = new Thickness(0, 0, 8, 0) };
        var cancel = new Button { Content = "Cancel", IsCancel = true, MinWidth = 80 };
        ok.Click += (_, _) => DialogResult = true;

        var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
        buttons.Children.Add(ok);
        buttons.Children.Add(cancel);

        var panel = new StackPanel { Margin = new Thickness(16) };
        panel.Children.Add(new TextBlock { Text = prompt, TextWrapping = TextWrapping.Wrap });
        panel.Children.Add(_input);
        panel.Children.Add(buttons);
        Content = panel;

        Loaded += (_, _) =>
        {
            Activate();
            _input.Focus();
            _input.SelectAll();
            Keyboard.Focus(_input);
        };
    }

    public static string? Ask(string title, string prompt, string initial = "")
    {
        var dialog = new PromptDialog(title, prompt, initial);
        return dialog.ShowDialog() == true ? dialog._input.Text.Trim() : null;
    }
}

/// <summary>A message in the app's own look, with text that can be selected and copied (job details).</summary>
public sealed class InfoDialog : Window
{
    private InfoDialog(string title, string text)
    {
        Title = title;
        Width = 460;
        SizeToContent = SizeToContent.Height;
        ResizeMode = ResizeMode.NoResize;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        ShowInTaskbar = false;
        OrbitStyle.Apply(this);

        var body = new TextBox
        {
            Text = text,
            IsReadOnly = true,
            TextWrapping = TextWrapping.Wrap,
            BorderThickness = new Thickness(0),
            Background = System.Windows.Media.Brushes.Transparent,
            Padding = new Thickness(0),
            MaxHeight = 360,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
        };
        System.Windows.Automation.AutomationProperties.SetName(body, "Details");
        var ok = new Button { Content = "OK", IsDefault = true, IsCancel = true, MinWidth = 90, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 14, 0, 0) };
        ok.Click += (_, _) => Close();
        Content = new StackPanel { Margin = new Thickness(18, 14, 18, 16), Children = { body, ok } };
    }

    internal static InfoDialog Create(string title, string text) => new(title, text);

    public static void Show(Window owner, string title, string text) =>
        new InfoDialog(title, text) { Owner = owner }.ShowDialog();
}
