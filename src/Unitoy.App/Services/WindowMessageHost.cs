using System.Runtime.InteropServices;
using Unitoy.Core.Models;
using Unitoy.Core.Native;
using Unitoy.Core.Services;

namespace Unitoy.App.Services;

public sealed class WindowMessageHost : IDisposable
{
    public const int HotkeyColorPicker = 1001;
    public const int HotkeyClipboardManager = 1002;
    public const int HotkeyFlowLauncher = 1003;
    public const int HotkeyAutoClicker = 1005;
    public const int HotkeyAutoClickerRecord = 1006;
    public const int HotkeyAutoClickerPlayMacro = 1007;
    public const int HotkeyMouseHighlighter = 1008;
    public const int HotkeyMouseCrosshairs = 1009;
    public const int HotkeySnapPicker = 1010;
    public const int HotkeySnapLeftHalf = 1011;
    public const int HotkeySnapRightHalf = 1012;
    public const int HotkeySnapTopHalf = 1013;
    public const int HotkeySnapBottomHalf = 1014;
    public const int HotkeySnapLeftThird = 1015;
    public const int HotkeySnapCenterThird = 1016;
    public const int HotkeySnapRightThird = 1017;
    public const int HotkeySnapCenter = 1018;

    private const uint WM_NCDESTROY = 0x0082;

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern uint RegisterWindowMessageW(string lpString);

    private readonly nint _hwnd;
    private readonly nint _prevWndProc;
    private readonly Win32Interop.WndProcDelegate _wndProcDelegate;
    private readonly uint _taskbarCreatedMsg;
    private bool _disposed;

    public event Action<int>? HotkeyPressed;
    public event Action? ClipboardUpdated;
    public event Action<nint>? TrayMessageReceived;
    public event Action? TaskbarCreated;

    public WindowMessageHost(nint hwnd)
    {
        _hwnd = hwnd;
        _taskbarCreatedMsg = RegisterWindowMessageW("TaskbarCreated");
        _wndProcDelegate = WndProc;
        nint newProc = Marshal.GetFunctionPointerForDelegate(_wndProcDelegate);
        _prevWndProc = Win32Interop.SetWindowLongPtr(_hwnd, Win32Interop.GWLP_WNDPROC, newProc);
        Win32Interop.AddClipboardFormatListener(_hwnd);
    }

    public void RegisterAllHotkeys(AppSettings settings)
    {
        UnregisterAllHotkeys();

        if (settings.ColorPicker.Enabled)
            TryRegister(HotkeyColorPicker, settings.ColorPicker.Hotkey);
        if (settings.ClipboardManager.Enabled)
            TryRegister(HotkeyClipboardManager, settings.ClipboardManager.Hotkey);
        if (settings.FlowLauncher.Enabled)
            TryRegister(HotkeyFlowLauncher, settings.FlowLauncher.Hotkey);
        if (settings.AutoClicker.Enabled)
        {
            TryRegister(HotkeyAutoClicker, settings.AutoClicker.Hotkey);
            TryRegister(HotkeyAutoClickerRecord, settings.AutoClicker.RecordHotkey);
            TryRegister(HotkeyAutoClickerPlayMacro, settings.AutoClicker.PlayMacroHotkey);
        }
        if (settings.MouseUtilities.Enabled)
        {
            if (settings.MouseUtilities.HighlighterEnabled)
                TryRegister(HotkeyMouseHighlighter, settings.MouseUtilities.HighlighterHotkey);
            if (settings.MouseUtilities.CrosshairsEnabled)
                TryRegister(HotkeyMouseCrosshairs, settings.MouseUtilities.CrosshairsHotkey);
        }
        if (settings.WindowSnap.Enabled)
        {
            TryRegister(HotkeySnapPicker, settings.WindowSnap.PickerHotkey);
            TryRegister(HotkeySnapLeftHalf, settings.WindowSnap.LeftHalfHotkey);
            TryRegister(HotkeySnapRightHalf, settings.WindowSnap.RightHalfHotkey);
            TryRegister(HotkeySnapTopHalf, settings.WindowSnap.TopHalfHotkey);
            TryRegister(HotkeySnapBottomHalf, settings.WindowSnap.BottomHalfHotkey);
            TryRegister(HotkeySnapLeftThird, settings.WindowSnap.LeftThirdHotkey);
            TryRegister(HotkeySnapCenterThird, settings.WindowSnap.CenterThirdHotkey);
            TryRegister(HotkeySnapRightThird, settings.WindowSnap.RightThirdHotkey);
            TryRegister(HotkeySnapCenter, settings.WindowSnap.CenterHotkey);
        }
    }

