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

namespace Unitoy.App.Overlays;

public sealed partial class WindowSnapOverlayWindow : Window
{
    private const int WinWidth = 580;
    private const int WinHeight = 360;

    private sealed record TileSpec(
        WindowSnapPreset Preset,
        string LabelKey,
        string KeyHint,
        int Row,
        int Col,
        double LeftPct,
        double TopPct,
        double WidthPct,
        double HeightPct);

    private static readonly TileSpec[] Specs =
    {
        new(WindowSnapPreset.LeftHalf,           "WindowSnap.LeftHalf",        "1", 0, 0, 0.00, 0.00, 0.50, 1.00),
        new(WindowSnapPreset.RightHalf,          "WindowSnap.RightHalf",       "2", 0, 1, 0.50, 0.00, 0.50, 1.00),
        new(WindowSnapPreset.TopHalf,            "WindowSnap.TopHalf",         "3", 0, 2, 0.00, 0.00, 1.00, 0.50),
        new(WindowSnapPreset.BottomHalf,         "WindowSnap.BottomHalf",      "4", 0, 3, 0.00, 0.50, 1.00, 0.50),
        new(WindowSnapPreset.Center,             "WindowSnap.Center",          "5", 0, 4, 0.14, 0.10, 0.72, 0.80),

        new(WindowSnapPreset.LeftThird,          "WindowSnap.LeftThird",       "6", 1, 0, 0.00, 0.00, 0.33, 1.00),
        new(WindowSnapPreset.CenterThird,        "WindowSnap.CenterThird",     "7", 1, 1, 0.33, 0.00, 0.34, 1.00),
        new(WindowSnapPreset.RightThird,         "WindowSnap.RightThird",      "8", 1, 2, 0.67, 0.00, 0.33, 1.00),
        new(WindowSnapPreset.LeftTwoThirds,      "WindowSnap.LeftTwoThirds",   "9", 1, 3, 0.00, 0.00, 0.67, 1.00),
        new(WindowSnapPreset.RightTwoThirds,     "WindowSnap.RightTwoThirds",  "0", 1, 4, 0.33, 0.00, 0.67, 1.00),

        new(WindowSnapPreset.TopLeftQuarter,     "WindowSnap.TopLeft",         "",  2, 0, 0.00, 0.00, 0.50, 0.50),
        new(WindowSnapPreset.TopRightQuarter,    "WindowSnap.TopRight",        "",  2, 1, 0.50, 0.00, 0.50, 0.50),
        new(WindowSnapPreset.BottomLeftQuarter,  "WindowSnap.BottomLeft",      "",  2, 2, 0.00, 0.50, 0.50, 0.50),
        new(WindowSnapPreset.BottomRightQuarter, "WindowSnap.BottomRight",     "",  2, 3, 0.50, 0.50, 0.50, 0.50),
        new(WindowSnapPreset.Maximize,           "WindowSnap.Maximize",        "M", 2, 4, 0.00, 0.00, 1.00, 1.00),
    };

    private nint _targetHwnd;

    public WindowSnapOverlayWindow()
    {
        InitializeComponent();
        ExtendsContentIntoTitleBar = true;
        AppWindow.Resize(new SizeInt32(WinWidth, WinHeight));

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
        _targetHwnd = targetHwnd != 0 ? targetHwnd : Win32Interop.GetForegroundWindow();
        OverlayRoot.RequestedTheme = ThemeHelper.ResolveElementTheme(App.Services.Settings.Current.ThemeMode);

        var loc = App.Services.Localization;
        TitleText.Text = loc["Nav.WindowSnap"];
        HintText.Text = loc["WindowSnap.OverlayHint"];
        AutomationProperties.SetName(CloseBtn, loc["Settings.Close"]);

        BuildTiles();
        CenterOnScreen();
        AppWindow.Show();
        Activate();
    }

    private void CenterOnScreen()
    {
        var display = DisplayArea.GetFromWindowId(AppWindow.Id, DisplayAreaFallback.Primary);
        if (display is null) return;
        var area = display.WorkArea;
        int x = area.X + (area.Width - WinWidth) / 2;
        int y = area.Y + (area.Height - WinHeight) / 3;
        AppWindow.Move(new PointInt32(x, y));
    }

    private void BuildTiles()
    {
        var loc = App.Services.Localization;
        TilesGrid.Children.Clear();
        TilesGrid.RowDefinitions.Clear();
        TilesGrid.ColumnDefinitions.Clear();

        for (int r = 0; r < 3; r++)
            TilesGrid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        for (int c = 0; c < 5; c++)
            TilesGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

        var accentBrush = (Brush)Application.Current.Resources["AccentFillColorDefaultBrush"];
        var wellBrush = (Brush)Application.Current.Resources["LayerFillColorDefaultBrush"];
        var strokeBrush = (Brush)Application.Current.Resources["CardStrokeColorDefaultBrush"];

        foreach (var spec in Specs)
        {
            var previewCanvas = new Canvas { Width = 68, Height = 40 };
            var screenFrame = new Border
            {
                Width = 68,
                Height = 40,
                CornerRadius = new CornerRadius(4),
                Background = wellBrush,
                BorderBrush = strokeBrush,
                BorderThickness = new Thickness(1)
            };
            previewCanvas.Children.Add(screenFrame);

            const double pad = 3;
            double innerW = 68 - pad * 2;
            double innerH = 40 - pad * 2;
            var activeZone = new Border
            {
                Width = Math.Max(6, innerW * spec.WidthPct - 1),
                Height = Math.Max(6, innerH * spec.HeightPct - 1),
                CornerRadius = new CornerRadius(2.5),
                Background = accentBrush,
                Opacity = 0.85
            };
            Canvas.SetLeft(activeZone, pad + innerW * spec.LeftPct);
            Canvas.SetTop(activeZone, pad + innerH * spec.TopPct);
            previewCanvas.Children.Add(activeZone);

            var content = new StackPanel
            {
                Spacing = 5,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center
            };
            content.Children.Add(previewCanvas);

            string title = loc[spec.LabelKey];
            string label = string.IsNullOrEmpty(spec.KeyHint) ? title : $"[{spec.KeyHint}] {title}";
            content.Children.Add(new TextBlock
            {
                Text = label,
                FontSize = 10.5,
                TextAlignment = TextAlignment.Center,
                TextTrimming = TextTrimming.CharacterEllipsis
            });

            var btn = new Button
            {
                Content = content,
                HorizontalAlignment = HorizontalAlignment.Stretch,
                VerticalAlignment = VerticalAlignment.Stretch,
                Padding = new Thickness(6),
                CornerRadius = new CornerRadius(8)
            };
            var preset = spec.Preset;
            btn.Click += (_, _) => ApplyAndClose(preset);

            Grid.SetRow(btn, spec.Row);
            Grid.SetColumn(btn, spec.Col);
            TilesGrid.Children.Add(btn);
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
