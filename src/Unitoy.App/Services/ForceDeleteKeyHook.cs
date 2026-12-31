using System.Runtime.InteropServices;
using System.Text;

namespace Unitoy.App.Services;

/// <summary>
/// Low-level keyboard hook that intercepts Ctrl+Shift+Delete only while a File Explorer window is in the foreground.
/// In any other application the key combination is passed through untouched.
/// </summary>
public sealed class ForceDeleteKeyHook : IDisposable
{
    private const int WH_KEYBOARD_LL = 13;
    private const int WM_KEYDOWN = 0x0100;
    private const int WM_KEYUP = 0x0101;
    private const int WM_SYSKEYDOWN = 0x0104;
    private const int WM_SYSKEYUP = 0x0105;
    private const int VK_DELETE = 0x2E;
    private const int VK_CONTROL = 0x11;
    private const int VK_SHIFT = 0x10;
    private const int VK_MENU = 0x12;

    private delegate nint HookProc(int nCode, nint wParam, nint lParam);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern nint SetWindowsHookExW(int idHook, HookProc lpfn, nint hMod, uint dwThreadId);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool UnhookWindowsHookEx(nint hhk);

    [DllImport("user32.dll")]
    private static extern nint CallNextHookEx(nint hhk, int nCode, nint wParam, nint lParam);

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
    private static extern nint GetModuleHandleW(string? lpModuleName);

    [DllImport("user32.dll")]
    private static extern short GetAsyncKeyState(int vKey);

    [DllImport("user32.dll")]
    private static extern nint GetForegroundWindow();

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern int GetClassNameW(nint hWnd, StringBuilder lpClassName, int nMaxCount);

    private readonly HookProc _proc;
    private readonly Func<bool> _isEnabled;
    private nint _hook;
    private bool _deleteDown;

    /// <summary>Raised with the Explorer window handle when Ctrl+Shift+Delete is pressed.</summary>
    public event Action<nint>? Triggered;

    public ForceDeleteKeyHook(Func<bool> isEnabled)
    {
        _isEnabled = isEnabled;
        _proc = Callback;
        _hook = SetWindowsHookExW(WH_KEYBOARD_LL, _proc, GetModuleHandleW(null), 0);
    }

    private nint Callback(int nCode, nint wParam, nint lParam)
    {
        if (nCode >= 0)
        {
            int vk = Marshal.ReadInt32(lParam);
            if (vk == VK_DELETE)
            {
                if (wParam == WM_KEYUP || wParam == WM_SYSKEYUP)
                {
                    _deleteDown = false;
                }
                else if (wParam == WM_KEYDOWN || wParam == WM_SYSKEYDOWN)
                {
                    if (IsDown(VK_CONTROL) && IsDown(VK_SHIFT) && !IsDown(VK_MENU) && _isEnabled())
                    {
                        nint fg = GetForegroundWindow();
                        if (IsExplorerWindow(fg))
                        {
                            // Ignore OS key-repeat while Ctrl+Shift+Delete is held down
                            if (!_deleteDown)
                            {
                                _deleteDown = true;
                                Triggered?.Invoke(fg);
                            }
                            return 1; // swallow so Explorer does not also process the key
                        }
                    }
                }
            }
        }

        return CallNextHookEx(_hook, nCode, wParam, lParam);
    }

    private static bool IsDown(int vk) => (GetAsyncKeyState(vk) & 0x8000) != 0;

    private static bool IsExplorerWindow(nint hwnd)
    {
        if (hwnd == 0) return false;
        var sb = new StringBuilder(64);
        GetClassNameW(hwnd, sb, sb.Capacity);
        string cls = sb.ToString();
        return cls is "CabinetWClass" or "ExploreWClass";
    }

    public void Dispose()
    {
        if (_hook != 0)
        {
            UnhookWindowsHookEx(_hook);
            _hook = 0;
        }
    }
}
