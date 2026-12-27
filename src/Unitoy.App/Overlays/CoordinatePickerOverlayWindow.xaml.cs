using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Input;
using Unitoy.App.Services;
using Windows.Graphics;
using Windows.System;

namespace Unitoy.App.Overlays;

public sealed partial class CoordinatePickerOverlayWindow : Window
{
    private readonly Action<int, int> _onPicked;
    private readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromMilliseconds(33) };
    private int _x;
    private int _y;

    public CoordinatePickerOverlayWindow(Action<int, int> onPicked)
    {
        InitializeComponent();
        _onPicked = onPicked;

        ExtendsContentIntoTitleBar = true;
        AppWindow.Resize(new SizeInt32(340, 74));
        if (AppWindow.Presenter is OverlappedPresenter p)
        {
            p.IsAlwaysOnTop = true;
            p.IsMinimizable = false;
            p.IsMaximizable = false;
            p.IsResizable = false;
            p.SetBorderAndTitleBar(true, false);
        }

        _timer.Tick += (_, _) =>
        {
            if (!Unitoy.Core.Native.Win32Interop.GetCursorPos(out var pt)) return;
            _x = pt.X;
            _y = pt.Y;
            CoordText.Text = $"X: {_x}, Y: {_y}";
            AppWindow.Move(new PointInt32(_x + 22, _y + 22));
        };

        Closed += (_, _) => _timer.Stop();
    }

    public void StartPicking()
    {
        CoordRoot.RequestedTheme = ThemeHelper.ResolveElementTheme(App.Services.Settings.Current.ThemeMode);
        CoordHintText.Text = App.Services.Localization["CoordPicker.OverlayHint"];
        CaptureBtn.Content = App.Services.Localization["Common.Pick"];
        Activate();
        _timer.Start();
    }

    private void Commit()
    {
        _timer.Stop();
        Close();
        _onPicked(_x, _y);
    }

    private void CaptureBtn_Click(object sender, RoutedEventArgs e) => Commit();

    private void CoordRoot_KeyDown(object sender, KeyRoutedEventArgs e)
    {
        if (e.Key is VirtualKey.Space or VirtualKey.Enter)
        {
            Commit();
            e.Handled = true;
        }
        else if (e.Key == VirtualKey.Escape)
        {
            _timer.Stop();
            Close();
            e.Handled = true;
        }
    }
}
