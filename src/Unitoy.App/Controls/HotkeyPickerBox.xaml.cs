using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Unitoy.App.Dialogs;
using Unitoy.App.Services;

namespace Unitoy.App.Controls;

/// <summary>
/// Reusable hotkey display + Assign button control that opens HotkeyPickerDialog
/// to record a global keyboard shortcut directly from the keyboard.
/// </summary>
public sealed partial class HotkeyPickerBox : UserControl
{
    private string _header = string.Empty;
    private string _hotkey = string.Empty;
    private string _defaultHotkey = string.Empty;

    public event Action<string>? HotkeyChanged;

    public string Header
    {
        get => _header;
        set
        {
            _header = value ?? string.Empty;
            if (HeaderText is not null)
            {
                HeaderText.Text = _header;
                HeaderText.Visibility = string.IsNullOrWhiteSpace(_header) ? Visibility.Collapsed : Visibility.Visible;
                UpdateAutomationNames();
            }
        }
    }

    public string Hotkey
    {
        get => _hotkey;
        set
        {
            _hotkey = value ?? string.Empty;
            if (HotkeyText is not null)
            {
                HotkeyText.Text = string.IsNullOrWhiteSpace(_hotkey) ? "—" : _hotkey;
                UpdateAutomationNames();
            }
        }
    }

    public string DefaultHotkey
    {
        get => _defaultHotkey;
        set => _defaultHotkey = value ?? string.Empty;
    }

    public bool ShowAssignText { get; set; } = true;

    private void OnLanguageChanged(Unitoy.Core.Models.AppLanguage _) => DispatcherQueue.TryEnqueue(ApplyLabels);

    public HotkeyPickerBox()
    {
        InitializeComponent();
        Loaded += (_, _) =>
        {
            ApplyLabels();
            App.Services.Localization.LanguageChanged -= OnLanguageChanged;
            App.Services.Localization.LanguageChanged += OnLanguageChanged;
        };
        Unloaded += (_, _) => App.Services.Localization.LanguageChanged -= OnLanguageChanged;
    }

    private void ApplyLabels()
    {
        var loc = App.Services.Localization;
        string assignLabel = loc["HotkeyPicker.AssignBtn"];
        AssignButtonText.Text = assignLabel;
        AssignButtonText.Visibility = ShowAssignText ? Visibility.Visible : Visibility.Collapsed;
        ToolTipService.SetToolTip(AssignButton, loc["HotkeyPicker.AssignTooltip"]);
        ToolTipService.SetToolTip(DisplayButton, loc["HotkeyPicker.AssignTooltip"]);
        UpdateAutomationNames();
    }

    private void UpdateAutomationNames()
    {
        if (AssignButton is null || DisplayButton is null) return;
        string assignLabel = App.Services.Localization["HotkeyPicker.AssignBtn"];
        string fullAssign = string.IsNullOrWhiteSpace(_header) ? assignLabel : $"{assignLabel} {_header}";
        AutomationProperties.SetName(AssignButton, fullAssign);
        AutomationProperties.SetName(DisplayButton, string.IsNullOrWhiteSpace(_header)
            ? (string.IsNullOrWhiteSpace(_hotkey) ? assignLabel : _hotkey)
            : $"{_header}: {(string.IsNullOrWhiteSpace(_hotkey) ? "—" : _hotkey)}");
    }

    private async void AssignButton_Click(object sender, RoutedEventArgs e)
    {
        if (XamlRoot is null) return;
        var mainWin = App.MainWindowInstance;
        if (mainWin is not null && !mainWin.TryEnterDialog()) return;
        try
        {
            var dialog = new HotkeyPickerDialog(_header, _hotkey, _defaultHotkey)
            {
                XamlRoot = XamlRoot,
                RequestedTheme = mainWin?.CurrentRequestedTheme ?? ThemeHelper.ResolveElementTheme(App.Services.Settings.Current.ThemeMode)
            };

            var result = await dialog.ShowAsync();
            if (result == ContentDialogResult.Primary && !string.IsNullOrWhiteSpace(dialog.CapturedHotkey))
            {
                Hotkey = dialog.CapturedHotkey;
                HotkeyChanged?.Invoke(_hotkey);
            }
        }
        catch
        {
            // Prevent modal re-entry exceptions
        }
        finally
        {
            mainWin?.ExitDialog();
        }
    }
}
