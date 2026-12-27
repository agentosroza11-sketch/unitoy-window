using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace Unitoy.App.Pages;

public sealed partial class PastePlainTextPage : Page
{
    private bool _loading = true;

    public PastePlainTextPage()
    {
        InitializeComponent();
        Loaded += (_, _) => LoadState();
        App.Services.Localization.LanguageChanged += _ => DispatcherQueue.TryEnqueue(ApplyLabels);
    }

    private void LoadState()
    {
        _loading = true;
        var cfg = App.Services.Settings.Current.PastePlainText;
        EnabledToggle.IsOn = cfg.Enabled;
        HotkeyBox.Text = cfg.Hotkey;
        NormalizeKhmerToggle.IsOn = cfg.NormalizeKhmerWhitespace;
        RestoreClipboardToggle.IsOn = cfg.RestoreOriginalClipboard;
        ApplyLabels();
        _loading = false;
    }

    private void ApplyLabels()
    {
        var loc = App.Services.Localization;
        PageTitle.Text = loc["Nav.PastePlainText"];
        PageDesc.Text = loc["Tool.PastePlainText.Desc"];
        EnabledToggle.Header = loc["Dashboard.Enabled"];
        HotkeyBox.Header = loc["Common.GlobalHotkey"];
        NormalizeKhmerToggle.Header = loc["PlainText.NormalizeKhmer"];
        RestoreClipboardToggle.Header = loc["PlainText.RestoreClipboard"];
        TestConvertBtn.Content = loc["PlainText.TestNow"];
    }

    private void Settings_Changed(object sender, RoutedEventArgs e)
    {
        if (_loading) return;
        var cfg = App.Services.Settings.Current.PastePlainText;
        cfg.Enabled = EnabledToggle.IsOn;
        cfg.NormalizeKhmerWhitespace = NormalizeKhmerToggle.IsOn;
        cfg.RestoreOriginalClipboard = RestoreClipboardToggle.IsOn;
        App.Services.Settings.Save();
    }

    private void HotkeyBox_LostFocus(object sender, RoutedEventArgs e)
    {
        if (_loading) return;
        App.Services.Settings.Current.PastePlainText.Hotkey = HotkeyBox.Text.Trim();
        App.Services.Settings.Save();
    }

    private async void TestConvertBtn_Click(object sender, RoutedEventArgs e)
    {
        if (App.MainWindowInstance is not null)
        {
            await App.MainWindowInstance.ExecutePasteAsPlainTextAsync(sendCtrlV: false);
            StatusInfoBar.Title = App.Services.Localization["ColorPicker.Copied"];
            StatusInfoBar.IsOpen = true;
        }
    }
}
