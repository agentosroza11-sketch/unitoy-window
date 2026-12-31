using Microsoft.UI.Text;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Unitoy.App.Services;
using Unitoy.Core.Models;
using Unitoy.Core.Native;
using Unitoy.Core.Services;
using Windows.Graphics;
using Windows.System;
using WinRT.Interop;

namespace Unitoy.App.Overlays;

public sealed partial class WindowSnapOverlayWindow : Window
{
    private const int LogicalWidth = 640;
    private const int LogicalHeight = 368;

    private readonly record struct ZoneRect(double L, double T, double W, double H);

    private sealed record TileSpec(
        WindowSnapPreset Preset,
        string LabelKey,
        string KeyHint,
        int Row,
        int Col,
        ZoneRect Active,
        ZoneRect[] BackgroundSlots);

    private static readonly TileSpec[] Specs =
    {
        // Row 0: Halves & Center
        new(WindowSnapPreset.LeftHalf,   "WindowSnap.LeftHalf",   "1", 0, 0,
            new(0.00, 0.00, 0.50, 1.00), new[] { new ZoneRect(0.50, 0.00, 0.50, 1.00) }),
        new(WindowSnapPreset.RightHalf,  "WindowSnap.RightHalf",  "2", 0, 1,
            new(0.50, 0.00, 0.50, 1.00), new[] { new ZoneRect(0.00, 0.00, 0.50, 1.00) }),
        new(WindowSnapPreset.TopHalf,    "WindowSnap.TopHalf",    "3", 0, 2,
            new(0.00, 0.00, 1.00, 0.50), new[] { new ZoneRect(0.00, 0.50, 1.00, 0.50) }),
        new(WindowSnapPreset.BottomHalf, "WindowSnap.BottomHalf", "4", 0, 3,
            new(0.00, 0.50, 1.00, 0.50), new[] { new ZoneRect(0.00, 0.00, 1.00, 0.50) }),
        new(WindowSnapPreset.Center,     "WindowSnap.Center",     "5", 0, 4,
            new(0.14, 0.10, 0.72, 0.80), Array.Empty<ZoneRect>()),

        // Row 1: Thirds & Two-Thirds
        new(WindowSnapPreset.LeftThird,      "WindowSnap.LeftThird",      "6", 1, 0,
            new(0.00, 0.00, 0.333, 1.00), new[] { new ZoneRect(0.333, 0.00, 0.333, 1.00), new ZoneRect(0.666, 0.00, 0.334, 1.00) }),
        new(WindowSnapPreset.CenterThird,    "WindowSnap.CenterThird",    "7", 1, 1,
            new(0.333, 0.00, 0.334, 1.00), new[] { new ZoneRect(0.00, 0.00, 0.333, 1.00), new ZoneRect(0.667, 0.00, 0.333, 1.00) }),
        new(WindowSnapPreset.RightThird,     "WindowSnap.RightThird",     "8", 1, 2,
            new(0.667, 0.00, 0.333, 1.00), new[] { new ZoneRect(0.00, 0.00, 0.333, 1.00), new ZoneRect(0.333, 0.00, 0.334, 1.00) }),
        new(WindowSnapPreset.LeftTwoThirds,  "WindowSnap.LeftTwoThirds",  "9", 1, 3,
            new(0.00, 0.00, 0.667, 1.00), new[] { new ZoneRect(0.667, 0.00, 0.333, 1.00) }),
        new(WindowSnapPreset.RightTwoThirds, "WindowSnap.RightTwoThirds", "0", 1, 4,
            new(0.333, 0.00, 0.667, 1.00), new[] { new ZoneRect(0.00, 0.00, 0.333, 1.00) }),

        // Row 2: Quarters & Maximize
        new(WindowSnapPreset.TopLeftQuarter,     "WindowSnap.TopLeft",     "",  2, 0,
            new(0.00, 0.00, 0.50, 0.50), new[] { new ZoneRect(0.50, 0.00, 0.50, 0.50), new ZoneRect(0.00, 0.50, 0.50, 0.50), new ZoneRect(0.50, 0.50, 0.50, 0.50) }),
        new(WindowSnapPreset.TopRightQuarter,    "WindowSnap.TopRight",    "",  2, 1,
            new(0.50, 0.00, 0.50, 0.50), new[] { new ZoneRect(0.00, 0.00, 0.50, 0.50), new ZoneRect(0.00, 0.50, 0.50, 0.50), new ZoneRect(0.50, 0.50, 0.50, 0.50) }),
        new(WindowSnapPreset.BottomLeftQuarter,  "WindowSnap.BottomLeft",  "",  2, 2,
            new(0.00, 0.50, 0.50, 0.50), new[] { new ZoneRect(0.00, 0.00, 0.50, 0.50), new ZoneRect(0.50, 0.00, 0.50, 0.50), new ZoneRect(0.50, 0.50, 0.50, 0.50) }),
        new(WindowSnapPreset.BottomRightQuarter, "WindowSnap.BottomRight", "",  2, 3,
            new(0.50, 0.50, 0.50, 0.50), new[] { new ZoneRect(0.00, 0.00, 0.50, 0.50), new ZoneRect(0.50, 0.00, 0.50, 0.50), new ZoneRect(0.00, 0.50, 0.50, 0.50) }),
        new(WindowSnapPreset.Maximize,           "WindowSnap.Maximize",    "M", 2, 4,
            new(0.00, 0.00, 1.00, 1.00), Array.Empty<ZoneRect>()),
    };

