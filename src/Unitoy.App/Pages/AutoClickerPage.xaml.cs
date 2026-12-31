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
            App.Services.AutoClicker.RunningStateChanged -= OnRunningStateChanged;
            App.Services.AutoClicker.RunningStateChanged += OnRunningStateChanged;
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
            App.Services.AutoClicker.RunningStateChanged -= OnRunningStateChanged;
            App.Services.AutoClicker.RecordingStateChanged -= OnRecordingStateChanged;
            App.Services.AutoClicker.MacroPlaybackStateChanged -= OnMacroPlaybackStateChanged;
            App.Services.AutoClicker.MacroStepRecorded -= OnMacroStepRecorded;
            App.Services.AutoClicker.ClickCountChanged -= OnClickCountChanged;
        };
    }

    private void OnLanguageChanged(AppLanguage _) => DispatcherQueue.TryEnqueue(() =>
    {
        ApplyLabels();
        RenderMacroSteps();
    });

    private void OnSettingsChanged(AppSettings _) => DispatcherQueue.TryEnqueue(ApplyLabels);

    private void OnRunningStateChanged(bool _) => DispatcherQueue.TryEnqueue(UpdateMacroUi);

    private void OnRecordingStateChanged(bool _) => DispatcherQueue.TryEnqueue(() =>
    {
        RenderMacroSteps();
        UpdateMacroUi();
    });

    private void OnMacroPlaybackStateChanged(bool _) => DispatcherQueue.TryEnqueue(UpdateMacroUi);

    private void OnMacroStepRecorded(AutoClickerMacroStep step) => DispatcherQueue.TryEnqueue(() =>
    {
        if (step.IsMoveOnly)
        {
            UpdateMacroUi();
            return;
        }
        int clickCount;
        lock (App.Services.Settings.Current.AutoClicker.RecordedSteps)
        {
            clickCount = App.Services.Settings.Current.AutoClicker.RecordedSteps.Count(s => !s.IsMoveOnly);
        }
        if (clickCount == 1) MacroStepsPanel.Children.Clear();
        MacroStepsPanel.Children.Add(CreateStepTextBlock(step, clickCount));
        UpdateMacroUi();
    });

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
        var cfg = App.Services.Settings.Current.AutoClicker;
        PageTitle.Text = loc["Nav.AutoClicker"];
        PageDesc.Text = loc["Tool.AutoClicker.Desc"];
        MacroHeader.Text = loc["AutoClicker.MacroHeader"];
        HotkeysSectionTitle.Text = loc["AutoClicker.HotkeysSection"];
        RecordedStepsSectionTitle.Text = loc["AutoClicker.MacroSteps"];
        StartRecordBtn.Content = ReplaceParentheticalHotkey(loc["AutoClicker.RecordStart"], cfg.RecordHotkey);
        StopRecordBtn.Content = ReplaceParentheticalHotkey(loc["AutoClicker.RecordStop"], cfg.RecordHotkey);
        PlayMacroBtn.Content = ReplaceParentheticalHotkey(loc["AutoClicker.PlayStart"], cfg.PlayMacroHotkey);
        StopMacroBtn.Content = ReplaceParentheticalHotkey(loc["AutoClicker.PlayStop"], cfg.PlayMacroHotkey);
        ClearMacroBtn.Content = loc["AutoClicker.ClearMacro"];
        MacroLoopCheck.Content = loc["AutoClicker.RepeatUntilStopped"];
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(MacroRepeatBox, loc["AutoClicker.RepeatCount"]);
        RecordHotkeyPicker.Header = loc["Shortcuts.RecordMacro"];
        PlayHotkeyPicker.Header = loc["Shortcuts.PlayMacro"];
        ClickCountText.Text = $"{loc["AutoClicker.ClicksCount"]}: {App.Services.AutoClicker.TotalClicks}";
        UpdateMacroUi();
    }

    private static string ReplaceParentheticalHotkey(string text, string hotkey)
    {
        if (string.IsNullOrWhiteSpace(hotkey)) return text;
        int open = text.LastIndexOf('(');
        int close = text.LastIndexOf(')');
        return open >= 0 && close > open ? $"{text[..open]}({hotkey}){text[(close + 1)..]}" : text;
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
        var cfg = App.Services.Settings.Current.AutoClicker;
        bool rec = App.Services.AutoClicker.IsRecording;
        bool active = App.Services.AutoClicker.IsPlayingMacro || App.Services.AutoClicker.IsRunning;
        int totalCount;
        int clickCount;
        lock (cfg.RecordedSteps)
        {
            var list = cfg.RecordedSteps;
            totalCount = list.Count;
            clickCount = list.Count(s => !s.IsMoveOnly);
        }

        StartRecordBtn.IsEnabled = !rec && !active;
        StopRecordBtn.IsEnabled = rec;
        PlayMacroBtn.IsEnabled = !rec && !active && totalCount > 0;
        StopMacroBtn.IsEnabled = active;
        ClearMacroBtn.IsEnabled = !rec && !active && totalCount > 0;
        MacroRepeatBox.IsEnabled = !(MacroLoopCheck.IsChecked ?? false);

        StatusText.Text = rec
            ? ReplaceParentheticalHotkey(loc["AutoClicker.MacroRecording"], $"{cfg.RecordHotkey} / Esc")
            : active
                ? loc["AutoClicker.StatusRunning"]
                : loc["AutoClicker.StatusStopped"];

        MacroStepsBadge.Text = $"{loc["AutoClicker.MacroSteps"]}: {clickCount} ({totalCount} {loc["AutoClicker.Points"]})";
    }

    private TextBlock CreateStepTextBlock(AutoClickerMacroStep s, int index)
    {
        var loc = App.Services.Localization;
        string btnLabel = s.Button switch
        {
            ClickMouseButton.Right => loc["AutoClicker.Btn.Right"],
            ClickMouseButton.Middle => loc["AutoClicker.Btn.Middle"],
            _ => loc["AutoClicker.Btn.Left"]
        };
        return new TextBlock
        {
            Text = string.Format(loc["AutoClicker.StepFormat"], index, btnLabel, s.X, s.Y, s.DelayMs),
            Style = (Style)Application.Current.Resources["AppMonoStyle"],
            TextWrapping = TextWrapping.Wrap
        };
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

        for (int i = 0; i < clickSteps.Count; i++)
        {
            MacroStepsPanel.Children.Add(CreateStepTextBlock(clickSteps[i], i + 1));
        }
        UpdateMacroUi();
    }
}
