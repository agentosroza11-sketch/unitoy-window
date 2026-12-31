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
    private const int GWL_EXSTYLE = -20;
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

        long exStyle = GetWindowLongPtr(hwnd, GWL_EXSTYLE).ToInt64();
        if ((exStyle & WS_EX_TOOLWINDOW) != 0) return false;

        if (DwmGetWindowAttribute(hwnd, DWMWA_CLOAKED, out int cloaked, sizeof(int)) == 0 && cloaked != 0)
            return false;

        var sb = new StringBuilder(64);
        GetClassNameW(hwnd, sb, sb.Capacity);
        string cls = sb.ToString();
        if (cls is "Progman" or "WorkerW" or "Shell_TrayWnd" or "Shell_SecondaryTrayWnd" or "TaskListThumbnailWnd" or "MultitaskingViewFrame")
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
            ShowWindow(hwnd, SW_MAXIMIZE);
            return true;
        }

        nint monitor = MonitorFromWindow(hwnd, MONITOR_DEFAULTTONEAREST);
        if (monitor == 0) return false;

        var info = new MONITORINFO { cbSize = (uint)Marshal.SizeOf<MONITORINFO>() };
        if (!GetMonitorInfo(monitor, ref info)) return false;

        if (IsZoomed(hwnd) || IsIconic(hwnd))
        {
            ShowWindow(hwnd, SW_RESTORE);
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

        // Compensate for invisible DWM drop-shadow borders so windows sit flush
        int insetLeft = 0, insetTop = 0, insetRight = 0, insetBottom = 0;
        if (GetWindowRect(hwnd, out var winRect) &&
            DwmGetWindowAttribute(hwnd, DWMWA_EXTENDED_FRAME_BOUNDS, out RECT extRect, Marshal.SizeOf<RECT>()) == 0)
        {
            insetLeft = Math.Clamp(extRect.Left - winRect.Left, 0, 24);
            insetTop = Math.Clamp(extRect.Top - winRect.Top, 0, 24);
            insetRight = Math.Clamp(winRect.Right - extRect.Right, 0, 24);
            insetBottom = Math.Clamp(winRect.Bottom - extRect.Bottom, 0, 24);
        }

        int x = target.Left - insetLeft;
        int y = target.Top - insetTop;
        int w = target.Width + insetLeft + insetRight;
        int h = target.Height + insetTop + insetBottom;

        return SetWindowPos(hwnd, 0, x, y, w, h, SWP_NOZORDER | SWP_NOACTIVATE | SWP_FRAMECHANGED);
    }
}
