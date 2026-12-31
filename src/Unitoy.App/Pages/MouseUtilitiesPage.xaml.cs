using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using Unitoy.Core.Services;

namespace Unitoy.App.Pages;

public sealed partial class MouseUtilitiesPage : Page
{
    private bool _loading = true;

    public MouseUtilitiesPage()
    {
        InitializeComponent();
        Loaded += (_, _) =>
        {
            LoadFromSettings();
            App.Services.Localization.LanguageChanged -= OnLanguageChanged;
            App.Services.Localization.LanguageChanged += OnLanguageChanged;
            App.Services.MouseUtilitiesStateChanged -= OnMouseUtilitiesStateChanged;
            App.Services.MouseUtilitiesStateChanged += OnMouseUtilitiesStateChanged;
        };
        Unloaded += (_, _) =>
        {
            App.Services.Localization.LanguageChanged -= OnLanguageChanged;
            App.Services.MouseUtilitiesStateChanged -= OnMouseUtilitiesStateChanged;
        };
    }

    private void OnLanguageChanged(Unitoy.Core.Models.AppLanguage _) => DispatcherQueue.TryEnqueue(ApplyLabels);
    private void OnMouseUtilitiesStateChanged() => DispatcherQueue.TryEnqueue(UpdateLiveButtons);

    private void LoadFromSettings()
    {
        _loading = true;
        var cfg = App.Services.Settings.Current.MouseUtilities;

        MasterEnabledToggle.IsOn = cfg.Enabled;

        FindEnabledToggle.IsOn = cfg.FindMyMouseEnabled;
        SpotlightRadiusSlider.Value = cfg.SpotlightRadius;
        SpotlightDimSlider.Value = cfg.SpotlightDimOpacity;
        DoubleCtrlMsSlider.Value = cfg.DoubleCtrlIntervalMs;

        HighlightEnabledToggle.IsOn = cfg.HighlighterEnabled;
        HighlightHotkeyPicker.Hotkey = cfg.HighlighterHotkey;
        HighlightLeftColorBox.Text = cfg.HighlighterLeftColorHex;
        HighlightRightColorBox.Text = cfg.HighlighterRightColorHex;
        HighlightRadiusSlider.Value = cfg.HighlighterRadius;
        HighlightFadeSlider.Value = cfg.HighlighterFadeMs;

        CrosshairsEnabledToggle.IsOn = cfg.CrosshairsEnabled;
        CrosshairsHotkeyPicker.Hotkey = cfg.CrosshairsHotkey;
        CrosshairsColorBox.Text = cfg.CrosshairsColorHex;
        CrosshairsOpacitySlider.Value = cfg.CrosshairsOpacity;
        CrosshairsThicknessSlider.Value = cfg.CrosshairsThickness;
        CrosshairsGapSlider.Value = cfg.CrosshairsCenterRadius;

        ApplyLabels();
        _loading = false;
    }

    private void ApplyLabels()
    {
        var loc = App.Services.Localization;
        PageTitle.Text = loc["Nav.MouseUtilities"];
        PageDesc.Text = loc["Tool.MouseUtilities.Desc"];

        MasterEnabledToggle.Header = loc["MouseUtils.MasterEnable"];
        MasterEnabledToggle.OnContent = loc["Dashboard.Enabled"];
        MasterEnabledToggle.OffContent = loc["Dashboard.Disabled"];

        FindTitle.Text = loc["MouseUtils.FindTitle"];
        FindDesc.Text = loc["MouseUtils.FindDesc"];
        TestSpotlightBtn.Content = loc["MouseUtils.TestSpotlight"];
        FindEnabledToggle.Header = loc["MouseUtils.FindToggle"];
        FindEnabledToggle.OnContent = loc["Dashboard.Enabled"];
        FindEnabledToggle.OffContent = loc["Dashboard.Disabled"];
        SpotlightRadiusSlider.Header = loc["MouseUtils.SpotlightRadius"];
        SpotlightDimSlider.Header = loc["MouseUtils.SpotlightDim"];
        DoubleCtrlMsSlider.Header = loc["MouseUtils.DoubleCtrlMs"];

        HighlightTitle.Text = loc["MouseUtils.HighlightTitle"];
        HighlightDesc.Text = loc["MouseUtils.HighlightDesc"];
        HighlightEnabledToggle.Header = loc["MouseUtils.HighlightToggle"];
        HighlightEnabledToggle.OnContent = loc["Dashboard.Enabled"];
        HighlightEnabledToggle.OffContent = loc["Dashboard.Disabled"];
        HighlightHotkeyPicker.Header = loc["Common.GlobalHotkey"];
        HighlightLeftColorBox.Header = loc["MouseUtils.LeftColor"];
        HighlightRightColorBox.Header = loc["MouseUtils.RightColor"];
        HighlightRadiusSlider.Header = loc["MouseUtils.HighlightRadius"];
        HighlightFadeSlider.Header = loc["MouseUtils.HighlightFade"];

        CrosshairsTitle.Text = loc["MouseUtils.CrosshairsTitle"];
        CrosshairsDesc.Text = loc["MouseUtils.CrosshairsDesc"];
        CrosshairsEnabledToggle.Header = loc["MouseUtils.CrosshairsToggle"];
        CrosshairsEnabledToggle.OnContent = loc["Dashboard.Enabled"];
        CrosshairsEnabledToggle.OffContent = loc["Dashboard.Disabled"];
        CrosshairsHotkeyPicker.Header = loc["Common.GlobalHotkey"];
        CrosshairsColorBox.Header = loc["MouseUtils.CrosshairsColor"];
        CrosshairsOpacitySlider.Header = loc["MouseUtils.CrosshairsOpacity"];
        CrosshairsThicknessSlider.Header = loc["MouseUtils.CrosshairsThickness"];
        CrosshairsGapSlider.Header = loc["MouseUtils.CrosshairsGap"];

        UpdateLiveButtons();
    }

