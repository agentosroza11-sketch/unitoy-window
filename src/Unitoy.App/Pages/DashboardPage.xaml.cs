using Microsoft.UI.Text;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;

namespace Unitoy.App.Pages;

public sealed partial class DashboardPage : Page
{
    private record ToolCardInfo(
        string Tag,
        string Glyph,
        string NameKey,
        string DescKey,
        Func<string> GetHotkey,
        Func<bool> IsEnabled,
        Action<bool> SetEnabled,
        Action LaunchAction);

    private readonly List<ToolCardInfo> _tools;

    public DashboardPage()
    {
        InitializeComponent();

        var cfg = App.Services.Settings.Current;
        _tools = new List<ToolCardInfo>
        {
            new("colorpicker", "\uEF3C", "Nav.ColorPicker", "Tool.ColorPicker.Desc",
                () => cfg.ColorPicker.Hotkey, () => cfg.ColorPicker.Enabled,
                v => { cfg.ColorPicker.Enabled = v; App.Services.Settings.Save(); },
                () => App.Services.TriggerColorPicker()),

            new("imageresizer", "\uEB9F", "Nav.ImageResizer", "Tool.ImageResizer.Desc",
                () => App.Services.Localization["Common.ContextMenu"], () => cfg.ImageResizer.Enabled,
                v => { cfg.ImageResizer.Enabled = v; App.Services.Settings.Save(); },
                () => App.Services.TriggerImageResizer()),

            new("clipboard", "\uE77F", "Nav.ClipboardManager", "Tool.ClipboardManager.Desc",
                () => cfg.ClipboardManager.Hotkey, () => cfg.ClipboardManager.Enabled,
                v => { cfg.ClipboardManager.Enabled = v; App.Services.Settings.Save(); },
                () => App.Services.TriggerClipboardPopup()),

            new("launcher", "\uE721", "Nav.FlowLauncher", "Tool.FlowLauncher.Desc",
                () => cfg.FlowLauncher.Hotkey, () => cfg.FlowLauncher.Enabled,
                v => { cfg.FlowLauncher.Enabled = v; App.Services.Settings.Save(); },
                () => App.Services.TriggerFlowLauncher()),

            new("autoclicker", "\uE962", "Nav.AutoClicker", "Tool.AutoClicker.Desc",
                () => $"{cfg.AutoClicker.RecordHotkey} / {cfg.AutoClicker.PlayMacroHotkey}", () => cfg.AutoClicker.Enabled,
                v => { cfg.AutoClicker.Enabled = v; App.Services.Settings.Save(); },
                () => App.Services.TriggerAutoClickerPage()),

            new("forcedelete", "\uE74D", "Nav.ForceDelete", "Tool.ForceDelete.Desc",
                () => "Ctrl+Shift+Delete", () => cfg.ForceDelete.Enabled,
                v => { cfg.ForceDelete.Enabled = v; App.Services.Settings.Save(); Services.ShellIntegration.Apply(); },
                () => App.Services.TriggerForceDeletePage()),

            new("mouseutils", "\uE7C4", "Nav.MouseUtilities", "Tool.MouseUtilities.Desc",
                () => $"2×Ctrl · {cfg.MouseUtilities.HighlighterHotkey}", () => cfg.MouseUtilities.Enabled,
                v => { cfg.MouseUtilities.Enabled = v; App.Services.Settings.Save(); },
                () => App.Services.TriggerFindMyMouse()),

            new("windowsnap", "\uE737", "Nav.WindowSnap", "Tool.WindowSnap.Desc",
                () => cfg.WindowSnap.PickerHotkey, () => cfg.WindowSnap.Enabled,
                v => { cfg.WindowSnap.Enabled = v; App.Services.Settings.Save(); },
                () => App.Services.TriggerWindowSnapPicker()),

            new("hostseditor", "\uE774", "Nav.HostsEditor", "Tool.HostsEditor.Desc",
                () => "hosts", () => cfg.HostsEditor.Enabled,
                v => { cfg.HostsEditor.Enabled = v; App.Services.Settings.Save(); },
                () => App.Services.TriggerHostsEditorPage())
        };

        Loaded += (_, _) =>
        {
            Render();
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

    private void OnLanguageChanged(Unitoy.Core.Models.AppLanguage _) => DispatcherQueue.TryEnqueue(Render);
    private void OnSettingsChanged(Unitoy.Core.Models.AppSettings _) => DispatcherQueue.TryEnqueue(Render);

    private void Render()
    {
        var loc = App.Services.Localization;
        WelcomeTitle.Text = loc["Dashboard.Welcome"];
        WelcomeSubtitle.Text = loc["Dashboard.Subtitle"];
        SearchBox.PlaceholderText = loc["Dashboard.SearchPlaceholder"];
        ToolsSectionTitle.Text = loc["Dashboard.ToolsSection"];

        int active = _tools.Count(t => t.IsEnabled());
        ActiveCountBadge.Text = $"{loc["Dashboard.ActiveTools"]}: {active} / {_tools.Count}";

        var filter = SearchBox.Text?.Trim() ?? string.Empty;
        CardsContainer.Children.Clear();

        var monoFont = Application.Current.Resources.TryGetValue("AppMonoFontFamily", out var mf) && mf is FontFamily ff
            ? ff
            : new FontFamily("Consolas, AgentosUI");

        var subtleBrush = Application.Current.Resources.TryGetValue("SubtleFillColorSecondaryBrush", out var sb) && sb is Brush b
            ? b
            : null;

        foreach (var tool in _tools)
        {
            string title = loc[tool.NameKey];
            string desc = loc[tool.DescKey];
            string hk = tool.GetHotkey();

            if (!string.IsNullOrEmpty(filter) &&
                !title.Contains(filter, StringComparison.OrdinalIgnoreCase) &&
                !desc.Contains(filter, StringComparison.OrdinalIgnoreCase) &&
                !hk.Contains(filter, StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            var rowBorder = new Border
            {
                Style = (Style)Application.Current.Resources["AppSettingsRowStyle"],
                CornerRadius = new CornerRadius(8),
                Padding = new Thickness(12, 10, 12, 10)
            };

            var grid = new Grid { ColumnSpacing = 12 };
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            // Borderless subtle icon container (zero card-in-card)
            var iconHolder = new Grid
            {
                Width = 34,
                Height = 34,
                CornerRadius = new CornerRadius(6),
                Background = subtleBrush,
                VerticalAlignment = VerticalAlignment.Center
            };
            var icon = new FontIcon { Glyph = tool.Glyph, FontSize = 15, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
            AutomationProperties.SetAccessibilityView(icon, Microsoft.UI.Xaml.Automation.Peers.AccessibilityView.Raw);
            iconHolder.Children.Add(icon);

            var info = new StackPanel { Spacing = 3, VerticalAlignment = VerticalAlignment.Center };
            var titleRow = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
            titleRow.Children.Add(new TextBlock
            {
                Text = title,
                Style = (Style)Application.Current.Resources["AppSectionTitleStyle"],
                VerticalAlignment = VerticalAlignment.Center
            });
            titleRow.Children.Add(new Border
            {
                Style = (Style)Application.Current.Resources["AppKeycapStyle"],
                Padding = new Thickness(6, 2, 6, 2),
                Child = new TextBlock
                {
                    Text = hk,
                    FontFamily = monoFont,
                    Style = (Style)Application.Current.Resources["AppCaptionStyle"],
                    FontWeight = FontWeights.SemiBold
                }
            });
            info.Children.Add(titleRow);
            info.Children.Add(new TextBlock
            {
                Text = desc,
                Style = (Style)Application.Current.Resources["AppSubtitleStyle"]
            });
            Grid.SetColumn(info, 1);

            var actions = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6, VerticalAlignment = VerticalAlignment.Center };
            var launchBtn = new Button { Content = loc["Dashboard.QuickLaunch"], CornerRadius = new CornerRadius(6) };
            AutomationProperties.SetName(launchBtn, $"{loc["Dashboard.QuickLaunch"]} {title}");
            launchBtn.Click += (_, _) => tool.LaunchAction();

            var cfgBtn = new Button { Content = loc["Dashboard.Configure"], CornerRadius = new CornerRadius(6) };
            AutomationProperties.SetName(cfgBtn, $"{loc["Dashboard.Configure"]} {title}");
            cfgBtn.Click += (_, _) => App.MainWindowInstance?.NavigateToTag(tool.Tag);

            var toggle = new ToggleSwitch
            {
                IsOn = tool.IsEnabled(),
                OnContent = string.Empty,
                OffContent = string.Empty,
                MinWidth = 0,
                VerticalAlignment = VerticalAlignment.Center
            };
            AutomationProperties.SetName(toggle, title);
            toggle.Toggled += (_, _) =>
            {
                tool.SetEnabled(toggle.IsOn);
                int count = _tools.Count(t => t.IsEnabled());
                ActiveCountBadge.Text = $"{loc["Dashboard.ActiveTools"]}: {count} / {_tools.Count}";
            };

            actions.Children.Add(launchBtn);
            actions.Children.Add(cfgBtn);
            actions.Children.Add(toggle);
            Grid.SetColumn(actions, 2);

            grid.Children.Add(iconHolder);
            grid.Children.Add(info);
            grid.Children.Add(actions);
            rowBorder.Child = grid;
            CardsContainer.Children.Add(rowBorder);
        }
    }

    private void SearchBox_TextChanged(AutoSuggestBox sender, AutoSuggestBoxTextChangedEventArgs args)
        => Render();
}
