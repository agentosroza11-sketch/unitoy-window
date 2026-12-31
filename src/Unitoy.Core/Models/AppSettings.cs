using System.Text.Json.Serialization;

namespace Unitoy.Core.Models;

[JsonConverter(typeof(JsonStringEnumConverter))]
public enum AppLanguage
{
    Khmer,
    English
}

[JsonConverter(typeof(JsonStringEnumConverter))]
public enum AppThemeMode
{
    System,
    Dark,
    Light
}

[JsonConverter(typeof(JsonStringEnumConverter))]
public enum ClickMouseButton
{
    Left,
    Right,
    Middle
}

[JsonConverter(typeof(JsonStringEnumConverter))]
public enum ClickType
{
    Single,
    Double
}

[JsonConverter(typeof(JsonStringEnumConverter))]
public enum ClickRepeatMode
{
    UntilStopped,
    FixedCount
}

[JsonConverter(typeof(JsonStringEnumConverter))]
public enum ClickPositionMode
{
    CurrentLocation,
    FixedLocation
}

[JsonConverter(typeof(JsonStringEnumConverter))]
public enum ImageResizeMode
{
    Fit,
    Fill,
    Stretch
}

[JsonConverter(typeof(JsonStringEnumConverter))]
public enum ImageOutputFormat
{
    SameAsSource,
    Png,
    Jpeg,
    WebP
}

public sealed class AppSettings
{
    public const int CurrentSettingsVersion = 1;
    public const string DefaultPrimaryFont = "Segoe UI";
    public const string DefaultKhmerFont = "AgentosUI";
    public const double DefaultFontSize = 11.0;
    public const double DefaultLineHeightMultiplier = 1.25;

    // 0 indicates a legacy settings.json created before versioned migrations.
    public int SettingsVersion { get; set; } = 0;

    public AppLanguage Language { get; set; } = AppLanguage.Khmer;
    public AppThemeMode ThemeMode { get; set; } = AppThemeMode.System;
    public string ColorPaletteId { get; set; } = "angkor-night";
    public bool ShowShortcutHintsBar { get; set; } = true;
    public bool MinimizeToTray { get; set; } = true;
    public bool RunAtStartup { get; set; } = false;
    public bool StartMinimized { get; set; } = false;

    public string PrimaryFontFamily { get; set; } = DefaultPrimaryFont;
    public string KhmerFallbackFont { get; set; } = DefaultKhmerFont;
    public double BaseFontSize { get; set; } = DefaultFontSize;
    public double KhmerLineHeight { get; set; } = DefaultLineHeightMultiplier;

    public string BuildFontFamilyString()
    {
        string primary = string.IsNullOrWhiteSpace(PrimaryFontFamily) ? DefaultPrimaryFont : PrimaryFontFamily.Trim();
        string khmer = string.IsNullOrWhiteSpace(KhmerFallbackFont) ? DefaultKhmerFont : KhmerFallbackFont.Trim();
        return string.Equals(primary, khmer, StringComparison.OrdinalIgnoreCase)
            ? primary
            : $"{primary}, {khmer}";
    }

    public string BuildMonoFontFamilyString()
    {
        string khmer = string.IsNullOrWhiteSpace(KhmerFallbackFont) ? DefaultKhmerFont : KhmerFallbackFont.Trim();
        return $"Consolas, {khmer}";
    }

    public double GetComputedLineHeight(double? sizeOverride = null)
    {
        double size = sizeOverride ?? (BaseFontSize > 0 ? BaseFontSize : DefaultFontSize);
        double mult = KhmerLineHeight > 0 ? KhmerLineHeight : DefaultLineHeightMultiplier;
        return Math.Round(size * mult, 2);
    }

    public void NormalizeTypography()
    {
        if (string.IsNullOrWhiteSpace(PrimaryFontFamily)) PrimaryFontFamily = DefaultPrimaryFont;
        if (string.IsNullOrWhiteSpace(KhmerFallbackFont)) KhmerFallbackFont = DefaultKhmerFont;
        if (BaseFontSize < 8 || BaseFontSize > 24 || double.IsNaN(BaseFontSize)) BaseFontSize = DefaultFontSize;
        if (KhmerLineHeight < 1.0 || KhmerLineHeight > 2.2 || double.IsNaN(KhmerLineHeight))
            KhmerLineHeight = DefaultLineHeightMultiplier;
    }

    public ColorPickerSettings ColorPicker { get; set; } = new();
    public ImageResizerSettings ImageResizer { get; set; } = new();
    public ClipboardManagerSettings ClipboardManager { get; set; } = new();
    public FlowLauncherSettings FlowLauncher { get; set; } = new();
    public AutoClickerSettings AutoClicker { get; set; } = new();
    public ForceDeleteSettings ForceDelete { get; set; } = new();
    public MouseUtilitiesSettings MouseUtilities { get; set; } = new();
    public WindowSnapSettings WindowSnap { get; set; } = new();
    public HostsEditorSettings HostsEditor { get; set; } = new();
}

public sealed class ForceDeleteSettings
{
    public bool Enabled { get; set; } = true;
}

public sealed class ColorPickerSettings
{
    public bool Enabled { get; set; } = true;
    public string Hotkey { get; set; } = "Win+Ctrl+Shift+P";
    public string DefaultFormat { get; set; } = "HEX";
    public bool CopyImmediately { get; set; } = true;
    public List<string> RecentColors { get; set; } = new()
    {
        "#F5B841", "#3B82F6", "#10B981", "#EF4444", "#8B5CF6"
    };
}

