using System.Diagnostics;
using System.Windows;
using OrbitWheel.Infrastructure;

namespace OrbitWheel.App;

/// <summary>Actions wheel items that run immediately with no engine (FR-022).</summary>
public static class ShellActions
{
    public static void Run(string actionId, IReadOnlyList<string> paths)
    {
        switch (actionId)
        {
            case "copy-path":
                Clipboard.SetText(string.Join(Environment.NewLine, paths));
                break;
            case "show-in-folder":
                ShowInFolder(paths[0]);
                break;
            case "open-terminal":
                OpenTerminal(Directory.Exists(paths[0]) ? paths[0] : Path.GetDirectoryName(paths[0])!);
                break;
            case "rename":
                Rename(paths[0]);
                break;
            case "open-with":
                var info = new Interop.OPENASINFO
                {
                    pcszFile = paths[0],
                    oaifInFlags = Interop.OAIF_EXEC | Interop.OAIF_ALLOW_REGISTRATION,
                };
                Interop.SHOpenWithDialog(IntPtr.Zero, ref info);
                break;
            case "settings":
                ((App)Application.Current).ShowSettings();
                break;
        }
    }

    public static void ShowInFolder(string path)
    {
        // explorer.exe takes "/select,<path>" as a single argument.
        Start(new ProcessStartInfo("explorer.exe") { ArgumentList = { $"/select,{path}" }, UseShellExecute = false });
    }

    public static void OpenFile(string path) =>
        Start(new ProcessStartInfo(path) { UseShellExecute = true });

    public static void OpenFolder(string path) =>
        Start(new ProcessStartInfo("explorer.exe") { ArgumentList = { path }, UseShellExecute = false });

    private static void OpenTerminal(string directory)
    {
        var wt = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), @"Microsoft\WindowsApps\wt.exe");
        if (File.Exists(wt))
        {
            Start(new ProcessStartInfo(wt) { ArgumentList = { "-d", directory }, UseShellExecute = false });
            return;
        }

        Start(new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "cmd.exe")) { WorkingDirectory = directory, UseShellExecute = true });
    }

    private static void Rename(string path)
    {
        var isDir = Directory.Exists(path);
        var current = Path.GetFileName(path.TrimEnd(Path.DirectorySeparatorChar));
        var name = PromptDialog.Ask("Rename", $"New name for {current}:", current);
        if (string.IsNullOrWhiteSpace(name) || name == current) return;

        if (name.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0 || name is "." or "..")
        {
            MessageBox.Show("That name contains characters Windows doesn't allow.", "Orbit Wheel", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        var target = Path.Combine(Path.GetDirectoryName(path.TrimEnd(Path.DirectorySeparatorChar))!, name);
        if (File.Exists(target) || Directory.Exists(target))
        {
            MessageBox.Show("A file with that name already exists. Nothing was renamed.", "Orbit Wheel", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        try
        {
            if (isDir) Directory.Move(path, target);
            else File.Move(path, target, overwrite: false);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            MessageBox.Show($"Couldn't rename: {ex.Message}", "Orbit Wheel", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }

    private static void Start(ProcessStartInfo psi)
    {
        try
        {
            Process.Start(psi)?.Dispose();
        }
        catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException)
        {
            Log.Warn($"Shell action failed: {ex.Message}");
        }
    }
}
