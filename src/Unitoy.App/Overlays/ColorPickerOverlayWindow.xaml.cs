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

namespace Unitoy.App.Overlays;

public sealed partial class ColorPickerOverlayWindow : Window
{
    private const int GridSize = 5;
    private readonly Action<ColorFormatInfo> _onPicked;
    private readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromMilliseconds(20) };
    private readonly Border[,] _loupeCells = new Border[GridSize, GridSize];
    private readonly SolidColorBrush[,] _loupeBrushes = new SolidColorBrush[GridSize, GridSize];
    private readonly SolidColorBrush _swatchBrush = new(Color.FromArgb(255, 245, 184, 65));
    private ColorFormatInfo _lastColor = ColorConverterService.FromRgb(245, 184, 65);
    private bool _wasLeftDown;
    private bool _wasRightDown;
    private bool _closed;
    private long _startedTick;

    public ColorPickerOverlayWindow(Action<ColorFormatInfo> onPicked)
    {
        InitializeComponent();
        _onPicked = onPicked;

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
        };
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
                _loupeCells[r, c] = cell;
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
        UpdateLoupeAtCursor();
        Activate();
        _timer.Start();
    }

    private void Timer_Tick(object? sender, object e)
    {
        if (_closed) return;

        // Allow 180ms grace period after opening so the button click that launched picker doesn't immediately commit
        bool ready = Environment.TickCount64 - _startedTick > 180;

        bool escDown = Unitoy.Core.Native.Win32Interop.IsKeyDown(Unitoy.Core.Native.Win32Interop.VK_ESCAPE);
        bool rightDown = Unitoy.Core.Native.Win32Interop.IsKeyDown(Unitoy.Core.Native.Win32Interop.VK_RBUTTON);
        bool leftDown = Unitoy.Core.Native.Win32Interop.IsKeyDown(Unitoy.Core.Native.Win32Interop.VK_LBUTTON);

        if (ready && (escDown || (rightDown && !_wasRightDown)))
        {
            CancelAndClose();
            return;
        }

        if (ready && leftDown && !_wasLeftDown)
        {
            UpdateLoupeAtCursor();
            CommitAndClose();
            return;
        }

        _wasLeftDown = leftDown;
        _wasRightDown = rightDown;

        UpdateLoupeAtCursor();
    }

    private void UpdateLoupeAtCursor()
    {
        if (!Unitoy.Core.Native.Win32Interop.GetCursorPos(out var pt)) return;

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

        AppWindow.Move(new PointInt32(pt.X + 24, pt.Y + 24));
    }

    private void CommitAndClose()
    {
        if (_closed) return;
        _closed = true;
        _timer.Stop();
        var picked = _lastColor;
        Close();
        _onPicked(picked);
    }

    private void CancelAndClose()
    {
        if (_closed) return;
        _closed = true;
        _timer.Stop();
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
