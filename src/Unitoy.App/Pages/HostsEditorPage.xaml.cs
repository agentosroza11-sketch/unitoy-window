using System.ComponentModel;
using System.Diagnostics;
using System.Text;
using Microsoft.UI.Text;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Unitoy.Core.Models;
using Unitoy.Core.Services;

namespace Unitoy.App.Pages;

public sealed partial class HostsEditorPage : Page
{
    private List<HostEntry> _lines = new();
    private Guid? _editingId;
    private bool _dirty;
    private bool _loading = true;
    private bool _isCompactWidth;

    public HostsEditorPage()
    {
        InitializeComponent();
        SizeChanged += (_, e) =>
        {
            bool compact = e.NewSize.Width < 680;
            if (compact != _isCompactWidth)
            {
                _isCompactWidth = compact;
                RenderEntries();
            }
        };
        Loaded += (_, _) =>
        {
            _isCompactWidth = ActualWidth > 0 && ActualWidth < 680;
            InitializePage();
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

    private void OnLanguageChanged(AppLanguage _) => DispatcherQueue.TryEnqueue(() =>
    {
        ApplyLabels();
        RenderEntries();
    });

    private void OnSettingsChanged(AppSettings _) => DispatcherQueue.TryEnqueue(() =>
    {
        ApplyLabels();
        RenderEntries();
    });

    private void InitializePage()
    {
        _loading = true;
        BackupToggle.IsOn = App.Services.Settings.Current.HostsEditor.AutoBackupOnSave;
        ApplyLabels();
        LoadHostsFile();
        _loading = false;
    }

    private void ApplyLabels()
    {
        var loc = App.Services.Localization;
        PageTitle.Text = loc["Nav.HostsEditor"];
        PageDesc.Text = loc["Tool.HostsEditor.Desc"];
        AddEditSectionTitle.Text = loc["Hosts.AddEditSection"];
        EntriesSectionTitle.Text = loc["Hosts.EntriesSection"];
        BackupsBtn.Content = loc["Hosts.Backups"];
        ReloadBtn.Content = loc["Hosts.Reload"];
        UpdateSaveButtonLabel();

        AddressLabel.Text = loc["Hosts.Address"];
        HostsLabel.Text = loc["Hosts.Hostnames"];
        CommentLabel.Text = loc["Hosts.Comment"];
        CommentBox.PlaceholderText = loc["Hosts.CommentPlaceholder"];
        AutomationProperties.SetName(AddressBox, loc["Hosts.Address"]);
        AutomationProperties.SetName(HostsBox, loc["Hosts.Hostnames"]);
        AutomationProperties.SetName(CommentBox, loc["Hosts.Comment"]);
        AddOrUpdateBtn.Content = _editingId.HasValue ? loc["Hosts.Update"] : loc["Hosts.Add"];
        CancelEditBtn.Content = loc["Common.Cancel"];

        SearchBox.PlaceholderText = loc["Hosts.SearchPlaceholder"];
        AutomationProperties.SetName(SearchBox, loc["Hosts.SearchPlaceholder"]);
        AutomationProperties.SetName(FilterCombo, loc["Hosts.EntriesSection"]);
        FilterAllItem.Content = loc["Hosts.Filter.All"];
        FilterActiveItem.Content = loc["Hosts.Filter.Active"];
        FilterDisabledItem.Content = loc["Hosts.Filter.Disabled"];
        FilterDuplicatesItem.Content = loc["Hosts.Filter.Duplicates"];

        BackupToggle.Header = loc["Hosts.AutoBackup"];
        BackupToggle.OnContent = loc["Dashboard.Enabled"];
        BackupToggle.OffContent = loc["Dashboard.Disabled"];
        AutomationProperties.SetName(BackupToggle, loc["Hosts.AutoBackup"]);
    }

    private void UpdateSaveButtonLabel()
    {
        var loc = App.Services.Localization;
        SaveBtn.Content = _dirty ? $"{loc["Hosts.Save"]} *" : loc["Hosts.Save"];
    }

    private void LoadHostsFile()
    {
        try
        {
            _lines = HostsFileService.LoadFromDisk();
            _dirty = false;
            ClearEditMode();
            UpdateSaveButtonLabel();
            RenderEntries();
        }
        catch (Exception ex)
        {
            ShowStatus(InfoBarSeverity.Error, ex.Message);
        }
    }

    private void RenderEntries()
    {
        var loc = App.Services.Localization;
        EntriesPanel.Children.Clear();

        var duplicates = HostsFileService.FindDuplicateHosts(_lines);
        var query = SearchBox.Text?.Trim() ?? string.Empty;
        string filterTag = (FilterCombo.SelectedItem as ComboBoxItem)?.Tag?.ToString() ?? "all";

        var visible = _lines
            .Where(l => l.Kind == HostLineKind.Entry)
            .Where(e =>
            {
                if (filterTag == "active" && !e.Enabled) return false;
                if (filterTag == "disabled" && e.Enabled) return false;
                if (filterTag == "duplicates" && (!e.Enabled || !e.GetHostNames().Any(h => duplicates.Contains(h)))) return false;

                if (!string.IsNullOrEmpty(query) &&
                    !e.Address.Contains(query, StringComparison.OrdinalIgnoreCase) &&
                    !e.Hosts.Contains(query, StringComparison.OrdinalIgnoreCase) &&
                    !e.Comment.Contains(query, StringComparison.OrdinalIgnoreCase))
                {
                    return false;
                }
                return true;
            })
            .ToList();

        if (visible.Count == 0)
        {
            EntriesPanel.Children.Add(new TextBlock
            {
                Text = loc["Hosts.Empty"],
                Opacity = 0.7,
                Margin = new Thickness(4, 12, 4, 4)
            });
            return;
        }

        var monoFont = Application.Current.Resources.TryGetValue("AppMonoFontFamily", out var mf) && mf is FontFamily ff
            ? ff
            : new FontFamily("Consolas, AgentosUI");

        var dupTextStyle = (Style)((Grid)Content).Resources["DuplicateBadgeTextStyle"];

        foreach (var entry in visible)
        {
            bool hasDuplicate = entry.Enabled && entry.GetHostNames().Any(h => duplicates.Contains(h));

            var card = new Border
            {
                Style = (Style)Application.Current.Resources["AppSettingsRowStyle"],
                CornerRadius = new CornerRadius(8),
                Padding = new Thickness(12, 8, 12, 8),
                Opacity = entry.Enabled ? 1.0 : 0.65
            };

            var grid = new Grid { ColumnSpacing = 12, RowSpacing = 8 };
            if (_isCompactWidth)
            {
                grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
                grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
                grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            }
            else
            {
                grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(145) });
                grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            }

            var toggle = new ToggleSwitch
            {
                IsOn = entry.Enabled,
                OnContent = string.Empty,
                OffContent = string.Empty,
                MinWidth = 0,
                VerticalAlignment = VerticalAlignment.Center
            };
            AutomationProperties.SetName(toggle, $"{entry.Address} {entry.Hosts}");
            toggle.Toggled += (_, _) =>
            {
                entry.Enabled = toggle.IsOn;
                card.Opacity = entry.Enabled ? 1.0 : 0.65;
                MarkDirty();
                // Only rebuild full list if active filter requires hiding the toggled row
                if (filterTag is "active" or "disabled" or "duplicates")
                {
                    RenderEntries();
                }
            };

            var ipBadge = new Border
            {
                Style = (Style)Application.Current.Resources["AppKeycapStyle"],
                HorizontalAlignment = HorizontalAlignment.Left,
                Child = new TextBlock
                {
                    Text = entry.Address,
                    FontFamily = monoFont,
                    FontWeight = FontWeights.SemiBold
                }
            };
            Grid.SetColumn(ipBadge, 1);

            var infoStack = new StackPanel { Spacing = 2, VerticalAlignment = VerticalAlignment.Center };
            var hostRow = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
            hostRow.Children.Add(new TextBlock
            {
                Text = entry.Hosts,
                FontWeight = FontWeights.SemiBold,
                TextWrapping = TextWrapping.Wrap
            });
            if (hasDuplicate)
            {
                var dupText = new TextBlock
                {
                    Text = loc["Hosts.DuplicateBadge"],
                    Style = dupTextStyle
                };
                hostRow.Children.Add(new Border
                {
                    Style = (Style)Application.Current.Resources["AppBadgeStyle"],
                    Child = dupText
                });
            }
            infoStack.Children.Add(hostRow);

            if (!string.IsNullOrWhiteSpace(entry.Comment))
            {
                infoStack.Children.Add(new TextBlock
                {
                    Text = $"# {entry.Comment}",
                    Style = (Style)Application.Current.Resources["AppCaptionStyle"]
                });
            }

            var btns = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6, VerticalAlignment = VerticalAlignment.Center };
            var editBtn = new Button { Content = loc["Hosts.Edit"], CornerRadius = new CornerRadius(6) };
            editBtn.Click += (_, _) => StartEdit(entry);

            var delBtn = new Button { Content = "✕", Width = 32, CornerRadius = new CornerRadius(6) };
            AutomationProperties.SetName(delBtn, loc["Common.Delete"]);
            delBtn.Click += (_, _) =>
            {
                if (_editingId == entry.Id) ClearEditMode();
                _lines.Remove(entry);
                MarkDirty();
                RenderEntries();
            };

            btns.Children.Add(editBtn);
            btns.Children.Add(delBtn);

            if (_isCompactWidth)
            {
                Grid.SetRow(btns, 0);
                Grid.SetColumn(btns, 2);
                Grid.SetRow(infoStack, 1);
                Grid.SetColumn(infoStack, 0);
                Grid.SetColumnSpan(infoStack, 3);
            }
            else
            {
                Grid.SetColumn(infoStack, 2);
                Grid.SetColumn(btns, 3);
            }

            grid.Children.Add(toggle);
            grid.Children.Add(ipBadge);
            grid.Children.Add(infoStack);
            grid.Children.Add(btns);
            card.Child = grid;
            EntriesPanel.Children.Add(card);
        }
    }

    private void StartEdit(HostEntry entry)
    {
        _editingId = entry.Id;
        AddressBox.Text = entry.Address;
        HostsBox.Text = entry.Hosts;
        CommentBox.Text = entry.Comment;
        AddOrUpdateBtn.Content = App.Services.Localization["Hosts.Update"];
        CancelEditBtn.Visibility = Visibility.Visible;
        AddressBox.Focus(FocusState.Programmatic);
    }

    private void ClearEditMode()
    {
        _editingId = null;
        AddressBox.Text = string.Empty;
        HostsBox.Text = string.Empty;
        CommentBox.Text = string.Empty;
        AddOrUpdateBtn.Content = App.Services.Localization["Hosts.Add"];
        CancelEditBtn.Visibility = Visibility.Collapsed;
    }

    private void AddOrUpdateBtn_Click(object sender, RoutedEventArgs e)
    {
        var loc = App.Services.Localization;
        var addr = AddressBox.Text.Trim();
        var hosts = HostsBox.Text.Trim();
        var comment = CommentBox.Text.Trim();

        var validation = HostsFileService.ValidateEntry(addr, hosts);
        if (!validation.IsValid)
        {
            ShowStatus(InfoBarSeverity.Warning, loc[validation.ErrorKey ?? "Hosts.Error.InvalidHost"]);
            return;
        }

        if (_editingId.HasValue)
        {
            var existing = _lines.FirstOrDefault(l => l.Id == _editingId.Value);
            if (existing is not null)
            {
                existing.Address = addr;
                existing.Hosts = string.Join(' ', hosts.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
                existing.Comment = comment;
            }
        }
        else
        {
            _lines.Add(new HostEntry
            {
                Kind = HostLineKind.Entry,
                Enabled = true,
                Address = addr,
                Hosts = string.Join(' ', hosts.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries)),
                Comment = comment
            });
        }

        ClearEditMode();
        MarkDirty();
        StatusInfoBar.IsOpen = false;
        RenderEntries();
    }

    private void CancelEditBtn_Click(object sender, RoutedEventArgs e) => ClearEditMode();

    private async void SaveBtn_Click(object sender, RoutedEventArgs e)
    {
        if (!SaveBtn.IsEnabled) return;
        SaveBtn.IsEnabled = false;

        var loc = App.Services.Localization;
        var content = HostsFileService.Serialize(_lines);
        bool backup = App.Services.Settings.Current.HostsEditor.AutoBackupOnSave;

        try
        {
            try
            {
                HostsFileService.SaveDirect(content, createBackup: backup);
                _dirty = false;
                UpdateSaveButtonLabel();
                ShowStatus(InfoBarSeverity.Success, loc["Hosts.Saved"]);
                return;
            }
            catch (UnauthorizedAccessException)
            {
                // Expected when Unitoy is running as standard user; elevate a one-shot helper
            }
            catch (Exception ex)
            {
                ShowStatus(InfoBarSeverity.Error, ex.Message);
                return;
            }

            // Create a backup under the current user's AppData before UAC elevation
            // so the "Backups" folder always contains it even if UAC elevates as a different admin account.
            if (backup)
            {
                try { HostsFileService.CreateBackup(); } catch { }
            }

            string stagedPath = Path.Combine(Path.GetTempPath(), $"unitoy-hosts-{Guid.NewGuid():N}.tmp");
            try
            {
                File.WriteAllText(stagedPath, content, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));

                string exePath = Environment.ProcessPath ?? Path.Combine(AppContext.BaseDirectory, "Unitoy.App.exe");
                var psi = new ProcessStartInfo
                {
                    FileName = exePath,
                    Arguments = $"--write-hosts \"{stagedPath}\" --no-backup",
                    UseShellExecute = true,
                    Verb = "runas",
                    WindowStyle = ProcessWindowStyle.Hidden
                };

                using var proc = Process.Start(psi);
                if (proc is null)
                {
                    ShowStatus(InfoBarSeverity.Error, loc["Hosts.SaveFailed"]);
                    return;
                }

                await proc.WaitForExitAsync();
                if (proc.ExitCode == 0)
                {
                    _dirty = false;
                    UpdateSaveButtonLabel();
                    ShowStatus(InfoBarSeverity.Success, loc["Hosts.Saved"]);
                }
                else
                {
                    ShowStatus(InfoBarSeverity.Error, loc["Hosts.SaveFailed"]);
                }
            }
            catch (Win32Exception ex) when (ex.NativeErrorCode == 1223) // ERROR_CANCELLED (UAC dismissed)
            {
                ShowStatus(InfoBarSeverity.Informational, loc["Hosts.ElevationCancelled"]);
            }
            catch (Exception ex)
            {
                ShowStatus(InfoBarSeverity.Error, ex.Message);
            }
            finally
            {
                try { if (File.Exists(stagedPath)) File.Delete(stagedPath); } catch { }
            }
        }
        finally
        {
            SaveBtn.IsEnabled = true;
        }
    }

    private void ReloadBtn_Click(object sender, RoutedEventArgs e)
    {
        LoadHostsFile();
        ShowStatus(InfoBarSeverity.Informational, App.Services.Localization["Hosts.Reloaded"]);
    }

    private void BackupsBtn_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            var dir = HostsFileService.DefaultBackupDirectory;
            Directory.CreateDirectory(dir);
            Process.Start(new ProcessStartInfo(dir) { UseShellExecute = true });
        }
        catch { }
    }

    private void BackupToggle_Toggled(object sender, RoutedEventArgs e)
    {
        if (_loading) return;
        App.Services.Settings.Current.HostsEditor.AutoBackupOnSave = BackupToggle.IsOn;
        App.Services.Settings.Save();
    }

    private void SearchBox_TextChanged(AutoSuggestBox sender, AutoSuggestBoxTextChangedEventArgs args) => RenderEntries();
    private void FilterCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (!_loading) RenderEntries();
    }

    private void MarkDirty()
    {
        _dirty = true;
        UpdateSaveButtonLabel();
    }

    private void ShowStatus(InfoBarSeverity severity, string message)
    {
        StatusInfoBar.Severity = severity;
        StatusInfoBar.Message = message;
        StatusInfoBar.IsOpen = true;
    }
}
