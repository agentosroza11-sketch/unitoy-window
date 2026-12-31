using System.Runtime.InteropServices;
using Microsoft.UI.Text;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Unitoy.Core.Services;

namespace Unitoy.App.Dialogs;

/// <summary>
/// Modal dialog that captures a global hotkey combination directly from the keyboard
/// using a temporary low-level keyboard hook so Win/Alt/Ctrl/Shift combos are recorded
/// cleanly without triggering Windows shell shortcuts or existing Unitoy hotkeys.
/// </summary>
public sealed partial class HotkeyPickerDialog : ContentDialog
{
    private const int WH_KEYBOARD_LL = 13;
    private const int WM_KEYDOWN = 0x0100;
    private const int WM_KEYUP = 0x0101;
    private const int WM_SYSKEYDOWN = 0x0104;
    private const int WM_SYSKEYUP = 0x0105;

    private const int VK_SHIFT = 0x10;
    private const int VK_CONTROL = 0x11;
    private const int VK_MENU = 0x12;
    private const int VK_ESCAPE = 0x1B;
    private const int VK_LWIN = 0x5B;
    private const int VK_RWIN = 0x5C;
    private const int VK_LSHIFT = 0xA0;
    private const int VK_RSHIFT = 0xA1;
    private const int VK_LCONTROL = 0xA2;
    private const int VK_RCONTROL = 0xA3;
    private const int VK_LMENU = 0xA4;
    private const int VK_RMENU = 0xA5;

    private delegate nint HookProc(int nCode, nint wParam, nint lParam);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern nint SetWindowsHookExW(int idHook, HookProc lpfn, nint hMod, uint dwThreadId);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool UnhookWindowsHookEx(nint hhk);

    [DllImport("user32.dll")]
    private static extern nint CallNextHookEx(nint hhk, int nCode, nint wParam, nint lParam);

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
    private static extern nint GetModuleHandleW(string? lpModuleName);

    private readonly HookProc _hookProc;
    private readonly string _defaultHotkey;
    private nint _hook;

    private bool _winDown;
    private bool _ctrlDown;
    private bool _altDown;
    private bool _shiftDown;
    private bool _capturedInCurrentChord;
    private readonly HashSet<int> _swallowedNonModKeys = new();

    public string? CapturedHotkey { get; private set; }

    public HotkeyPickerDialog(string label, string currentHotkey, string defaultHotkey)
    {
        InitializeComponent();
        _defaultHotkey = defaultHotkey;
        _hookProc = KeyboardHookCallback;
        CapturedHotkey = currentHotkey;

        var loc = App.Services.Localization;
        DialogTitleText.Text = string.IsNullOrWhiteSpace(label)
            ? loc["HotkeyPicker.Title"]
            : $"{loc["HotkeyPicker.Title"]} — {label}";
        PromptText.Text = loc["HotkeyPicker.Prompt"];
        PrimaryButtonText = loc["HotkeyPicker.Save"];
        CloseButtonText = loc["Common.Cancel"];
        ResetDefaultBtn.Content = loc["HotkeyPicker.ResetDefault"];
        ResetDefaultBtn.Visibility = string.IsNullOrWhiteSpace(defaultHotkey) ? Visibility.Collapsed : Visibility.Visible;
        AutomationProperties.SetName(ModalCloseButton, loc["Settings.Close"]);

        StatusText.Text = loc["HotkeyPicker.Waiting"];
        RenderKeyCaps(HotkeyParser.SplitKeyCaps(currentHotkey), isComplete: !string.IsNullOrWhiteSpace(currentHotkey));
        IsPrimaryButtonEnabled = HotkeyParser.TryParse(currentHotkey, out _, out _);

        Opened += OnOpened;
        Closed += OnClosed;
    }

    private void OnOpened(ContentDialog sender, ContentDialogOpenedEventArgs args)
    {
        App.MainWindowInstance?.SuspendGlobalHotkeys();
        if (_hook == 0)
        {
            _hook = SetWindowsHookExW(WH_KEYBOARD_LL, _hookProc, GetModuleHandleW(null), 0);
        }
    }

    private void OnClosed(ContentDialog sender, ContentDialogClosedEventArgs args)
    {
        if (_hook != 0)
        {
            UnhookWindowsHookEx(_hook);
            _hook = 0;
        }
        App.MainWindowInstance?.ResumeGlobalHotkeys();
    }

