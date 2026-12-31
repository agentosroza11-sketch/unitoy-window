using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Input;
using Unitoy.App.Services;
using Windows.Graphics;
using Windows.System;
using WinRT.Interop;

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

            nint hwnd = WindowNative.GetWindowHandle(this);
            uint dpi = Unitoy.Core.Native.Win32Interop.GetDpiForWindow(hwnd);
            double scale = dpi >= 96 ? dpi / 96.0 : 1.0;
            int physW = (int)Math.Round(340 * scale);
            int physH = (int)Math.Round(74 * scale);
            int offset = (int)Math.Round(22 * scale);

            int x = _x + offset;
            int y = _y + offset;
            var display = DisplayArea.GetFromPoint(new PointInt32(_x, _y), DisplayAreaFallback.Primary);
            if (display is not null)
            {
                var area = display.WorkArea;
                if (x + physW > area.X + area.Width) x = _x - offset - physW;
                if (y + physH > area.Y + area.Height) y = _y - offset - physH;
                x = Math.Clamp(x, area.X, Math.Max(area.X, area.X + area.Width - physW));
                y = Math.Clamp(y, area.Y, Math.Max(area.Y, area.Y + area.Height - physH));
            }
            AppWindow.MoveAndResize(new RectInt32(x, y, physW, physH));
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
