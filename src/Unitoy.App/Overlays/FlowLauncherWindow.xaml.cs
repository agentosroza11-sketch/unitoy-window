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
using WinRT.Interop;

namespace Unitoy.App.Overlays;

public sealed partial class FlowLauncherWindow : Window
{
    private const int WinWidth = 690;
    private const int WinHeight = 450;

    private readonly FlowLauncherEngine _engine = new();
    private IReadOnlyList<LauncherItem> _currentItems = Array.Empty<LauncherItem>();
    private CancellationTokenSource? _iconLoadCts;
    private bool _closed;

    private static readonly Dictionary<string, SolidColorBrush> CategoryBrushes = new(StringComparer.OrdinalIgnoreCase);

    public FlowLauncherWindow()
    {
        InitializeComponent();
        ExtendsContentIntoTitleBar = true;
        AppWindow.Resize(new SizeInt32(WinWidth, WinHeight));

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
                _iconLoadCts?.Cancel();
                AppWindow.Hide();
            }
        };

        Closed += (_, _) =>
        {
            _closed = true;
            _iconLoadCts?.Cancel();
            _iconLoadCts?.Dispose();
            _iconLoadCts = null;
        };

        // Pre-warm Start Menu index on background thread so opening has 0ms lag
        _engine.PreloadAppsAsync();
    }

    public void ShowAndFocus()
    {
        LauncherRoot.RequestedTheme = ThemeHelper.ResolveElementTheme(App.Services.Settings.Current.ThemeMode);
        ClockText.Text = DateTime.Now.ToString("h:mm tt");
        QueryBox.PlaceholderText = App.Services.Localization["Launcher.SearchPlaceholder"];
        QueryBox.Text = string.Empty;
        RefreshResults();
        CenterOnScreen();
        AppWindow.Show();
        Activate();
        Unitoy.Core.Native.Win32Interop.SetForegroundWindow(WindowNative.GetWindowHandle(this));
        QueryBox.Focus(FocusState.Programmatic);
    }

    private void CenterOnScreen()
    {
        DisplayArea? display = Unitoy.Core.Native.Win32Interop.GetCursorPos(out var pt)
            ? DisplayArea.GetFromPoint(new PointInt32(pt.X, pt.Y), DisplayAreaFallback.Primary)
            : DisplayArea.GetFromWindowId(AppWindow.Id, DisplayAreaFallback.Primary);

        nint hwnd = WindowNative.GetWindowHandle(this);
        uint dpi = Unitoy.Core.Native.Win32Interop.GetDpiForWindow(hwnd);
        double scale = dpi >= 96 ? dpi / 96.0 : 1.0;

        int physW = (int)Math.Round(WinWidth * scale);
        int physH = (int)Math.Round(WinHeight * scale);

        if (display is not null)
        {
            var area = display.WorkArea;
            physW = Math.Min(physW, (int)(area.Width * 0.92));
            physH = Math.Min(physH, (int)(area.Height * 0.90));

            int x = area.X + (area.Width - physW) / 2;
            int y = area.Y + (area.Height - physH) / 3;
            AppWindow.MoveAndResize(new RectInt32(x, y, physW, physH));
        }
        else
        {
            AppWindow.Resize(new SizeInt32(physW, physH));
        }
    }

    private void RefreshResults()
    {
        if (_closed) return;
        _iconLoadCts?.Cancel();
        _iconLoadCts?.Dispose();
        _iconLoadCts = new CancellationTokenSource();
        var iconToken = _iconLoadCts.Token;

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
                _ = ApplyShellIconAsync(iconTile, item.IconSource, iconToken);
            }

            var stack = new StackPanel { Spacing = 2, VerticalAlignment = VerticalAlignment.Center };
            stack.Children.Add(new TextBlock { Text = item.Title, FontWeight = FontWeights.SemiBold, FontSize = 14.5 });
            stack.Children.Add(new TextBlock { Text = item.Subtitle, FontSize = 12, Opacity = 0.68, TextTrimming = TextTrimming.CharacterEllipsis });
            Grid.SetColumn(stack, 1);

            string? badgeText = item.ExecuteCompletesInput && !string.IsNullOrEmpty(item.AutocompleteText)
                ? "Tab"
                : shortcutNum <= 9 ? $"Alt+{shortcutNum}" : null;

            row.Children.Add(iconTile);
            row.Children.Add(stack);

            if (badgeText is not null)
            {
                var badge = new Border
                {
                    Style = (Style)Application.Current.Resources["UnitoyKeyBadgeStyle"],
                    Child = new TextBlock { Text = badgeText, FontSize = 11, Opacity = 0.72 }
                };
                Grid.SetColumn(badge, 2);
                row.Children.Add(badge);
            }

            row.Tag = item;
            ResultsList.Items.Add(row);
        }

        if (ResultsList.Items.Count > 0)
        {
            ResultsList.SelectedIndex = 0;
        }
    }

    private async Task ApplyShellIconAsync(Border tile, string path, CancellationToken token)
    {
        try
        {
            var image = await ShellIconService.GetBitmapImageAsync(path);
            if (image is null || token.IsCancellationRequested || _closed) return;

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

    private static SolidColorBrush GetCategoryBrush(string category)
    {
        if (CategoryBrushes.TryGetValue(category, out var cached)) return cached;
        var brush = category switch
        {
            "Unitoy" => new SolidColorBrush(Color.FromArgb(255, 217, 119, 6)),
            "AI" => new SolidColorBrush(Color.FromArgb(255, 139, 92, 246)),
            "Translate" => new SolidColorBrush(Color.FromArgb(255, 20, 184, 166)),
            "Dev" => new SolidColorBrush(Color.FromArgb(255, 99, 102, 241)),
            "Terminal" => new SolidColorBrush(Color.FromArgb(255, 51, 65, 85)),
            "URL" => new SolidColorBrush(Color.FromArgb(255, 37, 99, 235)),
            "Calculator" => new SolidColorBrush(Color.FromArgb(255, 16, 185, 129)),
            "Web" => new SolidColorBrush(Color.FromArgb(255, 14, 165, 233)),
            "Path" or "Folder" => new SolidColorBrush(Color.FromArgb(255, 234, 179, 8)),
            "System" => new SolidColorBrush(Color.FromArgb(255, 71, 85, 105)),
            _ => new SolidColorBrush(Color.FromArgb(255, 59, 130, 246))
        };
        CategoryBrushes[category] = brush;
        return brush;
    }

    private void QueryBox_TextChanged(object sender, TextChangedEventArgs e)
    {
        ClockText.Text = DateTime.Now.ToString("h:mm tt");
        RefreshResults();
    }

    private void ApplyAutocomplete(string text)
    {
        QueryBox.Text = text;
        QueryBox.SelectionStart = text.Length;
        QueryBox.SelectionLength = 0;
        QueryBox.Focus(FocusState.Programmatic);
    }

    private void ExecuteAt(int index)
    {
        if (index < 0 || index >= _currentItems.Count) return;
        var item = _currentItems[index];
        if (item.ExecuteCompletesInput && !string.IsNullOrEmpty(item.AutocompleteText))
        {
            ApplyAutocomplete(item.AutocompleteText);
            return;
        }
        AppWindow.Hide();
        item.Execute();
    }

    private void ResultsList_ItemClick(object sender, ItemClickEventArgs e)
    {
        if (e.ClickedItem is FrameworkElement fe && fe.Tag is LauncherItem item)
        {
            if (item.ExecuteCompletesInput && !string.IsNullOrEmpty(item.AutocompleteText))
            {
                ApplyAutocomplete(item.AutocompleteText);
                return;
            }
            AppWindow.Hide();
            item.Execute();
        }
    }

    private void QueryBox_PreviewKeyDown(object sender, KeyRoutedEventArgs e)
    {
        if (e.Key == VirtualKey.Tab && ResultsList.SelectedIndex >= 0 && ResultsList.SelectedIndex < _currentItems.Count)
        {
            var selected = _currentItems[ResultsList.SelectedIndex];
            if (!string.IsNullOrEmpty(selected.AutocompleteText))
            {
                ApplyAutocomplete(selected.AutocompleteText);
                e.Handled = true;
            }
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

        if (e.Key == VirtualKey.Tab && ResultsList.SelectedIndex >= 0 && ResultsList.SelectedIndex < _currentItems.Count)
        {
            var selected = _currentItems[ResultsList.SelectedIndex];
            if (!string.IsNullOrEmpty(selected.AutocompleteText))
            {
                ApplyAutocomplete(selected.AutocompleteText);
                e.Handled = true;
                return;
            }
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
            ResultsList.ScrollIntoView(ResultsList.SelectedItem);
            e.Handled = true;
        }
        else if (e.Key == VirtualKey.Up && ResultsList.Items.Count > 0)
        {
            ResultsList.SelectedIndex = (ResultsList.SelectedIndex - 1 + ResultsList.Items.Count) % ResultsList.Items.Count;
            ResultsList.ScrollIntoView(ResultsList.SelectedItem);
            e.Handled = true;
        }
    }
}