    public void UnregisterAllHotkeys()
    {
        Win32Interop.UnregisterHotKey(_hwnd, HotkeyColorPicker);
        Win32Interop.UnregisterHotKey(_hwnd, HotkeyClipboardManager);
        Win32Interop.UnregisterHotKey(_hwnd, HotkeyFlowLauncher);
        Win32Interop.UnregisterHotKey(_hwnd, HotkeyAutoClicker);
        Win32Interop.UnregisterHotKey(_hwnd, HotkeyAutoClickerRecord);
        Win32Interop.UnregisterHotKey(_hwnd, HotkeyAutoClickerPlayMacro);
        Win32Interop.UnregisterHotKey(_hwnd, HotkeyMouseHighlighter);
        Win32Interop.UnregisterHotKey(_hwnd, HotkeyMouseCrosshairs);
        Win32Interop.UnregisterHotKey(_hwnd, HotkeySnapPicker);
        Win32Interop.UnregisterHotKey(_hwnd, HotkeySnapLeftHalf);
        Win32Interop.UnregisterHotKey(_hwnd, HotkeySnapRightHalf);
        Win32Interop.UnregisterHotKey(_hwnd, HotkeySnapTopHalf);
        Win32Interop.UnregisterHotKey(_hwnd, HotkeySnapBottomHalf);
        Win32Interop.UnregisterHotKey(_hwnd, HotkeySnapLeftThird);
        Win32Interop.UnregisterHotKey(_hwnd, HotkeySnapCenterThird);
        Win32Interop.UnregisterHotKey(_hwnd, HotkeySnapRightThird);
        Win32Interop.UnregisterHotKey(_hwnd, HotkeySnapCenter);
    }

    private void TryRegister(int id, string gesture)
    {
        if (HotkeyParser.TryParse(gesture, out uint mods, out uint vk))
        {
            Win32Interop.RegisterHotKey(_hwnd, id, mods, vk);
        }
    }

    private nint WndProc(nint hWnd, uint msg, nint wParam, nint lParam)
    {
        if (msg == Win32Interop.WM_HOTKEY)
        {
            HotkeyPressed?.Invoke((int)wParam);
        }
        else if (msg == Win32Interop.WM_CLIPBOARDUPDATE)
        {
            ClipboardUpdated?.Invoke();
        }
        else if (msg == TrayIconService.WM_TRAYICON)
        {
            TrayMessageReceived?.Invoke(lParam);
        }
        else if (_taskbarCreatedMsg != 0 && msg == _taskbarCreatedMsg)
        {
            TaskbarCreated?.Invoke();
        }
        else if (msg == WM_NCDESTROY)
        {
            _disposed = true;
            if (_prevWndProc != 0)
            {
                Win32Interop.SetWindowLongPtr(_hwnd, Win32Interop.GWLP_WNDPROC, _prevWndProc);
            }
        }

        return Win32Interop.CallWindowProc(_prevWndProc, hWnd, msg, wParam, lParam);
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        UnregisterAllHotkeys();
        Win32Interop.RemoveClipboardFormatListener(_hwnd);
        if (_prevWndProc != 0)
        {
            Win32Interop.SetWindowLongPtr(_hwnd, Win32Interop.GWLP_WNDPROC, _prevWndProc);
        }
    }
}
