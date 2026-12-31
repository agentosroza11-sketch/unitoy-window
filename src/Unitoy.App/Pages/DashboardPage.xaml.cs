using Microsoft.UI.Text;
using Microsoft.UI.Xaml;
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
        };
        Unloaded += (_, _) => App.Services.Localization.LanguageChanged -= OnLanguageChanged;
    }

    private void OnLanguageChanged(Unitoy.Core.Models.AppLanguage _) => DispatcherQueue.TryEnqueue(Render);

    private void Render()
    {
        var loc = App.Services.Localization;
        WelcomeTitle.Text = loc["Dashboard.Welcome"];
        WelcomeSubtitle.Text = loc["Dashboard.Subtitle"];
        SearchBox.PlaceholderText = loc["Dashboard.SearchPlaceholder"];

        int active = _tools.Count(t => t.IsEnabled());
        ActiveCountBadge.Text = $"{loc["Dashboard.ActiveTools"]}: {active} / {_tools.Count}";

        var filter = SearchBox.Text?.Trim() ?? string.Empty;
        CardsContainer.Children.Clear();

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

            var card = new Border
            {
                Style = (Style)Application.Current.Resources["UnitoyCardBorderStyle"]
            };

            var grid = new Grid { ColumnSpacing = 14 };
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            var iconBox = new Border
            {
                Style = (Style)Application.Current.Resources["UnitoyIconBoxStyle"],
                Child = new FontIcon { Glyph = tool.Glyph, FontSize = 18 }
            };

            var info = new StackPanel { Spacing = 3, VerticalAlignment = VerticalAlignment.Center };
            var titleRow = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
            titleRow.Children.Add(new TextBlock { Text = title, FontWeight = FontWeights.SemiBold, FontSize = 13 });
            titleRow.Children.Add(new Border
            {
                Style = (Style)Application.Current.Resources["UnitoyKeyBadgeStyle"],
                Child = new TextBlock { Text = hk, FontSize = 10.5, Opacity = 0.85 }
            });
            info.Children.Add(titleRow);
            info.Children.Add(new TextBlock { Text = desc, FontSize = 11, LineHeight = 14, Opacity = 0.78, TextWrapping = TextWrapping.Wrap });
            Grid.SetColumn(info, 1);

            var actions = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, VerticalAlignment = VerticalAlignment.Center };
            var launchBtn = new Button { Content = loc["Dashboard.QuickLaunch"], CornerRadius = new CornerRadius(6) };
            launchBtn.Click += (_, _) => tool.LaunchAction();

            var cfgBtn = new Button { Content = loc["Dashboard.Configure"], CornerRadius = new CornerRadius(6) };
            cfgBtn.Click += (_, _) => App.MainWindowInstance?.NavigateToTag(tool.Tag);

            var toggle = new ToggleSwitch
            {
                IsOn = tool.IsEnabled(),
                OnContent = loc["Dashboard.Enabled"],
                OffContent = loc["Dashboard.Disabled"],
                MinWidth = 0
            };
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

            grid.Children.Add(iconBox);
            grid.Children.Add(info);
            grid.Children.Add(actions);
            card.Child = grid;
            CardsContainer.Children.Add(card);
        }
    }

    private void SearchBox_TextChanged(AutoSuggestBox sender, AutoSuggestBoxTextChangedEventArgs args)
        => Render();
}
