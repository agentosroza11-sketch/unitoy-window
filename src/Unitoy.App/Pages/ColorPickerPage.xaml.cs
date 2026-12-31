using Microsoft.UI;
using Microsoft.UI.Text;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Unitoy.App.Services;
using Unitoy.Core.Models;
using Unitoy.Core.Services;
using Windows.ApplicationModel.DataTransfer;
using Windows.UI;

namespace Unitoy.App.Pages;

public sealed partial class ColorPickerPage : Page
{
    private ColorFormatInfo _current = ColorConverterService.FromRgb(245, 184, 65);

    public ColorPickerPage()
    {
        InitializeComponent();
        Loaded += (_, _) =>
        {
            var first = App.Services.Settings.Current.ColorPicker.RecentColors.FirstOrDefault();
            if (first is not null && ColorConverterService.TryParseHex(first, out var r, out var g, out var b))
            {
                _current = ColorConverterService.FromRgb(r, g, b);
            }
            Render();
            App.Services.Localization.LanguageChanged -= OnLanguageChanged;
            App.Services.Localization.LanguageChanged += OnLanguageChanged;
            App.Services.Settings.SettingsChanged -= OnSettingsChanged;
            App.Services.Settings.SettingsChanged += OnSettingsChanged;
        };
        Unloaded += (_, _) =>
        {
            App.Services.Localization.LanguageChanged -= OnLanguageChanged;
            App.Services.Settings.SettingsChanged -= OnSettingsChanged;
        };
    }

    private void OnLanguageChanged(AppLanguage _) => DispatcherQueue.TryEnqueue(Render);
    private void OnSettingsChanged(AppSettings _) => DispatcherQueue.TryEnqueue(Render);

    public void ShowPickedColor(ColorFormatInfo info)
    {
        _current = info;
        Render();
    }

    private void Render()
    {
        var loc = App.Services.Localization;
        var activeHotkey = App.Services.Settings.Current.ColorPicker.Hotkey;
        PageTitle.Text = loc["Nav.ColorPicker"];
        PageDesc.Text = loc["Tool.ColorPicker.Desc"];
        ActionsSectionTitle.Text = loc["ColorPicker.ActionsSection"];
        ShadesSectionTitle.Text = loc["ColorPicker.ShadesSection"];
        FormatsSectionTitle.Text = loc["ColorPicker.FormatsSection"];
        PickNowBtn.Content = ReplaceParentheticalHotkey(loc["ColorPicker.PickNow"], activeHotkey);
        ActionCol1.Header = loc["Common.GlobalHotkey"];
        ActionCol1.Hotkey = activeHotkey;
        CurrentColorLabel.Text = $"{loc["ColorPicker.CurrentColor"]}: {_current.Hex}";
        RecentColorsLabel.Text = loc["ColorPicker.RecentColors"];

        ActiveSwatch.Background = new SolidColorBrush(Color.FromArgb(255, _current.R, _current.G, _current.B));

        ShadesPanel.Children.Clear();
        foreach (var shade in ColorConverterService.GenerateShades(_current.R, _current.G, _current.B))
        {
            var btn = new Button
            {
                Width = 36,
                Height = 30,
                Padding = new Thickness(2),
                CornerRadius = new CornerRadius(6),
                Background = new SolidColorBrush(Colors.Transparent),
                Content = new Border
                {
                    CornerRadius = new CornerRadius(4),
                    HorizontalAlignment = HorizontalAlignment.Stretch,
                    VerticalAlignment = VerticalAlignment.Stretch,
                    Background = ThemeHelper.BrushFromHex(shade, Colors.Gray)
                }
            };
            ToolTipService.SetToolTip(btn, shade);
            AutomationProperties.SetName(btn, shade);
            btn.Click += (_, _) =>
            {
                if (ColorConverterService.TryParseHex(shade, out var sr, out var sg, out var sb))
                {
                    _current = ColorConverterService.FromRgb(sr, sg, sb);
                    CopyText(shade);
                    Render();
                }
            };
            ShadesPanel.Children.Add(btn);
        }

        FormatsPanel.Children.Clear();
        AddFormatRow("HEX", _current.Hex);
        AddFormatRow("RGB", _current.Rgb);
        AddFormatRow("HSL", _current.Hsl);
        AddFormatRow("HSV", _current.Hsv);
        AddFormatRow("CMYK", _current.Cmyk);

        RecentColorsPanel.Children.Clear();
        foreach (var hex in App.Services.Settings.Current.ColorPicker.RecentColors.Take(12))
        {
            var swatchBtn = new Button
            {
                Width = 38,
                Height = 38,
                Padding = new Thickness(2),
                CornerRadius = new CornerRadius(8),
                Background = new SolidColorBrush(Colors.Transparent),
                Content = new Border
                {
                    CornerRadius = new CornerRadius(6),
                    HorizontalAlignment = HorizontalAlignment.Stretch,
                    VerticalAlignment = VerticalAlignment.Stretch,
                    Background = ThemeHelper.BrushFromHex(hex, Colors.Gray)
                }
            };
            ToolTipService.SetToolTip(swatchBtn, hex);
            AutomationProperties.SetName(swatchBtn, hex);
            swatchBtn.Click += (_, _) =>
            {
                if (ColorConverterService.TryParseHex(hex, out var r, out var g, out var b))
                {
                    _current = ColorConverterService.FromRgb(r, g, b);
                    Render();
                }
            };
            RecentColorsPanel.Children.Add(swatchBtn);
        }
    }

