using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Unitoy.Core.Services;
using Windows.ApplicationModel.DataTransfer;

namespace Unitoy.App.Pages;

public sealed partial class ClipboardManagerPage : Page
{
    private bool _isCompactWidth;

    public ClipboardManagerPage()
    {
        InitializeComponent();
        SizeChanged += (_, e) =>
        {
            bool compact = e.NewSize.Width < 600;
            if (compact != _isCompactWidth)
            {
                _isCompactWidth = compact;
                Refresh();
            }
        };
        Loaded += (_, _) =>
        {
            _isCompactWidth = ActualWidth > 0 && ActualWidth < 600;
            Refresh();
            App.Services.ClipboardStore.HistoryChanged -= OnHistoryChanged;
            App.Services.ClipboardStore.HistoryChanged += OnHistoryChanged;
            App.Services.Localization.LanguageChanged -= OnLanguageChanged;
            App.Services.Localization.LanguageChanged += OnLanguageChanged;
            App.Services.Settings.SettingsChanged -= OnSettingsChanged;
            App.Services.Settings.SettingsChanged += OnSettingsChanged;
        };
        Unloaded += (_, _) =>
        {
            App.Services.ClipboardStore.HistoryChanged -= OnHistoryChanged;
            App.Services.Localization.LanguageChanged -= OnLanguageChanged;
            App.Services.Settings.SettingsChanged -= OnSettingsChanged;
        };
    }

    private void OnHistoryChanged() => DispatcherQueue.TryEnqueue(Refresh);
    private void OnLanguageChanged(Unitoy.Core.Models.AppLanguage _) => DispatcherQueue.TryEnqueue(Refresh);
    private void OnSettingsChanged(Unitoy.Core.Models.AppSettings _) => DispatcherQueue.TryEnqueue(Refresh);

    private void Refresh()
    {
        var loc = App.Services.Localization;
        var activeHotkey = App.Services.Settings.Current.ClipboardManager.Hotkey;
        PageTitle.Text = loc["Nav.ClipboardManager"];
        PageDesc.Text = loc["Tool.ClipboardManager.Desc"];
        HotkeyPicker.Header = loc["Common.GlobalHotkey"];
        HotkeyPicker.Hotkey = activeHotkey;
        FilterBox.PlaceholderText = loc["Clipboard.SearchPlaceholder"];
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(FilterBox, loc["Clipboard.SearchPlaceholder"]);
        OpenPopupBtn.Content = ReplaceParentheticalHotkey(loc["Clipboard.OpenPopup"], activeHotkey);
        ClearUnpinnedBtn.Content = loc["Clipboard.ClearUnpinned"];
        ToolbarButtons.Orientation = _isCompactWidth ? Orientation.Vertical : Orientation.Horizontal;

        var items = App.Services.ClipboardStore.GetItems(FilterBox.Text);
        HistoryListPanel.Children.Clear();

        if (items.Count == 0)
        {
            HistoryListPanel.Children.Add(new TextBlock
            {
                Text = loc["Clipboard.Empty"],
                Opacity = 0.7,
                Margin = new Thickness(4, 12, 4, 4)
            });
            return;
        }

        foreach (var item in items)
        {
            var card = new Border
            {
                Style = (Style)Application.Current.Resources["AppSettingsRowStyle"],
                CornerRadius = new CornerRadius(8),
                Padding = new Thickness(12, 10, 12, 10)
            };

            var grid = new Grid { ColumnSpacing = 12, RowSpacing = 8 };
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            if (!_isCompactWidth)
            {
                grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            }
            else
            {
                grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
                grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            }

            var textStack = new StackPanel { Spacing = 4, VerticalAlignment = VerticalAlignment.Center };
            textStack.Children.Add(new TextBlock
            {
                Text = (item.IsPinned ? "📌 " : "") + item.Preview,
                TextWrapping = TextWrapping.Wrap,
                MaxLines = 3
            });
            textStack.Children.Add(new TextBlock
            {
                Text = item.CapturedAt.ToLocalTime().ToString("HH:mm:ss · yyyy-MM-dd"),
                Style = (Style)Application.Current.Resources["AppCaptionStyle"]
            });

            var btns = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6, VerticalAlignment = VerticalAlignment.Center };

            var copyBtn = new Button { Content = loc["Clipboard.CopyPlain"], CornerRadius = new CornerRadius(6) };
            copyBtn.Click += (_, _) =>
            {
                try
                {
                    var pkg = new DataPackage();
                    pkg.SetText(PlainTextNormalizer.Normalize(item.Content, App.Services.Settings.Current.ClipboardManager.NormalizeKhmerWhitespace));
                    Clipboard.SetContent(pkg);
                    Clipboard.Flush();
                }
                catch
                {
                    // Ignore transient clipboard lock
                }
            };

            var pinBtn = new Button { Content = item.IsPinned ? loc["Clipboard.Unpin"] : loc["Clipboard.Pin"], CornerRadius = new CornerRadius(6) };
            pinBtn.Click += (_, _) => App.Services.ClipboardStore.TogglePin(item.Id);

            var delBtn = new Button { Content = "✕", Width = 32, CornerRadius = new CornerRadius(6) };
            Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(delBtn, loc["Common.Delete"]);
            delBtn.Click += (_, _) => App.Services.ClipboardStore.Remove(item.Id);

            btns.Children.Add(copyBtn);
            btns.Children.Add(pinBtn);
            btns.Children.Add(delBtn);
            if (_isCompactWidth)
            {
                Grid.SetRow(btns, 1);
                Grid.SetColumn(btns, 0);
            }
            else
            {
                Grid.SetColumn(btns, 1);
            }

            grid.Children.Add(textStack);
            grid.Children.Add(btns);
            card.Child = grid;
            HistoryListPanel.Children.Add(card);
        }
    }

    private void FilterBox_TextChanged(AutoSuggestBox sender, AutoSuggestBoxTextChangedEventArgs args) => Refresh();
    private void OpenPopupBtn_Click(object sender, RoutedEventArgs e) => App.Services.TriggerClipboardPopup();
    private void ClearUnpinnedBtn_Click(object sender, RoutedEventArgs e) => App.Services.ClipboardStore.ClearUnpinned();

    private void HotkeyPicker_Changed(string hotkey)
    {
        App.Services.Settings.Current.ClipboardManager.Hotkey = hotkey;
        App.Services.Settings.Save();
        App.Services.NotifyHotkeysChanged();
    }

    private static string ReplaceParentheticalHotkey(string text, string hotkey)
    {
        if (string.IsNullOrWhiteSpace(hotkey)) return text;
        int open = text.LastIndexOf('(');
        int close = text.LastIndexOf(')');
        return open >= 0 && close > open ? $"{text[..open]}({hotkey}){text[(close + 1)..]}" : text;
    }
}
