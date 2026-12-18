using Microsoft.Win32;

namespace OrbitWheel.Windows;

/// <summary>
/// Per-user Explorer integration (FR-020): context-menu verb, Send to shortcut, and start at sign-in.
/// Writes only under HKCU and the user's profile; never needs admin rights.
/// On Windows 11 the classic verb shows under "Show more options" (D-8).
/// </summary>
public static class ShellIntegration
{
    private const string VerbKey = "OrbitWheel";
    private static readonly string[] VerbParents = [@"Software\Classes\*\shell", @"Software\Classes\Directory\shell"];
    private const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";

    public static string SendToShortcutPath => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.SendTo), "Orbit Wheel.lnk");

    public static void SetContextMenu(bool enabled, string exePath)
    {
        foreach (var parent in VerbParents)
        {
            if (!enabled)
            {
                Registry.CurrentUser.DeleteSubKeyTree($@"{parent}\{VerbKey}", throwOnMissingSubKey: false);
                continue;
            }

            using var key = Registry.CurrentUser.CreateSubKey($@"{parent}\{VerbKey}");
            key.SetValue("MUIVerb", "Orbit Wheel actions");
            key.SetValue("Icon", $"\"{exePath}\",0");
            key.SetValue("MultiSelectModel", "Player");
            using var command = key.CreateSubKey("command");
            command.SetValue("", $"\"{exePath}\" --open \"%1\"");
        }
    }

    public static bool IsContextMenuRegistered()
    {
        using var key = Registry.CurrentUser.OpenSubKey($@"{VerbParents[0]}\{VerbKey}\command");
        return key is not null;
    }

    public static void SetSendTo(bool enabled, string exePath)
    {
        var link = SendToShortcutPath;
        if (!enabled)
        {
            if (File.Exists(link)) File.Delete(link);
            return;
        }

        var shellType = Type.GetTypeFromProgID("WScript.Shell");
        if (shellType is null) return;
        dynamic shell = Activator.CreateInstance(shellType)!;
        try
        {
            dynamic shortcut = shell.CreateShortcut(link);
            shortcut.TargetPath = exePath;
            shortcut.Arguments = "--open";
            shortcut.IconLocation = exePath + ",0";
            shortcut.Description = "Open these files in Orbit Wheel";
            shortcut.Save();
        }
        finally
        {
            System.Runtime.InteropServices.Marshal.FinalReleaseComObject(shell);
        }
    }

    public static void SetStartAtSignIn(bool enabled, string exePath)
    {
        using var key = Registry.CurrentUser.CreateSubKey(RunKey);
        if (enabled)
        {
            key.SetValue(VerbKey, $"\"{exePath}\" --tray");
        }
        else
        {
            key.DeleteValue(VerbKey, throwOnMissingValue: false);
        }
    }

    public static void RemoveAll(string exePath)
    {
        SetContextMenu(false, exePath);
        SetSendTo(false, exePath);
        SetStartAtSignIn(false, exePath);
    }
}
