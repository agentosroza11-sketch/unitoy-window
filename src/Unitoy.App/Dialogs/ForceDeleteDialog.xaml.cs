using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Unitoy.Core.Services;

namespace Unitoy.App.Dialogs;

public sealed partial class ForceDeleteDialog : ContentDialog
{
    private const int MaxListedItems = 12;
    private readonly IReadOnlyList<string> _paths;

    public bool CloseLockingProcesses => KillCheck.Visibility == Visibility.Visible && KillCheck.IsChecked == true;

    public ForceDeleteDialog(IReadOnlyList<string> paths)
    {
        InitializeComponent();
        _paths = paths;

        var loc = App.Services.Localization;
        DialogTitleText.Text = loc["ForceDelete.DialogTitle"];
        PrimaryButtonText = loc["ForceDelete.Confirm"];
        CloseButtonText = loc["Common.Cancel"];
        AutomationProperties.SetName(ModalCloseButton, loc["Common.Cancel"]);
        WarningBar.Message = loc["ForceDelete.DialogMessage"];
        ItemsHeader.Text = string.Format(loc["ForceDelete.ItemsHeader"], paths.Count);
        LockersHeader.Text = loc["ForceDelete.LockedBy"];
        ScanText.Text = loc["ForceDelete.Scanning"];
        KillCheck.Content = loc["ForceDelete.Kill"];

        foreach (var path in paths.Take(MaxListedItems))
        {
            bool isProtected = ForceDeleteService.IsProtectedPath(path);
            ItemsPanel.Children.Add(new TextBlock
            {
                Text = isProtected ? $"{path}  [{loc["ForceDelete.ProtectedTag"]}]" : path,
                FontSize = 12,
                TextTrimming = TextTrimming.CharacterEllipsis,
                Opacity = isProtected ? 0.55 : 1.0
            });
        }

        if (paths.Count > MaxListedItems)
        {
            ItemsPanel.Children.Add(new TextBlock
            {
                Text = string.Format(loc["ForceDelete.More"], paths.Count - MaxListedItems),
                FontSize = 12,
                Opacity = 0.65
            });
        }

        IsPrimaryButtonEnabled = paths.Any(p => !ForceDeleteService.IsProtectedPath(p));
        Opened += async (_, _) => await ScanLockersAsync();
    }

    private async Task ScanLockersAsync()
    {
        var loc = App.Services.Localization;
        var lockers = await Task.Run(() => ForceDeleteService.FindLockers(_paths));

        ScanRing.IsActive = false;
        ScanRing.Visibility = Visibility.Collapsed;
        LockersPanel.Children.Clear();

        if (lockers.Count == 0)
        {
            ScanText.Text = loc["ForceDelete.NoLockers"];
            return;
        }

        ScanText.Visibility = Visibility.Collapsed;
        foreach (var locker in lockers)
        {
            string label = $"{locker.Name} (PID {locker.Pid})";
            bool isProtected = ForceDeleteService.IsProtectedProcess(locker);
            LockersPanel.Children.Add(new TextBlock
            {
                Text = isProtected ? string.Format(loc["ForceDelete.ProtectedProcess"], label) : label,
                FontSize = 12,
                Opacity = isProtected ? 0.6 : 1.0
            });
        }

        KillCheck.Visibility = Visibility.Visible;
    }

    private void ModalCloseButton_Click(object sender, RoutedEventArgs e) => Hide();
}
