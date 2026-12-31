using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Unitoy.App.Services;
using Unitoy.Core.Services;
using Windows.Graphics;
using Windows.System;
using WinRT.Interop;

namespace Unitoy.App.Overlays;

public sealed partial class ForceDeleteWindow : Window
{
    private const int MaxListedItems = 12;
    private readonly IReadOnlyList<string> _paths;
    private readonly bool _hasDeletableItems;
    private readonly TaskCompletionSource<IReadOnlyList<ForceDeleteResult>?> _tcs = new();
    private IReadOnlyList<ForceDeleteResult>? _results;
    private bool _closed;
    private bool _deleting;

    public Task<IReadOnlyList<ForceDeleteResult>?> CompletionTask => _tcs.Task;

    public ForceDeleteWindow(IReadOnlyList<string> paths)
    {
        InitializeComponent();
        _paths = paths;

        ExtendsContentIntoTitleBar = true;
        SetTitleBar(DragHeader);
        AppWindow.Resize(new SizeInt32(540, 480));

        string iconPath = Path.Combine(AppContext.BaseDirectory, "Assets", "Unitoy.ico");
        if (File.Exists(iconPath))
        {
            AppWindow.SetIcon(iconPath);
        }

        if (AppWindow.Presenter is OverlappedPresenter p)
        {
            p.IsAlwaysOnTop = true;
            p.IsMinimizable = false;
            p.IsMaximizable = false;
            p.IsResizable = false;
            p.SetBorderAndTitleBar(true, false);
        }

        RootGrid.RequestedTheme = ThemeHelper.ResolveElementTheme(App.Services.Settings.Current.ThemeMode);

        var loc = App.Services.Localization;
        Title = loc["ForceDelete.DialogTitle"];
        DialogTitleText.Text = loc["ForceDelete.DialogTitle"];
        ConfirmBtn.Content = loc["ForceDelete.Confirm"];
        CancelBtn.Content = loc["Common.Cancel"];
        DoneCloseBtn.Content = loc["Settings.Close"];
        AutomationProperties.SetName(ModalCloseButton, loc["Common.Cancel"]);
        WarningBar.Message = loc["ForceDelete.DialogMessage"];
        ItemsHeader.Text = string.Format(loc["ForceDelete.ItemsHeader"], paths.Count);
        LockersHeader.Text = loc["ForceDelete.LockedBy"];
        ScanText.Text = loc["ForceDelete.Scanning"];
        KillCheck.Content = loc["ForceDelete.Kill"];

        foreach (var path in paths.Take(MaxListedItems))
        {
            bool isProtected = ForceDeleteService.IsProtectedPath(path);
            ItemsPanel.Children.Add(new TextBlock
            {
                Text = isProtected ? $"{path}  [{loc["ForceDelete.ProtectedTag"]}]" : path,
                FontSize = 12,
                TextTrimming = TextTrimming.CharacterEllipsis,
                Opacity = isProtected ? 0.55 : 1.0
            });
        }

        if (paths.Count > MaxListedItems)
        {
            ItemsPanel.Children.Add(new TextBlock
            {
                Text = string.Format(loc["ForceDelete.More"], paths.Count - MaxListedItems),
                FontSize = 12,
                Opacity = 0.65
            });
        }

        _hasDeletableItems = paths.Any(p => !ForceDeleteService.IsProtectedPath(p));
        // Keep ConfirmBtn disabled until locker scan finishes so KillCheck is reliably evaluated
        ConfirmBtn.IsEnabled = false;
        CenterOnScreen();

        Closed += (_, _) =>
        {
            _closed = true;
            _tcs.TrySetResult(_results);
        };
        _ = ScanLockersAsync();
    }

    private void CenterOnScreen()
    {
        var display = DisplayArea.GetFromWindowId(AppWindow.Id, DisplayAreaFallback.Primary);
        nint hwnd = WindowNative.GetWindowHandle(this);
        uint dpi = Unitoy.Core.Native.Win32Interop.GetDpiForWindow(hwnd);
        double scale = dpi >= 96 ? dpi / 96.0 : 1.0;

        int physW = (int)Math.Round(540 * scale);
        int physH = (int)Math.Round(480 * scale);

        if (display is not null)
        {
            var area = display.WorkArea;
            physW = Math.Min(physW, (int)(area.Width * 0.90));
            physH = Math.Min(physH, (int)(area.Height * 0.90));
            AppWindow.Resize(new SizeInt32(physW, physH));

            int x = area.X + (area.Width - physW) / 2;
            int y = area.Y + (area.Height - physH) / 2;
            AppWindow.Move(new PointInt32(x, y));
        }
        else
        {
            AppWindow.Resize(new SizeInt32(physW, physH));
        }
    }