    private nint _targetHwnd;
    private Button? _firstTileButton;

    public WindowSnapOverlayWindow()
    {
        InitializeComponent();
        ExtendsContentIntoTitleBar = true;

        if (AppWindow.Presenter is OverlappedPresenter p)
        {
            p.IsAlwaysOnTop = true;
            p.IsMinimizable = false;
            p.IsMaximizable = false;
            p.IsResizable = false;
            p.SetBorderAndTitleBar(true, false);
        }

        Activated += (_, e) =>
        {
            if (e.WindowActivationState == WindowActivationState.Deactivated)
            {
                AppWindow.Hide();
            }
        };
    }

    public void ShowForForegroundWindow(nint targetHwnd)
    {
        nint selfHwnd = WindowNative.GetWindowHandle(this);
        nint candidate = targetHwnd != 0 ? targetHwnd : Win32Interop.GetForegroundWindow();
        if (candidate != 0 && candidate != selfHwnd && WindowSnapService.IsSnappableWindow(candidate, selfHwnd))
        {
            _targetHwnd = candidate;
        }
        else
        {
            // Never reuse a stale handle to an unrelated window if current foreground isn't snappable
            _targetHwnd = 0;
        }
        OverlayRoot.RequestedTheme = ThemeHelper.ResolveElementTheme(App.Services.Settings.Current.ThemeMode);

        var loc = App.Services.Localization;
        TitleText.Text = loc["Nav.WindowSnap"];
        HintText.Text = loc["WindowSnap.OverlayHint"];
        AutomationProperties.SetName(CloseBtn, loc["Settings.Close"]);

        string targetTitle = Win32Interop.GetWindowTitle(_targetHwnd);
        TargetWindowText.Text = string.IsNullOrWhiteSpace(targetTitle)
            ? loc["Tool.WindowSnap.Desc"]
            : targetTitle;

        BuildTiles();
        ResizeAndCenterDpiAware();
        AppWindow.Show();
        Activate();
        Win32Interop.SetForegroundWindow(selfHwnd);
        _firstTileButton?.Focus(FocusState.Programmatic);
    }

