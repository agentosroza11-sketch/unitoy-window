using System.Globalization;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Unitoy.App.Services;
using Unitoy.Core.Models;

namespace Unitoy.App.Dialogs;

public sealed partial class SettingsDialog : ContentDialog
{
    private bool _initializing = true;
    private AppLanguage _pendingLanguage;
    private AppThemeMode _pendingTheme;

    public SettingsDialog()
    {
        InitializeComponent();

        var cfg = App.Services.Settings.Current;
        cfg.NormalizeTypography();
        _pendingLanguage = cfg.Language;
        _pendingTheme = cfg.ThemeMode;

        SettingsLanguageCombo.SelectedIndex = _pendingLanguage == AppLanguage.Khmer ? 0 : 1;
        SettingsThemeCombo.SelectedIndex = _pendingTheme switch
        {
            AppThemeMode.Dark => 1,
            AppThemeMode.Light => 2,
            _ => 0
        };

        PrimaryFontCombo.Text = cfg.PrimaryFontFamily;
        KhmerFontCombo.Text = cfg.KhmerFallbackFont;
        FontSizeBox.Value = cfg.BaseFontSize;
        KhmerLineHeightBox.Value = cfg.KhmerLineHeight;

        RunAtStartupToggle.IsOn = Core.Services.StartupService.IsRunAtStartupEnabled();
        StartMinimizedToggle.IsOn = cfg.StartMinimized;
        SettingsHintsBarToggle.IsOn = cfg.ShowShortcutHintsBar;
        MinimizeToTrayToggle.IsOn = cfg.MinimizeToTray;

        PrimaryButtonClick += SettingsDialog_PrimaryButtonClick;
        _initializing = false;

        ApplyLocalizedText();
        UpdateFontPreview();
    }

    private void ApplyLocalizedText()
    {
        var map = _pendingLanguage == AppLanguage.Khmer
            ? Core.Services.LocalizationService.KhmerStrings
            : Core.Services.LocalizationService.EnglishStrings;

        string T(string k) => map.TryGetValue(k, out var v) ? v : k;

        DialogTitleText.Text = T("Settings.Title");
        PrimaryButtonText = T("Settings.Apply");
        CloseButtonText = T("Common.Cancel");
        AutomationProperties.SetName(SettingsModalCloseButton, T("Settings.Close"));

        TabAppearance.Text = T("Settings.Tab.Appearance");
        TabBehavior.Text = T("Settings.SystemSection");
        TabAbout.Text = T("Settings.Tab.About");

        LangLabel.Text = T("Settings.Language");
        LangDesc.Text = T("Settings.LanguageDesc");
        ThemeLabel.Text = T("Settings.AppTheme");
        ThemeDesc.Text = T("Settings.AppThemeDesc");
        ThemeSystemItem.Content = T("Settings.Theme.System");
        ThemeDarkItem.Content = T("Settings.Theme.Dark");
        ThemeLightItem.Content = T("Settings.Theme.Light");

        ShowHintsBarTitle.Text = T("Settings.ShowHintsBarTitle");
        ShowHintsBarDesc.Text = T("Settings.ShowHintsBarDesc");

        TypographyHeaderText.Text = T("Settings.TypographyHeader");
        PrimaryFontLabel.Text = T("Settings.PrimaryFont");
        KhmerFontLabel.Text = T("Settings.KhmerFont");
        FontSizeLabel.Text = T("Settings.FontSize");
        LineHeightLabel.Text = T("Settings.KhmerLineHeight");
        TypographyPreviewText.Text = T("Settings.TypographyPreview");
        ResetTypographyButton.Content = T("Settings.TypographyReset");

        RunAtStartupTitle.Text = T("Settings.RunAtStartup");
        RunAtStartupDesc.Text = T("Settings.RunAtStartupDesc");
        StartMinimizedTitle.Text = T("Settings.StartMinimized");
        StartMinimizedDesc.Text = T("Settings.StartMinimizedDesc");
        MinimizeToTrayTitle.Text = T("Settings.MinimizeToTray");
        MinimizeToTrayDesc.Text = T("Settings.MinimizeToTrayDesc");
        ShellExtHeaderText.Text = T("Settings.ShellExtHeader");
        ShellExtDescText.Text = T("Settings.ShellExtDesc");
        RegisterShellExtBtn.Content = T("Settings.ShellExtBtn");

        AboutVersionText.Text = string.Format(T("Settings.VersionFormat"), Core.AppInfo.Version);
        AboutToolsListText.Text = T("Settings.AboutToolsList");
        CopyrightLine1.Text = T("Settings.Copyright1");
        CopyrightLine2.Text = T("Settings.Copyright2");

        AutomationProperties.SetName(SettingsLanguageCombo, T("Settings.Language"));
        AutomationProperties.SetName(SettingsThemeCombo, T("Settings.AppTheme"));
        AutomationProperties.SetName(SettingsHintsBarToggle, T("Settings.ShowHintsBarTitle"));
        AutomationProperties.SetName(PrimaryFontCombo, T("Settings.PrimaryFont"));
        AutomationProperties.SetName(KhmerFontCombo, T("Settings.KhmerFont"));
        AutomationProperties.SetName(FontSizeBox, T("Settings.FontSize"));
        AutomationProperties.SetName(KhmerLineHeightBox, T("Settings.KhmerLineHeight"));
        AutomationProperties.SetName(RunAtStartupToggle, T("Settings.RunAtStartup"));
        AutomationProperties.SetName(StartMinimizedToggle, T("Settings.StartMinimized"));
        AutomationProperties.SetName(MinimizeToTrayToggle, T("Settings.MinimizeToTray"));
    }

