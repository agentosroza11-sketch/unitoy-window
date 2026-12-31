using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using Microsoft.UI.Xaml.Input;
using Unitoy.Core.Services;
using Windows.System;

namespace Unitoy.App.Pages;

public sealed partial class MouseUtilitiesPage : Page
{
    private Microsoft.UI.Dispatching.DispatcherQueueTimer? _sliderSaveTimer;
    private bool _loading = true;
    private bool _savingSelf;

    public MouseUtilitiesPage()
    {
        InitializeComponent();
        Loaded += (_, _) =>
        {
            LoadFromSettings();
            App.Services.Localization.LanguageChanged -= OnLanguageChanged;
            App.Services.Localization.LanguageChanged += OnLanguageChanged;
            App.Services.Settings.SettingsChanged -= OnSettingsChanged;
            App.Services.Settings.SettingsChanged += OnSettingsChanged;
            App.Services.MouseUtilitiesStateChanged -= OnMouseUtilitiesStateChanged;
            App.Services.MouseUtilitiesStateChanged += OnMouseUtilitiesStateChanged;
        };
        Unloaded += (_, _) =>
        {
            _sliderSaveTimer?.Stop();
            App.Services.Localization.LanguageChanged -= OnLanguageChanged;
            App.Services.Settings.SettingsChanged -= OnSettingsChanged;
            App.Services.MouseUtilitiesStateChanged -= OnMouseUtilitiesStateChanged;
        };
    }

    private void OnLanguageChanged(Unitoy.Core.Models.AppLanguage _) => DispatcherQueue.TryEnqueue(ApplyLabels);
    private void OnSettingsChanged(Unitoy.Core.Models.AppSettings _)
    {
        if (_savingSelf) return;
        DispatcherQueue.TryEnqueue(LoadFromSettings);
    }
    private void OnMouseUtilitiesStateChanged() => DispatcherQueue.TryEnqueue(UpdateLiveButtons);

    private void LoadFromSettings()
    {
        _loading = true;
        var cfg = App.Services.Settings.Current.MouseUtilities;

        MasterEnabledToggle.IsOn = cfg.Enabled;

        FindEnabledToggle.IsOn = cfg.FindMyMouseEnabled;
        FindCol0.Value = cfg.SpotlightRadius;
        FindCol1.Value = cfg.SpotlightDimOpacity;
        FindCol2.Value = cfg.DoubleCtrlIntervalMs;

        HighlightEnabledToggle.IsOn = cfg.HighlighterEnabled;
        HlCol0.Hotkey = cfg.HighlighterHotkey;
        HlCol1.Text = cfg.HighlighterLeftColorHex;
        HlCol2.Text = cfg.HighlighterRightColorHex;
        HlSliderCol0.Value = cfg.HighlighterRadius;
        HlSliderCol1.Value = cfg.HighlighterFadeMs;

        CrosshairsEnabledToggle.IsOn = cfg.CrosshairsEnabled;
        ChTopCol0.Hotkey = cfg.CrosshairsHotkey;
        ChTopCol1.Text = cfg.CrosshairsColorHex;
        ChCol0.Value = cfg.CrosshairsOpacity;
        ChCol1.Value = cfg.CrosshairsThickness;
        ChCol2.Value = cfg.CrosshairsCenterRadius;

        ApplyLabels();
        _loading = false;
    }

    private void ApplyLabels()
    {
        var loc = App.Services.Localization;
        PageTitle.Text = loc["Nav.MouseUtilities"];
        PageDesc.Text = loc["Tool.MouseUtilities.Desc"];

        MasterEnabledTitle.Text = loc["MouseUtils.MasterEnable"];
        AutomationProperties.SetName(MasterEnabledToggle, loc["MouseUtils.MasterEnable"]);

        FindTitle.Text = loc["MouseUtils.FindTitle"];
        FindDesc.Text = loc["MouseUtils.FindDesc"];
        TestSpotlightBtn.Content = loc["MouseUtils.TestSpotlight"];
        FindEnabledToggle.Header = loc["MouseUtils.FindToggle"];
        FindEnabledToggle.OnContent = loc["Dashboard.Enabled"];
        FindEnabledToggle.OffContent = loc["Dashboard.Disabled"];
        FindCol0.Header = loc["MouseUtils.SpotlightRadius"];
        FindCol1.Header = loc["MouseUtils.SpotlightDim"];
        FindCol2.Header = loc["MouseUtils.DoubleCtrlMs"];

        HighlightTitle.Text = loc["MouseUtils.HighlightTitle"];
        HighlightDesc.Text = loc["MouseUtils.HighlightDesc"];
        HighlightEnabledToggle.Header = loc["MouseUtils.HighlightToggle"];
        HighlightEnabledToggle.OnContent = loc["Dashboard.Enabled"];
        HighlightEnabledToggle.OffContent = loc["Dashboard.Disabled"];
        HlCol0.Header = loc["Common.GlobalHotkey"];
        HlCol1.Header = loc["MouseUtils.LeftColor"];
        HlCol2.Header = loc["MouseUtils.RightColor"];
        HlSliderCol0.Header = loc["MouseUtils.HighlightRadius"];
        HlSliderCol1.Header = loc["MouseUtils.HighlightFade"];

        CrosshairsTitle.Text = loc["MouseUtils.CrosshairsTitle"];
        CrosshairsDesc.Text = loc["MouseUtils.CrosshairsDesc"];
        CrosshairsEnabledToggle.Header = loc["MouseUtils.CrosshairsToggle"];
        CrosshairsEnabledToggle.OnContent = loc["Dashboard.Enabled"];
        CrosshairsEnabledToggle.OffContent = loc["Dashboard.Disabled"];
        ChTopCol0.Header = loc["Common.GlobalHotkey"];
        ChTopCol1.Header = loc["MouseUtils.CrosshairsColor"];
        ChCol0.Header = loc["MouseUtils.CrosshairsOpacity"];
        ChCol1.Header = loc["MouseUtils.CrosshairsThickness"];
        ChCol2.Header = loc["MouseUtils.CrosshairsGap"];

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
        ApplyValuesToModel();
        if (_sliderSaveTimer is null)
        {
            _sliderSaveTimer = DispatcherQueue.CreateTimer();
            _sliderSaveTimer.Interval = TimeSpan.FromMilliseconds(250);
            _sliderSaveTimer.IsRepeating = false;
            _sliderSaveTimer.Tick += (_, _) => SaveSettings();
        }
        _sliderSaveTimer.Stop();
        _sliderSaveTimer.Start();
    }

