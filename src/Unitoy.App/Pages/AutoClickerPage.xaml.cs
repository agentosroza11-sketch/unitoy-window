using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Unitoy.Core.Models;

namespace Unitoy.App.Pages;

public sealed partial class AutoClickerPage : Page
{
    private bool _loading = true;

    public AutoClickerPage()
    {
        InitializeComponent();
        Loaded += (_, _) =>
        {
            LoadState();
            App.Services.Localization.LanguageChanged -= OnLanguageChanged;
            App.Services.Localization.LanguageChanged += OnLanguageChanged;
            App.Services.Settings.SettingsChanged -= OnSettingsChanged;
            App.Services.Settings.SettingsChanged += OnSettingsChanged;
            App.Services.AutoClicker.RecordingStateChanged -= OnRecordingStateChanged;
            App.Services.AutoClicker.RecordingStateChanged += OnRecordingStateChanged;
            App.Services.AutoClicker.MacroPlaybackStateChanged -= OnMacroPlaybackStateChanged;
            App.Services.AutoClicker.MacroPlaybackStateChanged += OnMacroPlaybackStateChanged;
            App.Services.AutoClicker.MacroStepRecorded -= OnMacroStepRecorded;
            App.Services.AutoClicker.MacroStepRecorded += OnMacroStepRecorded;
            App.Services.AutoClicker.ClickCountChanged -= OnClickCountChanged;
            App.Services.AutoClicker.ClickCountChanged += OnClickCountChanged;
        };
        Unloaded += (_, _) =>
        {
            App.Services.Localization.LanguageChanged -= OnLanguageChanged;
            App.Services.Settings.SettingsChanged -= OnSettingsChanged;
            App.Services.AutoClicker.RecordingStateChanged -= OnRecordingStateChanged;
            App.Services.AutoClicker.MacroPlaybackStateChanged -= OnMacroPlaybackStateChanged;
            App.Services.AutoClicker.MacroStepRecorded -= OnMacroStepRecorded;
            App.Services.AutoClicker.ClickCountChanged -= OnClickCountChanged;
        };
    }

    private void OnLanguageChanged(AppLanguage _) => DispatcherQueue.TryEnqueue(ApplyLabels);
    private void OnSettingsChanged(AppSettings _) => DispatcherQueue.TryEnqueue(ApplyLabels);

    private void OnRecordingStateChanged(bool _) => DispatcherQueue.TryEnqueue(() =>
    {
        if (!App.Services.AutoClicker.IsRecording) App.Services.Settings.Save();
        RenderMacroSteps();
        UpdateMacroUi();
    });

    private void OnMacroPlaybackStateChanged(bool _) => DispatcherQueue.TryEnqueue(UpdateMacroUi);
    private void OnMacroStepRecorded(AutoClickerMacroStep _) => DispatcherQueue.TryEnqueue(RenderMacroSteps);

    private void OnClickCountChanged(long count) => DispatcherQueue.TryEnqueue(() =>
    {
        ClickCountText.Text = $"{App.Services.Localization["AutoClicker.ClicksCount"]}: {count}";
    });

    private void LoadState()
    {
        _loading = true;
        var cfg = App.Services.Settings.Current.AutoClicker;
        MacroLoopCheck.IsChecked = cfg.MacroRepeatUntilStopped;
        MacroRepeatBox.Value = cfg.MacroRepeatCount;
        RecordHotkeyPicker.Hotkey = cfg.RecordHotkey;
        PlayHotkeyPicker.Hotkey = cfg.PlayMacroHotkey;

        ApplyLabels();
        RenderMacroSteps();
        UpdateMacroUi();
        _loading = false;
    }

    private void ApplyLabels()
    {
        var loc = App.Services.Localization;
        PageTitle.Text = loc["Nav.AutoClicker"];
        PageDesc.Text = loc["Tool.AutoClicker.Desc"];
        MacroHeader.Text = loc["AutoClicker.MacroHeader"];
        HotkeysSectionTitle.Text = loc["AutoClicker.HotkeysSection"];
        RecordedStepsSectionTitle.Text = loc["AutoClicker.MacroSteps"];
        StartRecordBtn.Content = loc["AutoClicker.RecordStart"];
        StopRecordBtn.Content = loc["AutoClicker.RecordStop"];
        PlayMacroBtn.Content = loc["AutoClicker.PlayStart"];
        StopMacroBtn.Content = loc["AutoClicker.PlayStop"];
        ClearMacroBtn.Content = loc["AutoClicker.ClearMacro"];
        MacroLoopCheck.Content = loc["AutoClicker.RepeatUntilStopped"];
        RecordHotkeyPicker.Header = loc["AutoClicker.RecordStart"];
        PlayHotkeyPicker.Header = loc["AutoClicker.PlayStart"];
        ClickCountText.Text = $"{loc["AutoClicker.ClicksCount"]}: {App.Services.AutoClicker.TotalClicks}";
        RenderMacroSteps();
        UpdateMacroUi();
    }

