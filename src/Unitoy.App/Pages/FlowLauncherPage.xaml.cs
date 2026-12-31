using Microsoft.UI.Text;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Unitoy.Core.Models;
using Unitoy.Core.Services;

namespace Unitoy.App.Pages;

public sealed partial class FlowLauncherPage : Page
{
    private bool _loading = true;
    private Guid? _editingCustomId;

    public FlowLauncherPage()
    {
        InitializeComponent();
        Loaded += (_, _) =>
        {
            LoadState();
            App.Services.Localization.LanguageChanged -= OnLanguageChanged;
            App.Services.Localization.LanguageChanged += OnLanguageChanged;
            App.Services.Settings.SettingsChanged -= OnSettingsChanged;
            App.Services.Settings.SettingsChanged += OnSettingsChanged;
        };
        Unloaded += (_, _) =>
        {
            App.Services.Localization.LanguageChanged -= OnLanguageChanged;
            App.Services.Settings.SettingsChanged -= OnSettingsChanged;
        };
    }

    private void OnLanguageChanged(AppLanguage _) => DispatcherQueue.TryEnqueue(() =>
    {
        ApplyLabels();
        RenderBuiltInSlashReference();
        RenderCustomCommands();
    });

    private void OnSettingsChanged(AppSettings _) => DispatcherQueue.TryEnqueue(LoadState);

    private void LoadState()
    {
        _loading = true;
        var cfg = App.Services.Settings.Current.FlowLauncher;
        EnabledToggle.IsOn = cfg.Enabled;
        HotkeyPicker.Hotkey = cfg.Hotkey;
        AppsCheck.IsChecked = cfg.EnableAppsProvider;
        CalcCheck.IsChecked = cfg.EnableCalculatorProvider;
        WebCheck.IsChecked = cfg.EnableWebSearchProvider;
        SystemCheck.IsChecked = cfg.EnableSystemCommandsProvider;
        UnitoyCheck.IsChecked = cfg.EnableUnitoyActionsProvider;
        ApplyLabels();
        RenderBuiltInSlashReference();
        RenderCustomCommands();
        _loading = false;
    }

    private void ApplyLabels()
    {
        var loc = App.Services.Localization;
        var activeHotkey = App.Services.Settings.Current.FlowLauncher.Hotkey;
        PageTitle.Text = loc["Nav.FlowLauncher"];
        PageDesc.Text = loc["Tool.FlowLauncher.Desc"];
        OpenNowBtn.Content = ReplaceParentheticalHotkey(loc["Launcher.OpenNow"], activeHotkey);
        EnabledToggle.Header = loc["Dashboard.Enabled"];
        AutomationProperties.SetName(EnabledToggle, loc["Dashboard.Enabled"]);
        HotkeyPicker.Header = loc["Common.GlobalHotkey"];
        ProvidersHeader.Text = loc["Launcher.Providers"];
        AppsCheck.Content = loc["Launcher.Provider.Apps"];
        CalcCheck.Content = loc["Launcher.Provider.Calc"];
        WebCheck.Content = loc["Launcher.Provider.Web"];
        SystemCheck.Content = loc["Launcher.Provider.System"];
        UnitoyCheck.Content = loc["Launcher.Provider.Unitoy"];

        BuiltInSlashExpander.Header = loc["Launcher.BuiltInSlashHeader"];
        BuiltInSlashDesc.Text = loc["Launcher.BuiltInSlashDesc"];

        CustomSlashHeader.Text = loc["Launcher.Custom.Header"];
        CustomSlashDesc.Text = loc["Launcher.Custom.Desc"];
        CustomTriggerLabel.Text = loc["Launcher.Custom.Trigger"];
        CustomTitleLabel.Text = loc["Launcher.Custom.Title"];
        CustomUrlLabel.Text = loc["Launcher.Custom.UrlTemplate"];
        AutomationProperties.SetName(CustomTriggerBox, loc["Launcher.Custom.Trigger"]);
        AutomationProperties.SetName(CustomTitleBox, loc["Launcher.Custom.Title"]);
        AutomationProperties.SetName(CustomUrlBox, loc["Launcher.Custom.UrlTemplate"]);
        CustomCopyPromptCheck.Content = loc["Launcher.Custom.CopyPrompt"];
        CustomAddBtn.Content = _editingCustomId.HasValue ? loc["Hosts.Update"] : loc["Hosts.Add"];
        CustomCancelBtn.Content = loc["Common.Cancel"];
    }

