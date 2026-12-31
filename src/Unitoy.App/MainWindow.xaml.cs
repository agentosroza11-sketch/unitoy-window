using Microsoft.UI.Input;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Unitoy.App.Dialogs;
using Unitoy.App.Overlays;
using Unitoy.App.Pages;
using Unitoy.App.Services;
using Unitoy.Core.Models;
using Unitoy.Core.Services;
using Windows.ApplicationModel.DataTransfer;
using Windows.Foundation;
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
    private string _lastHotkeySignature = string.Empty;
    private string _lastTypographySignature = string.Empty;

    // Coalesce rapid multi-select Explorer shell verb activations into one batch
    private readonly List<string> _pendingForceDeletePaths = new();
    private readonly List<string> _pendingResizePaths = new();
    private Microsoft.UI.Dispatching.DispatcherQueueTimer? _cliCoalesceTimer;

    public MouseUtilitiesService MouseUtilities => _mouseUtilities;
    public ElementTheme CurrentRequestedTheme => WindowRootGrid.RequestedTheme;

    public bool TryEnterDialog()
    {
        if (_isDialogOpen) return false;
        _isDialogOpen = true;
        return true;
    }

    public void ExitDialog() => _isDialogOpen = false;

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
        AppWindow.Resize(new SizeInt32(1280, 820));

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
        _messageHost.TaskbarCreated += () => DispatcherQueue.TryEnqueue(() => _trayIcon.ReAdd());
        _lastHotkeySignature = ComputeHotkeySignature(App.Services.Settings.Current);
        _lastTypographySignature = ComputeTypographySignature(App.Services.Settings.Current);
        _messageHost.RegisterAllHotkeys(App.Services.Settings.Current);

        App.Services.AutoClicker.RunningStateChanged += OnAutoClickerRunningChanged;
        App.Services.AutoClicker.RecordingStateChanged += OnAutoClickerRecordingChanged;

        AppWindow.Closing += (_, args) =>
        {
            if (!_forceExit && App.Services.Settings.Current.MinimizeToTray)
            {
                args.Cancel = true;
                AppWindow.Hide();
            }
        };

        App.Services.Localization.LanguageChanged += OnLanguageChanged;
        App.Services.Settings.SettingsChanged += OnSettingsChanged;
        App.Services.HotkeysChanged += OnHotkeysChanged;

        App.Services.RequestOpenColorPicker += OnRequestOpenColorPicker;
        App.Services.RequestOpenClipboardPopup += OnRequestOpenClipboardPopup;
        App.Services.RequestOpenFlowLauncher += OnRequestOpenFlowLauncher;
        App.Services.RequestNavigateToImageResizer += OnRequestNavigateToImageResizer;
        App.Services.RequestNavigateToAutoClicker += OnRequestNavigateToAutoClicker;
        App.Services.RequestNavigateToForceDelete += OnRequestNavigateToForceDelete;
        App.Services.RequestNavigateToMouseUtilities += OnRequestNavigateToMouseUtilities;
        App.Services.RequestNavigateToWindowSnap += OnRequestNavigateToWindowSnap;
        App.Services.RequestNavigateToHostsEditor += OnRequestNavigateToHostsEditor;
        App.Services.RequestFindMyMouse += OnRequestFindMyMouse;
        App.Services.RequestToggleMouseHighlighter += OnRequestToggleMouseHighlighter;
        App.Services.RequestToggleMouseCrosshairs += OnRequestToggleMouseCrosshairs;
        App.Services.RequestOpenWindowSnapPicker += OnRequestOpenWindowSnapPicker;

        _uiSettings.ColorValuesChanged += OnSystemColorValuesChanged;

        Closed += (_, _) =>
        {
            App.Services.AutoClicker.RunningStateChanged -= OnAutoClickerRunningChanged;
            App.Services.AutoClicker.RecordingStateChanged -= OnAutoClickerRecordingChanged;
            App.Services.Localization.LanguageChanged -= OnLanguageChanged;
            App.Services.Settings.SettingsChanged -= OnSettingsChanged;
            App.Services.HotkeysChanged -= OnHotkeysChanged;
            App.Services.RequestOpenColorPicker -= OnRequestOpenColorPicker;
            App.Services.RequestOpenClipboardPopup -= OnRequestOpenClipboardPopup;
            App.Services.RequestOpenFlowLauncher -= OnRequestOpenFlowLauncher;
            App.Services.RequestNavigateToImageResizer -= OnRequestNavigateToImageResizer;
            App.Services.RequestNavigateToAutoClicker -= OnRequestNavigateToAutoClicker;
            App.Services.RequestNavigateToForceDelete -= OnRequestNavigateToForceDelete;
            App.Services.RequestNavigateToMouseUtilities -= OnRequestNavigateToMouseUtilities;
            App.Services.RequestNavigateToWindowSnap -= OnRequestNavigateToWindowSnap;
            App.Services.RequestNavigateToHostsEditor -= OnRequestNavigateToHostsEditor;
            App.Services.RequestFindMyMouse -= OnRequestFindMyMouse;
            App.Services.RequestToggleMouseHighlighter -= OnRequestToggleMouseHighlighter;
            App.Services.RequestToggleMouseCrosshairs -= OnRequestToggleMouseCrosshairs;
            App.Services.RequestOpenWindowSnapPicker -= OnRequestOpenWindowSnapPicker;
            _uiSettings.ColorValuesChanged -= OnSystemColorValuesChanged;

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

        ApplyThemeAndLocalization();
        WindowRootGrid.SizeChanged += (_, e) =>
        {
            ShellCommandBar.DefaultLabelPosition = e.NewSize.Width < 700
                ? CommandBarDefaultLabelPosition.Collapsed
                : CommandBarDefaultLabelPosition.Right;
        };
        MainNavView.SelectedItem = NavDashboardItem;

        // Capture initial clipboard text so Clipboard Manager isn't empty on first open
        DispatcherQueue.TryEnqueue(OnClipboardUpdated);
    }

    private void OnAutoClickerRunningChanged(bool running) => DispatcherQueue.TryEnqueue(() =>
    {
        var loc = App.Services.Localization;
        _trayIcon.UpdateTooltip(running ? loc["Tray.TooltipAutoClicker"] : loc["Tray.TooltipIdle"]);
    });

    private void OnAutoClickerRecordingChanged(bool recording)
    {
        if (!recording)
        {
            // Persist recorded macro reliably once the background recording worker exits (e.g., F7 / Esc)
            DispatcherQueue.TryEnqueue(() => App.Services.Settings.Save());
        }
    }

    private void OnLanguageChanged(AppLanguage _) => DispatcherQueue.TryEnqueue(() =>
    {
        ApplyThemeAndLocalization();
        _trayIcon.UpdateTooltip(App.Services.AutoClicker.IsRunning || App.Services.AutoClicker.IsPlayingMacro
            ? App.Services.Localization["Tray.TooltipAutoClicker"]
            : App.Services.Localization["Tray.TooltipIdle"]);
    });

    private void OnSettingsChanged(AppSettings cfg) => DispatcherQueue.TryEnqueue(() =>
    {
        string typoSig = ComputeTypographySignature(cfg);
        bool typoChanged = !string.Equals(typoSig, _lastTypographySignature, StringComparison.Ordinal);
        if (typoChanged)
        {
            _lastTypographySignature = typoSig;
            App.ApplyTypographyResources(cfg);
        }

        ApplyThemeAndLocalization();

        string hkSig = ComputeHotkeySignature(cfg);
        if (!string.Equals(hkSig, _lastHotkeySignature, StringComparison.Ordinal))
        {
            _lastHotkeySignature = hkSig;
            _messageHost.RegisterAllHotkeys(cfg);
        }

        _mouseUtilities.ApplySettings();

        if (typoChanged)
        {
            RefreshActiveView();
        }
    });

    private static string ComputeTypographySignature(AppSettings cfg) =>
        $"{cfg.PrimaryFontFamily}|{cfg.KhmerFallbackFont}|{cfg.BaseFontSize:0.##}|{cfg.KhmerLineHeight:0.###}";

    private static string ComputeHotkeySignature(AppSettings cfg) => string.Join('|',
        cfg.ColorPicker.Enabled, cfg.ColorPicker.Hotkey,
        cfg.ClipboardManager.Enabled, cfg.ClipboardManager.Hotkey,
        cfg.FlowLauncher.Enabled, cfg.FlowLauncher.Hotkey,
        cfg.AutoClicker.Enabled, cfg.AutoClicker.Hotkey, cfg.AutoClicker.RecordHotkey, cfg.AutoClicker.PlayMacroHotkey,
        cfg.MouseUtilities.Enabled, cfg.MouseUtilities.HighlighterEnabled, cfg.MouseUtilities.HighlighterHotkey,
        cfg.MouseUtilities.CrosshairsEnabled, cfg.MouseUtilities.CrosshairsHotkey,
        cfg.WindowSnap.Enabled, cfg.WindowSnap.PickerHotkey, cfg.WindowSnap.LeftHalfHotkey, cfg.WindowSnap.RightHalfHotkey,
        cfg.WindowSnap.TopHalfHotkey, cfg.WindowSnap.BottomHalfHotkey, cfg.WindowSnap.LeftThirdHotkey,
        cfg.WindowSnap.CenterThirdHotkey, cfg.WindowSnap.RightThirdHotkey, cfg.WindowSnap.CenterHotkey);

    private void OnHotkeysChanged() => _messageHost.RegisterAllHotkeys(App.Services.Settings.Current);
    private void OnRequestOpenColorPicker() => DispatcherQueue.TryEnqueue(OpenColorPickerOverlay);
    private void OnRequestOpenClipboardPopup() => DispatcherQueue.TryEnqueue(OpenClipboardPopup);
    private void OnRequestOpenFlowLauncher() => DispatcherQueue.TryEnqueue(OpenFlowLauncher);
    private void OnRequestNavigateToImageResizer() => DispatcherQueue.TryEnqueue(() => NavigateToTag("imageresizer"));
    private void OnRequestNavigateToAutoClicker() => DispatcherQueue.TryEnqueue(() => NavigateToTag("autoclicker"));
    private void OnRequestNavigateToForceDelete() => DispatcherQueue.TryEnqueue(() => NavigateToTag("forcedelete"));
    private void OnRequestNavigateToMouseUtilities() => DispatcherQueue.TryEnqueue(() => NavigateToTag("mouseutils"));
    private void OnRequestNavigateToWindowSnap() => DispatcherQueue.TryEnqueue(() => NavigateToTag("windowsnap"));
    private void OnRequestNavigateToHostsEditor() => DispatcherQueue.TryEnqueue(() => NavigateToTag("hostseditor"));
    private void OnRequestFindMyMouse() => DispatcherQueue.TryEnqueue(() => _mouseUtilities.TriggerFindMyMouse());
    private void OnRequestToggleMouseHighlighter() => DispatcherQueue.TryEnqueue(() => _mouseUtilities.ToggleHighlighter());
    private void OnRequestToggleMouseCrosshairs() => DispatcherQueue.TryEnqueue(() => _mouseUtilities.ToggleCrosshairs());
    private void OnRequestOpenWindowSnapPicker() => DispatcherQueue.TryEnqueue(OpenWindowSnapOverlay);

    private void OnSystemColorValuesChanged(UISettings sender, object args)
    {
        if (App.Services.Settings.Current.ThemeMode == AppThemeMode.System)
        {
            DispatcherQueue.TryEnqueue(ApplyThemeAndLocalization);
        }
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
        foreach (var item in MainNavView.MenuItems.OfType<NavigationViewItem>())
        {
            if (string.Equals(item.Tag?.ToString(), tag, StringComparison.OrdinalIgnoreCase))
            {
                MainNavView.SelectedItem = item;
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

    public void HandleCliRequest(CliRequest request)
    {
        if (request.ResizeFiles.Count > 0 || request.ForceDeleteFiles.Count > 0)
        {
            if (request.ResizeFiles.Count > 0)
            {
                foreach (var f in request.ResizeFiles)
                {
                    if (!_pendingResizePaths.Contains(f, StringComparer.OrdinalIgnoreCase))
                        _pendingResizePaths.Add(f);
                }
            }
            if (request.ForceDeleteFiles.Count > 0)
            {
                foreach (var f in request.ForceDeleteFiles)
                {
                    if (!_pendingForceDeletePaths.Contains(f, StringComparer.OrdinalIgnoreCase))
                        _pendingForceDeletePaths.Add(f);
                }
            }

            if (_cliCoalesceTimer is null)
            {
                _cliCoalesceTimer = DispatcherQueue.CreateTimer();
                _cliCoalesceTimer.Interval = TimeSpan.FromMilliseconds(220);
                _cliCoalesceTimer.IsRepeating = false;
                _cliCoalesceTimer.Tick += async (_, _) => await FlushCoalescedCliRequestsAsync();
            }
            _cliCoalesceTimer.Stop();
            _cliCoalesceTimer.Start();
            return;
        }

        // Plain re-launch while already running (e.g. minimized in tray): restore the main window
        if (!request.StartMinimized)
        {
            RestoreFromTray();
        }
    }

    private async Task FlushCoalescedCliRequestsAsync()
    {
        if (_pendingResizePaths.Count > 0)
        {
            var files = _pendingResizePaths.ToList();
            _pendingResizePaths.Clear();
            RestoreFromTray();
            NavigateToImageResizer(files);
        }

        if (_pendingForceDeletePaths.Count > 0)
        {
            var paths = _pendingForceDeletePaths.ToList();
            _pendingForceDeletePaths.Clear();
            // Show ONLY the standalone Force Delete window without opening MainWindow
            await ConfirmAndForceDeleteAsync(paths);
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

    private void ApplyThemeAndLocalization()
    {
        var cfg = App.Services.Settings.Current;
        cfg.NormalizeTypography();
        var theme = ThemeHelper.ResolveElementTheme(cfg.ThemeMode);

        WindowRootGrid.RequestedTheme = theme;
        ShortcutHintsBar.RequestedTheme = theme;
        ShortcutHintsBar.Visibility = cfg.ShowShortcutHintsBar ? Visibility.Visible : Visibility.Collapsed;

        // Mirror runtime typography onto NavigationView so nav items reflect live changes
        MainNavView.FontFamily = new FontFamily(cfg.BuildFontFamilyString());
        MainNavView.FontSize = cfg.BaseFontSize;

        ThemeToggleIcon.Glyph = cfg.ThemeMode switch
        {
            AppThemeMode.Dark => "\uE708",
            AppThemeMode.Light => "\uE706",
            _ => "\uE793"
        };

        ThemeHelper.ApplyTitleBarColors(AppWindow, cfg.ThemeMode);

        var loc = App.Services.Localization;
        TitleSubtitleText.Text = loc["App.Tagline"];

        RefreshTopButton.Label = loc["TopBar.Refresh"];
        LangToggleButton.Label = loc["Lang.Short"];
        ThemeToggleButton.Label = loc["TopBar.Theme"];
        ShortcutsButton.Label = loc["Shortcuts.Title"];
        SettingsButton.Label = loc["Nav.Settings"];

        AutomationProperties.SetName(RefreshTopButton, loc["TopBar.RefreshTooltip"]);
        AutomationProperties.SetName(LangToggleButton, loc["TopBar.LanguageTooltip"]);
        AutomationProperties.SetName(ThemeToggleButton, loc["TopBar.ThemeTooltip"]);
        AutomationProperties.SetName(ShortcutsButton, loc["TopBar.ShortcutsTooltip"]);
        AutomationProperties.SetName(SettingsButton, loc["TopBar.SettingsTooltip"]);
        AutomationProperties.SetName(HideHintsBarButton, loc["Hints.HideTooltip"]);

        ToolTipService.SetToolTip(RefreshTopButton, loc["TopBar.RefreshTooltip"]);
        ToolTipService.SetToolTip(LangToggleButton, loc["TopBar.LanguageTooltip"]);
        ToolTipService.SetToolTip(ThemeToggleButton, loc["TopBar.ThemeTooltip"]);
        ToolTipService.SetToolTip(ShortcutsButton, loc["TopBar.ShortcutsTooltip"]);
        ToolTipService.SetToolTip(SettingsButton, loc["TopBar.SettingsTooltip"]);
        ToolTipService.SetToolTip(HideHintsBarButton, loc["Hints.HideTooltip"]);

        NavDashboardItem.Content = loc["Nav.Dashboard"];
        NavColorPickerItem.Content = loc["Nav.ColorPicker"];
        NavImageResizerItem.Content = loc["Nav.ImageResizer"];
        NavClipboardItem.Content = loc["Nav.ClipboardManager"];
        NavFlowLauncherItem.Content = loc["Nav.FlowLauncher"];
        NavAutoClickerItem.Content = loc["Nav.AutoClicker"];
        NavForceDeleteItem.Content = loc["Nav.ForceDelete"];
        NavMouseUtilitiesItem.Content = loc["Nav.MouseUtilities"];
        NavWindowSnapItem.Content = loc["Nav.WindowSnap"];
        NavHostsEditorItem.Content = loc["Nav.HostsEditor"];
        NavShortcutsItem.Content = loc["Shortcuts.Title"];
        NavSettingsItem.Content = loc["Nav.Settings"];

        HintRefreshText.Text = loc["Hints.Refresh"];
        HintTabsText.Text = loc["Hints.SwitchViews"];
        HintLauncherKeyText.Text = cfg.FlowLauncher.Hotkey;
        HintLauncherText.Text = loc["Nav.FlowLauncher"];
        HintSettingsText.Text = loc["Hints.SettingsLabel"];
        HintShortcutsText.Text = loc["Hints.Shortcuts"];
        HintHideText.Text = loc["Hints.HideBar"];
    }

    private void MainNavView_SelectionChanged(NavigationView sender, NavigationViewSelectionChangedEventArgs args)
    {
        if (args.SelectedItemContainer is not NavigationViewItem item) return;
        string tag = item.Tag?.ToString() ?? "dashboard";
        if (tag is "settings" or "shortcuts") return;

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

    private async void MainNavView_ItemInvoked(NavigationView sender, NavigationViewItemInvokedEventArgs args)
    {
        if (args.InvokedItemContainer is not NavigationViewItem item) return;
        string? tag = item.Tag?.ToString();
        if (tag == "settings")
        {
            await OpenSettingsDialogAsync();
        }
        else if (tag == "shortcuts")
        {
            await OpenShortcutsDialogAsync();
        }
    }

    private void RefreshActiveView()
    {
        OnClipboardUpdated();
        if (ContentFrame.CurrentSourcePageType is Type pageType)
        {
            ContentFrame.Navigate(pageType);
            ContentFrame.BackStack.Clear();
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
                        string copyVal = cfg.DefaultFormat?.ToUpperInvariant() switch
                        {
                            "RGB" => color.Rgb,
                            "HSL" => color.Hsl,
                            "HSV" => color.Hsv,
                            "CMYK" => color.Cmyk,
                            _ => color.Hex
                        };
                        var pkg = new DataPackage();
                        pkg.SetText(copyVal);
                        Clipboard.SetContent(pkg);
                        Clipboard.Flush();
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

    private void RefreshTopButton_Click(object sender, RoutedEventArgs e)
        => RefreshActiveView();

    private void LangToggleButton_Click(object sender, RoutedEventArgs e)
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
        catch (Exception ex)
        {
            App.LogCrash("OpenShortcutsDialog", ex);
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
        catch (Exception ex)
        {
            App.LogCrash("OpenShortcutsDialog", ex);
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

        if (!ctrl && !shift && e.Key == VirtualKey.F5)
        {
            e.Handled = true;
            RefreshActiveView();
            return;
        }

        if (ctrl && !shift)
        {
            string? navTag = e.Key switch
            {
                VirtualKey.Number1 => "dashboard",
                VirtualKey.Number2 => "colorpicker",
                VirtualKey.Number3 => "imageresizer",
                VirtualKey.Number4 => "clipboard",
                VirtualKey.Number5 => "launcher",
                VirtualKey.Number6 => "autoclicker",
                VirtualKey.Number7 => "forcedelete",
                VirtualKey.Number8 => "mouseutils",
                VirtualKey.Number9 => "windowsnap",
                VirtualKey.Number0 => "hostseditor",
                _ => null
            };
            if (navTag is not null)
            {
                e.Handled = true;
                NavigateToTag(navTag);
                return;
            }

            if (e.Key == (VirtualKey)188) // Ctrl+,
            {
                e.Handled = true;
                await OpenSettingsDialogAsync();
                return;
            }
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