    private nint KeyboardHookCallback(int nCode, nint wParam, nint lParam)
    {
        if (nCode >= 0)
        {
            int vk = Marshal.ReadInt32(lParam);
            bool isDown = wParam == WM_KEYDOWN || wParam == WM_SYSKEYDOWN;
            bool isUp = wParam == WM_KEYUP || wParam == WM_SYSKEYUP;

            if (isDown || isUp)
            {
                if (IsModifierKey(vk))
                {
                    bool wasDown = IsTrackedModifierDown(vk);
                    UpdateModifierState(vk, isDown);

                    if (isDown)
                    {
                        _capturedInCurrentChord = false;
                        var liveMods = GetActiveModifierNames();
                        DispatcherQueue.TryEnqueue(() =>
                        {
                            if (liveMods.Count > 0)
                            {
                                RenderKeyCaps(liveMods, isComplete: false);
                                StatusText.Text = App.Services.Localization["HotkeyPicker.PressMainKey"];
                            }
                        });
                        // Swallow Win/Alt while recording so Start Menu / system menus don't pop up
                        return 1;
                    }

                    // Modifier released: update live preview or restore captured hotkey when all modifiers are up
                    var remainingMods = GetActiveModifierNames();
                    bool chordCaptured = _capturedInCurrentChord;
                    DispatcherQueue.TryEnqueue(() =>
                    {
                        if (remainingMods.Count > 0 && !chordCaptured)
                        {
                            RenderKeyCaps(remainingMods, isComplete: false);
                            StatusText.Text = App.Services.Localization["HotkeyPicker.PressMainKey"];
                        }
                        else if (remainingMods.Count == 0 && !chordCaptured)
                        {
                            RenderKeyCaps(HotkeyParser.SplitKeyCaps(CapturedHotkey), isComplete: !string.IsNullOrWhiteSpace(CapturedHotkey));
                            StatusText.Text = App.Services.Localization[
                                string.IsNullOrWhiteSpace(CapturedHotkey) ? "HotkeyPicker.Waiting" : "HotkeyPicker.Ready"];
                        }
                    });

                    // Only swallow KEYUP if we saw the corresponding KEYDOWN so OS modifier state never sticks
                    return wasDown ? 1 : CallNextHookEx(_hook, nCode, wParam, lParam);
                }

                if (isDown)
                {
                    bool anyMod = _winDown || _ctrlDown || _altDown || _shiftDown;

                    // Plain Escape cancels the modal cleanly
                    if (vk == VK_ESCAPE && !anyMod)
                    {
                        _swallowedNonModKeys.Add(vk);
                        DispatcherQueue.TryEnqueue(Hide);
                        return 1;
                    }

                    // Allow unmodified Tab / Enter to navigate and confirm dialog buttons normally
                    if (!anyMod && (vk == 0x09 /* VK_TAB */ || vk == 0x0D /* VK_RETURN */))
                    {
                        return CallNextHookEx(_hook, nCode, wParam, lParam);
                    }

                    _swallowedNonModKeys.Add(vk);

                    bool win = _winDown, ctrl = _ctrlDown, alt = _altDown, shift = _shiftDown;
                    uint key = (uint)vk;

                    if (HotkeyParser.TryFormatGesture(win, ctrl, alt, shift, key, out var gesture))
                    {
                        _capturedInCurrentChord = true;
                        DispatcherQueue.TryEnqueue(() =>
                        {
                            CapturedHotkey = gesture;
                            RenderKeyCaps(HotkeyParser.SplitKeyCaps(gesture), isComplete: true);
                            StatusText.Text = App.Services.Localization["HotkeyPicker.Ready"];
                            IsPrimaryButtonEnabled = true;
                        });
                    }
                    else
                    {
                        DispatcherQueue.TryEnqueue(() =>
                        {
                            StatusText.Text = App.Services.Localization["HotkeyPicker.UnsupportedKey"];
                        });
                    }

                    return 1;
                }

                if (isUp)
                {
                    // Only swallow KEYUP if we swallowed the matching KEYDOWN
                    return _swallowedNonModKeys.Remove(vk) ? 1 : CallNextHookEx(_hook, nCode, wParam, lParam);
                }
            }
        }

        return CallNextHookEx(_hook, nCode, wParam, lParam);
    }

