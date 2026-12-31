using System.Runtime.InteropServices;
using Microsoft.UI.Dispatching;
using Unitoy.Core.Models;
using Unitoy.Core.Native;
using Unitoy.Core.Services;

namespace Unitoy.App.Services;

/// <summary>
/// Manages PowerToys-style Mouse Utilities:
/// - Find My Mouse (double-tap Left Ctrl spotlight)
/// - Mouse Highlighter (click ripples while toggled on)
/// - Mouse Crosshairs (full-screen pointer guide lines)
/// </summary>
public sealed class MouseUtilitiesService : IDisposable
{
    private const int WH_KEYBOARD_LL = 13;
    private const int WH_MOUSE_LL = 14;
    private const int WM_KEYDOWN = 0x0100;
    private const int WM_KEYUP = 0x0101;
    private const int WM_SYSKEYDOWN = 0x0104;
    private const int WM_SYSKEYUP = 0x0105;
    private const int WM_LBUTTONDOWN = 0x0201;
    private const int WM_LBUTTONUP = 0x0202;
    private const int WM_RBUTTONDOWN = 0x0204;
    private const int WM_RBUTTONUP = 0x0205;
    private const int VK_LCONTROL = 0xA2;

    private delegate nint HookProc(int nCode, nint wParam, nint lParam);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern nint SetWindowsHookExW(int idHook, HookProc lpfn, nint hMod, uint dwThreadId);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool UnhookWindowsHookEx(nint hhk);

    [DllImport("user32.dll")]
    private static extern nint CallNextHookEx(nint hhk, int nCode, nint wParam, nint lParam);

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
    private static extern nint GetModuleHandleW(string? lpModuleName);

    private sealed class FadeRipple
    {
        public int X;
        public int Y;
        public uint Color;
        public long ReleasedTick;
        public int FadeMs;
    }

    private readonly DispatcherQueue _dispatcher;
    private readonly DispatcherQueueTimer _renderTimer;
    private readonly MouseOverlayWindow _overlay = new();
    private readonly HookProc _kbProc;
    private readonly HookProc _mouseProc;
    private readonly List<FadeRipple> _fadingRipples = new();

    private nint _kbHook;
    private nint _mouseHook;
    private bool _suspended;
    private bool _disposed;

    // Double-Ctrl detection state
    private bool _leftCtrlDown;
    private bool _otherKeyDuringCtrl;
    private long _lastCtrlTapTick;

    // Active utility states
    private bool _spotlightActive;
    private bool _spotlightFadingOut;
    private long _spotlightChangeTick;
    private bool _highlighterActive;
    private bool _crosshairsActive;

    // Live mouse button states for Highlighter
    private bool _leftPressed;
    private bool _rightPressed;

    // Static frame cache so idle Crosshairs / Spotlight does not re-upload full virtual screen at 60 FPS
    private bool _hasLastStaticFrame;
    private (int X, int Y, bool Spot, int SpotR, int SpotDim, uint SpotBorder, bool Cross, uint CrossRgb, int CrossOp, int CrossThick, int CrossGap) _lastStaticKey;

    public bool IsSpotlightActive => _spotlightActive;
    public bool IsHighlighterActive => _highlighterActive;
    public bool IsCrosshairsActive => _crosshairsActive;

    public event Action? StateChanged;

    public MouseUtilitiesService(DispatcherQueue dispatcher)
    {
        _dispatcher = dispatcher;
        _kbProc = KeyboardHookCallback;
        _mouseProc = MouseHookCallback;

        _renderTimer = _dispatcher.CreateTimer();
        _renderTimer.Interval = TimeSpan.FromMilliseconds(16);
        _renderTimer.Tick += OnRenderTick;

        ApplySettings();
    }

    private MouseUtilitiesSettings Settings => App.Services.Settings.Current.MouseUtilities;

