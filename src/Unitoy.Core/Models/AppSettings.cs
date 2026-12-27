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
    public AppLanguage Language { get; set; } = AppLanguage.Khmer;
    public AppThemeMode ThemeMode { get; set; } = AppThemeMode.System;
    public string ColorPaletteId { get; set; } = "angkor-night";
    public bool ShowShortcutHintsBar { get; set; } = true;
    public bool MinimizeToTray { get; set; } = true;
    public bool RunAtStartup { get; set; } = false;
    public bool StartMinimized { get; set; } = false;

    public string PrimaryFontFamily { get; set; } = "Segoe UI Variable";
    public string KhmerFallbackFont { get; set; } = "Leelawadee UI";
    public double BaseFontSize { get; set; } = 14.0;
    public double KhmerLineHeight { get; set; } = 1.45;

    public ColorPickerSettings ColorPicker { get; set; } = new();
    public ImageResizerSettings ImageResizer { get; set; } = new();
    public ClipboardManagerSettings ClipboardManager { get; set; } = new();
    public FlowLauncherSettings FlowLauncher { get; set; } = new();
    public PastePlainTextSettings PastePlainText { get; set; } = new();
    public AutoClickerSettings AutoClicker { get; set; } = new();
    public ForceDeleteSettings ForceDelete { get; set; } = new();
}

public sealed class ForceDeleteSettings
{
    public bool Enabled { get; set; } = true;
}

public sealed class ColorPickerSettings
{
    public bool Enabled { get; set; } = true;
    public string Hotkey { get; set; } = "Ctrl+Shift+P";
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
    public string Hotkey { get; set; } = "Ctrl+Shift+V";
    public int MaxHistoryItems { get; set; } = 50;
    public bool SaveHistoryToDisk { get; set; } = true;
    public bool PasteImmediatelyOnSelect { get; set; } = true;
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
}

public sealed class PastePlainTextSettings
{
    public bool Enabled { get; set; } = true;
    public string Hotkey { get; set; } = "Win+Ctrl+Shift+V";
    public bool RestoreOriginalClipboard { get; set; } = false;
    public bool NormalizeKhmerWhitespace { get; set; } = true;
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
