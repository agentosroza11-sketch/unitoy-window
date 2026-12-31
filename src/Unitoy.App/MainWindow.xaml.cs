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
    private readonly MouseUtilitiesService _mouseUtilities;
    private readonly UISettings _uiSettings = new();
    private FlowLauncherWindow? _launcherWindow;
    private ClipboardPopupWindow? _clipboardWindow;
    private ColorPickerOverlayWindow? _colorPickerOverlay;
    private WindowSnapOverlayWindow? _windowSnapOverlay;
    private bool _forceExit;
    private bool _isDialogOpen;

    public MouseUtilitiesService MouseUtilities => _mouseUtilities;

    public void SuspendGlobalHotkeys()
    {
        _messageHost.UnregisterAllHotkeys();
        _mouseUtilities.SetSuspended(true);
    }

    public void ResumeGlobalHotkeys()
    {
        _mouseUtilities.SetSuspended(false);
        _messageHost.RegisterAllHotkeys(App.Services.Settings.Current);
    }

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
        _mouseUtilities = new MouseUtilitiesService(DispatcherQueue);
        _mouseUtilities.StateChanged += () => App.Services.NotifyMouseUtilitiesStateChanged();
        _forceDeleteHook = new ForceDeleteKeyHook(() => App.Services.Settings.Current.ForceDelete.Enabled);
        _forceDeleteHook.Triggered += explorerHwnd =>
        {
            DispatcherQueue.TryEnqueue(async () =>
            {
                var selected = ExplorerSelectionService.GetSelectedPaths(explorerHwnd);
                if (selected.Count > 0)
                {
                    // Show ONLY the standalone Force Delete window without opening MainWindow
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
            _mouseUtilities.ApplySettings();
        });
        App.Services.HotkeysChanged += () => _messageHost.RegisterAllHotkeys(App.Services.Settings.Current);

        App.Services.RequestOpenColorPicker += () => DispatcherQueue.TryEnqueue(OpenColorPickerOverlay);
        App.Services.RequestOpenClipboardPopup += () => DispatcherQueue.TryEnqueue(OpenClipboardPopup);
        App.Services.RequestOpenFlowLauncher += () => DispatcherQueue.TryEnqueue(OpenFlowLauncher);
        App.Services.RequestNavigateToImageResizer += () => DispatcherQueue.TryEnqueue(() => NavigateToTag("imageresizer"));
        App.Services.RequestNavigateToAutoClicker += () => DispatcherQueue.TryEnqueue(() => NavigateToTag("autoclicker"));
        App.Services.RequestNavigateToForceDelete += () => DispatcherQueue.TryEnqueue(() => NavigateToTag("forcedelete"));
        App.Services.RequestNavigateToMouseUtilities += () => DispatcherQueue.TryEnqueue(() => NavigateToTag("mouseutils"));
        App.Services.RequestNavigateToWindowSnap += () => DispatcherQueue.TryEnqueue(() => NavigateToTag("windowsnap"));
        App.Services.RequestNavigateToHostsEditor += () => DispatcherQueue.TryEnqueue(() => NavigateToTag("hostseditor"));
        App.Services.RequestFindMyMouse += () => DispatcherQueue.TryEnqueue(() => _mouseUtilities.TriggerFindMyMouse());
        App.Services.RequestToggleMouseHighlighter += () => DispatcherQueue.TryEnqueue(() => _mouseUtilities.ToggleHighlighter());
        App.Services.RequestToggleMouseCrosshairs += () => DispatcherQueue.TryEnqueue(() => _mouseUtilities.ToggleCrosshairs());
        App.Services.RequestOpenWindowSnapPicker += () => DispatcherQueue.TryEnqueue(OpenWindowSnapOverlay);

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
            _mouseUtilities.Dispose();
            _trayIcon.Dispose();
            _messageHost.Dispose();
            App.Services.Dispose();
            _launcherWindow?.Close();
            _clipboardWindow?.Close();
            _colorPickerOverlay?.Close();
            _windowSnapOverlay?.Close();
        };

        ApplyThemeAndPalette();
        ApplyLocalization();
        NavView.SelectedItem = NavDashboard;

        // Capture initial clipboard text so Clipboard Manager isn't empty on first open
        DispatcherQueue.TryEnqueue(OnClipboardUpdated);
    }

    public void RestoreFromTray()
    {
        if (AppWindow.Presenter is OverlappedPresenter p && p.State == OverlappedPresenterState.Minimized)
        {
            p.Restore();
        }
        AppWindow.Show();
        Activate();
        Unitoy.Core.Native.Win32Interop.SetForegroundWindow(WindowNative.GetWindowHandle(this));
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
            return;
        }
        if (request.ForceDeleteFiles.Count > 0)
        {
            // Show ONLY the standalone Force Delete window without opening MainWindow
            await ConfirmAndForceDeleteAsync(request.ForceDeleteFiles);
            return;
        }

        // Plain re-launch while already running (e.g. minimized in tray): restore the main window
        if (!request.StartMinimized)
        {
            RestoreFromTray();
        }
    }

    public async Task<IReadOnlyList<ForceDeleteResult>?> ConfirmAndForceDeleteAsync(IReadOnlyList<string> paths)
    {
        if (paths.Count == 0) return null;
        try
        {
            var win = new ForceDeleteWindow(paths);
            win.Activate();
            return await win.CompletionTask;
        }
        catch
        {
            return null;
        }
    }

    private void ApplyThemeAndPalette()
    {
        var cfg = App.Services.Settings.Current;
        var theme = ThemeHelper.ResolveElementTheme(cfg.ThemeMode);

        WindowRootGrid.RequestedTheme = theme;
        ShortcutHintsBar.RequestedTheme = theme;
        ShortcutHintsBar.Visibility = cfg.ShowShortcutHintsBar ? Visibility.Visible : Visibility.Collapsed;

        ThemeHelper.ApplyTitleBarColors(AppWindow, cfg.ThemeMode);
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
        NavAutoClicker.Content = loc["Nav.AutoClicker"];
        NavForceDelete.Content = loc["Nav.ForceDelete"];
        NavMouseUtilities.Content = loc["Nav.MouseUtilities"];
        NavWindowSnap.Content = loc["Nav.WindowSnap"];
        NavHostsEditor.Content = loc["Nav.HostsEditor"];

        var cfg = App.Services.Settings.Current;
        HintLauncherText.Text = $"{cfg.FlowLauncher.Hotkey} {loc["Nav.FlowLauncher"]}";
        HintColorPickerText.Text = $"{cfg.ColorPicker.Hotkey} {loc["Nav.ColorPicker"]}";
        HintClipboardText.Text = $"{cfg.ClipboardManager.Hotkey} {loc["Nav.ClipboardManager"]}";
        HintWindowSnapText.Text = $"{cfg.WindowSnap.PickerHotkey} {loc["Nav.WindowSnap"]}";
        HintAutoClickerText.Text = $"{cfg.AutoClicker.RecordHotkey}/{cfg.AutoClicker.PlayMacroHotkey} {loc["Nav.AutoClicker"]}";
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
            "autoclicker" => typeof(AutoClickerPage),
            "forcedelete" => typeof(ForceDeletePage),
            "mouseutils" => typeof(MouseUtilitiesPage),
            "windowsnap" => typeof(WindowSnapPage),
            "hostseditor" => typeof(HostsEditorPage),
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
                case WindowMessageHost.HotkeyMouseHighlighter:
                    _mouseUtilities.ToggleHighlighter();
                    break;
                case WindowMessageHost.HotkeyMouseCrosshairs:
                    _mouseUtilities.ToggleCrosshairs();
                    break;
                case WindowMessageHost.HotkeySnapPicker:
                    OpenWindowSnapOverlay();
                    break;
                case WindowMessageHost.HotkeySnapLeftHalf:
                    SnapActive(WindowSnapPreset.LeftHalf);
                    break;
                case WindowMessageHost.HotkeySnapRightHalf:
                    SnapActive(WindowSnapPreset.RightHalf);
                    break;
                case WindowMessageHost.HotkeySnapTopHalf:
                    SnapActive(WindowSnapPreset.TopHalf);
                    break;
                case WindowMessageHost.HotkeySnapBottomHalf:
                    SnapActive(WindowSnapPreset.BottomHalf);
                    break;
                case WindowMessageHost.HotkeySnapLeftThird:
                    SnapActive(WindowSnapPreset.LeftThird);
                    break;
                case WindowMessageHost.HotkeySnapCenterThird:
                    SnapActive(WindowSnapPreset.CenterThird);
                    break;
                case WindowMessageHost.HotkeySnapRightThird:
                    SnapActive(WindowSnapPreset.RightThird);
                    break;
                case WindowMessageHost.HotkeySnapCenter:
                    SnapActive(WindowSnapPreset.Center);
                    break;
            }
        });
    }

    private void SnapActive(WindowSnapPreset preset)
    {
        var cfg = App.Services.Settings.Current.WindowSnap;
        if (!cfg.Enabled) return;
        WindowSnapService.SnapForegroundWindow(preset, cfg);
    }

    private void OpenWindowSnapOverlay()
    {
        var cfg = App.Services.Settings.Current.WindowSnap;
        if (!cfg.Enabled) return;

        nint target = Unitoy.Core.Native.Win32Interop.GetForegroundWindow();
        if (_windowSnapOverlay is null)
        {
            _windowSnapOverlay = new WindowSnapOverlayWindow();
            _windowSnapOverlay.Closed += (_, _) => _windowSnapOverlay = null;
        }
        _windowSnapOverlay.ShowForForegroundWindow(target);
    }

    private async void OnClipboardUpdated()
    {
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
                    try
                    {
                        var pkg = new DataPackage();
                        pkg.SetText(color.Hex);
                        Clipboard.SetContent(pkg);
                    }
                    catch
                    {
                        // Ignore transient clipboard lock
                    }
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
