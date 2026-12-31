using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using Unitoy.Core.Services;

namespace Unitoy.App.Pages;

public sealed partial class WindowSnapPage : Page
{
    private Microsoft.UI.Dispatching.DispatcherQueueTimer? _sliderSaveTimer;
    private bool _loading = true;
    private bool _savingSelf;

    public WindowSnapPage()
    {
        InitializeComponent();
        Loaded += (_, _) =>
        {
            LoadFromSettings();
            App.Services.Localization.LanguageChanged -= OnLanguageChanged;
            App.Services.Localization.LanguageChanged += OnLanguageChanged;
            App.Services.Settings.SettingsChanged -= OnSettingsChanged;
            App.Services.Settings.SettingsChanged += OnSettingsChanged;
        };
        Unloaded += (_, _) =>
        {
            _sliderSaveTimer?.Stop();
            App.Services.Localization.LanguageChanged -= OnLanguageChanged;
            App.Services.Settings.SettingsChanged -= OnSettingsChanged;
        };
    }

    private void OnLanguageChanged(Unitoy.Core.Models.AppLanguage _) => DispatcherQueue.TryEnqueue(ApplyLabels);
    private void OnSettingsChanged(Unitoy.Core.Models.AppSettings _)
    {
        if (_savingSelf) return;
        DispatcherQueue.TryEnqueue(LoadFromSettings);
    }

    private void LoadFromSettings()
    {
        _loading = true;
        var cfg = App.Services.Settings.Current.WindowSnap;

        EnabledToggle.IsOn = cfg.Enabled;
        GapSlider.Value = cfg.GapPx;
        CenterWidthSlider.Value = cfg.CenterWidthPercent;
        CenterHeightSlider.Value = cfg.CenterHeightPercent;

        PickerHotkeyBox.Hotkey = cfg.PickerHotkey;
        LeftHalfBox.Hotkey = cfg.LeftHalfHotkey;
        RightHalfBox.Hotkey = cfg.RightHalfHotkey;
        TopHalfBox.Hotkey = cfg.TopHalfHotkey;
        BottomHalfBox.Hotkey = cfg.BottomHalfHotkey;
        CenterHotkeyBox.Hotkey = cfg.CenterHotkey;
        LeftThirdBox.Hotkey = cfg.LeftThirdHotkey;
        CenterThirdBox.Hotkey = cfg.CenterThirdHotkey;
        RightThirdBox.Hotkey = cfg.RightThirdHotkey;

        ApplyLabels();
        _loading = false;
    }

    private void ApplyLabels()
    {
        var loc = App.Services.Localization;
        PageTitle.Text = loc["Nav.WindowSnap"];
        PageDesc.Text = loc["Tool.WindowSnap.Desc"];
        OpenPickerBtn.Content = loc["WindowSnap.OpenPicker"];

        Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(EnabledToggle, loc["Nav.WindowSnap"]);

        GeometryHeader.Text = loc["WindowSnap.GeometryHeader"];
        GapSlider.Header = loc["WindowSnap.GapPx"];
        CenterWidthSlider.Header = loc["WindowSnap.CenterWidth"];
        CenterHeightSlider.Header = loc["WindowSnap.CenterHeight"];

        HotkeysHeader.Text = loc["WindowSnap.HotkeysHeader"];
        PickerHotkeyBox.Header = loc["WindowSnap.PickerHotkey"];
        LeftHalfBox.Header = loc["WindowSnap.LeftHalf"];
        RightHalfBox.Header = loc["WindowSnap.RightHalf"];
        TopHalfBox.Header = loc["WindowSnap.TopHalf"];
        BottomHalfBox.Header = loc["WindowSnap.BottomHalf"];
        CenterHotkeyBox.Header = loc["WindowSnap.Center"];
        LeftThirdBox.Header = loc["WindowSnap.LeftThird"];
        CenterThirdBox.Header = loc["WindowSnap.CenterThird"];
        RightThirdBox.Header = loc["WindowSnap.RightThird"];
    }

    private void Settings_Changed(object sender, RoutedEventArgs e)
    {
        if (_loading) return;
        SaveGeometry();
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
            _sliderSaveTimer.Tick += (_, _) => SaveGeometry();
        }
        _sliderSaveTimer.Stop();
        _sliderSaveTimer.Start();
    }

    private void ApplyValuesToModel()
    {
        var cfg = App.Services.Settings.Current.WindowSnap;
        cfg.Enabled = EnabledToggle.IsOn;
        cfg.GapPx = (int)GapSlider.Value;
        cfg.CenterWidthPercent = (int)CenterWidthSlider.Value;
        cfg.CenterHeightPercent = (int)CenterHeightSlider.Value;
    }

    private void SaveGeometry()
    {
        ApplyValuesToModel();
        _savingSelf = true;
        try { App.Services.Settings.Save(); }
        finally { _savingSelf = false; }
    }

    private void SaveHotkey(Action<string> setter, string hotkey)
    {
        if (_loading) return;
        setter(hotkey);
        App.Services.Settings.Save();
        App.Services.NotifyHotkeysChanged();
    }

    private void PickerHotkey_Changed(string hk) => SaveHotkey(v => App.Services.Settings.Current.WindowSnap.PickerHotkey = v, hk);
    private void LeftHalfHotkey_Changed(string hk) => SaveHotkey(v => App.Services.Settings.Current.WindowSnap.LeftHalfHotkey = v, hk);
    private void RightHalfHotkey_Changed(string hk) => SaveHotkey(v => App.Services.Settings.Current.WindowSnap.RightHalfHotkey = v, hk);
    private void TopHalfHotkey_Changed(string hk) => SaveHotkey(v => App.Services.Settings.Current.WindowSnap.TopHalfHotkey = v, hk);
    private void BottomHalfHotkey_Changed(string hk) => SaveHotkey(v => App.Services.Settings.Current.WindowSnap.BottomHalfHotkey = v, hk);
    private void CenterHotkey_Changed(string hk) => SaveHotkey(v => App.Services.Settings.Current.WindowSnap.CenterHotkey = v, hk);
    private void LeftThirdHotkey_Changed(string hk) => SaveHotkey(v => App.Services.Settings.Current.WindowSnap.LeftThirdHotkey = v, hk);
    private void CenterThirdHotkey_Changed(string hk) => SaveHotkey(v => App.Services.Settings.Current.WindowSnap.CenterThirdHotkey = v, hk);
    private void RightThirdHotkey_Changed(string hk) => SaveHotkey(v => App.Services.Settings.Current.WindowSnap.RightThirdHotkey = v, hk);

    private void OpenPickerBtn_Click(object sender, RoutedEventArgs e)
        => App.Services.TriggerWindowSnapPicker();
}
