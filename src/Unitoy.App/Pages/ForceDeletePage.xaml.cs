using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Unitoy.App.Services;
using Windows.ApplicationModel.DataTransfer;
using Windows.Storage;
using Windows.Storage.Pickers;
using WinRT.Interop;

namespace Unitoy.App.Pages;

public sealed partial class ForceDeletePage : Page
{
    private readonly List<string> _items = new();
    private bool _loading = true;
    private bool _busy;

    public ForceDeletePage()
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

    private void OnLanguageChanged(Unitoy.Core.Models.AppLanguage _) => DispatcherQueue.TryEnqueue(ApplyLabels);
    private void OnSettingsChanged(Unitoy.Core.Models.AppSettings _) => DispatcherQueue.TryEnqueue(LoadState);

    private void LoadState()
    {
        _loading = true;
        EnabledToggle.IsOn = App.Services.Settings.Current.ForceDelete.Enabled;
        ApplyLabels();
        _loading = false;
    }

    private void ApplyLabels()
    {
        var loc = App.Services.Localization;
        PageTitle.Text = loc["Nav.ForceDelete"];
        PageDesc.Text = loc["Tool.ForceDelete.Desc"];
        SettingsSectionTitle.Text = loc["ForceDelete.SettingsSection"];
        QueueSectionTitle.Text = loc["ForceDelete.QueueSection"];
        WarningHintText.Text = loc["ForceDelete.DialogMessage"];
        AutomationProperties.SetName(EnabledToggle, loc["Nav.ForceDelete"]);
        HowToHeader.Text = loc["ForceDelete.HowToHeader"];
        HowTo1.Text = loc["ForceDelete.HowTo1"];
        HowTo2.Text = loc["ForceDelete.HowTo2"];
        AddFilesBtn.Content = loc["ForceDelete.AddFiles"];
        AddFolderBtn.Content = loc["ForceDelete.AddFolder"];
        ClearBtn.Content = loc["ForceDelete.Clear"];
        RunBtn.Content = loc["ForceDelete.Run"];
        RenderItems();
    }

    private void RenderItems()
    {
        var loc = App.Services.Localization;
        ItemsPanel.Children.Clear();
        RunBtn.IsEnabled = !_busy && _items.Count > 0;
        ClearBtn.IsEnabled = !_busy && _items.Count > 0;
        AddFilesBtn.IsEnabled = !_busy;
        AddFolderBtn.IsEnabled = !_busy;

        if (_items.Count == 0)
        {
            ItemsPanel.Children.Add(new TextBlock { Text = loc["ForceDelete.Empty"], Opacity = 0.7 });
            return;
        }

        foreach (var path in _items)
        {
            var captured = path;
            var row = new Grid { ColumnSpacing = 8 };
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            row.Children.Add(new TextBlock
            {
                Text = $"• {captured}",
                VerticalAlignment = VerticalAlignment.Center,
                TextTrimming = TextTrimming.CharacterEllipsis
            });

            var remove = new Button
            {
                Content = "✕",
                Width = 26,
                Height = 26,
                Padding = new Thickness(0),
                CornerRadius = new CornerRadius(6),
                IsEnabled = !_busy,
                Background = new Microsoft.UI.Xaml.Media.SolidColorBrush(Microsoft.UI.Colors.Transparent),
                BorderThickness = new Thickness(0)
            };
            AutomationProperties.SetName(remove, loc["Common.Remove"]);
            remove.Click += (_, _) =>
            {
                if (_busy) return;
                _items.Remove(captured);
                RenderItems();
            };
            Grid.SetColumn(remove, 1);
            row.Children.Add(remove);
            ItemsPanel.Children.Add(row);
        }
    }

    private void AddPaths(IEnumerable<string> paths)
    {
        foreach (var p in paths)
        {
            if ((File.Exists(p) || Directory.Exists(p)) && !_items.Contains(p, StringComparer.OrdinalIgnoreCase))
            {
                _items.Add(p);
            }
        }
        RenderItems();
    }

    private void EnabledToggle_Toggled(object sender, RoutedEventArgs e)
    {
        if (_loading) return;
        App.Services.Settings.Current.ForceDelete.Enabled = EnabledToggle.IsOn;
        App.Services.Settings.Save();
        ShellIntegration.Apply();
    }

    private async void AddFilesBtn_Click(object sender, RoutedEventArgs e)
    {
        if (App.MainWindowInstance is null) return;
        var picker = new FileOpenPicker();
        picker.FileTypeFilter.Add("*");
        InitializeWithWindow.Initialize(picker, WindowNative.GetWindowHandle(App.MainWindowInstance));
        var files = await picker.PickMultipleFilesAsync();
        if (files is not null) AddPaths(files.Select(f => f.Path));
    }

    private async void AddFolderBtn_Click(object sender, RoutedEventArgs e)
    {
        if (App.MainWindowInstance is null) return;
        var picker = new FolderPicker();
        picker.FileTypeFilter.Add("*");
        InitializeWithWindow.Initialize(picker, WindowNative.GetWindowHandle(App.MainWindowInstance));
        var folder = await picker.PickSingleFolderAsync();
        if (folder is not null) AddPaths(new[] { folder.Path });
    }

    private void ClearBtn_Click(object sender, RoutedEventArgs e)
    {
        _items.Clear();
        RenderItems();
    }

    private async void RunBtn_Click(object sender, RoutedEventArgs e)
    {
        if (_busy || App.MainWindowInstance is null || _items.Count == 0) return;
        _busy = true;
        RenderItems();
        try
        {
            var results = await App.MainWindowInstance.ConfirmAndForceDeleteAsync(_items.ToList());
            if (results is not null)
            {
                _items.RemoveAll(p => !File.Exists(p) && !Directory.Exists(p));
            }
        }
        finally
        {
            _busy = false;
            RenderItems();
        }
    }

    private void DropZone_DragOver(object sender, DragEventArgs e)
    {
        if (e.DataView.Contains(StandardDataFormats.StorageItems))
        {
            e.AcceptedOperation = DataPackageOperation.Copy;
        }
    }

    private async void DropZone_Drop(object sender, DragEventArgs e)
    {
        if (!e.DataView.Contains(StandardDataFormats.StorageItems)) return;
        var items = await e.DataView.GetStorageItemsAsync();
        AddPaths(items.Select(i => i.Path));
    }
}
