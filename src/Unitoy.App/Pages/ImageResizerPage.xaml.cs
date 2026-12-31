using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Unitoy.Core.Models;
using Unitoy.Core.Services;
using Windows.Graphics.Imaging;
using Windows.Storage;
using Windows.Storage.Pickers;
using WinRT.Interop;

namespace Unitoy.App.Pages;

public sealed partial class ImageResizerPage : Page
{
    private static readonly HashSet<string> AllowedExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ".png", ".jpg", ".jpeg", ".webp", ".bmp"
    };

    private readonly List<string> _queuedFiles = new();
    private readonly List<(CheckBox Box, ImageResizePreset Preset)> _multiSizeChecks = new();
    private bool _loading = true;

    public ImageResizerPage()
    {
        InitializeComponent();
        Loaded += (_, _) =>
        {
            LoadState();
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

    private void OnLanguageChanged(AppLanguage _) => DispatcherQueue.TryEnqueue(ApplyLabels);
    private void OnSettingsChanged(AppSettings _) => DispatcherQueue.TryEnqueue(ApplyLabels);

    public void AddFiles(IEnumerable<string> paths)
    {
        foreach (var path in paths)
        {
            if (File.Exists(path) &&
                AllowedExtensions.Contains(Path.GetExtension(path)) &&
                !_queuedFiles.Contains(path, StringComparer.OrdinalIgnoreCase))
            {
                _queuedFiles.Add(path);
            }
        }
        RenderFileList();
    }

    private void LoadState()
    {
        _loading = true;
        var cfg = App.Services.Settings.Current.ImageResizer;

        PresetCombo.Items.Clear();
        foreach (var p in DefaultImagePresets.All)
        {
            PresetCombo.Items.Add(new ComboBoxItem { Tag = p, Content = $"{p.Name} ({p.Width}×{p.Height})" });
        }
        PresetCombo.Items.Add(new ComboBoxItem { Tag = "Custom", Content = App.Services.Localization["ImageResizer.Custom"] });

        int pIdx = string.Equals(cfg.SelectedPresetName, "Custom", StringComparison.OrdinalIgnoreCase)
            ? PresetCombo.Items.Count - 1
            : DefaultImagePresets.All.ToList().FindIndex(p => p.Name == cfg.SelectedPresetName);
        PresetCombo.SelectedIndex = pIdx >= 0 ? pIdx : 1;

        ModeCombo.SelectedIndex = (int)cfg.ResizeMode;
        FormatCombo.SelectedIndex = (int)cfg.OutputFormat;
        WidthBox.Value = cfg.CustomWidth;
        HeightBox.Value = cfg.CustomHeight;
        QualitySlider.Value = cfg.JpegQuality;
        IgnoreOrientationCheck.IsChecked = cfg.IgnoreOrientation;
        ShrinkOnlyCheck.IsChecked = cfg.ShrinkOnly;

        BuildMultiSizeCheckboxes();
        ApplyLabels();
        RenderFileList();
        _loading = false;
    }

    private void BuildMultiSizeCheckboxes()
    {
        if (_multiSizeChecks.Count > 0) return;

        const int cols = 4;
        for (int c = 0; c < cols; c++)
        {
            MultiSizesGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        }

        int rows = (int)Math.Ceiling(DefaultImagePresets.All.Count / (double)cols);
        for (int r = 0; r < rows; r++)
        {
            MultiSizesGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        }

        for (int i = 0; i < DefaultImagePresets.All.Count; i++)
        {
            var preset = DefaultImagePresets.All[i];
            var cb = new CheckBox
            {
                Content = $"{preset.Width}×{preset.Height}",
                Tag = preset
            };
            ToolTipService.SetToolTip(cb, preset.Name);
            Grid.SetRow(cb, i / cols);
            Grid.SetColumn(cb, i % cols);
            MultiSizesGrid.Children.Add(cb);
            _multiSizeChecks.Add((cb, preset));
        }
    }

    private void ApplyLabels()
    {
        var loc = App.Services.Localization;
        PageTitle.Text = loc["Nav.ImageResizer"];
        PageDesc.Text = loc["Tool.ImageResizer.Desc"];
        OptionsSectionTitle.Text = loc["ImageResizer.OptionsSection"];
        QueueSectionTitle.Text = loc["ImageResizer.QueueSection"];
        DropHintText.Text = loc["ImageResizer.DropHint"];
        PresetLabel.Text = loc["ImageResizer.Preset"];
        ModeLabel.Text = loc["ImageResizer.Mode"];
        FormatLabel.Text = loc["ImageResizer.Format"];
        ModeFitItem.Content = loc["ImageResizer.Mode.Fit"];
        ModeFillItem.Content = loc["ImageResizer.Mode.Fill"];
        ModeStretchItem.Content = loc["ImageResizer.Mode.Stretch"];
        FormatSameItem.Content = loc["ImageResizer.Format.Same"];
        WidthLabel.Text = loc["ImageResizer.Width"];
        HeightLabel.Text = loc["ImageResizer.Height"];
        QualityLabel.Text = loc["ImageResizer.Quality"];
        IgnoreOrientationCheck.Content = loc["ImageResizer.IgnoreOrientation"];
        ShrinkOnlyCheck.Content = loc["ImageResizer.ShrinkOnly"];
        MultiSizesExpander.Header = loc["ImageResizer.MultiSizesHeader"];
        SelectIconsBtn.Content = loc["ImageResizer.SelectIcons"];
        ClearSizesBtn.Content = loc["ImageResizer.ClearSizes"];
        AddFilesBtn.Content = loc["ImageResizer.AddFiles"];
        AddFolderBtn.Content = loc["ImageResizer.AddFolder"];
        ClearFilesBtn.Content = loc["ImageResizer.ClearFiles"];
        ResizeNowBtn.Content = loc["ImageResizer.ResizeNow"];
        if (PresetCombo.Items.LastOrDefault() is ComboBoxItem customItem && Equals(customItem.Tag, "Custom"))
        {
            customItem.Content = loc["ImageResizer.Custom"];
        }
        RenderFileList();
    }

    private void RenderFileList()
    {
        var loc = App.Services.Localization;
        QueuedCountText.Text = $"{loc["ImageResizer.QueuedCount"]}: {_queuedFiles.Count}";
        FilesListPanel.Children.Clear();

        if (_queuedFiles.Count == 0)
        {
            FilesListPanel.Children.Add(new TextBlock
            {
                Text = loc["ImageResizer.Empty"],
                Opacity = 0.7
            });
            return;
        }

        foreach (var filePath in _queuedFiles)
        {
            var capturedPath = filePath;
            var row = new Grid { ColumnSpacing = 8 };
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            row.Children.Add(new TextBlock
            {
                Text = $"• {Path.GetFileName(capturedPath)}  ({capturedPath})",
                VerticalAlignment = VerticalAlignment.Center,
                TextTrimming = TextTrimming.CharacterEllipsis
            });

            var removeBtn = new Button
            {
                Content = "✕",
                Width = 26,
                Height = 26,
                Padding = new Thickness(0),
                CornerRadius = new CornerRadius(6),
                Background = new Microsoft.UI.Xaml.Media.SolidColorBrush(Microsoft.UI.Colors.Transparent),
                BorderThickness = new Thickness(0)
            };
            AutomationProperties.SetName(removeBtn, loc["Settings.Close"]);
            removeBtn.Click += (_, _) =>
            {
                _queuedFiles.Remove(capturedPath);
                RenderFileList();
            };
            Grid.SetColumn(removeBtn, 1);
            row.Children.Add(removeBtn);

            FilesListPanel.Children.Add(row);
        }
    }

    private void PresetCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_loading) return;
        if (PresetCombo.SelectedItem is ComboBoxItem item && item.Tag is ImageResizePreset preset)
        {
            _loading = true;
            WidthBox.Value = preset.Width;
            HeightBox.Value = preset.Height;
            _loading = false;
            App.Services.Settings.Current.ImageResizer.SelectedPresetName = preset.Name;
        }
        else
        {
            App.Services.Settings.Current.ImageResizer.SelectedPresetName = "Custom";
        }
        SettingsChanged(sender, e);
    }

    private void SettingsChanged(object sender, object e)
    {
        if (_loading) return;
        var cfg = App.Services.Settings.Current.ImageResizer;
        if (ModeCombo.SelectedIndex >= 0) cfg.ResizeMode = (ImageResizeMode)ModeCombo.SelectedIndex;
        if (FormatCombo.SelectedIndex >= 0) cfg.OutputFormat = (ImageOutputFormat)FormatCombo.SelectedIndex;
        cfg.CustomWidth = double.IsNaN(WidthBox.Value) ? 1920 : (int)WidthBox.Value;
        cfg.CustomHeight = double.IsNaN(HeightBox.Value) ? 1080 : (int)HeightBox.Value;
        cfg.JpegQuality = (int)QualitySlider.Value;
        cfg.IgnoreOrientation = IgnoreOrientationCheck.IsChecked ?? true;
        cfg.ShrinkOnly = ShrinkOnlyCheck.IsChecked ?? false;
        App.Services.Settings.Save();
    }

    private void SelectIconsBtn_Click(object sender, RoutedEventArgs e)
    {
        foreach (var (box, preset) in _multiSizeChecks)
        {
            box.IsChecked = preset.Width == preset.Height && preset.Width <= 512;
        }
    }

    private void ClearSizesBtn_Click(object sender, RoutedEventArgs e)
    {
        foreach (var (box, _) in _multiSizeChecks)
        {
            box.IsChecked = false;
        }
    }

    private async void AddFilesBtn_Click(object sender, RoutedEventArgs e)
    {
        if (App.MainWindowInstance is null) return;
        var picker = new FileOpenPicker();
        foreach (var ext in AllowedExtensions) picker.FileTypeFilter.Add(ext);
        InitializeWithWindow.Initialize(picker, WindowNative.GetWindowHandle(App.MainWindowInstance));

        var files = await picker.PickMultipleFilesAsync();
        if (files is not null)
        {
            AddFiles(files.Select(f => f.Path));
        }
    }

    private async void AddFolderBtn_Click(object sender, RoutedEventArgs e)
    {
        if (App.MainWindowInstance is null) return;
        var picker = new FolderPicker();
        picker.FileTypeFilter.Add("*");
        InitializeWithWindow.Initialize(picker, WindowNative.GetWindowHandle(App.MainWindowInstance));

        var folder = await picker.PickSingleFolderAsync();
        if (folder is not null && Directory.Exists(folder.Path))
        {
            var files = Directory.EnumerateFiles(folder.Path)
                .Where(f => AllowedExtensions.Contains(Path.GetExtension(f)));
            AddFiles(files);
        }
    }

    private void ClearFilesBtn_Click(object sender, RoutedEventArgs e)
    {
        _queuedFiles.Clear();
        RenderFileList();
    }

    private void FilesDropZone_DragOver(object sender, DragEventArgs e)
    {
        if (e.DataView.Contains(Windows.ApplicationModel.DataTransfer.StandardDataFormats.StorageItems))
        {
            e.AcceptedOperation = Windows.ApplicationModel.DataTransfer.DataPackageOperation.Copy;
        }
    }

    private async void FilesDropZone_Drop(object sender, DragEventArgs e)
    {
        if (!e.DataView.Contains(Windows.ApplicationModel.DataTransfer.StandardDataFormats.StorageItems)) return;
        var items = await e.DataView.GetStorageItemsAsync();
        var files = items.OfType<StorageFile>()
            .Where(f => AllowedExtensions.Contains(Path.GetExtension(f.Path)))
            .Select(f => f.Path);
        AddFiles(files);
    }

    private async void ResizeNowBtn_Click(object sender, RoutedEventArgs e)
    {
        if (_queuedFiles.Count == 0) return;

        ResizeNowBtn.IsEnabled = false;
        var cfg = App.Services.Settings.Current.ImageResizer;

        // Collect all checked multi-sizes; if none checked, use single configured WxH
        var targetSizes = _multiSizeChecks
            .Where(x => x.Box.IsChecked == true)
            .Select(x => (Label: $"{x.Preset.Width}x{x.Preset.Height}", Width: x.Preset.Width, Height: x.Preset.Height))
            .ToList();

        if (targetSizes.Count == 0)
        {
            targetSizes.Add((Label: $"{cfg.CustomWidth}x{cfg.CustomHeight}", Width: cfg.CustomWidth, Height: cfg.CustomHeight));
        }

        int totalJobs = _queuedFiles.Count * targetSizes.Count;
        int completed = 0;
        int ok = 0;

        BatchProgressBar.Maximum = totalJobs;
        BatchProgressBar.Value = 0;
        BatchProgressBar.Visibility = Visibility.Visible;

        foreach (var filePath in _queuedFiles.ToList())
        {
            foreach (var target in targetSizes)
            {
                try
                {
                    var inputFile = await StorageFile.GetFileFromPathAsync(filePath);
                    using var inputStream = await inputFile.OpenAsync(FileAccessMode.Read);
                    var decoder = await BitmapDecoder.CreateAsync(inputStream);

                    var (w, h) = ImageResizeMath.ComputeTargetSize(
                        (int)decoder.PixelWidth,
                        (int)decoder.PixelHeight,
                        target.Width,
                        target.Height,
                        cfg.ResizeMode,
                        cfg.IgnoreOrientation,
                        cfg.ShrinkOnly);

                    string ext = cfg.OutputFormat switch
                    {
                        ImageOutputFormat.Png => ".png",
                        ImageOutputFormat.Jpeg => ".jpg",
                        ImageOutputFormat.WebP => ".webp",
                        _ => Path.GetExtension(filePath)
                    };

                    Guid encoderId;
                    bool isJpeg = false;
                    switch (ext.ToLowerInvariant())
                    {
                        case ".jpg":
                        case ".jpeg":
                            encoderId = BitmapEncoder.JpegEncoderId;
                            isJpeg = true;
                            break;
                        case ".bmp":
                            encoderId = BitmapEncoder.BmpEncoderId;
                            break;
                        case ".webp":
                            var webpCodec = BitmapEncoder.GetEncoderInformationEnumerator()
                                .FirstOrDefault(c => c.FileExtensions.Any(fe => fe.Equals(".webp", StringComparison.OrdinalIgnoreCase)));
                            if (webpCodec is not null)
                            {
                                encoderId = webpCodec.CodecId;
                            }
                            else
                            {
                                // Windows WIC lacks a built-in WebP encoder; write a valid PNG instead of mislabeled bytes
                                encoderId = BitmapEncoder.PngEncoderId;
                                ext = ".png";
                            }
                            break;
                        default:
                            encoderId = BitmapEncoder.PngEncoderId;
                            break;
                    }

                    string dir = Path.GetDirectoryName(filePath)!;
                    string baseName = Path.GetFileNameWithoutExtension(filePath);
                    string outName = $"{baseName}_{target.Label}{ext}";
                    var folder = await StorageFolder.GetFolderFromPathAsync(dir);
                    var outFile = await folder.CreateFileAsync(outName, CreationCollisionOption.GenerateUniqueName);

                    using var outStream = await outFile.OpenAsync(FileAccessMode.ReadWrite);
                    var pixelData = await decoder.GetPixelDataAsync(
                        BitmapPixelFormat.Bgra8,
                        BitmapAlphaMode.Premultiplied,
                        new BitmapTransform
                        {
                            ScaledWidth = (uint)w,
                            ScaledHeight = (uint)h,
                            InterpolationMode = BitmapInterpolationMode.Fant
                        },
                        ExifOrientationMode.RespectExifOrientation,
                        ColorManagementMode.DoNotColorManage);

                    BitmapEncoder encoder;
                    if (isJpeg)
                    {
                        var props = new BitmapPropertySet
                        {
                            ["ImageQuality"] = new BitmapTypedValue(
                                Math.Clamp(cfg.JpegQuality, 10, 100) / 100.0f,
                                Windows.Foundation.PropertyType.Single)
                        };
                        encoder = await BitmapEncoder.CreateAsync(encoderId, outStream, props);
                    }
                    else
                    {
                        encoder = await BitmapEncoder.CreateAsync(encoderId, outStream);
                    }
                    encoder.SetPixelData(
                        BitmapPixelFormat.Bgra8,
                        BitmapAlphaMode.Premultiplied,
                        (uint)w,
                        (uint)h,
                        decoder.DpiX,
                        decoder.DpiY,
                        pixelData.DetachPixelData());
                    await encoder.FlushAsync();
                    ok++;
                }
                catch
                {
                    // Continue with remaining files/sizes
                }
                finally
                {
                    completed++;
                    BatchProgressBar.Value = completed;
                }
            }
        }

        BatchProgressBar.Visibility = Visibility.Collapsed;
        ResultInfoBar.Severity = ok > 0 ? InfoBarSeverity.Success : InfoBarSeverity.Warning;
        ResultInfoBar.Title = string.Format(App.Services.Localization["ImageResizer.DoneFormat"], ok, totalJobs);
        ResultInfoBar.IsOpen = true;
        ResizeNowBtn.IsEnabled = true;
    }
}
