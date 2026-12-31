using System.Runtime.InteropServices;

namespace Unitoy.App.Services;

/// <summary>
/// Lightweight, click-through Win32 layered overlay spanning the full virtual desktop.
/// Renders true 32-bit premultiplied ARGB graphics for Find My Mouse spotlight,
/// Mouse Highlighter click ripples, and Mouse Crosshairs with zero focus stealing.
/// </summary>
public sealed class MouseOverlayWindow : IDisposable
{
    public readonly record struct ClickRipple(int ScreenX, int ScreenY, uint RgbColor, float Alpha, int Radius);

    public readonly record struct RenderFrame(
        int CursorScreenX,
        int CursorScreenY,
        bool SpotlightVisible,
        float SpotlightProgress,
        int SpotlightRadius,
        int SpotlightDimOpacityPercent,
        uint SpotlightBorderRgb,
        bool CrosshairsVisible,
        uint CrosshairsRgb,
        int CrosshairsOpacityPercent,
        int CrosshairsThickness,
        int CrosshairsCenterRadius,
        IReadOnlyList<ClickRipple> Ripples);

    private const uint WS_POPUP = 0x80000000;
    private const uint WS_EX_TOPMOST = 0x00000008;
    private const uint WS_EX_TRANSPARENT = 0x00000020;
    private const uint WS_EX_TOOLWINDOW = 0x00000080;
    private const uint WS_EX_LAYERED = 0x00080000;
    private const uint WS_EX_NOACTIVATE = 0x08000000;

    private const int SW_HIDE = 0;
    private const int SW_SHOWNOACTIVATE = 4;
    private static readonly nint HWND_TOPMOST = new(-1);
    private const uint SWP_NOMOVE = 0x0002;
    private const uint SWP_NOSIZE = 0x0001;
    private const uint SWP_NOACTIVATE = 0x0010;
    private const uint ULW_ALPHA = 0x00000002;
    private const byte AC_SRC_OVER = 0x00;
    private const byte AC_SRC_ALPHA = 0x01;

    private const int SM_XVIRTUALSCREEN = 76;
    private const int SM_YVIRTUALSCREEN = 77;
    private const int SM_CXVIRTUALSCREEN = 78;
    private const int SM_CYVIRTUALSCREEN = 79;

    private static readonly string ClassName = "Unitoy_MouseOverlay_" + Environment.ProcessId;
    private static bool _classRegistered;

