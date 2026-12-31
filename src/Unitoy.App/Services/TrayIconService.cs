using System.Runtime.InteropServices;

namespace Unitoy.App.Services;

public sealed class TrayIconService : IDisposable
{
    public const int WM_TRAYICON = 0x0400 + 42;
    private const int WM_LBUTTONUP = 0x0202;
    private const int WM_LBUTTONDBLCLK = 0x0203;
    private const int WM_RBUTTONUP = 0x0205;

    private const uint NIM_ADD = 0x00000000;
    private const uint NIM_MODIFY = 0x00000001;
    private const uint NIM_DELETE = 0x00000002;
    private const uint NIF_MESSAGE = 0x00000001;
    private const uint NIF_ICON = 0x00000002;
    private const uint NIF_TIP = 0x00000004;

    private const uint TPM_RETURNCMD = 0x0100;
    private const uint TPM_NONOTIFY = 0x0080;
    private const uint MF_STRING = 0x0000;
    private const uint MF_SEPARATOR = 0x0800;

    private const int CMD_OPEN = 1;
    private const int CMD_LAUNCHER = 2;
    private const int CMD_COLORPICKER = 3;
    private const int CMD_CLIPBOARD = 4;
    private const int CMD_AUTOCLICKER = 5;
    private const int CMD_EXIT = 99;

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct NOTIFYICONDATAW
    {
        public uint cbSize;
        public nint hWnd;
        public uint uID;
        public uint uFlags;
        public uint uCallbackMessage;
        public nint hIcon;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)]
        public string szTip;
        public uint dwState;
        public uint dwStateMask;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 256)]
        public string szInfo;
        public uint uTimeoutOrVersion;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 64)]
        public string szInfoTitle;
        public uint dwInfoFlags;
        public Guid guidItem;
        public nint hBalloonIcon;
    }

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern bool PostMessageW(nint hWnd, uint Msg, nint wParam, nint lParam);

    [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
    private static extern bool Shell_NotifyIconW(uint dwMessage, ref NOTIFYICONDATAW lpData);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern nint LoadImageW(nint hInst, string lpszName, uint uType, int cxDesired, int cyDesired, uint fuLoad);

    [DllImport("user32.dll")]
    private static extern nint LoadIconW(nint hInstance, nint lpIconName);

    [DllImport("user32.dll")]
    private static extern bool DestroyIcon(nint hIcon);

    [DllImport("user32.dll")]
    private static extern nint CreatePopupMenu();

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern bool AppendMenuW(nint hMenu, uint uFlags, nuint uIDNewItem, string? lpNewItem);

    [DllImport("user32.dll")]
    private static extern int TrackPopupMenuEx(nint hMenu, uint uFlags, int x, int y, nint hWnd, nint lptpm);

    [DllImport("user32.dll")]
    private static extern bool DestroyMenu(nint hMenu);

    private readonly nint _hwnd;
    private nint _hIcon;
    private bool _ownsIcon;
    private bool _added;

    private string _currentTooltip = string.Empty;

    public event Action? OpenRequested;
    public event Action? ExitRequested;

    public TrayIconService(nint hwnd, string? iconPath)
    {
        _hwnd = hwnd;

        if (!string.IsNullOrEmpty(iconPath) && File.Exists(iconPath))
        {
            _hIcon = LoadImageW(0, iconPath, 1 /* IMAGE_ICON */, 32, 32, 0x0010 /* LR_LOADFROMFILE */);
            _ownsIcon = _hIcon != 0;
        }

        if (_hIcon == 0)
        {
            _hIcon = LoadIconW(0, 32512 /* IDI_APPLICATION */);
        }

        _currentTooltip = App.Services.Localization["Tray.TooltipIdle"];
        AddIcon();
    }

    private void AddIcon()
    {
        string tip = _currentTooltip.Length > 127 ? _currentTooltip[..127] : _currentTooltip;
        var data = new NOTIFYICONDATAW
        {
            cbSize = (uint)Marshal.SizeOf<NOTIFYICONDATAW>(),
            hWnd = _hwnd,
            uID = 1,
            uFlags = NIF_MESSAGE | NIF_ICON | NIF_TIP,
            uCallbackMessage = WM_TRAYICON,
            hIcon = _hIcon,
            szTip = tip
        };

        _added = Shell_NotifyIconW(NIM_ADD, ref data);
    }

    /// <summary>Re-registers the tray icon when Explorer restarts (TaskbarCreated broadcast).</summary>
    public void ReAdd()
    {
        AddIcon();
    }

    public void UpdateTooltip(string tooltip)
    {
        _currentTooltip = tooltip;
        if (!_added) return;
        var data = new NOTIFYICONDATAW
        {
            cbSize = (uint)Marshal.SizeOf<NOTIFYICONDATAW>(),
            hWnd = _hwnd,
            uID = 1,
            uFlags = NIF_TIP,
            szTip = tooltip.Length > 127 ? tooltip[..127] : tooltip
        };
        Shell_NotifyIconW(NIM_MODIFY, ref data);
    }

    public void HandleTrayMessage(nint lParam)
    {
        int msg = (int)(lParam & 0xFFFF);
        if (msg is WM_LBUTTONUP or WM_LBUTTONDBLCLK)
        {
            OpenRequested?.Invoke();
        }
        else if (msg == WM_RBUTTONUP)
        {
            ShowContextMenu();
        }
    }

    private void ShowContextMenu()
    {
        nint menu = CreatePopupMenu();
        if (menu == 0) return;

        try
        {
            var loc = App.Services.Localization;
            AppendMenuW(menu, MF_STRING, CMD_OPEN, loc["Tray.Open"]);
            AppendMenuW(menu, MF_SEPARATOR, 0, null);
            AppendMenuW(menu, MF_STRING, CMD_LAUNCHER, loc["Nav.FlowLauncher"]);
            AppendMenuW(menu, MF_STRING, CMD_COLORPICKER, loc["Nav.ColorPicker"]);
            AppendMenuW(menu, MF_STRING, CMD_CLIPBOARD, loc["Nav.ClipboardManager"]);
            bool clickerActive = App.Services.AutoClicker.IsRunning || App.Services.AutoClicker.IsPlayingMacro;
            AppendMenuW(menu, MF_STRING, CMD_AUTOCLICKER,
                clickerActive ? loc["AutoClicker.PlayStop"] : loc["AutoClicker.PlayStart"]);
            AppendMenuW(menu, MF_SEPARATOR, 0, null);
            AppendMenuW(menu, MF_STRING, CMD_EXIT, loc["Tray.Exit"]);

            Unitoy.Core.Native.Win32Interop.GetCursorPos(out var pt);
            Unitoy.Core.Native.Win32Interop.SetForegroundWindow(_hwnd);
            int cmd = TrackPopupMenuEx(menu, TPM_RETURNCMD | TPM_NONOTIFY, pt.X, pt.Y, _hwnd, 0);
            // Required per Win32 KB135788 so subsequent right-clicks open cleanly
            PostMessageW(_hwnd, 0 /* WM_NULL */, 0, 0);

            switch (cmd)
            {
                case CMD_OPEN: OpenRequested?.Invoke(); break;
                case CMD_LAUNCHER: App.Services.TriggerFlowLauncher(); break;
                case CMD_COLORPICKER: App.Services.TriggerColorPicker(); break;
                case CMD_CLIPBOARD: App.Services.TriggerClipboardPopup(); break;
                case CMD_AUTOCLICKER:
                    if (App.Services.AutoClicker.IsRunning || App.Services.AutoClicker.IsPlayingMacro)
                        App.Services.AutoClicker.Stop();
                    else if (App.Services.Settings.Current.AutoClicker.RecordedSteps.Count > 0)
                        App.Services.AutoClicker.ToggleMacroPlayback(App.Services.Settings.Current.AutoClicker);
                    else
                        App.Services.TriggerAutoClickerPage();
                    break;
                case CMD_EXIT: ExitRequested?.Invoke(); break;
            }
        }
        finally
        {
            DestroyMenu(menu);
        }
    }

    public void Dispose()
    {
        if (_added)
        {
            var data = new NOTIFYICONDATAW
            {
                cbSize = (uint)Marshal.SizeOf<NOTIFYICONDATAW>(),
                hWnd = _hwnd,
                uID = 1
            };
            Shell_NotifyIconW(NIM_DELETE, ref data);
            _added = false;
        }

        if (_ownsIcon && _hIcon != 0)
        {
            DestroyIcon(_hIcon);
            _hIcon = 0;
        }
    }
}