    private void UpdateLiveButtons()
    {
        var loc = App.Services.Localization;
        bool hl = App.MainWindowInstance?.MouseUtilities?.IsHighlighterActive == true;
        bool ch = App.MainWindowInstance?.MouseUtilities?.IsCrosshairsActive == true;

        ToggleHighlightBtn.Content = hl ? loc["MouseUtils.StopActive"] : loc["MouseUtils.StartActive"];
        ToggleCrosshairsBtn.Content = ch ? loc["MouseUtils.StopActive"] : loc["MouseUtils.StartActive"];
    }

    private void Settings_Changed(object sender, RoutedEventArgs e)
    {
        if (_loading) return;
        SaveSettings();
    }

    private void Slider_Changed(object sender, RangeBaseValueChangedEventArgs e)
    {
        if (_loading) return;
        SaveSettings();
    }

    private void HighlightHotkey_Changed(string hotkey)
    {
        if (_loading) return;
        App.Services.Settings.Current.MouseUtilities.HighlighterHotkey = hotkey;
        App.Services.Settings.Save();
        App.Services.NotifyHotkeysChanged();
    }

    private void CrosshairsHotkey_Changed(string hotkey)
    {
        if (_loading) return;
        App.Services.Settings.Current.MouseUtilities.CrosshairsHotkey = hotkey;
        App.Services.Settings.Save();
        App.Services.NotifyHotkeysChanged();
    }

    private void ColorBox_LostFocus(object sender, RoutedEventArgs e)
    {
        if (_loading) return;
        var cfg = App.Services.Settings.Current.MouseUtilities;

        if (ColorConverterService.TryParseHex(HighlightLeftColorBox.Text.Trim(), out _, out _, out _))
            cfg.HighlighterLeftColorHex = HighlightLeftColorBox.Text.Trim().ToUpperInvariant();
        else
            HighlightLeftColorBox.Text = cfg.HighlighterLeftColorHex;

        if (ColorConverterService.TryParseHex(HighlightRightColorBox.Text.Trim(), out _, out _, out _))
            cfg.HighlighterRightColorHex = HighlightRightColorBox.Text.Trim().ToUpperInvariant();
        else
            HighlightRightColorBox.Text = cfg.HighlighterRightColorHex;

        if (ColorConverterService.TryParseHex(CrosshairsColorBox.Text.Trim(), out _, out _, out _))
            cfg.CrosshairsColorHex = CrosshairsColorBox.Text.Trim().ToUpperInvariant();
        else
            CrosshairsColorBox.Text = cfg.CrosshairsColorHex;

        App.Services.Settings.Save();
    }

    private void SaveSettings()
    {
        var cfg = App.Services.Settings.Current.MouseUtilities;
        cfg.Enabled = MasterEnabledToggle.IsOn;
        cfg.FindMyMouseEnabled = FindEnabledToggle.IsOn;
        cfg.SpotlightRadius = (int)SpotlightRadiusSlider.Value;
        cfg.SpotlightDimOpacity = (int)SpotlightDimSlider.Value;
        cfg.DoubleCtrlIntervalMs = (int)DoubleCtrlMsSlider.Value;

        cfg.HighlighterEnabled = HighlightEnabledToggle.IsOn;
        cfg.HighlighterRadius = (int)HighlightRadiusSlider.Value;
        cfg.HighlighterFadeMs = (int)HighlightFadeSlider.Value;

        cfg.CrosshairsEnabled = CrosshairsEnabledToggle.IsOn;
        cfg.CrosshairsOpacity = (int)CrosshairsOpacitySlider.Value;
        cfg.CrosshairsThickness = (int)CrosshairsThicknessSlider.Value;
        cfg.CrosshairsCenterRadius = (int)CrosshairsGapSlider.Value;

        App.Services.Settings.Save();
    }

    private void TestSpotlightBtn_Click(object sender, RoutedEventArgs e)
        => App.Services.TriggerFindMyMouse();

    private void ToggleHighlightBtn_Click(object sender, RoutedEventArgs e)
        => App.Services.TriggerToggleMouseHighlighter();

    private void ToggleCrosshairsBtn_Click(object sender, RoutedEventArgs e)
        => App.Services.TriggerToggleMouseCrosshairs();
}
