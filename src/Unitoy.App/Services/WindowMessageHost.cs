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
    public const int HotkeyPastePlainText = 1004;
    public const int HotkeyAutoClicker = 1005;
    public const int HotkeyAutoClickerRecord = 1006;
    public const int HotkeyAutoClickerPlayMacro = 1007;

    private readonly nint _hwnd;
    private readonly nint _prevWndProc;
    private readonly Win32Interop.WndProcDelegate _wndProcDelegate;
    private bool _disposed;

    public event Action<int>? HotkeyPressed;
    public event Action? ClipboardUpdated;
    public event Action<nint>? TrayMessageReceived;

    public WindowMessageHost(nint hwnd)
    {
        _hwnd = hwnd;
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
        if (settings.PastePlainText.Enabled)
            TryRegister(HotkeyPastePlainText, settings.PastePlainText.Hotkey);
        if (settings.AutoClicker.Enabled)
        {
            TryRegister(HotkeyAutoClicker, settings.AutoClicker.Hotkey);
            TryRegister(HotkeyAutoClickerRecord, settings.AutoClicker.RecordHotkey);
            TryRegister(HotkeyAutoClickerPlayMacro, settings.AutoClicker.PlayMacroHotkey);
        }
    }

    public void UnregisterAllHotkeys()
    {
        Win32Interop.UnregisterHotKey(_hwnd, HotkeyColorPicker);
        Win32Interop.UnregisterHotKey(_hwnd, HotkeyClipboardManager);
        Win32Interop.UnregisterHotKey(_hwnd, HotkeyFlowLauncher);
        Win32Interop.UnregisterHotKey(_hwnd, HotkeyPastePlainText);
        Win32Interop.UnregisterHotKey(_hwnd, HotkeyAutoClicker);
        Win32Interop.UnregisterHotKey(_hwnd, HotkeyAutoClickerRecord);
        Win32Interop.UnregisterHotKey(_hwnd, HotkeyAutoClickerPlayMacro);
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