    public void ApplySettings()
    {
        if (_disposed) return;

        var cfg = Settings;
        if (!cfg.Enabled)
        {
            _spotlightActive = false;
            _spotlightFadingOut = false;
            _highlighterActive = false;
            _crosshairsActive = false;
            _leftPressed = false;
            _rightPressed = false;
            _leftCtrlDown = false;
            _otherKeyDuringCtrl = false;
            _lastCtrlTapTick = 0;
            _fadingRipples.Clear();
            StopHooks();
            _renderTimer.Stop();
            _overlay.Hide();
            StateChanged?.Invoke();
            return;
        }

        if (!cfg.FindMyMouseEnabled && _spotlightActive)
        {
            _leftCtrlDown = false;
            _otherKeyDuringCtrl = false;
            _lastCtrlTapTick = 0;
            DismissSpotlight();
        }
        if (!cfg.HighlighterEnabled && _highlighterActive)
        {
            _highlighterActive = false;
            _leftPressed = false;
            _rightPressed = false;
            _fadingRipples.Clear();
        }
        if (!cfg.CrosshairsEnabled && _crosshairsActive)
        {
            _crosshairsActive = false;
        }

        UpdateHooks();
        _hasLastStaticFrame = false;
        UpdateTimerState();
        StateChanged?.Invoke();
    }

    public void SetSuspended(bool suspended)
    {
        _suspended = suspended;
        if (suspended)
        {
            _leftCtrlDown = false;
            _otherKeyDuringCtrl = false;
            _lastCtrlTapTick = 0;
        }
    }

    public void TriggerFindMyMouse()
    {
        var cfg = Settings;
        if (!cfg.Enabled || !cfg.FindMyMouseEnabled) return;

        if (_spotlightActive && !_spotlightFadingOut)
        {
            DismissSpotlight();
            return;
        }

        _spotlightActive = true;
        _spotlightFadingOut = false;
        _spotlightChangeTick = Environment.TickCount64;
        UpdateHooks();
        _hasLastStaticFrame = false;
        UpdateTimerState();
        StateChanged?.Invoke();
    }

    public void DismissSpotlight()
    {
        if (!_spotlightActive || _spotlightFadingOut) return;
        _spotlightFadingOut = true;
        _spotlightChangeTick = Environment.TickCount64;
        UpdateTimerState();
        StateChanged?.Invoke();
    }

    public void ToggleHighlighter()
    {
        var cfg = Settings;
        if (!cfg.Enabled || !cfg.HighlighterEnabled) return;

        _highlighterActive = !_highlighterActive;
        if (!_highlighterActive)
        {
            _leftPressed = false;
            _rightPressed = false;
        }
        UpdateHooks();
        _hasLastStaticFrame = false;
        UpdateTimerState();
        StateChanged?.Invoke();
    }

    public void ToggleCrosshairs()
    {
        var cfg = Settings;
        if (!cfg.Enabled || !cfg.CrosshairsEnabled) return;

        _crosshairsActive = !_crosshairsActive;
        UpdateHooks();
        _hasLastStaticFrame = false;
        UpdateTimerState();
        StateChanged?.Invoke();
    }

    private void UpdateHooks()
    {
        var cfg = Settings;
        bool needKb = cfg.Enabled && cfg.FindMyMouseEnabled;
        bool needMouse = cfg.Enabled && (_highlighterActive || _spotlightActive);

        if (needKb && _kbHook == 0)
        {
            _kbHook = SetWindowsHookExW(WH_KEYBOARD_LL, _kbProc, GetModuleHandleW(null), 0);
        }
        else if (!needKb && _kbHook != 0)
        {
            UnhookWindowsHookEx(_kbHook);
            _kbHook = 0;
        }

        if (needMouse && _mouseHook == 0)
        {
            _mouseHook = SetWindowsHookExW(WH_MOUSE_LL, _mouseProc, GetModuleHandleW(null), 0);
        }
        else if (!needMouse && _mouseHook != 0)
        {
            UnhookWindowsHookEx(_mouseHook);
            _mouseHook = 0;
        }
    }

    private void StopHooks()
    {
        if (_kbHook != 0)
        {
            UnhookWindowsHookEx(_kbHook);
            _kbHook = 0;
        }
        if (_mouseHook != 0)
        {
            UnhookWindowsHookEx(_mouseHook);
            _mouseHook = 0;
        }
    }

    private void UpdateTimerState()
    {
        bool needsRendering = _spotlightActive || _crosshairsActive || _leftPressed || _rightPressed || _fadingRipples.Count > 0;
        if (needsRendering)
        {
            if (!_renderTimer.IsRunning)
            {
                _hasLastStaticFrame = false;
                _renderTimer.Start();
            }
        }
        else
        {
            if (_renderTimer.IsRunning)
            {
                _renderTimer.Stop();
            }
            _hasLastStaticFrame = false;
            _overlay.Hide();
        }
    }