    private void ConfigChanged(object sender, object e)
    {
        if (_loading) return;
        var cfg = App.Services.Settings.Current.AutoClicker;
        cfg.MacroRepeatUntilStopped = MacroLoopCheck.IsChecked ?? false;
        cfg.MacroRepeatCount = double.IsNaN(MacroRepeatBox.Value) ? 1 : (int)MacroRepeatBox.Value;
        App.Services.Settings.Save();
    }

    private void StartRecordBtn_Click(object sender, RoutedEventArgs e)
    {
        App.Services.AutoClicker.StartRecording(App.Services.Settings.Current.AutoClicker.RecordedSteps);
        UpdateMacroUi();
    }

    private void StopRecordBtn_Click(object sender, RoutedEventArgs e)
    {
        App.Services.AutoClicker.StopRecording();
        App.Services.Settings.Save();
        UpdateMacroUi();
    }

    private void PlayMacroBtn_Click(object sender, RoutedEventArgs e)
    {
        App.Services.AutoClicker.StartMacroPlayback(App.Services.Settings.Current.AutoClicker);
        UpdateMacroUi();
    }

    private void StopMacroBtn_Click(object sender, RoutedEventArgs e)
    {
        App.Services.AutoClicker.Stop();
        UpdateMacroUi();
    }

    private void ClearMacroBtn_Click(object sender, RoutedEventArgs e)
    {
        lock (App.Services.Settings.Current.AutoClicker.RecordedSteps)
        {
            App.Services.Settings.Current.AutoClicker.RecordedSteps.Clear();
        }
        App.Services.Settings.Save();
        RenderMacroSteps();
        UpdateMacroUi();
    }

    private void RecordHotkey_Changed(string hotkey)
    {
        if (_loading) return;
        App.Services.Settings.Current.AutoClicker.RecordHotkey = hotkey;
        App.Services.Settings.Save();
        App.Services.NotifyHotkeysChanged();
    }

    private void PlayHotkey_Changed(string hotkey)
    {
        if (_loading) return;
        App.Services.Settings.Current.AutoClicker.PlayMacroHotkey = hotkey;
        App.Services.Settings.Save();
        App.Services.NotifyHotkeysChanged();
    }

    private void UpdateMacroUi()
    {
        var loc = App.Services.Localization;
        bool rec = App.Services.AutoClicker.IsRecording;
        bool play = App.Services.AutoClicker.IsPlayingMacro;
        int totalCount;
        int clickCount;
        lock (App.Services.Settings.Current.AutoClicker.RecordedSteps)
        {
            var list = App.Services.Settings.Current.AutoClicker.RecordedSteps;
            totalCount = list.Count;
            clickCount = list.Count(s => !s.IsMoveOnly);
        }

        StartRecordBtn.IsEnabled = !rec && !play;
        StopRecordBtn.IsEnabled = rec;
        PlayMacroBtn.IsEnabled = !rec && !play && totalCount > 0;
        StopMacroBtn.IsEnabled = play;
        ClearMacroBtn.IsEnabled = !rec && !play && totalCount > 0;
        MacroRepeatBox.IsEnabled = !(MacroLoopCheck.IsChecked ?? false);

        StatusText.Text = rec
            ? loc["AutoClicker.MacroRecording"]
            : play
                ? loc["AutoClicker.StatusRunning"]
                : loc["AutoClicker.StatusStopped"];

        MacroStepsBadge.Text = $"{loc["AutoClicker.MacroSteps"]}: {clickCount} ({totalCount} {loc["AutoClicker.Points"]})";
    }

    private void RenderMacroSteps()
    {
        List<AutoClickerMacroStep> clickSteps;
        lock (App.Services.Settings.Current.AutoClicker.RecordedSteps)
        {
            clickSteps = App.Services.Settings.Current.AutoClicker.RecordedSteps
                .Where(s => !s.IsMoveOnly)
                .ToList();
        }

        MacroStepsPanel.Children.Clear();
        if (clickSteps.Count == 0)
        {
            MacroStepsPanel.Children.Add(new TextBlock
            {
                Text = App.Services.Localization["AutoClicker.MacroEmpty"],
                Style = (Style)Application.Current.Resources["AppSubtitleStyle"]
            });
            UpdateMacroUi();
            return;
        }

        var loc = App.Services.Localization;
        for (int i = 0; i < clickSteps.Count; i++)
        {
            var s = clickSteps[i];
            string btnLabel = s.Button switch
            {
                ClickMouseButton.Right => loc["AutoClicker.Btn.Right"],
                ClickMouseButton.Middle => loc["AutoClicker.Btn.Middle"],
                _ => loc["AutoClicker.Btn.Left"]
            };
            MacroStepsPanel.Children.Add(new TextBlock
            {
                Text = string.Format(loc["AutoClicker.StepFormat"], i + 1, btnLabel, s.X, s.Y, s.DelayMs),
                Style = (Style)Application.Current.Resources["AppMonoStyle"],
                TextWrapping = TextWrapping.Wrap
            });
        }
        UpdateMacroUi();
    }
}