    private void ResizeAndCenterDpiAware()
    {
        DisplayArea? display = null;
        if (_targetHwnd != 0)
        {
            try
            {
                var targetWinId = Microsoft.UI.Win32Interop.GetWindowIdFromWindow(_targetHwnd);
                display = DisplayArea.GetFromWindowId(targetWinId, DisplayAreaFallback.None);
            }
            catch { }
        }
        if (display is null && Win32Interop.GetCursorPos(out var pt))
        {
            display = DisplayArea.GetFromPoint(new PointInt32(pt.X, pt.Y), DisplayAreaFallback.Primary);
        }
        display ??= DisplayArea.GetFromWindowId(AppWindow.Id, DisplayAreaFallback.Primary);

        nint hwnd = WindowNative.GetWindowHandle(this);
        uint dpi = Win32Interop.GetDpiForWindow(_targetHwnd != 0 ? _targetHwnd : hwnd);
        if (dpi < 96) dpi = Win32Interop.GetDpiForWindow(hwnd);
        double scale = dpi >= 96 ? dpi / 96.0 : 1.0;

        int physW = (int)Math.Round(LogicalWidth * scale);
        int physH = (int)Math.Round(LogicalHeight * scale);

        if (display is not null)
        {
            var area = display.WorkArea;
            physW = Math.Min(physW, (int)(area.Width * 0.92));
            physH = Math.Min(physH, (int)(area.Height * 0.90));

            int x = area.X + (area.Width - physW) / 2;
            int y = area.Y + (area.Height - physH) / 3;
            AppWindow.MoveAndResize(new RectInt32(x, y, physW, physH));
        }
        else
        {
            AppWindow.Resize(new SizeInt32(physW, physH));
        }
    }

    private void BuildTiles()
    {
        var loc = App.Services.Localization;
        TilesGrid.Children.Clear();
        TilesGrid.RowDefinitions.Clear();
        TilesGrid.ColumnDefinitions.Clear();
        _firstTileButton = null;

        for (int r = 0; r < 3; r++)
            TilesGrid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        for (int c = 0; c < 5; c++)
            TilesGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

        var frameStyle = (Style)OverlayRoot.Resources["SnapMonitorFrameStyle"];
        var slotStyle = (Style)OverlayRoot.Resources["SnapInactiveSlotStyle"];
        var activeStyle = (Style)OverlayRoot.Resources["SnapActiveZoneStyle"];
        var keyPillStyle = (Style)OverlayRoot.Resources["SnapKeyPillStyle"];

        const double previewW = 92;
        const double previewH = 56;
        const double outerPad = 4;
        const double slotGap = 2.5;

        foreach (var spec in Specs)
        {
            var previewCanvas = new Canvas
            {
                Width = previewW,
                Height = previewH,
                HorizontalAlignment = HorizontalAlignment.Center
            };

            // Monitor bezel frame
            previewCanvas.Children.Add(new Border
            {
                Width = previewW,
                Height = previewH,
                Style = frameStyle
            });

            double innerW = previewW - outerPad * 2;
            double innerH = previewH - outerPad * 2;

            // Inactive background zone slots for clear visual proportions
            foreach (var slot in spec.BackgroundSlots)
            {
                double sx = outerPad + innerW * slot.L + (slot.L > 0 ? slotGap * 0.5 : 0);
                double sy = outerPad + innerH * slot.T + (slot.T > 0 ? slotGap * 0.5 : 0);
                double sw = innerW * slot.W - (slot.L > 0 ? slotGap * 0.5 : 0) - (slot.L + slot.W < 0.99 ? slotGap * 0.5 : 0);
                double sh = innerH * slot.H - (slot.T > 0 ? slotGap * 0.5 : 0) - (slot.T + slot.H < 0.99 ? slotGap * 0.5 : 0);

                var slotRect = new Border
                {
                    Width = Math.Max(4, sw),
                    Height = Math.Max(4, sh),
                    Style = slotStyle
                };
                Canvas.SetLeft(slotRect, sx);
                Canvas.SetTop(slotRect, sy);
                previewCanvas.Children.Add(slotRect);
            }

            // Active snap zone
            {
                var a = spec.Active;
                double ax = outerPad + innerW * a.L + (a.L > 0 && spec.BackgroundSlots.Length > 0 ? slotGap * 0.5 : 0);
                double ay = outerPad + innerH * a.T + (a.T > 0 && spec.BackgroundSlots.Length > 0 ? slotGap * 0.5 : 0);
                double aw = innerW * a.W - (a.L > 0 && spec.BackgroundSlots.Length > 0 ? slotGap * 0.5 : 0) - (a.L + a.W < 0.99 && spec.BackgroundSlots.Length > 0 ? slotGap * 0.5 : 0);
                double ah = innerH * a.H - (a.T > 0 && spec.BackgroundSlots.Length > 0 ? slotGap * 0.5 : 0) - (a.T + a.H < 0.99 && spec.BackgroundSlots.Length > 0 ? slotGap * 0.5 : 0);

                var activeZone = new Border
                {
                    Width = Math.Max(8, aw),
                    Height = Math.Max(8, ah),
                    Style = activeStyle
                };
                Canvas.SetLeft(activeZone, ax);
                Canvas.SetTop(activeZone, ay);
                previewCanvas.Children.Add(activeZone);
            }

            // Visual-only card (clean monitor wireframe + optional corner shortcut badge; name shown on hover tooltip)
            var topContainer = new Grid
            {
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center
            };
            topContainer.Children.Add(previewCanvas);

            if (!string.IsNullOrEmpty(spec.KeyHint))
            {
                var keyPill = new Border
                {
                    Style = keyPillStyle,
                    HorizontalAlignment = HorizontalAlignment.Right,
                    VerticalAlignment = VerticalAlignment.Top,
                    Margin = new Thickness(0, -5, -5, 0),
                    Child = new TextBlock
                    {
                        Text = spec.KeyHint,
                        FontSize = 10,
                        FontWeight = FontWeights.SemiBold,
                        Opacity = 0.85
                    }
                };
                topContainer.Children.Add(keyPill);
            }

            var btn = new Button
            {
                Content = topContainer,
                HorizontalAlignment = HorizontalAlignment.Stretch,
                VerticalAlignment = VerticalAlignment.Stretch,
                HorizontalContentAlignment = HorizontalAlignment.Center,
                VerticalContentAlignment = VerticalAlignment.Center,
                Padding = new Thickness(8),
                CornerRadius = new CornerRadius(10)
            };
            string tip = string.IsNullOrEmpty(spec.KeyHint) ? loc[spec.LabelKey] : $"{loc[spec.LabelKey]} ({spec.KeyHint})";
            ToolTipService.SetToolTip(btn, tip);
            AutomationProperties.SetName(btn, tip);

            var preset = spec.Preset;
            btn.Click += (_, _) => ApplyAndClose(preset);

            Grid.SetRow(btn, spec.Row);
            Grid.SetColumn(btn, spec.Col);
            TilesGrid.Children.Add(btn);
            _firstTileButton ??= btn;
        }
    }