public sealed class ImageResizerSettings
{
    public bool Enabled { get; set; } = true;
    public string SelectedPresetName { get; set; } = "Medium";
    public int CustomWidth { get; set; } = 1920;
    public int CustomHeight { get; set; } = 1080;
    public ImageResizeMode ResizeMode { get; set; } = ImageResizeMode.Fit;
    public ImageOutputFormat OutputFormat { get; set; } = ImageOutputFormat.SameAsSource;
    public int JpegQuality { get; set; } = 90;
    public bool IgnoreOrientation { get; set; } = true;
    public bool ShrinkOnly { get; set; } = false;
    public string FileNameFormat { get; set; } = "{name} ({preset})";
}

public sealed class ClipboardManagerSettings
{
    public bool Enabled { get; set; } = true;
    public string Hotkey { get; set; } = "Win+Ctrl+Shift+V";
    public int MaxHistoryItems { get; set; } = 50;
    public bool SaveHistoryToDisk { get; set; } = true;
    public bool PasteImmediatelyOnSelect { get; set; } = true;
    public bool NormalizeKhmerWhitespace { get; set; } = true;
}

public sealed class FlowLauncherSettings
{
    public bool Enabled { get; set; } = true;
    public string Hotkey { get; set; } = "Alt+Space";
    public int MaxResults { get; set; } = 8;
    public bool EnableAppsProvider { get; set; } = true;
    public bool EnableCalculatorProvider { get; set; } = true;
    public bool EnableWebSearchProvider { get; set; } = true;
    public bool EnableSystemCommandsProvider { get; set; } = true;
    public bool EnableUnitoyActionsProvider { get; set; } = true;
    public List<CustomSlashCommand> CustomSlashCommands { get; set; } = new();
}

public sealed class MouseUtilitiesSettings
{
    public bool Enabled { get; set; } = true;

    // Find My Mouse (Double-tap Left Ctrl)
    public bool FindMyMouseEnabled { get; set; } = true;
    public int DoubleCtrlIntervalMs { get; set; } = 400;
    public int SpotlightRadius { get; set; } = 110;
    public int SpotlightDimOpacity { get; set; } = 58;
    public string SpotlightBorderHex { get; set; } = "#FFFFFF";

    // Mouse Highlighter (Click ripples)
    public bool HighlighterEnabled { get; set; } = true;
    public string HighlighterHotkey { get; set; } = "Win+Shift+H";
    public string HighlighterLeftColorHex { get; set; } = "#FFD54F";
    public string HighlighterRightColorHex { get; set; } = "#4FC3F7";
    public int HighlighterRadius { get; set; } = 24;
    public int HighlighterFadeMs { get; set; } = 300;

    // Mouse Crosshairs
    public bool CrosshairsEnabled { get; set; } = true;
    public string CrosshairsHotkey { get; set; } = "Win+Alt+P";
    public string CrosshairsColorHex { get; set; } = "#FF4D4F";
    public int CrosshairsOpacity { get; set; } = 75;
    public int CrosshairsThickness { get; set; } = 2;
    public int CrosshairsCenterRadius { get; set; } = 16;
}

public sealed class WindowSnapSettings
{
    public bool Enabled { get; set; } = true;
    public string PickerHotkey { get; set; } = "Win+Ctrl+Alt+S";
    public string LeftHalfHotkey { get; set; } = "Win+Ctrl+Alt+Left";
    public string RightHalfHotkey { get; set; } = "Win+Ctrl+Alt+Right";
    public string TopHalfHotkey { get; set; } = "Win+Ctrl+Alt+Up";
    public string BottomHalfHotkey { get; set; } = "Win+Ctrl+Alt+Down";
    public string LeftThirdHotkey { get; set; } = "Win+Ctrl+Alt+1";
    public string CenterThirdHotkey { get; set; } = "Win+Ctrl+Alt+2";
    public string RightThirdHotkey { get; set; } = "Win+Ctrl+Alt+3";
    public string CenterHotkey { get; set; } = "Win+Ctrl+Alt+C";
    public int GapPx { get; set; } = 8;
    public int CenterWidthPercent { get; set; } = 75;
    public int CenterHeightPercent { get; set; } = 82;
}

public sealed class HostsEditorSettings
{
    public bool Enabled { get; set; } = true;
    public bool AutoBackupOnSave { get; set; } = true;
}

public sealed class AutoClickerSettings
{
    public bool Enabled { get; set; } = true;
    public string Hotkey { get; set; } = "F6";
    public int Hours { get; set; } = 0;
    public int Minutes { get; set; } = 0;
    public int Seconds { get; set; } = 0;
    public int Milliseconds { get; set; } = 100;
    public bool EnableRandomOffset { get; set; } = false;
    public int RandomOffsetMs { get; set; } = 25;
    public ClickMouseButton MouseButton { get; set; } = ClickMouseButton.Left;
    public ClickType ClickType { get; set; } = ClickType.Single;
    public ClickRepeatMode RepeatMode { get; set; } = ClickRepeatMode.UntilStopped;
    public int RepeatCount { get; set; } = 100;
    public ClickPositionMode PositionMode { get; set; } = ClickPositionMode.CurrentLocation;
    public int FixedX { get; set; } = 0;
    public int FixedY { get; set; } = 0;

    // Macro Record & Replay
    public string RecordHotkey { get; set; } = "F7";
    public string PlayMacroHotkey { get; set; } = "F8";
    public bool MacroRepeatUntilStopped { get; set; } = false;
    public int MacroRepeatCount { get; set; } = 1;
    public List<AutoClickerMacroStep> RecordedSteps { get; set; } = new();
}