    private static string ReplaceParentheticalHotkey(string text, string hotkey)
    {
        if (string.IsNullOrWhiteSpace(hotkey)) return text;
        int open = text.LastIndexOf('(');
        int close = text.LastIndexOf(')');
        return open >= 0 && close > open ? $"{text[..open]}({hotkey}){text[(close + 1)..]}" : text;
    }

    private void RenderBuiltInSlashReference()
    {
        var loc = App.Services.Localization;
        BuiltInSlashPanel.Children.Clear();
        var groups = SlashCommandService.BuiltInCommands
            .GroupBy(c => c.Category)
            .ToList();

        foreach (var group in groups)
        {
            var row = new Grid { ColumnSpacing = 10 };
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(88) });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

            string catLabel = group.Key switch
            {
                "Web" => loc["Launcher.Cat.Web"],
                "AI" => loc["Launcher.Cat.AI"],
                "Translate" => loc["Launcher.Cat.Translate"],
                "Dev" => loc["Launcher.Cat.Dev"],
                "Terminal" => loc["Launcher.Cat.Terminal"],
                _ => group.Key
            };

            row.Children.Add(new TextBlock
            {
                Text = catLabel,
                FontWeight = FontWeights.SemiBold,
                Opacity = 0.78,
                VerticalAlignment = VerticalAlignment.Center
            });

            var summary = string.Join("   ·   ", group.Select(c => $"{c.Trigger} ({c.Title})"));
            var text = new TextBlock
            {
                Text = summary,
                TextWrapping = TextWrapping.Wrap,
                Style = (Style)Application.Current.Resources["AppSubtitleStyle"]
            };
            Grid.SetColumn(text, 1);
            row.Children.Add(text);

