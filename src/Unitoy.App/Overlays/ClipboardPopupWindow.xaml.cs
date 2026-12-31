using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Unitoy.App.Services;
using Unitoy.Core.Models;
using Unitoy.Core.Native;
using Unitoy.Core.Services;
using Windows.ApplicationModel.DataTransfer;
using Windows.Graphics;
using Windows.System;

namespace Unitoy.App.Overlays;

public sealed partial class ClipboardPopupWindow : Window
{
    private nint _previousForegroundHwnd;
    private IReadOnlyList<ClipboardItem> _currentItems = Array.Empty<ClipboardItem>();

    public ClipboardPopupWindow()
    {
        InitializeComponent();
        ExtendsContentIntoTitleBar = true;
        AppWindow.Resize(new SizeInt32(460, 520));

        if (AppWindow.Presenter is OverlappedPresenter p)
        {
            p.IsAlwaysOnTop = true;
            p.IsMinimizable = false;
            p.IsMaximizable = false;
            p.IsResizable = false;
            // Remove native title bar caption buttons so only our single custom '✕' button is shown
            p.SetBorderAndTitleBar(true, false);
        }

        Activated += (_, e) =>
        {
            if (e.WindowActivationState == WindowActivationState.Deactivated)
            {
                AppWindow.Hide();
            }
        };
    }

    public void ShowAndRefresh()
    {
        _previousForegroundHwnd = Unitoy.Core.Native.Win32Interop.GetForegroundWindow();
        PopupRoot.RequestedTheme = ThemeHelper.ResolveElementTheme(App.Services.Settings.Current.ThemeMode);
        TitleText.Text = App.Services.Localization["Nav.ClipboardManager"];
        SearchInput.PlaceholderText = App.Services.Localization["Clipboard.SearchPlaceholder"];
        AutomationProperties.SetName(CloseBtn, App.Services.Localization["Settings.Close"]);
        SearchInput.Text = string.Empty;
        PopulateList();
        CenterOnScreen();
        AppWindow.Show();
        Activate();
        SearchInput.Focus(FocusState.Programmatic);
    }

    private void CenterOnScreen()
    {
        var display = DisplayArea.GetFromWindowId(AppWindow.Id, DisplayAreaFallback.Primary);
        if (display is null) return;
        var area = display.WorkArea;
        int x = area.X + (area.Width - 460) / 2;
        int y = area.Y + (area.Height - 520) / 3;
        AppWindow.Move(new PointInt32(x, y));
    }

    private void PopulateList()
    {
        _currentItems = App.Services.ClipboardStore.GetItems(SearchInput.Text);
        ClipsList.Items.Clear();

        foreach (var item in _currentItems)
        {
            var stack = new StackPanel { Spacing = 2, Padding = new Thickness(4, 6, 4, 6), Tag = item };
            stack.Children.Add(new TextBlock
            {
                Text = (item.IsPinned ? "📌 " : "") + item.Preview,
                TextWrapping = TextWrapping.Wrap,
                MaxLines = 2,
                FontSize = 13.5
            });
            stack.Children.Add(new TextBlock
            {
                Text = item.CapturedAt.ToLocalTime().ToString("HH:mm:ss"),
                FontSize = 11,
                Opacity = 0.55
            });

            ClipsList.Items.Add(stack);
        }

        if (ClipsList.Items.Count > 0)
        {
            ClipsList.SelectedIndex = 0;
        }
    }

    private void SearchInput_TextChanged(object sender, TextChangedEventArgs e) => PopulateList();

    private async void ClipsList_ItemClick(object sender, ItemClickEventArgs e)
    {
        ClipboardItem? item = null;
        if (e.ClickedItem is FrameworkElement fe && fe.Tag is ClipboardItem tagged)
        {
            item = tagged;
        }
        else if (ClipsList.SelectedIndex >= 0 && ClipsList.SelectedIndex < _currentItems.Count)
        {
            item = _currentItems[ClipsList.SelectedIndex];
        }

        if (item is not null)
        {
            await PasteAndCloseAsync(item);
        }
    }

    private async Task PasteAndCloseAsync(ClipboardItem item)
    {
        var clean = PlainTextNormalizer.Normalize(item.Content, App.Services.Settings.Current.ClipboardManager.NormalizeKhmerWhitespace);
        var pkg = new DataPackage();
        pkg.SetText(clean);
        Clipboard.SetContent(pkg);
        Clipboard.Flush();

        // Hide popup immediately before restoring focus and pasting
        AppWindow.Hide();

        if (_previousForegroundHwnd != 0)
        {
            Unitoy.Core.Native.Win32Interop.SetForegroundWindow(_previousForegroundHwnd);
            await Task.Delay(120);
            Unitoy.Core.Native.Win32Interop.SendCtrlV();
        }
    }

    private async void PopupRoot_KeyDown(object sender, KeyRoutedEventArgs e)
    {
        if (e.Key == VirtualKey.Escape)
        {
            AppWindow.Hide();
            e.Handled = true;
        }
        else if (e.Key == VirtualKey.Down && ClipsList.Items.Count > 0)
        {
            ClipsList.SelectedIndex = (ClipsList.SelectedIndex + 1) % ClipsList.Items.Count;
            e.Handled = true;
        }
        else if (e.Key == VirtualKey.Up && ClipsList.Items.Count > 0)
        {
            ClipsList.SelectedIndex = (ClipsList.SelectedIndex - 1 + ClipsList.Items.Count) % ClipsList.Items.Count;
            e.Handled = true;
        }
        else if (e.Key == VirtualKey.Enter && ClipsList.SelectedIndex >= 0 && ClipsList.SelectedIndex < _currentItems.Count)
        {
            e.Handled = true;
            await PasteAndCloseAsync(_currentItems[ClipsList.SelectedIndex]);
        }
    }

    private void CloseBtn_Click(object sender, RoutedEventArgs e) => AppWindow.Hide();
}
