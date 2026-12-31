using System.Text.Json;
using Unitoy.Core.Models;

namespace Unitoy.Core.Services;

public sealed class SettingsService
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNameCaseInsensitive = true
    };

    private readonly string _settingsPath;
    private readonly object _saveLock = new();

    public AppSettings Current { get; private set; } = new() { SettingsVersion = AppSettings.CurrentSettingsVersion };

    public event Action<AppSettings>? SettingsChanged;

    public SettingsService(string? customDirectory = null)
    {
        var dir = customDirectory ?? Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "Unitoy");
        Directory.CreateDirectory(dir);
        _settingsPath = Path.Combine(dir, "settings.json");
    }

    public AppSettings Load()
    {
        bool migrated = false;
        try
        {
            if (File.Exists(_settingsPath))
            {
                var json = File.ReadAllText(_settingsPath);
                var loaded = JsonSerializer.Deserialize<AppSettings>(json, JsonOptions);
                if (loaded is not null)
                {
                    // Guard against partial/older settings.json files with missing or null sections
                    loaded.ColorPicker ??= new();
                    loaded.ColorPicker.RecentColors ??= new();
                    loaded.ImageResizer ??= new();
                    loaded.ClipboardManager ??= new();
                    loaded.FlowLauncher ??= new();
                    loaded.FlowLauncher.CustomSlashCommands ??= new();
                    loaded.AutoClicker ??= new();
                    loaded.AutoClicker.RecordedSteps ??= new();
                    loaded.ForceDelete ??= new();
                    loaded.MouseUtilities ??= new();
                    loaded.WindowSnap ??= new();
                    loaded.HostsEditor ??= new();

                    // Run one-time migration only for unversioned legacy settings files
                    if (loaded.SettingsVersion < AppSettings.CurrentSettingsVersion)
                    {
                        if (string.Equals(loaded.ColorPicker.Hotkey, "Win+Shift+C", StringComparison.OrdinalIgnoreCase) ||
                            string.Equals(loaded.ColorPicker.Hotkey, "Ctrl+Shift+P", StringComparison.OrdinalIgnoreCase) ||
                            string.Equals(loaded.ColorPicker.Hotkey, "Win+Shift+P", StringComparison.OrdinalIgnoreCase))
                            loaded.ColorPicker.Hotkey = "Win+Ctrl+Shift+P";
                        if (string.Equals(loaded.ClipboardManager.Hotkey, "Ctrl+Shift+V", StringComparison.OrdinalIgnoreCase) ||
                            string.Equals(loaded.ClipboardManager.Hotkey, "Win+Shift+V", StringComparison.OrdinalIgnoreCase))
                            loaded.ClipboardManager.Hotkey = "Win+Ctrl+Shift+V";

                        if (string.Equals(loaded.PrimaryFontFamily, "Segoe UI Variable", StringComparison.OrdinalIgnoreCase))
                            loaded.PrimaryFontFamily = "Segoe UI";
                        if (string.Equals(loaded.KhmerFallbackFont, "Leelawadee UI", StringComparison.OrdinalIgnoreCase))
                            loaded.KhmerFallbackFont = "AgentosUI";
                        if (Math.Abs(loaded.BaseFontSize - 14.0) < 0.01)
                            loaded.BaseFontSize = 11.0;
                        if (Math.Abs(loaded.KhmerLineHeight - 1.45) < 0.01)
                            loaded.KhmerLineHeight = 1.25;

                        loaded.SettingsVersion = AppSettings.CurrentSettingsVersion;
                        migrated = true;
                    }

                    loaded.NormalizeTypography();
                    Current = loaded;
                }
            }
        }
        catch
        {
            Current = new AppSettings { SettingsVersion = AppSettings.CurrentSettingsVersion };
        }

        if (migrated)
        {
            WriteToDisk(Current);
        }

        return Current;
    }

    public void Save()
    {
        Current.SettingsVersion = AppSettings.CurrentSettingsVersion;
        Current.NormalizeTypography();
        if (WriteToDisk(Current))
        {
            SettingsChanged?.Invoke(Current);
        }
    }

    private bool WriteToDisk(AppSettings settings)
    {
        lock (_saveLock)
        {
            try
            {
                var dir = Path.GetDirectoryName(_settingsPath);
                if (!string.IsNullOrEmpty(dir))
                {
                    Directory.CreateDirectory(dir);
                }

                string json;
                lock (settings.AutoClicker.RecordedSteps)
                {
                    json = JsonSerializer.Serialize(settings, JsonOptions);
                }

                var tmp = $"{_settingsPath}.{Environment.ProcessId}.{Guid.NewGuid():N}.tmp";
                File.WriteAllText(tmp, json);
                File.Move(tmp, _settingsPath, overwrite: true);
                return true;
            }
            catch
            {
                return false;
            }
        }
    }
}