            BuiltInSlashPanel.Children.Add(row);
        }
    }

    private void RenderCustomCommands()
    {
        var loc = App.Services.Localization;
        CustomCommandsListPanel.Children.Clear();

        var list = App.Services.Settings.Current.FlowLauncher.CustomSlashCommands;
        if (list.Count == 0)
        {
            CustomCommandsListPanel.Children.Add(new TextBlock
            {
                Text = loc["Launcher.Custom.Empty"],
                Style = (Style)Application.Current.Resources["AppCaptionStyle"],
                Margin = new Thickness(2, 4, 2, 2)
            });
            return;
        }

        var monoFont = Application.Current.Resources.TryGetValue("AppMonoFontFamily", out var mf) && mf is Microsoft.UI.Xaml.Media.FontFamily ff
            ? ff
            : new Microsoft.UI.Xaml.Media.FontFamily("Consolas, AgentosUI");

        foreach (var item in list)
        {
            var card = new Border
            {
                Style = (Style)Application.Current.Resources["AppSettingsRowStyle"],
                CornerRadius = new CornerRadius(8),
                Padding = new Thickness(12, 10, 12, 10)
            };

            var grid = new Grid { ColumnSpacing = 12 };
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            var badge = new Border
            {
                Style = (Style)Application.Current.Resources["AppKeycapStyle"],
                Child = new TextBlock { Text = item.Trigger, FontFamily = monoFont, FontWeight = FontWeights.SemiBold }
            };

            var info = new StackPanel { Spacing = 2, VerticalAlignment = VerticalAlignment.Center };
            info.Children.Add(new TextBlock { Text = item.Title, FontWeight = FontWeights.SemiBold });
            info.Children.Add(new TextBlock
            {
                Text = item.UrlTemplate,
                Style = (Style)Application.Current.Resources["AppCaptionStyle"],
                TextTrimming = TextTrimming.CharacterEllipsis
            });
            Grid.SetColumn(info, 1);

            var btns = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6, VerticalAlignment = VerticalAlignment.Center };
            var editBtn = new Button { Content = loc["Hosts.Edit"], CornerRadius = new CornerRadius(6) };
            editBtn.Click += (_, _) => StartEditCustom(item);

            var delBtn = new Button { Content = "✕", Width = 32, CornerRadius = new CornerRadius(6) };
            AutomationProperties.SetName(delBtn, loc["Common.Delete"]);
            delBtn.Click += (_, _) =>
            {
                if (_editingCustomId == item.Id) ClearCustomEdit();
                App.Services.Settings.Current.FlowLauncher.CustomSlashCommands.Remove(item);
                App.Services.Settings.Save();
                RenderCustomCommands();
            };

            btns.Children.Add(editBtn);
            btns.Children.Add(delBtn);
            Grid.SetColumn(btns, 2);

            grid.Children.Add(badge);
            grid.Children.Add(info);
            grid.Children.Add(btns);
            card.Child = grid;
            CustomCommandsListPanel.Children.Add(card);
        }
    }

    private void StartEditCustom(CustomSlashCommand item)
    {
        _editingCustomId = item.Id;
        CustomTriggerBox.Text = item.Trigger;
        CustomTitleBox.Text = item.Title;
        CustomUrlBox.Text = item.UrlTemplate;
        CustomCopyPromptCheck.IsChecked = item.CopyPromptToClipboard;
        CustomAddBtn.Content = App.Services.Localization["Hosts.Update"];
        CustomCancelBtn.Visibility = Visibility.Visible;
        CustomTriggerBox.Focus(FocusState.Programmatic);
    }

    private void ClearCustomEdit()
    {
        _editingCustomId = null;
        CustomTriggerBox.Text = string.Empty;
        CustomTitleBox.Text = string.Empty;
        CustomUrlBox.Text = string.Empty;
        CustomCopyPromptCheck.IsChecked = false;
        CustomAddBtn.Content = App.Services.Localization["Hosts.Add"];
        CustomCancelBtn.Visibility = Visibility.Collapsed;
    }

    private void CustomAddBtn_Click(object sender, RoutedEventArgs e)
    {
        var loc = App.Services.Localization;
        var validation = SlashCommandService.ValidateCustomCommand(
            CustomTriggerBox.Text,
            CustomTitleBox.Text,
            CustomUrlBox.Text);

        if (!validation.IsValid)
        {
            CustomStatusBar.Severity = InfoBarSeverity.Warning;
            CustomStatusBar.Message = loc[validation.ErrorKey ?? "Launcher.Custom.ErrUrl"];
            CustomStatusBar.IsOpen = true;
            return;
        }

        var list = App.Services.Settings.Current.FlowLauncher.CustomSlashCommands;
        if (_editingCustomId.HasValue)
        {
            var existing = list.FirstOrDefault(x => x.Id == _editingCustomId.Value);
            if (existing is not null)
            {
                existing.Trigger = validation.NormalizedTrigger;
                existing.Title = CustomTitleBox.Text.Trim();
                existing.UrlTemplate = CustomUrlBox.Text.Trim();
                existing.CopyPromptToClipboard = CustomCopyPromptCheck.IsChecked ?? false;
            }
        }
        else
        {
            list.Add(new CustomSlashCommand
            {
                Trigger = validation.NormalizedTrigger,
                Title = CustomTitleBox.Text.Trim(),
                UrlTemplate = CustomUrlBox.Text.Trim(),
                CopyPromptToClipboard = CustomCopyPromptCheck.IsChecked ?? false
            });
        }

        App.Services.Settings.Save();
        ClearCustomEdit();
        CustomStatusBar.IsOpen = false;
        RenderCustomCommands();
    }

    private void CustomCancelBtn_Click(object sender, RoutedEventArgs e) => ClearCustomEdit();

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

    private void HotkeyPicker_Changed(string hotkey)
    {
        if (_loading) return;
        App.Services.Settings.Current.FlowLauncher.Hotkey = hotkey;
        App.Services.Settings.Save();
        App.Services.NotifyHotkeysChanged();
    }

    private void OpenNowBtn_Click(object sender, RoutedEventArgs e) => App.Services.TriggerFlowLauncher();
}
