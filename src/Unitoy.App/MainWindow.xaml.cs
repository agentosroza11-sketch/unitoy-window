using Microsoft.UI;
using Microsoft.UI.Input;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Unitoy.App.Dialogs;
using Unitoy.App.Overlays;
using Unitoy.App.Pages;
using Unitoy.App.Services;
using Unitoy.Core.Models;
using Unitoy.Core.Native;
using Unitoy.Core.Services;
using Windows.ApplicationModel.DataTransfer;
using Windows.Graphics;
using Windows.System;
using Windows.UI.Core;
using Windows.UI.ViewManagement;
using WinRT.Interop;

namespace Unitoy.App;

public sealed partial class MainWindow : Window
{
    private readonly WindowMessageHost _messageHost;
    private readonly TrayIconService _trayIcon;
    private readonly ForceDeleteKeyHook _forceDeleteHook;
    private readonly UISettings _uiSettings = new();
    private FlowLauncherWindow? _launcherWindow;
    private ClipboardPopupWindow? _clipboardWindow;
    private ColorPickerOverlayWindow? _colorPickerOverlay;
    private bool _suppressNextClipboardCapture;
    private bool _forceExit;
    private bool _isDialogOpen;

    public MainWindow()
    {
        InitializeComponent();

        ExtendsContentIntoTitleBar = true;
        SetTitleBar(TitleBarDragRegion);
        AppWindow.Resize(new SizeInt32(1200, 760));

        string iconPath = Path.Combine(AppContext.BaseDirectory, "Assets", "Unitoy.ico");
        if (File.Exists(iconPath))
        {
            AppWindow.SetIcon(iconPath);
        }

        nint hwnd = WindowNative.GetWindowHandle(this);
        _messageHost = new WindowMessageHost(hwnd);
        _trayIcon = new TrayIconService(hwnd, iconPath);
        _forceDeleteHook = new ForceDeleteKeyHook(() => App.Services.Settings.Current.ForceDelete.Enabled);
        _forceDeleteHook.Triggered += explorerHwnd =>
        {
            DispatcherQueue.TryEnqueue(async () =>
            {
                var selected = ExplorerSelectionService.GetSelectedPaths(explorerHwnd);
                if (selected.Count > 0)
                {
                    RestoreFromTray();
                    await ConfirmAndForceDeleteAsync(selected);
                }
            });
        };
        _trayIcon.OpenRequested += () => DispatcherQueue.TryEnqueue(RestoreFromTray);
        _trayIcon.ExitRequested += () => DispatcherQueue.TryEnqueue(() =>
        {
            _forceExit = true;
            Close();
        });

        _messageHost.HotkeyPressed += OnGlobalHotkeyPressed;
        _messageHost.ClipboardUpdated += OnClipboardUpdated;
        _messageHost.TrayMessageReceived += lParam => _trayIcon.HandleTrayMessage(lParam);
        _messageHost.RegisterAllHotkeys(App.Services.Settings.Current);

        App.Services.AutoClicker.RunningStateChanged += running => DispatcherQueue.TryEnqueue(() =>
        {
            var loc = App.Services.Localization;
            _trayIcon.UpdateTooltip(running ? loc["Tray.TooltipAutoClicker"] : loc["Tray.TooltipIdle"]);
        });

        AppWindow.Closing += (_, args) =>
        {
            if (!_forceExit && App.Services.Settings.Current.MinimizeToTray)
            {
                args.Cancel = true;
                AppWindow.Hide();
            }
        };

        App.Services.Localization.LanguageChanged += _ => DispatcherQueue.TryEnqueue(() =>
        {
            ApplyLocalization();
            _trayIcon.UpdateTooltip(App.Services.AutoClicker.IsPlayingMacro
                ? App.Services.Localization["Tray.TooltipAutoClicker"]
                : App.Services.Localization["Tray.TooltipIdle"]);
        });
        App.Services.Settings.SettingsChanged += _ => DispatcherQueue.TryEnqueue(() =>
        {
            ApplyThemeAndPalette();
            ApplyLocalization();
            _messageHost.RegisterAllHotkeys(App.Services.Settings.Current);
        });
        App.Services.HotkeysChanged += () => _messageHost.RegisterAllHotkeys(App.Services.Settings.Current);

        App.Services.RequestOpenColorPicker += () => DispatcherQueue.TryEnqueue(OpenColorPickerOverlay);
        App.Services.RequestOpenClipboardPopup += () => DispatcherQueue.TryEnqueue(OpenClipboardPopup);
        App.Services.RequestOpenFlowLauncher += () => DispatcherQueue.TryEnqueue(OpenFlowLauncher);
        App.Services.RequestPastePlainText += () => DispatcherQueue.TryEnqueue(() => _ = ExecutePasteAsPlainTextAsync());
        App.Services.RequestNavigateToImageResizer += () => DispatcherQueue.TryEnqueue(() => NavigateToTag("imageresizer"));
        App.Services.RequestNavigateToAutoClicker += () => DispatcherQueue.TryEnqueue(() => NavigateToTag("autoclicker"));
        App.Services.RequestNavigateToForceDelete += () => DispatcherQueue.TryEnqueue(() => NavigateToTag("forcedelete"));

        _uiSettings.ColorValuesChanged += (_, _) =>
        {
            if (App.Services.Settings.Current.ThemeMode == AppThemeMode.System)
            {
                DispatcherQueue.TryEnqueue(ApplyThemeAndPalette);
            }
        };

        Closed += (_, _) =>
        {
            _forceDeleteHook.Dispose();
            _trayIcon.Dispose();
            _messageHost.Dispose();
            App.Services.Dispose();
            _launcherWindow?.Close();
            _clipboardWindow?.Close();
            _colorPickerOverlay?.Close();
        };

        ApplyThemeAndPalette();
        ApplyLocalization();
        NavView.SelectedItem = NavDashboard;

        // Capture initial clipboard text so Clipboard Manager isn't empty on first open
        DispatcherQueue.TryEnqueue(OnClipboardUpdated);
    }