    private void ApplyAndClose(WindowSnapPreset preset)
    {
        AppWindow.Hide();
        if (_targetHwnd != 0)
        {
            Win32Interop.SetForegroundWindow(_targetHwnd);
            WindowSnapService.SnapWindow(_targetHwnd, preset, App.Services.Settings.Current.WindowSnap);
        }
    }

    private void OverlayRoot_KeyDown(object sender, KeyRoutedEventArgs e)
    {
        if (e.Key == VirtualKey.Escape)
        {
            AppWindow.Hide();
            e.Handled = true;
            return;
        }

        WindowSnapPreset? chosen = e.Key switch
        {
            VirtualKey.Number1 or VirtualKey.NumberPad1 => WindowSnapPreset.LeftHalf,
            VirtualKey.Number2 or VirtualKey.NumberPad2 => WindowSnapPreset.RightHalf,
            VirtualKey.Number3 or VirtualKey.NumberPad3 => WindowSnapPreset.TopHalf,
            VirtualKey.Number4 or VirtualKey.NumberPad4 => WindowSnapPreset.BottomHalf,
            VirtualKey.Number5 or VirtualKey.NumberPad5 => WindowSnapPreset.Center,
            VirtualKey.Number6 or VirtualKey.NumberPad6 => WindowSnapPreset.LeftThird,
            VirtualKey.Number7 or VirtualKey.NumberPad7 => WindowSnapPreset.CenterThird,
            VirtualKey.Number8 or VirtualKey.NumberPad8 => WindowSnapPreset.RightThird,
            VirtualKey.Number9 or VirtualKey.NumberPad9 => WindowSnapPreset.LeftTwoThirds,
            VirtualKey.Number0 or VirtualKey.NumberPad0 => WindowSnapPreset.RightTwoThirds,
            VirtualKey.M => WindowSnapPreset.Maximize,
            _ => null
        };

        if (chosen.HasValue)
        {
            e.Handled = true;
            ApplyAndClose(chosen.Value);
        }
    }

    private void CloseBtn_Click(object sender, RoutedEventArgs e) => AppWindow.Hide();
}