    private nint KeyboardHookCallback(int nCode, nint wParam, nint lParam)
    {
        if (nCode >= 0 && !_suspended)
        {
            int vk = Marshal.ReadInt32(lParam);
            if (wParam == WM_KEYDOWN || wParam == WM_SYSKEYDOWN)
            {
                if (vk == VK_LCONTROL)
                {
                    if (!_leftCtrlDown)
                    {
                        _leftCtrlDown = true;
                        _otherKeyDuringCtrl = false;
                    }
                }
                else
                {
                    if (_leftCtrlDown) _otherKeyDuringCtrl = true;
                    if (_spotlightActive && !_spotlightFadingOut)
                    {
                        _dispatcher.TryEnqueue(DismissSpotlight);
                    }
                }
            }
            else if ((wParam == WM_KEYUP || wParam == WM_SYSKEYUP) && vk == VK_LCONTROL)
            {
                if (_leftCtrlDown && !_otherKeyDuringCtrl)
                {
                    long now = Environment.TickCount64;
                    int interval = Math.Clamp(Settings.DoubleCtrlIntervalMs, 150, 900);
                    if (_lastCtrlTapTick > 0 && (now - _lastCtrlTapTick) <= interval)
                    {
                        _lastCtrlTapTick = 0;
                        _dispatcher.TryEnqueue(TriggerFindMyMouse);
                    }
                    else
                    {
                        _lastCtrlTapTick = now;
                    }
                }
                _leftCtrlDown = false;
                _otherKeyDuringCtrl = false;
            }
        }

        return CallNextHookEx(_kbHook, nCode, wParam, lParam);
    }

    private nint MouseHookCallback(int nCode, nint wParam, nint lParam)
    {
        if (nCode >= 0)
        {
            int msg = (int)wParam;
            if (msg is WM_LBUTTONDOWN or WM_RBUTTONDOWN)
            {
                if (_spotlightActive && !_spotlightFadingOut)
                {
                    _dispatcher.TryEnqueue(DismissSpotlight);
                }

                if (_highlighterActive)
                {
                    bool isLeft = msg == WM_LBUTTONDOWN;
                    _dispatcher.TryEnqueue(() =>
                    {
                        if (isLeft) _leftPressed = true;
                        else _rightPressed = true;
                        UpdateTimerState();
                    });
                }
            }
            else if (msg is WM_LBUTTONUP or WM_RBUTTONUP)
            {
                if (_highlighterActive)
                {
                    bool isLeft = msg == WM_LBUTTONUP;
                    // Read exact screen coordinates synchronously from MSLLHOOKSTRUCT.pt
                    int cx = Marshal.ReadInt32(lParam, 0);
                    int cy = Marshal.ReadInt32(lParam, 4);
                    _dispatcher.TryEnqueue(() =>
                    {
                        var cfg = Settings;
                        uint color = ParseRgb(isLeft ? cfg.HighlighterLeftColorHex : cfg.HighlighterRightColorHex, isLeft ? 0xFFD54Fu : 0x4FC3F7u);

                        if (isLeft) _leftPressed = false;
                        else _rightPressed = false;

                        _fadingRipples.Add(new FadeRipple
                        {
                            X = cx,
                            Y = cy,
                            Color = color,
                            ReleasedTick = Environment.TickCount64,
                            FadeMs = Math.Clamp(cfg.HighlighterFadeMs, 80, 1200)
                        });
                        UpdateTimerState();
                    });
                }
            }
        }

        return CallNextHookEx(_mouseHook, nCode, wParam, lParam);
    }

