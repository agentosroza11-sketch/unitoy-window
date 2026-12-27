using Microsoft.Win32;

namespace Unitoy.Core.Services;

public static class StartupService
{
    private const string RunKeyPath = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string AppValueName = "Unitoy";

    public static bool IsRunAtStartupEnabled()
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(RunKeyPath, writable: false);
            return key?.GetValue(AppValueName) is string val && !string.IsNullOrWhiteSpace(val);
        }
        catch
        {
            return false;
        }
    }

    public static void SetRunAtStartup(bool enable, string exePath, bool startMinimized)
    {
        try
        {
            using var key = Registry.CurrentUser.CreateSubKey(RunKeyPath, writable: true);
            if (key is null) return;

            if (enable && !string.IsNullOrWhiteSpace(exePath))
            {
                string args = startMinimized ? " --minimized" : string.Empty;
                key.SetValue(AppValueName, $"\"{exePath}\"{args}");
            }
            else
            {
                key.DeleteValue(AppValueName, throwOnMissingValue: false);
            }
        }
        catch
        {
            // Ignore restricted registry environments
        }
    }

    /// <summary>
    /// Ensures the classic File Explorer right-click fallback ("Resize with Unitoy") is registered for image files.
    /// </summary>
    public static void EnsureClassicExplorerMenu(string exePath, string label = "Resize with Unitoy")
    {
        if (string.IsNullOrWhiteSpace(exePath) || !File.Exists(exePath)) return;
        try
        {
            using var verbKey = Registry.CurrentUser.CreateSubKey(@"Software\Classes\SystemFileAssociations\image\shell\UnitoyResize", writable: true);
            if (verbKey is null) return;
            verbKey.SetValue(null, label);
            verbKey.SetValue("Icon", $"\"{exePath}\",0");

            using var cmdKey = verbKey.CreateSubKey("command", writable: true);
            cmdKey?.SetValue(null, $"\"{exePath}\" --resize \"%1\"");
        }
        catch
        {
            // Ignore registry write failures
        }
    }

    private static readonly string[] ForceDeleteVerbRoots =
    {
        @"Software\Classes\*\shell\UnitoyForceDelete",
        @"Software\Classes\Directory\shell\UnitoyForceDelete"
    };

    /// <summary>
    /// Registers (or removes) the "Force delete with Unitoy" verb for all files and folders.
    /// The verb is marked Extended, so it appears when holding Shift (or Ctrl+Shift) while right-clicking.
    /// </summary>
    public static void SetForceDeleteMenu(bool enable, string exePath, string label)
    {
        try
        {
            foreach (var root in ForceDeleteVerbRoots)
            {
                if (!enable || string.IsNullOrWhiteSpace(exePath) || !File.Exists(exePath))
                {
                    Registry.CurrentUser.DeleteSubKeyTree(root, throwOnMissingSubKey: false);
                    continue;
                }

                using var verbKey = Registry.CurrentUser.CreateSubKey(root, writable: true);
                if (verbKey is null) continue;
                verbKey.SetValue(null, label);
                verbKey.SetValue("Icon", $"\"{exePath}\",0");
                verbKey.SetValue("Extended", string.Empty);

                using var cmdKey = verbKey.CreateSubKey("command", writable: true);
                cmdKey?.SetValue(null, $"\"{exePath}\" --force-delete \"%1\"");
            }
        }
        catch
        {
            // Ignore registry write failures
        }
    }
}
