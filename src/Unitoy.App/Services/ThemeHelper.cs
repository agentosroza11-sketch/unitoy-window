using Microsoft.UI;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Media;
using Unitoy.Core.Models;
using Unitoy.Core.Services;
using Windows.UI;
using Windows.UI.ViewManagement;

namespace Unitoy.App.Services;

public static class ThemeHelper
{
    public static ElementTheme ResolveElementTheme(AppThemeMode mode) => mode switch
    {
        AppThemeMode.Dark => ElementTheme.Dark,
        AppThemeMode.Light => ElementTheme.Light,
        _ => ElementTheme.Default
    };

    public static bool IsEffectivelyDark(AppThemeMode mode)
    {
        if (mode == AppThemeMode.Dark) return true;
        if (mode == AppThemeMode.Light) return false;

        try
        {
            var uiSettings = new UISettings();
            var bg = uiSettings.GetColorValue(UIColorType.Background);
            return (bg.R + bg.G + bg.B) < 384;
        }
        catch
        {
            return true;
        }
    }

    public static void ApplyTitleBarColors(AppWindow appWindow, AppThemeMode mode)
    {
        if (!AppWindowTitleBar.IsCustomizationSupported()) return;

        bool dark = IsEffectivelyDark(mode);
        var tb = appWindow.TitleBar;
        tb.ButtonBackgroundColor = Colors.Transparent;
        tb.ButtonInactiveBackgroundColor = Colors.Transparent;
        tb.ButtonForegroundColor = dark ? Color.FromArgb(255, 240, 240, 240) : Color.FromArgb(255, 28, 28, 28);
        tb.ButtonHoverForegroundColor = dark ? Colors.White : Colors.Black;
        tb.ButtonHoverBackgroundColor = dark
            ? Color.FromArgb(28, 255, 255, 255)
            : Color.FromArgb(20, 0, 0, 0);
        tb.ButtonPressedBackgroundColor = dark
            ? Color.FromArgb(44, 255, 255, 255)
            : Color.FromArgb(36, 0, 0, 0);
        tb.ButtonInactiveForegroundColor = dark
            ? Color.FromArgb(140, 240, 240, 240)
            : Color.FromArgb(140, 28, 28, 28);
    }

    public static Color ParseHexColor(string hex, Color fallback)
    {
        if (ColorConverterService.TryParseHex(hex, out var r, out var g, out var b))
        {
            return Color.FromArgb(255, r, g, b);
        }
        return fallback;
    }

    public static SolidColorBrush BrushFromHex(string hex, Color fallback)
        => new(ParseHexColor(hex, fallback));
}
