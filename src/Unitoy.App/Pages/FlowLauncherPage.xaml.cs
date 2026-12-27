using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace Unitoy.App.Pages;

public sealed partial class FlowLauncherPage : Page
{
    private bool _loading = true;

    public FlowLauncherPage()
    {
        InitializeComponent();
        Loaded += (_, _) => LoadState();
        App.Services.Localization.LanguageChanged += _ => DispatcherQueue.TryEnqueue(ApplyLabels);
    }

    private void LoadState()
    {
        _loading = true;
        var cfg = App.Services.Settings.Current.FlowLauncher;
        EnabledToggle.IsOn = cfg.Enabled;
        HotkeyBox.Text = cfg.Hotkey;
        AppsCheck.IsChecked = cfg.EnableAppsProvider;
        CalcCheck.IsChecked = cfg.EnableCalculatorProvider;
        WebCheck.IsChecked = cfg.EnableWebSearchProvider;
        SystemCheck.IsChecked = cfg.EnableSystemCommandsProvider;
        UnitoyCheck.IsChecked = cfg.EnableUnitoyActionsProvider;
        ApplyLabels();
        _loading = false;
    }

    private void ApplyLabels()
    {
        var loc = App.Services.Localization;
        PageTitle.Text = loc["Nav.FlowLauncher"];
        PageDesc.Text = loc["Tool.FlowLauncher.Desc"];
        OpenNowBtn.Content = loc["Launcher.OpenNow"];
        EnabledToggle.Header = loc["Dashboard.Enabled"];
        HotkeyBox.Header = loc["Common.GlobalHotkey"];
        ProvidersHeader.Text = loc["Launcher.Providers"];
        AppsCheck.Content = loc["Launcher.Provider.Apps"];
        CalcCheck.Content = loc["Launcher.Provider.Calc"];
        WebCheck.Content = loc["Launcher.Provider.Web"];
        SystemCheck.Content = loc["Launcher.Provider.System"];
        UnitoyCheck.Content = loc["Launcher.Provider.Unitoy"];
    }

    private void Settings_Changed(object sender, RoutedEventArgs e)
    {
        if (_loading) return;
        var cfg = App.Services.Settings.Current.FlowLauncher;
        cfg.Enabled = EnabledToggle.IsOn;
        cfg.EnableAppsProvider = AppsCheck.IsChecked ?? true;
        cfg.EnableCalculatorProvider = CalcCheck.IsChecked ?? true;
        cfg.EnableWebSearchProvider = WebCheck.IsChecked ?? true;
        cfg.EnableSystemCommandsProvider = SystemCheck.IsChecked ?? true;
        cfg.EnableUnitoyActionsProvider = UnitoyCheck.IsChecked ?? true;
        App.Services.Settings.Save();
    }

    private void HotkeyBox_LostFocus(object sender, RoutedEventArgs e)
    {
        if (_loading) return;
        App.Services.Settings.Current.FlowLauncher.Hotkey = HotkeyBox.Text.Trim();
        App.Services.Settings.Save();
    }

    private void OpenNowBtn_Click(object sender, RoutedEventArgs e) => App.Services.TriggerFlowLauncher();
}
