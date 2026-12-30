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
        _pendingLanguage = cfg.Language;
        _pendingTheme = cfg.ThemeMode;

        LanguageCombo.SelectedIndex = _pendingLanguage == AppLanguage.Khmer ? 0 : 1;
        AppThemeCombo.SelectedIndex = _pendingTheme switch
        {
            AppThemeMode.Dark => 1,
            AppThemeMode.Light => 2,
            _ => 0
        };

        PrimaryFontBox.Text = cfg.PrimaryFontFamily;
        KhmerFontBox.Text = cfg.KhmerFallbackFont;
        FontSizeBox.Value = cfg.BaseFontSize;
        KhmerLineHeightBox.Value = cfg.KhmerLineHeight;

        RunAtStartupToggle.IsOn = cfg.RunAtStartup || Core.Services.StartupService.IsRunAtStartupEnabled();
        StartMinimizedToggle.IsOn = cfg.StartMinimized;
        ShowHintsBarToggle.IsOn = cfg.ShowShortcutHintsBar;
        MinimizeToTrayToggle.IsOn = cfg.MinimizeToTray;

        PrimaryButtonClick += SettingsDialog_PrimaryButtonClick;
        _initializing = false;
        SidebarList.SelectedIndex = 0;

        RefreshLocalizedText();
        UpdateFontPreview();
    }

    private void RefreshLocalizedText()
    {
        var map = _pendingLanguage == AppLanguage.Khmer
            ? Core.Services.LocalizationService.KhmerStrings
            : Core.Services.LocalizationService.EnglishStrings;

        string T(string k) => map.TryGetValue(k, out var v) ? v : k;

        DialogTitleText.Text = T("Settings.Title");
        PrimaryButtonText = T("Settings.Apply");
        CloseButtonText = T("Settings.Close");
        AutomationProperties.SetName(ModalCloseButton, T("Settings.Close"));

        NavAppearanceItem.Content = T("Settings.Tab.Appearance");
        NavFontsItem.Content = T("Settings.Tab.FontsKhmer");
        NavBehaviorItem.Content = T("Settings.Tab.Behavior");
        NavAboutItem.Content = T("Settings.Tab.About");
        SidebarLangButton.Content = T("Lang.SwitchButton");

        LangLabel.Text = T("Settings.Language");
        ThemeLabel.Text = T("Settings.AppTheme");
        ThemeSystemItem.Content = T("Settings.Theme.System");
        ThemeDarkItem.Content = T("Settings.Theme.Dark");
        ThemeLightItem.Content = T("Settings.Theme.Light");

        PrimaryFontBox.Header = T("Settings.PrimaryFont");
        KhmerFontBox.Header = T("Settings.KhmerFont");
        FontSizeBox.Header = T("Settings.FontSize");
        KhmerLineHeightBox.Header = T("Settings.KhmerLineHeight");
        GlyphInfoBar.Title = T("Settings.GlyphCheckTitle");
        GlyphInfoBar.Message = T("Settings.GlyphCheckMsg");

        RunAtStartupToggle.Header = T("Settings.RunAtStartup");
        StartMinimizedToggle.Header = T("Settings.StartMinimized");
        ShowHintsBarToggle.Header = T("Settings.ShowHintsBar");
        MinimizeToTrayToggle.Header = T("Settings.MinimizeToTray");
        ShellExtHeaderText.Text = T("Settings.ShellExtHeader");
        RegisterShellExtBtn.Content = T("Settings.ShellExtBtn");

        AboutVersionText.Text = string.Format(T("Settings.VersionFormat"), Core.AppInfo.Version);
        CopyrightLine1.Text = T("Settings.Copyright1");
        CopyrightLine2.Text = T("Settings.Copyright2");
    }

    private void UpdateFontPreview()
    {
        if (KhmerSamplePreview is null) return;
        string primary = string.IsNullOrWhiteSpace(PrimaryFontBox.Text) ? "Segoe UI" : PrimaryFontBox.Text.Trim();
        string khmer = string.IsNullOrWhiteSpace(KhmerFontBox.Text) ? "AgentosUI" : KhmerFontBox.Text.Trim();
        double size = double.IsNaN(FontSizeBox.Value) ? 11.0 : Math.Clamp(FontSizeBox.Value, 9.0, 20.0);
        double lh = double.IsNaN(KhmerLineHeightBox.Value) ? 1.25 : Math.Clamp(KhmerLineHeightBox.Value, 1.0, 2.0);

        KhmerSamplePreview.FontFamily = new FontFamily($"{primary}, {khmer}");
        KhmerSamplePreview.FontSize = size;
        KhmerSamplePreview.LineHeight = Math.Round(size * lh, 1);
    }

    private void FontPreview_Changed(object sender, TextChangedEventArgs e)
    {
        if (!_initializing) UpdateFontPreview();
    }

    private void FontPreview_NumberChanged(NumberBox sender, NumberBoxValueChangedEventArgs args)
    {
        if (!_initializing) UpdateFontPreview();
    }

    private void SidebarList_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_initializing || AppearanceSection is null || FontsSection is null || BehaviorSection is null || AboutSection is null)
            return;
        if (SidebarList.SelectedItem is not ListViewItem item) return;
        string tag = item.Tag?.ToString() ?? "appearance";

        AppearanceSection.Visibility = tag == "appearance" ? Visibility.Visible : Visibility.Collapsed;
        FontsSection.Visibility = tag == "fonts" ? Visibility.Visible : Visibility.Collapsed;
        BehaviorSection.Visibility = tag == "behavior" ? Visibility.Visible : Visibility.Collapsed;
        AboutSection.Visibility = tag == "about" ? Visibility.Visible : Visibility.Collapsed;
    }

    private void SidebarLangButton_Click(object sender, RoutedEventArgs e)
    {
        _pendingLanguage = _pendingLanguage == AppLanguage.Khmer ? AppLanguage.English : AppLanguage.Khmer;
        _initializing = true;
        LanguageCombo.SelectedIndex = _pendingLanguage == AppLanguage.Khmer ? 0 : 1;
        _initializing = false;
        RefreshLocalizedText();
    }

    private void LanguageCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_initializing) return;
        _pendingLanguage = LanguageCombo.SelectedIndex == 0 ? AppLanguage.Khmer : AppLanguage.English;
        RefreshLocalizedText();
    }

    private void AppThemeCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_initializing) return;
        _pendingTheme = AppThemeCombo.SelectedIndex switch
        {
            1 => AppThemeMode.Dark,
            2 => AppThemeMode.Light,
            _ => AppThemeMode.System
        };
        RequestedTheme = ThemeHelper.ResolveElementTheme(_pendingTheme);
    }

    private void SettingsDialog_PrimaryButtonClick(ContentDialog sender, ContentDialogButtonClickEventArgs args)
    {
        var cfg = App.Services.Settings.Current;
        cfg.Language = _pendingLanguage;
        cfg.ThemeMode = _pendingTheme;
        cfg.PrimaryFontFamily = string.IsNullOrWhiteSpace(PrimaryFontBox.Text) ? "Segoe UI" : PrimaryFontBox.Text.Trim();
        cfg.KhmerFallbackFont = string.IsNullOrWhiteSpace(KhmerFontBox.Text) ? "AgentosUI" : KhmerFontBox.Text.Trim();
        cfg.BaseFontSize = double.IsNaN(FontSizeBox.Value) ? 11.0 : FontSizeBox.Value;
        cfg.KhmerLineHeight = double.IsNaN(KhmerLineHeightBox.Value) ? 1.25 : KhmerLineHeightBox.Value;
        cfg.ShowShortcutHintsBar = ShowHintsBarToggle.IsOn;
        cfg.MinimizeToTray = MinimizeToTrayToggle.IsOn;
        cfg.RunAtStartup = RunAtStartupToggle.IsOn;
        cfg.StartMinimized = StartMinimizedToggle.IsOn;

        var exePath = Environment.ProcessPath ?? System.IO.Path.Combine(AppContext.BaseDirectory, "Unitoy.App.exe");
        Core.Services.StartupService.SetRunAtStartup(cfg.RunAtStartup, exePath, cfg.StartMinimized);

        App.Services.Localization.CurrentLanguage = cfg.Language;
        App.Services.Settings.Save();
    }

    private void RegisterShellExtBtn_Click(object sender, RoutedEventArgs e)
    {
        ShellIntegration.Apply();
        ShellExtInfoBar.Title = App.Services.Localization["Settings.ShellExtDone"];
        ShellExtInfoBar.IsOpen = true;
    }

    private void ModalCloseButton_Click(object sender, RoutedEventArgs e) => Hide();
}
