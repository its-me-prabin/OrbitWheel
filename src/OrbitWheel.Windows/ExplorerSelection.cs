using System.Runtime.InteropServices;

namespace OrbitWheel.Windows;

/// <summary>Reads the selected items of the foreground File Explorer window (for the keyboard shortcut).</summary>
public static class ExplorerSelection
{
    public static IReadOnlyList<string> GetForForegroundWindow()
    {
        var foreground = NativeMethods.GetForegroundWindow();
        var result = new List<string>();
        var shellType = Type.GetTypeFromProgID("Shell.Application");
        if (shellType is null) return result;

        dynamic? shell = null;
        try
        {
            shell = Activator.CreateInstance(shellType);
            if (shell is null) return result;
            foreach (dynamic window in shell.Windows())
            {
                try
                {
                    if ((IntPtr)(long)window.HWND != foreground) continue;
                    foreach (dynamic item in window.Document.SelectedItems())
                    {
                        string path = item.Path;
                        if (!string.IsNullOrEmpty(path) && (File.Exists(path) || Directory.Exists(path)))
                        {
                            result.Add(path);
                        }
                    }
                }
                catch (Exception ex) when (ex is COMException or Microsoft.CSharp.RuntimeBinder.RuntimeBinderException or InvalidCastException)
                {
                    // Not a folder view (for example Control Panel); skip it.
                }
            }
        }
        catch (COMException)
        {
        }
        finally
        {
            if (shell is not null) Marshal.FinalReleaseComObject(shell);
        }

        return result;
    }
}