    private delegate nint WndProcDelegate(nint hWnd, uint msg, nint wParam, nint lParam);
    private static WndProcDelegate? _staticWndProc;

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct WNDCLASSEXW
    {
        public uint cbSize;
        public uint style;
        public nint lpfnWndProc;
        public int cbClsExtra;
        public int cbWndExtra;
        public nint hInstance;
        public nint hIcon;
        public nint hCursor;
        public nint hbrBackground;
        public string? lpszMenuName;
        public string lpszClassName;
        public nint hIconSm;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct POINT { public int X; public int Y; }

    [StructLayout(LayoutKind.Sequential)]
    private struct SIZE { public int cx; public int cy; }

    [StructLayout(LayoutKind.Sequential)]
    private struct BLENDFUNCTION
    {
        public byte BlendOp;
        public byte BlendFlags;
        public byte SourceConstantAlpha;
        public byte AlphaFormat;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct BITMAPINFOHEADER
    {
        public uint biSize;
        public int biWidth;
        public int biHeight;
        public ushort biPlanes;
        public ushort biBitCount;
        public uint biCompression;
        public uint biSizeImage;
        public int biXPelsPerMeter;
        public int biYPelsPerMeter;
        public uint biClrUsed;
        public uint biClrImportant;
    }

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
    private static extern nint GetModuleHandleW(string? lpModuleName);

    [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern ushort RegisterClassExW(ref WNDCLASSEXW lpwcx);

    [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern nint CreateWindowExW(
        uint dwExStyle, string lpClassName, string lpWindowName, uint dwStyle,
        int x, int y, int nWidth, int nHeight,
        nint hWndParent, nint hMenu, nint hInstance, nint lpParam);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool DestroyWindow(nint hWnd);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern nint DefWindowProcW(nint hWnd, uint msg, nint wParam, nint lParam);

    [DllImport("user32.dll")]
    private static extern bool ShowWindow(nint hWnd, int nCmdShow);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool SetWindowPos(nint hWnd, nint hWndInsertAfter, int X, int Y, int cx, int cy, uint uFlags);

    [DllImport("user32.dll")]
    private static extern int GetSystemMetrics(int nIndex);

    [DllImport("user32.dll")]
    private static extern nint GetDC(nint hWnd);

    [DllImport("user32.dll")]
    private static extern int ReleaseDC(nint hWnd, nint hDC);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool UpdateLayeredWindow(
        nint hWnd, nint hdcDst, ref POINT pptDst, ref SIZE psize,
        nint hdcSrc, ref POINT pptSrc, uint crKey, ref BLENDFUNCTION pblend, uint dwFlags);

    [DllImport("gdi32.dll")]
    private static extern nint CreateCompatibleDC(nint hdc);

    [DllImport("gdi32.dll")]
    private static extern bool DeleteDC(nint hdc);

    [DllImport("gdi32.dll")]
    private static extern nint SelectObject(nint hdc, nint hgdiobj);

    [DllImport("gdi32.dll")]
    private static extern bool DeleteObject(nint hObject);

    [DllImport("gdi32.dll")]
    private static extern nint CreateDIBSection(
        nint hdc, ref BITMAPINFOHEADER pbmi, uint usage, out nint ppvBits, nint hSection, uint offset);

    private nint _hwnd;
    private nint _memDc;
    private nint _dibBitmap;
    private nint _oldBitmap;
    private nint _dibBits;
    private int _vLeft;
    private int _vTop;
    private int _width;
    private int _height;
    private bool _visible;
    private bool _disposed;

    public MouseOverlayWindow()
    {
        EnsureWindowCreated();
    }

    private void EnsureWindowCreated()
    {
        if (_hwnd != 0 || _disposed) return;

        nint hInstance = GetModuleHandleW(null);
        if (!_classRegistered)
        {
            _staticWndProc = DefWindowProcW;
            var wc = new WNDCLASSEXW
            {
                cbSize = (uint)Marshal.SizeOf<WNDCLASSEXW>(),
                lpfnWndProc = Marshal.GetFunctionPointerForDelegate(_staticWndProc),
                hInstance = hInstance,
                lpszClassName = ClassName
            };
            if (RegisterClassExW(ref wc) != 0 || Marshal.GetLastWin32Error() == 1410 /* ERROR_CLASS_ALREADY_EXISTS */)
            {
                _classRegistered = true;
            }
        }

        _hwnd = CreateWindowExW(
            WS_EX_LAYERED | WS_EX_TRANSPARENT | WS_EX_TOPMOST | WS_EX_TOOLWINDOW | WS_EX_NOACTIVATE,
            ClassName,
            string.Empty,
            WS_POPUP,
            0, 0, 1, 1,
            0, 0, hInstance, 0);
    }

    private bool EnsureSurface()
    {
        int vx = GetSystemMetrics(SM_XVIRTUALSCREEN);
        int vy = GetSystemMetrics(SM_YVIRTUALSCREEN);
        int vw = Math.Max(1, GetSystemMetrics(SM_CXVIRTUALSCREEN));
        int vh = Math.Max(1, GetSystemMetrics(SM_CYVIRTUALSCREEN));

        if (_dibBitmap != 0 && _vLeft == vx && _vTop == vy && _width == vw && _height == vh)
            return true;

        ReleaseSurface();

        _vLeft = vx;
        _vTop = vy;
        _width = vw;
        _height = vh;

        nint screenDc = GetDC(0);
        if (screenDc == 0) return false;
        try
        {
            _memDc = CreateCompatibleDC(screenDc);
            if (_memDc == 0)
            {
                ReleaseSurface();
                return false;
            }
            var bmi = new BITMAPINFOHEADER
            {
                biSize = (uint)Marshal.SizeOf<BITMAPINFOHEADER>(),
                biWidth = vw,
                biHeight = -vh, // top-down
                biPlanes = 1,
                biBitCount = 32,
                biCompression = 0 // BI_RGB
            };
            _dibBitmap = CreateDIBSection(_memDc, ref bmi, 0, out _dibBits, 0, 0);
            if (_dibBitmap == 0 || _dibBits == 0)
            {
                ReleaseSurface();
                return false;
            }
            _oldBitmap = SelectObject(_memDc, _dibBitmap);
            return true;
        }
        finally
        {
            ReleaseDC(0, screenDc);
        }
    }

    private void ReleaseSurface()
    {
        if (_memDc != 0)
        {
            if (_oldBitmap != 0)
            {
                SelectObject(_memDc, _oldBitmap);
                _oldBitmap = 0;
            }
            DeleteDC(_memDc);
            _memDc = 0;
        }
        if (_dibBitmap != 0)
        {
            DeleteObject(_dibBitmap);
            _dibBitmap = 0;
        }
        _dibBits = 0;
    }

    public unsafe void Render(in RenderFrame frame)
    {
        if (_disposed) return;
        EnsureWindowCreated();
        if (_hwnd == 0 || !EnsureSurface()) return;

        int w = _width;
        int h = _height;
        uint* pixels = (uint*)_dibBits;
        int totalPixels = w * h;

        int cx = frame.CursorScreenX - _vLeft;
        int cy = frame.CursorScreenY - _vTop;

        // 1. Base layer: either spotlight dim backdrop or transparent clear
        if (frame.SpotlightVisible && frame.SpotlightProgress > 0.01f)
        {
            float progress = Math.Clamp(frame.SpotlightProgress, 0f, 1f);
            byte dimAlpha = (byte)Math.Clamp((int)Math.Round(frame.SpotlightDimOpacityPercent * 2.55f * progress), 0, 235);
            uint dimPixel = (uint)dimAlpha << 24; // premultiplied black (RGB = 0)

            new Span<uint>(pixels, totalPixels).Fill(dimPixel);

            float radius = Math.Max(20f, frame.SpotlightRadius * (1.25f - 0.25f * progress));
            float innerR = Math.Max(1f, radius - 3f);
            float outerR = radius + 6f;
            int minX = Math.Clamp((int)(cx - outerR - 2), 0, w - 1);
            int maxX = Math.Clamp((int)(cx + outerR + 2), 0, w - 1);
            int minY = Math.Clamp((int)(cy - outerR - 2), 0, h - 1);
            int maxY = Math.Clamp((int)(cy + outerR + 2), 0, h - 1);

            byte bR = (byte)((frame.SpotlightBorderRgb >> 16) & 0xFF);
            byte bG = (byte)((frame.SpotlightBorderRgb >> 8) & 0xFF);
            byte bB = (byte)(frame.SpotlightBorderRgb & 0xFF);

            float outerR2 = outerR * outerR;
            for (int y = minY; y <= maxY; y++)
            {
                int dy = y - cy;
                int dy2 = dy * dy;
                uint* row = pixels + (y * w);
                for (int x = minX; x <= maxX; x++)
                {
                    int dx = x - cx;
                    float d2 = dx * dx + dy2;
                    if (d2 >= outerR2) continue;

                    float dist = MathF.Sqrt(d2);
                    if (dist <= innerR)
                    {
                        row[x] = 0u; // crystal-clear spotlight cutout
                    }
                    else if (dist <= radius)
                    {
                        // Subtle glowing spotlight ring
                        float ringT = 1f - MathF.Abs(dist - (radius - 1.5f)) / 1.5f;
                        byte ra = (byte)Math.Clamp((int)(ringT * 210f * progress), 0, 255);
                        row[x] = PackPremul(ra, bR, bG, bB);
                    }
                    else
                    {
                        // Smooth feather from ring edge into dimmed backdrop
                        float t = (dist - radius) / (outerR - radius);
                        byte a = (byte)Math.Clamp((int)(t * dimAlpha), 0, 255);
                        row[x] = (uint)a << 24;
                    }
                }
            }
        }
        else
        {
            new Span<uint>(pixels, totalPixels).Clear();
        }

        // 2. Mouse Crosshairs
        if (frame.CrosshairsVisible)
        {
            byte cAlpha = (byte)Math.Clamp((int)Math.Round(frame.CrosshairsOpacityPercent * 2.55f), 10, 255);
            byte cR = (byte)((frame.CrosshairsRgb >> 16) & 0xFF);
            byte cG = (byte)((frame.CrosshairsRgb >> 8) & 0xFF);
            byte cB = (byte)(frame.CrosshairsRgb & 0xFF);
            uint linePx = PackPremul(cAlpha, cR, cG, cB);

            int thick = Math.Clamp(frame.CrosshairsThickness, 1, 10);
            int halfT = thick / 2;
            int gap = Math.Clamp(frame.CrosshairsCenterRadius, 0, 80);

            // Horizontal bar
            int hyStart = Math.Max(0, cy - halfT);
            int hyEnd = Math.Min(h - 1, cy - halfT + thick - 1);
            int leftEnd = Math.Clamp(cx - gap, 0, w);
            int rightStart = Math.Clamp(cx + gap, 0, w);

            if (hyStart <= hyEnd)
            {
                for (int y = hyStart; y <= hyEnd; y++)
                {
                    uint* row = pixels + (y * w);
                    for (int x = 0; x < leftEnd; x++) row[x] = BlendOver(row[x], linePx);
                    for (int x = rightStart; x < w; x++) row[x] = BlendOver(row[x], linePx);
                }
            }

            // Vertical bar (skip rows already drawn by the horizontal bar when gap == 0 to avoid double-blending)
            int vxStart = Math.Max(0, cx - halfT);
            int vxEnd = Math.Min(w - 1, cx - halfT + thick - 1);
            int topEnd = Math.Clamp(gap == 0 ? Math.Min(cy, hyStart) : cy - gap, 0, h);
            int botStart = Math.Clamp(gap == 0 ? Math.Max(cy, hyEnd + 1) : cy + gap, 0, h);

            if (vxStart <= vxEnd)
            {
                for (int y = 0; y < topEnd; y++)
                {
                    uint* row = pixels + (y * w);
                    for (int x = vxStart; x <= vxEnd; x++) row[x] = BlendOver(row[x], linePx);
                }
                for (int y = botStart; y < h; y++)
                {
                    uint* row = pixels + (y * w);
                    for (int x = vxStart; x <= vxEnd; x++) row[x] = BlendOver(row[x], linePx);
                }
            }
        }

        // 3. Mouse Highlighter click ripples
        if (frame.Ripples.Count > 0)
        {
            foreach (var ripple in frame.Ripples)
            {
                if (ripple.Alpha <= 0.01f) continue;
                int rx = ripple.ScreenX - _vLeft;
                int ry = ripple.ScreenY - _vTop;
                float r = Math.Max(6f, ripple.Radius);
                float edge = r + 2f;
                int minX = Math.Clamp((int)(rx - edge), 0, w - 1);
                int maxX = Math.Clamp((int)(rx + edge), 0, w - 1);
                int minY = Math.Clamp((int)(ry - edge), 0, h - 1);
                int maxY = Math.Clamp((int)(ry + edge), 0, h - 1);

                byte rR = (byte)((ripple.RgbColor >> 16) & 0xFF);
                byte rG = (byte)((ripple.RgbColor >> 8) & 0xFF);
                byte rB = (byte)(ripple.RgbColor & 0xFF);
                float edge2 = edge * edge;

                for (int y = minY; y <= maxY; y++)
                {
                    int dy = y - ry;
                    int dy2 = dy * dy;
                    uint* row = pixels + (y * w);
                    for (int x = minX; x <= maxX; x++)
                    {
                        int dx = x - rx;
                        float d2 = dx * dx + dy2;
                        if (d2 >= edge2) continue;

                        float dist = MathF.Sqrt(d2);
                        float cov = dist <= r - 2f
                            ? 0.48f
                            : dist <= r
                                ? 0.92f // crisp outer ring
                                : Math.Clamp(1f - (dist - r) / 2f, 0f, 1f) * 0.92f;

                        byte a = (byte)Math.Clamp((int)(cov * ripple.Alpha * 255f), 0, 255);
                        if (a > 0)
                        {
                            row[x] = BlendOver(row[x], PackPremul(a, rR, rG, rB));
                        }
                    }
                }
            }
        }

        // Present layered frame
        nint screenDc = GetDC(0);
        if (screenDc != 0)
        {
            try
            {
                var dstPt = new POINT { X = _vLeft, Y = _vTop };
                var srcPt = new POINT { X = 0, Y = 0 };
                var sz = new SIZE { cx = w, cy = h };
                var blend = new BLENDFUNCTION
                {
                    BlendOp = AC_SRC_OVER,
                    BlendFlags = 0,
                    SourceConstantAlpha = 255,
                    AlphaFormat = AC_SRC_ALPHA
                };
                UpdateLayeredWindow(_hwnd, screenDc, ref dstPt, ref sz, _memDc, ref srcPt, 0, ref blend, ULW_ALPHA);
            }
            finally
            {
                ReleaseDC(0, screenDc);
            }
        }

        if (!_visible)
        {
            ShowWindow(_hwnd, SW_SHOWNOACTIVATE);
            SetWindowPos(_hwnd, HWND_TOPMOST, 0, 0, 0, 0, SWP_NOMOVE | SWP_NOSIZE | SWP_NOACTIVATE);
            _visible = true;
        }
    }

    public void Hide()
    {
        if (_visible && _hwnd != 0)
        {
            ShowWindow(_hwnd, SW_HIDE);
            _visible = false;
        }
    }

    private static uint PackPremul(byte a, byte r, byte g, byte b)
    {
        uint pr = (uint)((r * a + 127) / 255);
        uint pg = (uint)((g * a + 127) / 255);
        uint pb = (uint)((b * a + 127) / 255);
        return ((uint)a << 24) | (pr << 16) | (pg << 8) | pb;
    }

    private static uint BlendOver(uint dst, uint src)
    {
        uint sa = src >> 24;
        if (sa == 0) return dst;
        if (sa == 255) return src;
        if (dst == 0) return src;

        uint inv = 255 - sa;
        uint da = dst >> 24;
        uint outA = sa + ((da * inv + 127) / 255);
        uint outR = ((src >> 16) & 0xFF) + ((((dst >> 16) & 0xFF) * inv + 127) / 255);
        uint outG = ((src >> 8) & 0xFF) + ((((dst >> 8) & 0xFF) * inv + 127) / 255);
        uint outB = (src & 0xFF) + (((dst & 0xFF) * inv + 127) / 255);
        return (Math.Min(255u, outA) << 24) | (Math.Min(255u, outR) << 16) | (Math.Min(255u, outG) << 8) | Math.Min(255u, outB);
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        Hide();
        ReleaseSurface();
        if (_hwnd != 0)
        {
            DestroyWindow(_hwnd);
            _hwnd = 0;
        }
    }
}