    private void OnRenderTick(DispatcherQueueTimer sender, object args)
    {
        if (_disposed) return;

        long now = Environment.TickCount64;
        var cfg = Settings;
        GetCursorScreenPos(out int cx, out int cy);

        // Spotlight animation progress
        float spotlightProgress = 0f;
        if (_spotlightActive)
        {
            const float animMs = 180f;
            float elapsed = (now - _spotlightChangeTick) / animMs;
            if (_spotlightFadingOut)
            {
                spotlightProgress = Math.Clamp(1f - elapsed, 0f, 1f);
                if (spotlightProgress <= 0.01f)
                {
                    _spotlightActive = false;
                    _spotlightFadingOut = false;
                    UpdateHooks();
                    StateChanged?.Invoke();
                }
            }
            else
            {
                spotlightProgress = Math.Clamp(elapsed, 0.05f, 1f);
            }
        }

        // Gather active + fading click ripples
        var ripples = new List<MouseOverlayWindow.ClickRipple>();
        int radius = Math.Clamp(cfg.HighlighterRadius, 10, 80);

        if (_highlighterActive && _leftPressed)
        {
            ripples.Add(new MouseOverlayWindow.ClickRipple(
                cx, cy,
                ParseRgb(cfg.HighlighterLeftColorHex, 0xFFD54Fu),
                1.0f,
                radius));
        }
        if (_highlighterActive && _rightPressed)
        {
            ripples.Add(new MouseOverlayWindow.ClickRipple(
                cx, cy,
                ParseRgb(cfg.HighlighterRightColorHex, 0x4FC3F7u),
                1.0f,
                radius));
        }

        for (int i = _fadingRipples.Count - 1; i >= 0; i--)
        {
            var r = _fadingRipples[i];
            float t = (now - r.ReleasedTick) / (float)r.FadeMs;
            if (t >= 1f)
            {
                _fadingRipples.RemoveAt(i);
            }
            else
            {
                ripples.Add(new MouseOverlayWindow.ClickRipple(r.X, r.Y, r.Color, 1f - t, radius + (int)(t * 8f)));
            }
        }

        bool spotVisible = _spotlightActive && spotlightProgress > 0.01f;
        bool anyVisible = spotVisible || _crosshairsActive || ripples.Count > 0;
        if (!anyVisible)
        {
            _renderTimer.Stop();
            _hasLastStaticFrame = false;
            _overlay.Hide();
            return;
        }

        int spotRadius = Math.Clamp(cfg.SpotlightRadius, 40, 300);
        int spotDim = Math.Clamp(cfg.SpotlightDimOpacity, 15, 90);
        uint spotBorder = ParseRgb(cfg.SpotlightBorderHex, 0xFFFFFFu);
        uint crossRgb = ParseRgb(cfg.CrosshairsColorHex, 0xFF4D4Fu);
        int crossOpacity = Math.Clamp(cfg.CrosshairsOpacity, 15, 100);
        int crossThick = Math.Clamp(cfg.CrosshairsThickness, 1, 10);
        int crossGap = Math.Clamp(cfg.CrosshairsCenterRadius, 0, 60);

        // Skip expensive full-desktop redraw when nothing animated or moved
        bool isStatic = (!spotVisible || (!_spotlightFadingOut && spotlightProgress >= 0.999f)) && ripples.Count == 0;
        var staticKey = (cx, cy, spotVisible, spotRadius, spotDim, spotBorder, _crosshairsActive, crossRgb, crossOpacity, crossThick, crossGap);
        if (isStatic && _hasLastStaticFrame && _lastStaticKey == staticKey)
        {
            return;
        }

        var frame = new MouseOverlayWindow.RenderFrame(
            CursorScreenX: cx,
            CursorScreenY: cy,
            SpotlightVisible: spotVisible,
            SpotlightProgress: spotlightProgress,
            SpotlightRadius: spotRadius,
            SpotlightDimOpacityPercent: spotDim,
            SpotlightBorderRgb: spotBorder,
            CrosshairsVisible: _crosshairsActive,
            CrosshairsRgb: crossRgb,
            CrosshairsOpacityPercent: crossOpacity,
            CrosshairsThickness: crossThick,
            CrosshairsCenterRadius: crossGap,
            Ripples: ripples);

        _overlay.Render(in frame);
        _hasLastStaticFrame = isStatic;
        if (isStatic) _lastStaticKey = staticKey;
    }

    private static void GetCursorScreenPos(out int x, out int y)
    {
        if (Win32Interop.GetPhysicalCursorPos(out var pt) || Win32Interop.GetCursorPos(out pt))
        {
            x = pt.X;
            y = pt.Y;
            return;
        }
        x = y = 0;
    }

    private static uint ParseRgb(string? hex, uint fallback)
    {
        if (!string.IsNullOrWhiteSpace(hex) && ColorConverterService.TryParseHex(hex, out byte r, out byte g, out byte b))
        {
            return ((uint)r << 16) | ((uint)g << 8) | b;
        }
        return fallback;
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        _renderTimer.Stop();
        StopHooks();
        _overlay.Dispose();
    }
}