    private async Task ScanLockersAsync()
    {
        try
        {
            var loc = App.Services.Localization;
            var lockers = await Task.Run(() => ForceDeleteService.FindLockers(_paths));
            if (_closed) return;

            ScanRing.IsActive = false;
            ScanRing.Visibility = Visibility.Collapsed;
            LockersPanel.Children.Clear();

            if (lockers.Count == 0)
            {
                ScanText.Text = loc["ForceDelete.NoLockers"];
            }
            else
            {
                ScanText.Visibility = Visibility.Collapsed;
                foreach (var locker in lockers)
                {
                    string label = $"{locker.Name} (PID {locker.Pid})";
                    bool isProtected = ForceDeleteService.IsProtectedProcess(locker);
                    LockersPanel.Children.Add(new TextBlock
                    {
                        Text = isProtected ? string.Format(loc["ForceDelete.ProtectedProcess"], label) : label,
                        FontSize = 12,
                        Opacity = isProtected ? 0.6 : 1.0
                    });
                }

                KillCheck.Visibility = Visibility.Visible;
            }

            if (!_deleting)
            {
                ConfirmBtn.IsEnabled = _hasDeletableItems;
            }
        }
        catch (Exception ex)
        {
            App.LogCrash("ForceDeleteWindow.ScanLockersAsync", ex);
            if (!_closed)
            {
                ScanRing.IsActive = false;
                ScanRing.Visibility = Visibility.Collapsed;
                if (!_deleting) ConfirmBtn.IsEnabled = _hasDeletableItems;
            }
        }
    }

    private async void ConfirmBtn_Click(object sender, RoutedEventArgs e)
    {
        if (_deleting || _closed) return;
        _deleting = true;
        ConfirmBtn.IsEnabled = false;
        CancelBtn.IsEnabled = false;
        ModalCloseButton.IsEnabled = false;

        try
        {
            bool killLockers = KillCheck.Visibility == Visibility.Visible && KillCheck.IsChecked == true;
            _results = await Task.Run(() => ForceDeleteService.DeleteMany(_paths, killLockers));
            if (!_closed)
            {
                ShowResults(_results);
            }
        }
        catch (Exception ex)
        {
            App.LogCrash("ForceDeleteWindow.ConfirmBtn_Click", ex);
        }
        finally
        {
            _deleting = false;
            if (!_closed) ModalCloseButton.IsEnabled = true;
        }
    }

    private void ShowResults(IReadOnlyList<ForceDeleteResult> results)
    {
        var loc = App.Services.Localization;
        int deleted = results.Count(r => r.Status == ForceDeleteStatus.Deleted);

        DialogTitleText.Text = loc["ForceDelete.ResultTitle"];
        ResultSummaryText.Text = string.Format(loc["ForceDelete.ResultSummary"], deleted, results.Count);
        ResultItemsPanel.Children.Clear();

        foreach (var r in results.Take(12))
        {
            string status = r.Status switch
            {
                ForceDeleteStatus.Deleted => loc["ForceDelete.Status.Deleted"],
                ForceDeleteStatus.NotFound => loc["ForceDelete.Status.NotFound"],
                ForceDeleteStatus.Protected => loc["ForceDelete.Status.Protected"],
                ForceDeleteStatus.ScheduledOnReboot => loc["ForceDelete.Status.Scheduled"],
                _ => loc["ForceDelete.Status.Failed"]
            };
            string extra = r.ClosedProcesses is { Count: > 0 }
                ? $" ({string.Format(loc["ForceDelete.Closed"], string.Join(", ", r.ClosedProcesses.Distinct()))})"
                : !string.IsNullOrWhiteSpace(r.Message) ? $" — {r.Message}" : string.Empty;

            ResultItemsPanel.Children.Add(new TextBlock
            {
                Text = $"• {Path.GetFileName(r.Path)}: {status}{extra}",
                FontSize = 12,
                TextWrapping = TextWrapping.Wrap
            });
        }

        if (results.Count > MaxListedItems)
        {
            ResultItemsPanel.Children.Add(new TextBlock
            {
                Text = string.Format(loc["ForceDelete.More"], results.Count - MaxListedItems),
                FontSize = 12,
                Opacity = 0.65
            });
        }

        ConfirmView.Visibility = Visibility.Collapsed;
        ResultView.Visibility = Visibility.Visible;
        ConfirmBtn.Visibility = Visibility.Collapsed;
        CancelBtn.Visibility = Visibility.Collapsed;
        DoneCloseBtn.Visibility = Visibility.Visible;
    }

    private void CancelBtn_Click(object sender, RoutedEventArgs e)
    {
        if (!_deleting) Close();
    }

    private void RootGrid_KeyDown(object sender, KeyRoutedEventArgs e)
    {
        if (e.Key == VirtualKey.Escape && !_deleting)
        {
            Close();
            e.Handled = true;
        }
    }
}