    private string ReadComboFont(ComboBox combo, string fallback)
    {
        if (!string.IsNullOrWhiteSpace(combo.Text))
            return combo.Text.Trim();
        if (combo.SelectedItem is ComboBoxItem item && item.Content is string s && !string.IsNullOrWhiteSpace(s))
            return s.Trim();
        return fallback;
    }

    private void UpdateFontPreview()
    {
        if (TypographyPreviewText is null || TypographySummaryText is null) return;

        string primary = ReadComboFont(PrimaryFontCombo, AppSettings.DefaultPrimaryFont);
        string khmer = ReadComboFont(KhmerFontCombo, AppSettings.DefaultKhmerFont);
        double size = double.IsNaN(FontSizeBox.Value)
            ? AppSettings.DefaultFontSize
            : Math.Clamp(FontSizeBox.Value, 8.0, 24.0);
        double mult = double.IsNaN(KhmerLineHeightBox.Value)
            ? AppSettings.DefaultLineHeightMultiplier
            : Math.Clamp(KhmerLineHeightBox.Value, 1.0, 2.2);
        double lineHeight = Math.Round(size * mult, 2);

        string composite = string.Equals(primary, khmer, StringComparison.OrdinalIgnoreCase)
            ? primary
            : $"{primary}, {khmer}";

        TypographyPreviewText.FontFamily = new FontFamily(composite);
        TypographyPreviewText.FontSize = size;
        TypographyPreviewText.LineHeight = lineHeight;

        var map = _pendingLanguage == AppLanguage.Khmer
            ? Core.Services.LocalizationService.KhmerStrings
            : Core.Services.LocalizationService.EnglishStrings;
        string summaryFmt = map.TryGetValue("Settings.TypographySummary", out var fmt)
            ? fmt
            : "Primary: {0} • Khmer: {1} • Size: {2:0.#} • Line Height: {3:0.##} ({4:0.##}px)";

        TypographySummaryText.Text = string.Format(
            CultureInfo.InvariantCulture,
            summaryFmt,
            primary, khmer, size, mult, lineHeight);
    }

    private void SettingsSelectorBar_SelectionChanged(SelectorBar sender, SelectorBarSelectionChangedEventArgs args)
    {
        if (AppearanceSection is null || BehaviorSection is null || AboutSection is null) return;
        string tag = sender.SelectedItem?.Tag?.ToString() ?? "appearance";

        AppearanceSection.Visibility = tag == "appearance" ? Visibility.Visible : Visibility.Collapsed;
        BehaviorSection.Visibility = tag == "behavior" ? Visibility.Visible : Visibility.Collapsed;
        AboutSection.Visibility = tag == "about" ? Visibility.Visible : Visibility.Collapsed;
    }