    public void RestoreFromTray()
    {
        AppWindow.Show();
        Activate();
    }

    public void NavigateToTag(string tag)
    {
        foreach (var item in NavView.MenuItems.OfType<NavigationViewItem>())
        {
            if (string.Equals(item.Tag?.ToString(), tag, StringComparison.OrdinalIgnoreCase))
            {
                NavView.SelectedItem = item;
                return;
            }
        }
    }

    public void NavigateToImageResizer(IReadOnlyList<string> files)
    {
        NavigateToTag("imageresizer");
        if (ContentFrame.Content is ImageResizerPage page)
        {
            page.AddFiles(files);
        }
    }

    public async void HandleCliRequest(CliRequest request)
    {
        if (request.ResizeFiles.Count > 0)
        {
            RestoreFromTray();
            NavigateToImageResizer(request.ResizeFiles);
        }
        if (request.ForceDeleteFiles.Count > 0)
        {
            RestoreFromTray();
            NavigateToTag("forcedelete");
            await ConfirmAndForceDeleteAsync(request.ForceDeleteFiles);
        }
    }

    public async Task<IReadOnlyList<ForceDeleteResult>?> ConfirmAndForceDeleteAsync(IReadOnlyList<string> paths)
    {
        if (_isDialogOpen || Content?.XamlRoot is null || paths.Count == 0) return null;
        _isDialogOpen = true;
        try
        {
            var confirm = new ForceDeleteDialog(paths)
            {
                XamlRoot = Content.XamlRoot,
                RequestedTheme = WindowRootGrid.RequestedTheme
            };
            var choice = await confirm.ShowAsync();
            if (choice != ContentDialogResult.Primary) return null;

            bool killLockers = confirm.CloseLockingProcesses;
            var results = await Task.Run(() => ForceDeleteService.DeleteMany(paths, killLockers));

            await ShowForceDeleteResultAsync(results);
            return results;
        }
        catch
        {
            return null;
        }
        finally
        {
            _isDialogOpen = false;
        }
    }

    private async Task ShowForceDeleteResultAsync(IReadOnlyList<ForceDeleteResult> results)
    {
        if (Content?.XamlRoot is null) return;
        var loc = App.Services.Localization;
        int deleted = results.Count(r => r.Status == ForceDeleteStatus.Deleted);

        var panel = new StackPanel { Spacing = 6 };
        panel.Children.Add(new TextBlock
        {
            Text = string.Format(loc["ForceDelete.ResultSummary"], deleted, results.Count),
            FontWeight = Microsoft.UI.Text.FontWeights.SemiBold
        });

        foreach (var r in results.Take(10))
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

            panel.Children.Add(new TextBlock
            {
                Text = $"• {Path.GetFileName(r.Path)}: {status}{extra}",
                FontSize = 12,
                TextWrapping = TextWrapping.Wrap
            });
        }