    private static bool IsModifierKey(int vk) => vk is
        VK_LWIN or VK_RWIN or
        VK_CONTROL or VK_LCONTROL or VK_RCONTROL or
        VK_MENU or VK_LMENU or VK_RMENU or
        VK_SHIFT or VK_LSHIFT or VK_RSHIFT;

    private bool IsTrackedModifierDown(int vk) => vk switch
    {
        VK_LWIN or VK_RWIN => _winDown,
        VK_CONTROL or VK_LCONTROL or VK_RCONTROL => _ctrlDown,
        VK_MENU or VK_LMENU or VK_RMENU => _altDown,
        VK_SHIFT or VK_LSHIFT or VK_RSHIFT => _shiftDown,
        _ => false
    };

    private bool UpdateModifierState(int vk, bool isDown)
    {
        switch (vk)
        {
            case VK_LWIN:
            case VK_RWIN:
                _winDown = isDown;
                return true;
            case VK_CONTROL:
            case VK_LCONTROL:
            case VK_RCONTROL:
                _ctrlDown = isDown;
                return true;
            case VK_MENU:
            case VK_LMENU:
            case VK_RMENU:
                _altDown = isDown;
                return true;
            case VK_SHIFT:
            case VK_LSHIFT:
            case VK_RSHIFT:
                _shiftDown = isDown;
                return true;
            default:
                return false;
        }
    }

    private List<string> GetActiveModifierNames()
    {
        var list = new List<string>(4);
        if (_winDown) list.Add("Win");
        if (_ctrlDown) list.Add("Ctrl");
        if (_altDown) list.Add("Alt");
        if (_shiftDown) list.Add("Shift");
        return list;
    }

    private void RenderKeyCaps(IReadOnlyList<string> keys, bool isComplete)
    {
        KeyCapsPanel.Children.Clear();
        if (keys.Count == 0)
        {
            KeyCapsPanel.Children.Add(new TextBlock
            {
                Text = App.Services.Localization["HotkeyPicker.Waiting"],
                Opacity = 0.65,
                FontSize = 13
            });
            return;
        }

        for (int i = 0; i < keys.Count; i++)
        {
            if (i > 0)
            {
                KeyCapsPanel.Children.Add(new TextBlock
                {
                    Text = "+",
                    FontSize = 14,
                    FontWeight = FontWeights.SemiBold,
                    Opacity = 0.6,
                    VerticalAlignment = VerticalAlignment.Center
                });
            }

            var monoFont = Application.Current.Resources.TryGetValue("AppMonoFontFamily", out var mf) && mf is Microsoft.UI.Xaml.Media.FontFamily ff
                ? ff
                : new Microsoft.UI.Xaml.Media.FontFamily("Consolas, AgentosUI");

            var cap = new Border
            {
                Style = (Style)Application.Current.Resources["AppKeycapStyle"],
                Padding = new Thickness(12, 6, 12, 6),
                CornerRadius = new CornerRadius(6),
                Child = new TextBlock
                {
                    Text = keys[i],
                    FontFamily = monoFont,
                    FontSize = 13,
                    FontWeight = FontWeights.SemiBold
                }
            };
            KeyCapsPanel.Children.Add(cap);
        }

        if (!isComplete)
        {
            KeyCapsPanel.Children.Add(new TextBlock
            {
                Text = "+ …",
                FontSize = 14,
                Opacity = 0.5,
                VerticalAlignment = VerticalAlignment.Center
            });
        }
    }

    private void ResetDefaultBtn_Click(object sender, RoutedEventArgs e)
    {
        if (string.IsNullOrWhiteSpace(_defaultHotkey)) return;
        CapturedHotkey = _defaultHotkey;
        RenderKeyCaps(HotkeyParser.SplitKeyCaps(_defaultHotkey), isComplete: true);
        StatusText.Text = App.Services.Localization["HotkeyPicker.Ready"];
        IsPrimaryButtonEnabled = HotkeyParser.TryParse(_defaultHotkey, out _, out _);
    }

    private void ModalCloseButton_Click(object sender, RoutedEventArgs e) => Hide();
}