    private void AddFormatRow(string label, string value)
    {
        var grid = new Grid { ColumnSpacing = 12 };
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(60) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        grid.Children.Add(new TextBlock
        {
            Text = label,
            Style = (Style)Application.Current.Resources["AppFieldLabelStyle"],
            FontWeight = FontWeights.SemiBold,
            VerticalAlignment = VerticalAlignment.Center
        });

        var valBox = new TextBlock
        {
            Text = value,
            Style = (Style)Application.Current.Resources["AppMonoStyle"],
            VerticalAlignment = VerticalAlignment.Center,
            IsTextSelectionEnabled = true
        };
        Grid.SetColumn(valBox, 1);
        grid.Children.Add(valBox);

        var copyBtn = new Button
        {
            Content = App.Services.Localization["Common.Copy"],
            Padding = new Thickness(10, 4, 10, 4),
            CornerRadius = new CornerRadius(6)
        };
        AutomationProperties.SetName(copyBtn, $"{App.Services.Localization["Common.Copy"]} {label}");
        copyBtn.Click += (_, _) => CopyText(value);
        Grid.SetColumn(copyBtn, 2);
        grid.Children.Add(copyBtn);

        FormatsPanel.Children.Add(grid);
    }

    private void CopyText(string text)
    {
        try
        {
            var pkg = new DataPackage();
            pkg.SetText(text);
            Clipboard.SetContent(pkg);
            Clipboard.Flush();
            CopyInfoBar.Title = $"{App.Services.Localization["ColorPicker.Copied"]} ({text})";
            CopyInfoBar.IsOpen = true;
        }
        catch
        {
            // Ignore transient clipboard lock
        }
    }

    private static string ReplaceParentheticalHotkey(string text, string hotkey)
    {
        if (string.IsNullOrWhiteSpace(hotkey)) return text;
        int open = text.LastIndexOf('(');
        int close = text.LastIndexOf(')');
        return open >= 0 && close > open ? $"{text[..open]}({hotkey}){text[(close + 1)..]}" : text;
    }

    private void PickNowBtn_Click(object sender, RoutedEventArgs e)
        => App.Services.TriggerColorPicker();

    private void HotkeyPicker_Changed(string hotkey)
    {
        App.Services.Settings.Current.ColorPicker.Hotkey = hotkey;
        App.Services.Settings.Save();
        App.Services.NotifyHotkeysChanged();
    }
}
