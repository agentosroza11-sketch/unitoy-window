using System.Runtime.InteropServices;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Unitoy.App.Services;
using Unitoy.Core.Models;
using Unitoy.Core.Services;
using Windows.Graphics;
using Windows.System;
using Windows.UI;
using WinRT.Interop;

namespace Unitoy.App.Overlays;

public sealed partial class ColorPickerOverlayWindow : Window
{
    private const int GridSize = 5;
    private const int WH_MOUSE_LL = 14;
    private const int WM_LBUTTONDOWN = 0x0201;
    private const int WM_LBUTTONUP = 0x0202;
    private const int WM_RBUTTONDOWN = 0x0204;
    private const int WM_RBUTTONUP = 0x0205;

    private delegate nint HookProc(int nCode, nint wParam, nint lParam);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern nint SetWindowsHookExW(int idHook, HookProc lpfn, nint hMod, uint dwThreadId);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool UnhookWindowsHookEx(nint hhk);

    [DllImport("user32.dll")]
    private static extern nint CallNextHookEx(nint hhk, int nCode, nint wParam, nint lParam);

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
    private static extern nint GetModuleHandleW(string? lpModuleName);

    private readonly Action<ColorFormatInfo> _onPicked;
    private readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromMilliseconds(20) };
    private readonly SolidColorBrush[,] _loupeBrushes = new SolidColorBrush[GridSize, GridSize];
    private readonly SolidColorBrush _swatchBrush = new(Color.FromArgb(255, 245, 184, 65));
    private readonly HookProc _mouseHookProc;
    private nint _mouseHook;
    private ColorFormatInfo _lastColor = ColorConverterService.FromRgb(245, 184, 65);
    private int _lastCursorX = int.MinValue;
    private int _lastCursorY = int.MinValue;
    private bool _wasLeftDown;
    private bool _wasRightDown;
    private bool _swallowNextLeftUp;
    private bool _swallowNextRightUp;
    private bool _closed;
    private long _startedTick;

    public ColorPickerOverlayWindow(Action<ColorFormatInfo> onPicked)
    {
        InitializeComponent();
        _onPicked = onPicked;
        _mouseHookProc = MouseHookCallback;

        ExtendsContentIntoTitleBar = true;
        AppWindow.Resize(new SizeInt32(340, 88));
        if (AppWindow.Presenter is OverlappedPresenter p)
        {
            p.IsAlwaysOnTop = true;
            p.IsMinimizable = false;
            p.IsMaximizable = false;
            p.IsResizable = false;
            p.SetBorderAndTitleBar(true, false);
        }

        ColorSwatch.Background = _swatchBrush;
        BuildLoupeGrid();
        _timer.Tick += Timer_Tick;
        Closed += (_, _) =>
        {
            _closed = true;
            _timer.Stop();
            UninstallMouseHook();
        };
    }

    private void UninstallMouseHook()
    {
        if (_mouseHook != 0)
        {
            UnhookWindowsHookEx(_mouseHook);
            _mouseHook = 0;
        }
    }

    private nint MouseHookCallback(int nCode, nint wParam, nint lParam)
    {
        if (nCode >= 0 && !_closed)
        {
            int msg = (int)wParam;
            bool ready = Environment.TickCount64 - _startedTick > 180;

            if (msg == WM_LBUTTONDOWN && ready)
            {
                _swallowNextLeftUp = true;
                DispatcherQueue.TryEnqueue(() =>
                {
                    UpdateLoupeAtCursor(force: true);
                    CommitAndClose();
                });
                return 1; // consume pick click so underlying app is not clicked
            }
            if (msg == WM_LBUTTONUP && _swallowNextLeftUp)
            {
                _swallowNextLeftUp = false;
                return 1;
            }
            if (msg == WM_RBUTTONDOWN && ready)
            {
                _swallowNextRightUp = true;
                DispatcherQueue.TryEnqueue(CancelAndClose);
                return 1; // consume cancel click so context menu doesn't open
            }
            if (msg == WM_RBUTTONUP && _swallowNextRightUp)
            {
                _swallowNextRightUp = false;
                return 1;
            }
        }

        return CallNextHookEx(_mouseHook, nCode, wParam, lParam);
    }

    private void BuildLoupeGrid()
    {
        for (int i = 0; i < GridSize; i++)
        {
            LoupeGrid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            LoupeGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        }

        int center = GridSize / 2;
        for (int r = 0; r < GridSize; r++)
        {
            for (int c = 0; c < GridSize; c++)
            {
                bool isCenter = r == center && c == center;
                var brush = new SolidColorBrush(Color.FromArgb(255, 32, 32, 32));
                var cell = new Border
                {
                    Background = brush,
                    BorderBrush = isCenter
                        ? new SolidColorBrush(Color.FromArgb(255, 255, 255, 255))
                        : new SolidColorBrush(Color.FromArgb(40, 0, 0, 0)),
                    BorderThickness = new Thickness(isCenter ? 1.5 : 0.5)
                };
                Grid.SetRow(cell, r);
                Grid.SetColumn(cell, c);
                LoupeGrid.Children.Add(cell);
                _loupeBrushes[r, c] = brush;
            }
        }
    }

    public void StartPicking()
    {
        if (_closed) return;
        PickerRoot.RequestedTheme = ThemeHelper.ResolveElementTheme(App.Services.Settings.Current.ThemeMode);
        OverlayHintText.Text = App.Services.Localization["ColorPicker.OverlayHint"];
        _wasLeftDown = Unitoy.Core.Native.Win32Interop.IsKeyDown(Unitoy.Core.Native.Win32Interop.VK_LBUTTON);
        _wasRightDown = Unitoy.Core.Native.Win32Interop.IsKeyDown(Unitoy.Core.Native.Win32Interop.VK_RBUTTON);
        _startedTick = Environment.TickCount64;
        _lastCursorX = int.MinValue;
        _lastCursorY = int.MinValue;
        if (_mouseHook == 0)
        {
            _mouseHook = SetWindowsHookExW(WH_MOUSE_LL, _mouseHookProc, GetModuleHandleW(null), 0);
        }
        UpdateLoupeAtCursor(force: true);
        Activate();
        _timer.Start();
    }

    private void Timer_Tick(object? sender, object e)
    {
        if (_closed) return;

        // Allow 180ms grace period after opening so the button click that launched picker doesn't immediately commit
        bool ready = Environment.TickCount64 - _startedTick > 180;

        bool escDown = Unitoy.Core.Native.Win32Interop.IsKeyDown(Unitoy.Core.Native.Win32Interop.VK_ESCAPE);
        if (ready && escDown)
        {
            CancelAndClose();
            return;
        }

        // Fallback polling only if WH_MOUSE_LL failed to install
        if (_mouseHook == 0)
        {
            bool rightDown = Unitoy.Core.Native.Win32Interop.IsKeyDown(Unitoy.Core.Native.Win32Interop.VK_RBUTTON);
            bool leftDown = Unitoy.Core.Native.Win32Interop.IsKeyDown(Unitoy.Core.Native.Win32Interop.VK_LBUTTON);
            if (ready && rightDown && !_wasRightDown)
            {
                CancelAndClose();
                return;
            }
            if (ready && leftDown && !_wasLeftDown)
            {
                UpdateLoupeAtCursor(force: true);
                CommitAndClose();
                return;
            }
            _wasLeftDown = leftDown;
            _wasRightDown = rightDown;
        }

        UpdateLoupeAtCursor(force: false);
    }

    private void UpdateLoupeAtCursor(bool force)
    {
        if (!Unitoy.Core.Native.Win32Interop.GetCursorPos(out var pt)) return;
        if (!force && pt.X == _lastCursorX && pt.Y == _lastCursorY) return;
        _lastCursorX = pt.X;
        _lastCursorY = pt.Y;

        int half = GridSize / 2;
        // Single fast BitBlt call for the entire 5x5 loupe (< 0.5 ms)
        var bgra = Unitoy.Core.Native.Win32Interop.CaptureScreenRegionBgra(pt.X - half, pt.Y - half, GridSize, GridSize);

        for (int row = 0; row < GridSize; row++)
        {
            for (int col = 0; col < GridSize; col++)
            {
                int idx = (row * GridSize + col) * 4;
                byte pb = bgra[idx];
                byte pg = bgra[idx + 1];
                byte pr = bgra[idx + 2];
                _loupeBrushes[row, col].Color = Color.FromArgb(255, pr, pg, pb);

                if (row == half && col == half)
                {
                    _lastColor = ColorConverterService.FromRgb(pr, pg, pb);
                }
            }
        }

        _swatchBrush.Color = Color.FromArgb(255, _lastColor.R, _lastColor.G, _lastColor.B);
        HexText.Text = _lastColor.Hex;
        RgbText.Text = _lastColor.Rgb;

        nint hwnd = WindowNative.GetWindowHandle(this);
        uint dpi = Unitoy.Core.Native.Win32Interop.GetDpiForWindow(hwnd);
        double scale = dpi >= 96 ? dpi / 96.0 : 1.0;
        int physW = (int)Math.Round(340 * scale);
        int physH = (int)Math.Round(88 * scale);
        int offset = (int)Math.Round(24 * scale);

        int x = pt.X + offset;
        int y = pt.Y + offset;

        var display = DisplayArea.GetFromPoint(new PointInt32(pt.X, pt.Y), DisplayAreaFallback.Primary);
        if (display is not null)
        {
            var area = display.WorkArea;
            if (x + physW > area.X + area.Width) x = pt.X - offset - physW;
            if (y + physH > area.Y + area.Height) y = pt.Y - offset - physH;
            x = Math.Clamp(x, area.X, Math.Max(area.X, area.X + area.Width - physW));
            y = Math.Clamp(y, area.Y, Math.Max(area.Y, area.Y + area.Height - physH));
        }

        AppWindow.MoveAndResize(new RectInt32(x, y, physW, physH));
    }

    private void CommitAndClose()
    {
        if (_closed) return;
        _closed = true;
        _timer.Stop();
        UninstallMouseHook();
        var picked = _lastColor;
        Close();
        _onPicked(picked);
    }

    private void CancelAndClose()
    {
        if (_closed) return;
        _closed = true;
        _timer.Stop();
        UninstallMouseHook();
        Close();
    }

    private void PickerRoot_KeyDown(object sender, KeyRoutedEventArgs e)
    {
        if (e.Key is VirtualKey.Space or VirtualKey.Enter)
        {
            CommitAndClose();
            e.Handled = true;
        }
        else if (e.Key == VirtualKey.Escape)
        {
            CancelAndClose();
            e.Handled = true;
        }
    }
}
