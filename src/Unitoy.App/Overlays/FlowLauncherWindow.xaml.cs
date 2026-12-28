using Microsoft.UI;
using Microsoft.UI.Input;
using Microsoft.UI.Text;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Unitoy.App.Services;
using Unitoy.Core.Models;
using Windows.Graphics;
using Windows.System;
using Windows.UI;
using Windows.UI.Core;

namespace Unitoy.App.Overlays;

public sealed partial class FlowLauncherWindow : Window
{
    private readonly FlowLauncherEngine _engine = new();
    private IReadOnlyList<LauncherItem> _currentItems = Array.Empty<LauncherItem>();

    public FlowLauncherWindow()
    {
        InitializeComponent();
        ExtendsContentIntoTitleBar = true;
        AppWindow.Resize(new SizeInt32(680, 440));

        if (AppWindow.Presenter is OverlappedPresenter p)
        {
            p.IsAlwaysOnTop = true;
            p.IsMinimizable = false;
            p.IsMaximizable = false;
            p.IsResizable = false;
            p.SetBorderAndTitleBar(true, false);
        }

        Activated += (_, e) =>
        {
            if (e.WindowActivationState == WindowActivationState.Deactivated)
            {
                AppWindow.Hide();
            }
        };

        // Pre-warm Start Menu index on background thread so opening has 0ms lag
        _engine.PreloadAppsAsync();
    }

    public void ShowAndFocus()
    {
        LauncherRoot.RequestedTheme = ThemeHelper.ResolveElementTheme(App.Services.Settings.Current.ThemeMode);
        ClockText.Text = DateTime.Now.ToString("h:mm tt");
        QueryBox.PlaceholderText = App.Services.Localization.CurrentLanguage == AppLanguage.Khmer
            ? "វាយទីនេះដើម្បីស្វែងរក..."
            : "Type here to search";
        QueryBox.Text = string.Empty;
        RefreshResults();
        CenterOnScreen();
        AppWindow.Show();
        Activate();
        QueryBox.Focus(FocusState.Programmatic);
    }

    private void CenterOnScreen()
    {
        var display = DisplayArea.GetFromWindowId(AppWindow.Id, DisplayAreaFallback.Primary);
        if (display is null) return;
        var area = display.WorkArea;
        int x = area.X + (area.Width - 680) / 2;
        int y = area.Y + (area.Height - 440) / 3;
        AppWindow.Move(new PointInt32(x, y));
    }

    private void RefreshResults()
    {
        _currentItems = _engine.Query(QueryBox.Text);
        ResultsList.Items.Clear();

        for (int i = 0; i < _currentItems.Count; i++)
        {
            var item = _currentItems[i];
            int shortcutNum = i + 1;

            var row = new Grid { ColumnSpacing = 14, Padding = new Thickness(6, 8, 8, 8) };
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            var iconTile = new Border
            {
                Width = 34,
                Height = 34,
                CornerRadius = new CornerRadius(8),
                VerticalAlignment = VerticalAlignment.Center,
                Background = GetCategoryBrush(item.Category),
                Child = new FontIcon
                {
                    Glyph = item.Glyph,
                    FontSize = 16,
                    Foreground = new SolidColorBrush(Colors.White),
                    HorizontalAlignment = HorizontalAlignment.Center,
                    VerticalAlignment = VerticalAlignment.Center
                }
            };

            if (!string.IsNullOrEmpty(item.IconSource))
            {
                _ = ApplyShellIconAsync(iconTile, item.IconSource);
            }

            var stack = new StackPanel { Spacing = 2, VerticalAlignment = VerticalAlignment.Center };
            stack.Children.Add(new TextBlock { Text = item.Title, FontWeight = FontWeights.SemiBold, FontSize = 14.5 });
            stack.Children.Add(new TextBlock { Text = item.Subtitle, FontSize = 12, Opacity = 0.68, TextTrimming = TextTrimming.CharacterEllipsis });
            Grid.SetColumn(stack, 1);

            var badge = new Border
            {
                Style = (Style)Application.Current.Resources["UnitoyKeyBadgeStyle"],
                Child = new TextBlock { Text = $"Alt+{shortcutNum}", FontSize = 11, Opacity = 0.72 }
            };
            Grid.SetColumn(badge, 2);

            row.Children.Add(iconTile);
            row.Children.Add(stack);
            row.Children.Add(badge);

            row.Tag = item;
            ResultsList.Items.Add(row);
        }

        if (ResultsList.Items.Count > 0)
        {
            ResultsList.SelectedIndex = 0;
        }
    }

    private static async Task ApplyShellIconAsync(Border tile, string path)
    {
        try
        {
            var image = await ShellIconService.GetBitmapImageAsync(path);
            if (image is null) return;

            tile.Background = new SolidColorBrush(Colors.Transparent);
            tile.Child = new Image
            {
                Source = image,
                Width = 30,
                Height = 30,
                Stretch = Stretch.Uniform,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center
            };
        }
        catch
        {
            // Keep the glyph fallback if the icon cannot be loaded
        }
    }

    private static SolidColorBrush GetCategoryBrush(string category) => category switch
    {
        "Unitoy" => new SolidColorBrush(Color.FromArgb(255, 217, 119, 6)),
        "Calculator" => new SolidColorBrush(Color.FromArgb(255, 16, 185, 129)),
        "Web" => new SolidColorBrush(Color.FromArgb(255, 14, 165, 233)),
        "Path" or "Folder" => new SolidColorBrush(Color.FromArgb(255, 234, 179, 8)),
        "System" => new SolidColorBrush(Color.FromArgb(255, 71, 85, 105)),
        _ => new SolidColorBrush(Color.FromArgb(255, 59, 130, 246))
    };

    private void QueryBox_TextChanged(object sender, TextChangedEventArgs e)
    {
        ClockText.Text = DateTime.Now.ToString("h:mm tt");
        RefreshResults();
    }

    private void ExecuteAt(int index)
    {
        if (index < 0 || index >= _currentItems.Count) return;
        var item = _currentItems[index];
        AppWindow.Hide();
        item.Execute();
    }

    private void ResultsList_ItemClick(object sender, ItemClickEventArgs e)
    {
        if (e.ClickedItem is FrameworkElement fe && fe.Tag is LauncherItem item)
        {
            AppWindow.Hide();
            item.Execute();
        }
    }

    private void LauncherRoot_KeyDown(object sender, KeyRoutedEventArgs e)
    {
        bool alt = InputKeyboardSource.GetKeyStateForCurrentThread(VirtualKey.Menu).HasFlag(CoreVirtualKeyStates.Down);
        if (alt && e.Key is >= VirtualKey.Number1 and <= VirtualKey.Number9)
        {
            int idx = (int)(e.Key - VirtualKey.Number1);
            ExecuteAt(idx);
            e.Handled = true;
            return;
        }

        if (e.Key == VirtualKey.Escape)
        {
            AppWindow.Hide();
            e.Handled = true;
        }
        else if (e.Key == VirtualKey.Enter)
        {
            ExecuteAt(ResultsList.SelectedIndex);
            e.Handled = true;
        }
        else if (e.Key == VirtualKey.Down && ResultsList.Items.Count > 0)
        {
            ResultsList.SelectedIndex = (ResultsList.SelectedIndex + 1) % ResultsList.Items.Count;
            e.Handled = true;
        }
        else if (e.Key == VirtualKey.Up && ResultsList.Items.Count > 0)
        {
            ResultsList.SelectedIndex = (ResultsList.SelectedIndex - 1 + ResultsList.Items.Count) % ResultsList.Items.Count;
            e.Handled = true;
        }
    }
}
