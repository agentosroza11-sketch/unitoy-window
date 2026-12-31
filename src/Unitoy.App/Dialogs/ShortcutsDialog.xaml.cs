using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;

namespace Unitoy.App.Dialogs;

public sealed partial class ShortcutsDialog : ContentDialog
{
    public ShortcutsDialog()
    {
        InitializeComponent();

        var loc = App.Services.Localization;
        var cfg = App.Services.Settings.Current;

        DialogTitleText.Text = loc["Shortcuts.Title"];
        CloseButtonText = loc["Settings.Close"];
        AutomationProperties.SetName(ModalCloseButton, loc["Settings.Close"]);
        GlobalSectionHeader.Text = loc["Shortcuts.GlobalSection"];
        AppSectionHeader.Text = loc["Shortcuts.AppSection"];

        AddRow(GlobalShortcutsPanel, cfg.FlowLauncher.Hotkey, loc["Nav.FlowLauncher"]);
        AddRow(GlobalShortcutsPanel, cfg.ColorPicker.Hotkey, loc["Nav.ColorPicker"]);
        AddRow(GlobalShortcutsPanel, cfg.ClipboardManager.Hotkey, loc["Nav.ClipboardManager"]);
        AddRow(GlobalShortcutsPanel, cfg.AutoClicker.RecordHotkey, loc["AutoClicker.RecordStart"]);
        AddRow(GlobalShortcutsPanel, cfg.AutoClicker.PlayMacroHotkey, loc["AutoClicker.PlayStart"]);
        AddRow(GlobalShortcutsPanel, "Ctrl+Shift+Delete", loc["Shortcuts.ForceDelete"]);
        AddRow(GlobalShortcutsPanel, "2× Left Ctrl", loc["MouseUtils.FindTitle"]);
        AddRow(GlobalShortcutsPanel, cfg.MouseUtilities.HighlighterHotkey, loc["MouseUtils.HighlightTitle"]);
        AddRow(GlobalShortcutsPanel, cfg.MouseUtilities.CrosshairsHotkey, loc["MouseUtils.CrosshairsTitle"]);
        AddRow(GlobalShortcutsPanel, cfg.WindowSnap.PickerHotkey, loc["WindowSnap.PickerHotkey"]);
        AddRow(GlobalShortcutsPanel, $"{cfg.WindowSnap.LeftHalfHotkey} / Right / Up / Down", loc["Shortcuts.WindowSnapHalves"]);
        AddRow(GlobalShortcutsPanel, $"{cfg.WindowSnap.LeftThirdHotkey} / 2 / 3", loc["Shortcuts.WindowSnapThirds"]);
        AddRow(GlobalShortcutsPanel, cfg.WindowSnap.CenterHotkey, loc["WindowSnap.Center"]);

        AddRow(AppShortcutsPanel, "Ctrl+,", loc["Nav.Settings"]);
        AddRow(AppShortcutsPanel, "Ctrl+Shift+H", loc["Hints.HideTooltip"]);
        AddRow(AppShortcutsPanel, "Ctrl+Shift+?", loc["Shortcuts.Title"]);
    }

    private static void AddRow(StackPanel parent, string keys, string desc)
    {
        var grid = new Grid { ColumnSpacing = 12, Padding = new Thickness(10, 6, 10, 6) };
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(160) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

        var keyBadge = new Border
        {
            Style = (Style)Application.Current.Resources["UnitoyKeyBadgeStyle"],
            HorizontalAlignment = HorizontalAlignment.Left,
            Child = new TextBlock { Text = keys, FontWeight = Microsoft.UI.Text.FontWeights.SemiBold, FontSize = 12 }
        };

        var label = new TextBlock
        {
            Text = desc,
            VerticalAlignment = VerticalAlignment.Center,
            TextWrapping = TextWrapping.Wrap
        };
        Grid.SetColumn(label, 1);

        grid.Children.Add(keyBadge);
        grid.Children.Add(label);
        parent.Children.Add(grid);
    }

    private void ModalCloseButton_Click(object sender, RoutedEventArgs e) => Hide();
}
