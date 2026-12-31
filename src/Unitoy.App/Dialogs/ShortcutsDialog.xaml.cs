using Microsoft.UI.Text;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;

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
        AutomationProperties.SetName(ShortcutsModalCloseButton, loc["Settings.Close"]);
        AppSectionHeader.Text = loc["Shortcuts.AppSection"];
        GlobalSectionHeader.Text = loc["Shortcuts.GlobalSection"];

        AddRow(AppShortcutsGrid, loc["Shortcuts.Refresh"], "F5");
        AddRow(AppShortcutsGrid, loc["Shortcuts.SwitchViews"], "Ctrl+1..9 / 0");
        AddRow(AppShortcutsGrid, loc["Nav.Settings"], "Ctrl+,");
        AddRow(AppShortcutsGrid, loc["Shortcuts.Title"], "Ctrl+Shift+?");
        AddRow(AppShortcutsGrid, loc["Shortcuts.HideHintsBar"], "Ctrl+Shift+H");

        AddRow(GlobalShortcutsGrid, loc["Nav.FlowLauncher"], cfg.FlowLauncher.Hotkey);
        AddRow(GlobalShortcutsGrid, loc["Nav.ColorPicker"], cfg.ColorPicker.Hotkey);
        AddRow(GlobalShortcutsGrid, loc["Nav.ClipboardManager"], cfg.ClipboardManager.Hotkey);
        AddRow(GlobalShortcutsGrid, loc["Shortcuts.AutoClickerToggle"], cfg.AutoClicker.Hotkey);
        AddRow(GlobalShortcutsGrid, loc["Shortcuts.RecordMacro"], cfg.AutoClicker.RecordHotkey);
        AddRow(GlobalShortcutsGrid, loc["Shortcuts.PlayMacro"], cfg.AutoClicker.PlayMacroHotkey);
        AddRow(GlobalShortcutsGrid, loc["Shortcuts.ForceDelete"], "Ctrl+Shift+Delete");
        AddRow(GlobalShortcutsGrid, loc["MouseUtils.FindTitle"], loc["Shortcuts.FindMyMouseKey"]);
        AddRow(GlobalShortcutsGrid, loc["MouseUtils.HighlightTitle"], cfg.MouseUtilities.HighlighterHotkey);
        AddRow(GlobalShortcutsGrid, loc["MouseUtils.CrosshairsTitle"], cfg.MouseUtilities.CrosshairsHotkey);
        AddRow(GlobalShortcutsGrid, loc["WindowSnap.PickerHotkey"], cfg.WindowSnap.PickerHotkey);
        AddRow(GlobalShortcutsGrid, loc["Shortcuts.WindowSnapHalves"], $"{cfg.WindowSnap.LeftHalfHotkey} · {cfg.WindowSnap.RightHalfHotkey}");
        AddRow(GlobalShortcutsGrid, loc["Shortcuts.WindowSnapThirds"], $"{cfg.WindowSnap.LeftThirdHotkey} · {cfg.WindowSnap.CenterThirdHotkey} · {cfg.WindowSnap.RightThirdHotkey}");
        AddRow(GlobalShortcutsGrid, loc["WindowSnap.Center"], cfg.WindowSnap.CenterHotkey);
    }

    private static void AddRow(Grid grid, string desc, string keys)
    {
        int row = grid.RowDefinitions.Count;
        grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

        var label = new TextBlock
        {
            Text = desc,
            VerticalAlignment = VerticalAlignment.Center,
            TextWrapping = TextWrapping.Wrap
        };
        Grid.SetRow(label, row);
        Grid.SetColumn(label, 0);

        var monoFont = Application.Current.Resources.TryGetValue("AppMonoFontFamily", out var mf) && mf is FontFamily ff
            ? ff
            : new FontFamily("Consolas, AgentosUI");

        var keyCap = new Border
        {
            Style = (Style)Application.Current.Resources["AppKeycapStyle"],
            HorizontalAlignment = HorizontalAlignment.Right,
            Child = new TextBlock
            {
                Text = keys,
                FontFamily = monoFont,
                FontWeight = FontWeights.SemiBold
            }
        };
        Grid.SetRow(keyCap, row);
        Grid.SetColumn(keyCap, 1);

        grid.Children.Add(label);
        grid.Children.Add(keyCap);
    }

    private void ModalCloseButton_Click(object sender, RoutedEventArgs e) => Hide();
}