        var dlg = new ContentDialog
        {
            XamlRoot = Content.XamlRoot,
            RequestedTheme = WindowRootGrid.RequestedTheme,
            CornerRadius = new CornerRadius(16),
            Title = loc["ForceDelete.ResultTitle"],
            Content = new ScrollViewer { MaxHeight = 320, Content = panel },
            CloseButtonText = loc["Settings.Close"]
        };
        await dlg.ShowAsync();
    }

    private void ApplyThemeAndPalette()
    {
        var cfg = App.Services.Settings.Current;
        var theme = ThemeHelper.ResolveElementTheme(cfg.ThemeMode);

        WindowRootGrid.RequestedTheme = theme;
        ShortcutHintsBar.RequestedTheme = theme;
        ShortcutHintsBar.Visibility = cfg.ShowShortcutHintsBar ? Visibility.Visible : Visibility.Collapsed;

        ThemeHelper.ApplyTitleBarColors(AppWindow, cfg.ThemeMode);

        var palette = BuiltInPalettes.GetById(cfg.ColorPaletteId);
        BrandBadge.Background = ThemeHelper.BrushFromHex(palette.AccentHex, Colors.DodgerBlue);
    }

    private void ApplyLocalization()
    {
        var loc = App.Services.Localization;
        TitleTaglineText.Text = loc["App.Tagline"];
        LanguageToggleButton.Content = loc["Lang.Short"];

        AutomationProperties.SetName(LanguageToggleButton, loc["TopBar.LanguageTooltip"]);
        AutomationProperties.SetName(ThemeToggleButton, loc["TopBar.ThemeTooltip"]);
        AutomationProperties.SetName(ShortcutsButton, loc["TopBar.ShortcutsTooltip"]);
        AutomationProperties.SetName(SettingsButton, loc["TopBar.SettingsTooltip"]);
        AutomationProperties.SetName(HideHintsBarButton, loc["Hints.HideTooltip"]);

        ToolTipService.SetToolTip(LanguageToggleButton, loc["TopBar.LanguageTooltip"]);
        ToolTipService.SetToolTip(ThemeToggleButton, loc["TopBar.ThemeTooltip"]);
        ToolTipService.SetToolTip(ShortcutsButton, loc["TopBar.ShortcutsTooltip"]);
        ToolTipService.SetToolTip(SettingsButton, loc["TopBar.SettingsTooltip"]);
        ToolTipService.SetToolTip(HideHintsBarButton, loc["Hints.HideTooltip"]);

        NavDashboard.Content = loc["Nav.Dashboard"];
        NavColorPicker.Content = loc["Nav.ColorPicker"];
        NavImageResizer.Content = loc["Nav.ImageResizer"];
        NavClipboard.Content = loc["Nav.ClipboardManager"];
        NavFlowLauncher.Content = loc["Nav.FlowLauncher"];
        NavPlainText.Content = loc["Nav.PastePlainText"];
        NavAutoClicker.Content = loc["Nav.AutoClicker"];
        NavForceDelete.Content = loc["Nav.ForceDelete"];

        HintLauncherText.Text = loc["Hints.Launcher"];
        HintColorPickerText.Text = loc["Hints.ColorPicker"];
        HintClipboardText.Text = loc["Hints.Clipboard"];
        HintPlainTextText.Text = loc["Hints.PlainText"];
        HintAutoClickerText.Text = loc["Hints.AutoClicker"];
        HintSettingsText.Text = loc["Hints.Settings"];
    }

    private void NavView_SelectionChanged(NavigationView sender, NavigationViewSelectionChangedEventArgs args)
    {
        if (args.SelectedItemContainer is not NavigationViewItem item) return;
        string tag = item.Tag?.ToString() ?? "dashboard";

        Type target = tag switch
        {
            "colorpicker" => typeof(ColorPickerPage),
            "imageresizer" => typeof(ImageResizerPage),
            "clipboard" => typeof(ClipboardManagerPage),
            "launcher" => typeof(FlowLauncherPage),
            "plaintext" => typeof(PastePlainTextPage),
            "autoclicker" => typeof(AutoClickerPage),
            "forcedelete" => typeof(ForceDeletePage),
            _ => typeof(DashboardPage)
        };

        if (ContentFrame.CurrentSourcePageType != target)
        {
            ContentFrame.Navigate(target);
        }
    }

    private void OnGlobalHotkeyPressed(int id)
    {
        DispatcherQueue.TryEnqueue(() =>
        {
            switch (id)
            {
                case WindowMessageHost.HotkeyColorPicker:
                    OpenColorPickerOverlay();
                    break;
                case WindowMessageHost.HotkeyClipboardManager:
                    OpenClipboardPopup();
                    break;
                case WindowMessageHost.HotkeyFlowLauncher:
                    OpenFlowLauncher();
                    break;
                case WindowMessageHost.HotkeyPastePlainText:
                    _ = ExecutePasteAsPlainTextAsync();
                    break;
                case WindowMessageHost.HotkeyAutoClicker:
                    App.Services.ToggleAutoClicker();
                    break;
                case WindowMessageHost.HotkeyAutoClickerRecord:
                    if (App.Services.Settings.Current.AutoClicker.Enabled)
                    {
                        App.Services.AutoClicker.ToggleRecording(App.Services.Settings.Current.AutoClicker.RecordedSteps);
                        if (!App.Services.AutoClicker.IsRecording) App.Services.Settings.Save();
                    }
                    break;
                case WindowMessageHost.HotkeyAutoClickerPlayMacro:
                    if (App.Services.Settings.Current.AutoClicker.Enabled)
                    {
                        App.Services.AutoClicker.ToggleMacroPlayback(App.Services.Settings.Current.AutoClicker);
                    }
                    break;
            }
        });
    }

    private async void OnClipboardUpdated()
    {
        if (_suppressNextClipboardCapture)
        {
            _suppressNextClipboardCapture = false;
            return;
        }

        var cfg = App.Services.Settings.Current.ClipboardManager;
        if (!cfg.Enabled) return;

        try
        {
            var content = Clipboard.GetContent();
            if (content.Contains(StandardDataFormats.Text))
            {
                var text = await content.GetTextAsync();
                if (!string.IsNullOrWhiteSpace(text))
                {
                    App.Services.ClipboardStore.AddOrPromote(text, cfg.MaxHistoryItems, cfg.SaveHistoryToDisk);
                }
            }
        }
        catch
        {
            // Clipboard temporarily locked by another app
        }
    }

    public async Task ExecutePasteAsPlainTextAsync(bool sendCtrlV = true)
    {
        var cfg = App.Services.Settings.Current.PastePlainText;
        if (!cfg.Enabled) return;

        try
        {
            var content = Clipboard.GetContent();
            if (!content.Contains(StandardDataFormats.Text)) return;

            var raw = await content.GetTextAsync();
            var clean = PlainTextNormalizer.Normalize(raw, cfg.NormalizeKhmerWhitespace);

            _suppressNextClipboardCapture = true;
            var pkg = new DataPackage();
            pkg.SetText(clean);
            Clipboard.SetContent(pkg);
            Clipboard.Flush();

            if (sendCtrlV)
            {
                // Wait for Win / Shift / Alt keys from Win+Ctrl+Shift+V to be released so SendCtrlV isn't modified
                var deadline = Environment.TickCount64 + 500;
                while (Environment.TickCount64 < deadline &&
                       (Unitoy.Core.Native.Win32Interop.IsKeyDown(Unitoy.Core.Native.Win32Interop.VK_LWIN) ||
                        Unitoy.Core.Native.Win32Interop.IsKeyDown(Unitoy.Core.Native.Win32Interop.VK_RWIN) ||
                        Unitoy.Core.Native.Win32Interop.IsKeyDown(Unitoy.Core.Native.Win32Interop.VK_SHIFT) ||
                        Unitoy.Core.Native.Win32Interop.IsKeyDown(Unitoy.Core.Native.Win32Interop.VK_MENU)))
                {
                    await Task.Delay(20);
                }

                await Task.Delay(40);
                Unitoy.Core.Native.Win32Interop.SendCtrlV();
                if (cfg.RestoreOriginalClipboard)
                {
                    await Task.Delay(120);
                    _suppressNextClipboardCapture = true;
                    var restorePkg = new DataPackage();
                    restorePkg.SetText(raw);
                    Clipboard.SetContent(restorePkg);
                }
            }
        }
        catch
        {
            // Ignore transient clipboard lock
        }
    }

    private void OpenFlowLauncher()
    {
        if (_launcherWindow is null)
        {
            _launcherWindow = new FlowLauncherWindow();
            _launcherWindow.Closed += (_, _) => _launcherWindow = null;
        }
        _launcherWindow.ShowAndFocus();
    }

    private void OpenClipboardPopup()
    {
        if (_clipboardWindow is null)
        {
            _clipboardWindow = new ClipboardPopupWindow();
            _clipboardWindow.Closed += (_, _) => _clipboardWindow = null;
        }
        _clipboardWindow.ShowAndRefresh();
    }

    private void OpenColorPickerOverlay()
    {
        if (_colorPickerOverlay is not null)
        {
            try { _colorPickerOverlay.Close(); } catch { }
            _colorPickerOverlay = null;
        }

        _colorPickerOverlay = new ColorPickerOverlayWindow(color =>
        {
            DispatcherQueue.TryEnqueue(() =>
            {
                var cfg = App.Services.Settings.Current.ColorPicker;
                cfg.RecentColors.RemoveAll(c => string.Equals(c, color.Hex, StringComparison.OrdinalIgnoreCase));
                cfg.RecentColors.Insert(0, color.Hex);
                if (cfg.RecentColors.Count > 24) cfg.RecentColors.RemoveRange(24, cfg.RecentColors.Count - 24);
                App.Services.Settings.Save();

                if (cfg.CopyImmediately)
                {
                    var pkg = new DataPackage();
                    pkg.SetText(color.Hex);
                    Clipboard.SetContent(pkg);
                }

                RestoreFromTray();
                NavigateToTag("colorpicker");
                if (ContentFrame.Content is ColorPickerPage page)
                {
                    page.ShowPickedColor(color);
                }
            });
        });
        _colorPickerOverlay.Closed += (_, _) => _colorPickerOverlay = null;
        _colorPickerOverlay.StartPicking();
    }

    private void LanguageToggleButton_Click(object sender, RoutedEventArgs e)
        => App.Services.ToggleLanguage();

    private void ThemeToggleButton_Click(object sender, RoutedEventArgs e)
    {
        var cfg = App.Services.Settings.Current;
        cfg.ThemeMode = cfg.ThemeMode switch
        {
            AppThemeMode.System => AppThemeMode.Dark,
            AppThemeMode.Dark => AppThemeMode.Light,
            _ => AppThemeMode.System
        };
        App.Services.Settings.Save();
    }

    private async void ShortcutsButton_Click(object sender, RoutedEventArgs e)
        => await OpenShortcutsDialogAsync();

    private async void SettingsButton_Click(object sender, RoutedEventArgs e)
        => await OpenSettingsDialogAsync();

    private void HideHintsBarButton_Click(object sender, RoutedEventArgs e)
    {
        App.Services.Settings.Current.ShowShortcutHintsBar = false;
        App.Services.Settings.Save();
    }

    private async Task OpenSettingsDialogAsync()
    {
        if (_isDialogOpen || Content?.XamlRoot is null) return;
        _isDialogOpen = true;
        try
        {
            var dialog = new SettingsDialog
            {
                XamlRoot = Content.XamlRoot,
                RequestedTheme = WindowRootGrid.RequestedTheme
            };
            await dialog.ShowAsync();
        }
        catch
        {
            // Prevent modal errors from closing MainWindow
        }
        finally
        {
            _isDialogOpen = false;
        }
    }

    private async Task OpenShortcutsDialogAsync()
    {
        if (_isDialogOpen || Content?.XamlRoot is null) return;
        _isDialogOpen = true;
        try
        {
            var dialog = new ShortcutsDialog
            {
                XamlRoot = Content.XamlRoot,
                RequestedTheme = WindowRootGrid.RequestedTheme
            };
            await dialog.ShowAsync();
        }
        catch
        {
            // Prevent modal errors from closing MainWindow
        }
        finally
        {
            _isDialogOpen = false;
        }
    }

    private async void WindowRootGrid_KeyDown(object sender, KeyRoutedEventArgs e)
    {
        bool ctrl = InputKeyboardSource.GetKeyStateForCurrentThread(VirtualKey.Control).HasFlag(CoreVirtualKeyStates.Down);
        bool shift = InputKeyboardSource.GetKeyStateForCurrentThread(VirtualKey.Shift).HasFlag(CoreVirtualKeyStates.Down);

        if (ctrl && !shift && e.Key == (VirtualKey)188) // Ctrl+,
        {
            e.Handled = true;
            await OpenSettingsDialogAsync();
        }
        else if (ctrl && shift && e.Key == VirtualKey.H) // Ctrl+Shift+H
        {
            e.Handled = true;
            App.Services.Settings.Current.ShowShortcutHintsBar = !App.Services.Settings.Current.ShowShortcutHintsBar;
            App.Services.Settings.Save();
        }
        else if (ctrl && shift && e.Key == (VirtualKey)191) // Ctrl+Shift+?
        {
            e.Handled = true;
            await OpenShortcutsDialogAsync();
        }
    }
}
