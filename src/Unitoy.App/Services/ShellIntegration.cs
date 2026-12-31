using Unitoy.Core.Services;

namespace Unitoy.App.Services;

/// <summary>Keeps the File Explorer context-menu verbs in sync with the current language and settings.</summary>
public static class ShellIntegration
{
    public static void Apply()
    {
        var exePath = Environment.ProcessPath ?? Path.Combine(AppContext.BaseDirectory, "Unitoy.App.exe");
        var loc = App.Services.Localization;
        var cfg = App.Services.Settings.Current;

        StartupService.EnsureClassicExplorerMenu(exePath, loc["Shell.ResizeVerb"], cfg.ImageResizer.Enabled);
        StartupService.SetForceDeleteMenu(cfg.ForceDelete.Enabled, exePath, loc["Shell.ForceDeleteVerb"]);
    }
}
