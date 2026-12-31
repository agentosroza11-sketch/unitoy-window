using System.Runtime.InteropServices;
using System.Text;
using Unitoy.Core.Models;

namespace Unitoy.Core.Services;

public static class WindowSnapService
{
    private const uint MONITOR_DEFAULTTONEAREST = 2;
    private const int SW_RESTORE = 9;
    private const int SW_MAXIMIZE = 3;
    private const uint SWP_NOZORDER = 0x0004;
    private const uint SWP_NOACTIVATE = 0x0010;
    private const uint SWP_FRAMECHANGED = 0x0020;
    private const int DWMWA_EXTENDED_FRAME_BOUNDS = 9;
    private const int DWMWA_CLOAKED = 14;
    private const int GWL_STYLE = -16;
    private const int GWL_EXSTYLE = -20;
    private const long WS_CHILD = 0x40000000L;
    private const long WS_THICKFRAME = 0x00040000L;
    private const long WS_EX_TOOLWINDOW = 0x00000080L;

    [StructLayout(LayoutKind.Sequential)]
    private struct RECT
    {
        public int Left;
        public int Top;
        public int Right;
        public int Bottom;
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Auto)]
    private struct MONITORINFO
    {
        public uint cbSize;
        public RECT rcMonitor;
        public RECT rcWork;
        public uint dwFlags;
    }

    [DllImport("user32.dll")]
    private static extern nint GetForegroundWindow();

    [DllImport("user32.dll")]
    private static extern bool IsWindow(nint hWnd);

    [DllImport("user32.dll")]
    private static extern bool IsWindowVisible(nint hWnd);

    [DllImport("user32.dll")]
    private static extern bool IsZoomed(nint hWnd);

    [DllImport("user32.dll")]
    private static extern bool IsIconic(nint hWnd);

    [DllImport("user32.dll")]
    private static extern bool ShowWindow(nint hWnd, int nCmdShow);

    [DllImport("user32.dll")]
    private static extern nint MonitorFromWindow(nint hwnd, uint dwFlags);

    [DllImport("user32.dll", CharSet = CharSet.Auto)]
    private static extern bool GetMonitorInfo(nint hMonitor, ref MONITORINFO lpmi);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool GetWindowRect(nint hWnd, out RECT lpRect);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool SetWindowPos(nint hWnd, nint hWndInsertAfter, int X, int Y, int cx, int cy, uint uFlags);

    [DllImport("user32.dll", EntryPoint = "GetWindowLongPtrW")]
    private static extern nint GetWindowLongPtr(nint hWnd, int nIndex);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern int GetClassNameW(nint hWnd, StringBuilder lpClassName, int nMaxCount);

    [DllImport("dwmapi.dll")]
    private static extern int DwmGetWindowAttribute(nint hwnd, int dwAttribute, out RECT pvAttribute, int cbAttribute);

    [DllImport("dwmapi.dll")]
    private static extern int DwmGetWindowAttribute(nint hwnd, int dwAttribute, out int pvAttribute, int cbAttribute);

    /// <summary>
    /// Computes the exact pixel target rectangle inside a monitor work area for the given snap preset.
    /// Pure function suitable for unit testing on both positive and negative monitor coordinates.
    /// </summary>
    public static RectInt ComputeTargetRect(
        RectInt workArea,
        WindowSnapPreset preset,
        int gapPx = 8,
        int centerWidthPercent = 75,
        int centerHeightPercent = 82)
    {
        int gap = Math.Clamp(gapPx, 0, 32);
        int innerLeft = workArea.Left + gap;
        int innerTop = workArea.Top + gap;
        int innerW = Math.Max(100, workArea.Width - (gap * 2));
        int innerH = Math.Max(100, workArea.Height - (gap * 2));

        int halfW = (innerW - gap) / 2;
        int rightHalfX = innerLeft + halfW + gap;
        int rightHalfW = innerLeft + innerW - rightHalfX;

        int halfH = (innerH - gap) / 2;
        int bottomHalfY = innerTop + halfH + gap;
        int bottomHalfH = innerTop + innerH - bottomHalfY;

        int thirdW = (innerW - (gap * 2)) / 3;
        int secondThirdX = innerLeft + thirdW + gap;
        int thirdThirdX = secondThirdX + thirdW + gap;
        int thirdThirdW = innerLeft + innerW - thirdThirdX;

        int twoThirdsLeftW = (thirdW * 2) + gap;
        int twoThirdsRightW = innerLeft + innerW - secondThirdX;

        switch (preset)
        {
            case WindowSnapPreset.LeftHalf:
                return new RectInt(innerLeft, innerTop, halfW, innerH);

            case WindowSnapPreset.RightHalf:
                return new RectInt(rightHalfX, innerTop, rightHalfW, innerH);

            case WindowSnapPreset.TopHalf:
                return new RectInt(innerLeft, innerTop, innerW, halfH);

            case WindowSnapPreset.BottomHalf:
                return new RectInt(innerLeft, bottomHalfY, innerW, bottomHalfH);

            case WindowSnapPreset.LeftThird:
                return new RectInt(innerLeft, innerTop, thirdW, innerH);

            case WindowSnapPreset.CenterThird:
                return new RectInt(secondThirdX, innerTop, thirdW, innerH);

            case WindowSnapPreset.RightThird:
                return new RectInt(thirdThirdX, innerTop, thirdThirdW, innerH);

            case WindowSnapPreset.LeftTwoThirds:
                return new RectInt(innerLeft, innerTop, twoThirdsLeftW, innerH);

            case WindowSnapPreset.RightTwoThirds:
                return new RectInt(secondThirdX, innerTop, twoThirdsRightW, innerH);

            case WindowSnapPreset.TopLeftQuarter:
                return new RectInt(innerLeft, innerTop, halfW, halfH);

            case WindowSnapPreset.TopRightQuarter:
                return new RectInt(rightHalfX, innerTop, rightHalfW, halfH);

            case WindowSnapPreset.BottomLeftQuarter:
                return new RectInt(innerLeft, bottomHalfY, halfW, bottomHalfH);

            case WindowSnapPreset.BottomRightQuarter:
                return new RectInt(rightHalfX, bottomHalfY, rightHalfW, bottomHalfH);

            case WindowSnapPreset.Center:
            {
                double wp = Math.Clamp(centerWidthPercent, 30, 100) / 100.0;
                double hp = Math.Clamp(centerHeightPercent, 30, 100) / 100.0;
                int cw = Math.Max(200, (int)Math.Round(innerW * wp));
                int ch = Math.Max(200, (int)Math.Round(innerH * hp));
                int cx = workArea.Left + (workArea.Width - cw) / 2;
                int cy = workArea.Top + (workArea.Height - ch) / 2;
                return new RectInt(cx, cy, cw, ch);
            }

            case WindowSnapPreset.Maximize:
            default:
                return workArea;
        }
    }

    public static bool IsSnappableWindow(nint hwnd, nint excludeHwnd = 0)
    {
        if (hwnd == 0 || hwnd == excludeHwnd) return false;
        if (!IsWindow(hwnd) || !IsWindowVisible(hwnd)) return false;

        long style = GetWindowLongPtr(hwnd, GWL_STYLE).ToInt64();
        if ((style & WS_CHILD) != 0) return false;

        long exStyle = GetWindowLongPtr(hwnd, GWL_EXSTYLE).ToInt64();
        if ((exStyle & WS_EX_TOOLWINDOW) != 0) return false;

        if (DwmGetWindowAttribute(hwnd, DWMWA_CLOAKED, out int cloaked, sizeof(int)) == 0 && cloaked != 0)
            return false;

        var sb = new StringBuilder(64);
        GetClassNameW(hwnd, sb, sb.Capacity);
        string cls = sb.ToString();
        if (cls is "Progman" or "WorkerW" or "Shell_TrayWnd" or "Shell_SecondaryTrayWnd"
            or "TaskListThumbnailWnd" or "MultitaskingViewFrame" or "Windows.UI.Core.CoreWindow")
            return false;

        return true;
    }

    public static bool SnapForegroundWindow(WindowSnapPreset preset, WindowSnapSettings settings, nint excludeHwnd = 0)
    {
        nint fg = GetForegroundWindow();
        return SnapWindow(fg, preset, settings, excludeHwnd);
    }

    public static bool SnapWindow(nint hwnd, WindowSnapPreset preset, WindowSnapSettings settings, nint excludeHwnd = 0)
    {
        if (!IsSnappableWindow(hwnd, excludeHwnd)) return false;

        if (preset == WindowSnapPreset.Maximize)
        {
            return ShowWindow(hwnd, SW_MAXIMIZE) || IsZoomed(hwnd);
        }

        // Skip non-resizable dialogs for resizing snap presets (still allow Center positioning if desired)
        long style = GetWindowLongPtr(hwnd, GWL_STYLE).ToInt64();
        if (preset != WindowSnapPreset.Center && (style & WS_THICKFRAME) == 0)
            return false;

        nint monitor = MonitorFromWindow(hwnd, MONITOR_DEFAULTTONEAREST);
        if (monitor == 0) return false;

        var info = new MONITORINFO { cbSize = (uint)Marshal.SizeOf<MONITORINFO>() };
        if (!GetMonitorInfo(monitor, ref info)) return false;

        bool wasRestored = false;
        if (IsZoomed(hwnd) || IsIconic(hwnd))
        {
            ShowWindow(hwnd, SW_RESTORE);
            wasRestored = true;
        }

        var workArea = new RectInt(
            info.rcWork.Left,
            info.rcWork.Top,
            info.rcWork.Right - info.rcWork.Left,
            info.rcWork.Bottom - info.rcWork.Top);

        var target = ComputeTargetRect(
            workArea,
            preset,
            settings.GapPx,
            settings.CenterWidthPercent,
            settings.CenterHeightPercent);

        static (int Left, int Top, int Right, int Bottom) ReadDwmInsets(nint h)
        {
            if (GetWindowRect(h, out var winRect) &&
                DwmGetWindowAttribute(h, DWMWA_EXTENDED_FRAME_BOUNDS, out RECT extRect, Marshal.SizeOf<RECT>()) == 0)
            {
                return (
                    Math.Clamp(extRect.Left - winRect.Left, 0, 24),
                    Math.Clamp(extRect.Top - winRect.Top, 0, 24),
                    Math.Clamp(winRect.Right - extRect.Right, 0, 24),
                    Math.Clamp(winRect.Bottom - extRect.Bottom, 0, 24));
            }
            return (0, 0, 0, 0);
        }

        var insets = ReadDwmInsets(hwnd);
        bool ok = SetWindowPos(
            hwnd,
            0,
            target.Left - insets.Left,
            target.Top - insets.Top,
            target.Width + insets.Left + insets.Right,
            target.Height + insets.Top + insets.Bottom,
            SWP_NOZORDER | SWP_NOACTIVATE | SWP_FRAMECHANGED);

        // If restored from maximized/minimized, DWM frame bounds may only stabilize after the first SetWindowPos
        if (ok && wasRestored)
        {
            var updatedInsets = ReadDwmInsets(hwnd);
            if (updatedInsets != insets)
            {
                SetWindowPos(
                    hwnd,
                    0,
                    target.Left - updatedInsets.Left,
                    target.Top - updatedInsets.Top,
                    target.Width + updatedInsets.Left + updatedInsets.Right,
                    target.Height + updatedInsets.Top + updatedInsets.Bottom,
                    SWP_NOZORDER | SWP_NOACTIVATE | SWP_FRAMECHANGED);
            }
        }

        return ok;
    }
}
