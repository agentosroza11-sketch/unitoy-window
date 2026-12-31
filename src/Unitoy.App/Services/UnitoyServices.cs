using Unitoy.Core.Models;
using Unitoy.Core.Services;

namespace Unitoy.App.Services;

public sealed class UnitoyServices : IDisposable
{
    public SettingsService Settings { get; } = new();
    public LocalizationService Localization { get; } = new();
    public ClipboardHistoryStore ClipboardStore { get; } = new();
    public AutoClickerEngine AutoClicker { get; } = new();

    public event Action? RequestOpenColorPicker;
    public event Action? RequestOpenClipboardPopup;
    public event Action? RequestOpenFlowLauncher;
    public event Action? RequestNavigateToImageResizer;
    public event Action? RequestNavigateToAutoClicker;
    public event Action? RequestNavigateToForceDelete;
    public event Action? RequestNavigateToMouseUtilities;
    public event Action? RequestNavigateToWindowSnap;
    public event Action? RequestNavigateToHostsEditor;
    public event Action? RequestFindMyMouse;
    public event Action? RequestToggleMouseHighlighter;
    public event Action? RequestToggleMouseCrosshairs;
    public event Action? RequestOpenWindowSnapPicker;
    public event Action? MouseUtilitiesStateChanged;
    public event Action? HotkeysChanged;

    public void Initialize()
    {
        var cfg = Settings.Load();
        cfg.NormalizeTypography();
        Localization.CurrentLanguage = cfg.Language;
        if (cfg.ClipboardManager.SaveHistoryToDisk)
        {
            ClipboardStore.Load();
        }
    }

    public void SetLanguage(AppLanguage language)
    {
        Settings.Current.Language = language;
        Localization.CurrentLanguage = language;
        Settings.Save();
    }

    public void ToggleLanguage()
    {
        var next = Localization.CurrentLanguage == AppLanguage.Khmer
            ? AppLanguage.English
            : AppLanguage.Khmer;
        SetLanguage(next);
    }

    public void NotifyHotkeysChanged() => HotkeysChanged?.Invoke();
    public void NotifyMouseUtilitiesStateChanged() => MouseUtilitiesStateChanged?.Invoke();

    public void TriggerColorPicker() => RequestOpenColorPicker?.Invoke();
    public void TriggerClipboardPopup() => RequestOpenClipboardPopup?.Invoke();
    public void TriggerFlowLauncher() => RequestOpenFlowLauncher?.Invoke();
    public void TriggerImageResizer() => RequestNavigateToImageResizer?.Invoke();
    public void TriggerAutoClickerPage() => RequestNavigateToAutoClicker?.Invoke();
    public void TriggerForceDeletePage() => RequestNavigateToForceDelete?.Invoke();
    public void TriggerMouseUtilitiesPage() => RequestNavigateToMouseUtilities?.Invoke();
    public void TriggerWindowSnapPage() => RequestNavigateToWindowSnap?.Invoke();
    public void TriggerHostsEditorPage() => RequestNavigateToHostsEditor?.Invoke();
    public void TriggerFindMyMouse() => RequestFindMyMouse?.Invoke();
    public void TriggerToggleMouseHighlighter() => RequestToggleMouseHighlighter?.Invoke();
    public void TriggerToggleMouseCrosshairs() => RequestToggleMouseCrosshairs?.Invoke();
    public void TriggerWindowSnapPicker() => RequestOpenWindowSnapPicker?.Invoke();

    public void ToggleAutoClicker()
    {
        if (!Settings.Current.AutoClicker.Enabled) return;
        AutoClicker.Toggle(Settings.Current.AutoClicker);
    }

    public void Dispose()
    {
        AutoClicker.Dispose();
    }
}