    private void HighlightHotkey_Changed(string hotkey)
    {
        if (_loading) return;
        App.Services.Settings.Current.MouseUtilities.HighlighterHotkey = hotkey;
        SaveSelf();
        App.Services.NotifyHotkeysChanged();
    }

    private void CrosshairsHotkey_Changed(string hotkey)
    {
        if (_loading) return;
        App.Services.Settings.Current.MouseUtilities.CrosshairsHotkey = hotkey;
        SaveSelf();
        App.Services.NotifyHotkeysChanged();
    }

    private void ColorBox_KeyDown(object sender, KeyRoutedEventArgs e)
    {
        if (e.Key == VirtualKey.Enter)
        {
            CommitColorBoxes();
            e.Handled = true;
        }
    }

    private void ColorBox_LostFocus(object sender, RoutedEventArgs e)
    {
        if (_loading) return;
        CommitColorBoxes();
    }

    private void CommitColorBoxes()
    {
        var cfg = App.Services.Settings.Current.MouseUtilities;
        bool invalid = false;

        if (ColorConverterService.TryParseHex(HlCol1.Text.Trim(), out _, out _, out _))
            cfg.HighlighterLeftColorHex = HlCol1.Text.Trim().ToUpperInvariant();
        else
        {
            HlCol1.Text = cfg.HighlighterLeftColorHex;
            invalid = true;
        }

        if (ColorConverterService.TryParseHex(HlCol2.Text.Trim(), out _, out _, out _))
            cfg.HighlighterRightColorHex = HlCol2.Text.Trim().ToUpperInvariant();
        else
        {
            HlCol2.Text = cfg.HighlighterRightColorHex;
            invalid = true;
        }

        if (ColorConverterService.TryParseHex(ChTopCol1.Text.Trim(), out _, out _, out _))
            cfg.CrosshairsColorHex = ChTopCol1.Text.Trim().ToUpperInvariant();
        else
        {
            ChTopCol1.Text = cfg.CrosshairsColorHex;
            invalid = true;
        }

        if (invalid)
        {
            ValidationInfoBar.Message = App.Services.Localization["Mouse.InvalidHex"];
            ValidationInfoBar.IsOpen = true;
        }
        else
        {
            ValidationInfoBar.IsOpen = false;
        }

        SaveSelf();
    }

    private void ApplyValuesToModel()
    {
        var cfg = App.Services.Settings.Current.MouseUtilities;
        cfg.Enabled = MasterEnabledToggle.IsOn;
        cfg.FindMyMouseEnabled = FindEnabledToggle.IsOn;
        cfg.SpotlightRadius = (int)FindCol0.Value;
        cfg.SpotlightDimOpacity = (int)FindCol1.Value;
        cfg.DoubleCtrlIntervalMs = (int)FindCol2.Value;

        cfg.HighlighterEnabled = HighlightEnabledToggle.IsOn;
        cfg.HighlighterRadius = (int)HlSliderCol0.Value;
        cfg.HighlighterFadeMs = (int)HlSliderCol1.Value;

        cfg.CrosshairsEnabled = CrosshairsEnabledToggle.IsOn;
        cfg.CrosshairsOpacity = (int)ChCol0.Value;
        cfg.CrosshairsThickness = (int)ChCol1.Value;
        cfg.CrosshairsCenterRadius = (int)ChCol2.Value;
    }

    private void SaveSettings()
    {
        ApplyValuesToModel();
        SaveSelf();
    }

    private void SaveSelf()
    {
        _savingSelf = true;
        try { App.Services.Settings.Save(); }
        finally { _savingSelf = false; }
    }

    private void TestSpotlightBtn_Click(object sender, RoutedEventArgs e)
        => App.Services.TriggerFindMyMouse();

    private void ToggleHighlightBtn_Click(object sender, RoutedEventArgs e)
        => App.Services.TriggerToggleMouseHighlighter();

    private void ToggleCrosshairsBtn_Click(object sender, RoutedEventArgs e)
        => App.Services.TriggerToggleMouseCrosshairs();
}