    private void LanguageCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_initializing) return;
        _pendingLanguage = SettingsLanguageCombo.SelectedIndex == 0 ? AppLanguage.Khmer : AppLanguage.English;
        ApplyLocalizedText();
        UpdateFontPreview();
    }

    private void AppThemeCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_initializing) return;
        _pendingTheme = SettingsThemeCombo.SelectedIndex switch
        {
            1 => AppThemeMode.Dark,
            2 => AppThemeMode.Light,
            _ => AppThemeMode.System
        };
        RequestedTheme = ThemeHelper.ResolveElementTheme(_pendingTheme);
    }

    private void TypographyCombo_Changed(object sender, SelectionChangedEventArgs e)
    {
        if (!_initializing)
        {
            if (sender is ComboBox combo && combo.SelectedItem is ComboBoxItem item && item.Content is string text)
            {
                combo.Text = text;
            }
            UpdateFontPreview();
        }
    }

    private void TypographyCombo_TextSubmitted(ComboBox sender, ComboBoxTextSubmittedEventArgs args)
    {
        if (!_initializing)
        {
            sender.Text = args.Text;
            UpdateFontPreview();
        }
    }

    private void TypographyControl_LostFocus(object sender, RoutedEventArgs e)
    {
        if (!_initializing) UpdateFontPreview();
    }

    private void FontPreview_NumberChanged(NumberBox sender, NumberBoxValueChangedEventArgs args)
    {
        if (!_initializing) UpdateFontPreview();
    }

    private void ResetTypographyButton_Click(object sender, RoutedEventArgs e)
    {
        _initializing = true;
        PrimaryFontCombo.SelectedIndex = 0;
        PrimaryFontCombo.Text = AppSettings.DefaultPrimaryFont;
        KhmerFontCombo.SelectedIndex = 0;
        KhmerFontCombo.Text = AppSettings.DefaultKhmerFont;
        FontSizeBox.Value = AppSettings.DefaultFontSize;
        KhmerLineHeightBox.Value = AppSettings.DefaultLineHeightMultiplier;
        _initializing = false;
        UpdateFontPreview();
    }

    private void SettingsDialog_PrimaryButtonClick(ContentDialog sender, ContentDialogButtonClickEventArgs args)
    {
        var cfg = App.Services.Settings.Current;
        cfg.Language = _pendingLanguage;
        cfg.ThemeMode = _pendingTheme;
        cfg.PrimaryFontFamily = ReadComboFont(PrimaryFontCombo, AppSettings.DefaultPrimaryFont);
        cfg.KhmerFallbackFont = ReadComboFont(KhmerFontCombo, AppSettings.DefaultKhmerFont);
        cfg.BaseFontSize = double.IsNaN(FontSizeBox.Value) ? AppSettings.DefaultFontSize : FontSizeBox.Value;
        cfg.KhmerLineHeight = double.IsNaN(KhmerLineHeightBox.Value) ? AppSettings.DefaultLineHeightMultiplier : KhmerLineHeightBox.Value;
        cfg.NormalizeTypography();
        cfg.ShowShortcutHintsBar = SettingsHintsBarToggle.IsOn;
        cfg.MinimizeToTray = MinimizeToTrayToggle.IsOn;
        cfg.RunAtStartup = RunAtStartupToggle.IsOn;
        cfg.StartMinimized = StartMinimizedToggle.IsOn;

        var exePath = Environment.ProcessPath ?? Path.Combine(AppContext.BaseDirectory, "Unitoy.App.exe");
        Core.Services.StartupService.SetRunAtStartup(cfg.RunAtStartup, exePath, cfg.StartMinimized);

        App.ApplyTypographyResources(cfg);
        App.Services.Localization.CurrentLanguage = cfg.Language;
        App.Services.Settings.Save();
    }

    private void RegisterShellExtBtn_Click(object sender, RoutedEventArgs e)
    {
        ShellIntegration.Apply();
        var map = _pendingLanguage == AppLanguage.Khmer
            ? Core.Services.LocalizationService.KhmerStrings
            : Core.Services.LocalizationService.EnglishStrings;
        ShellExtInfoBar.Title = map.TryGetValue("Settings.ShellExtDone", out var done) ? done : "Done";
        ShellExtInfoBar.IsOpen = true;
    }

    private void ModalCloseButton_Click(object sender, RoutedEventArgs e) => Hide();
}
