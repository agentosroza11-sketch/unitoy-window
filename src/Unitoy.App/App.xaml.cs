using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Media;
using Microsoft.Windows.AppLifecycle;
using Unitoy.App.Services;
using Unitoy.Core.Models;
using Unitoy.Core.Services;

namespace Unitoy.App;

public partial class App : Application
{
    public static UnitoyServices Services { get; } = new();
    public static MainWindow? MainWindowInstance { get; private set; }

    public App()
    {
        InitializeComponent();
        UnhandledException += (_, e) =>
        {
            LogCrash("UnhandledException", e.Exception);
            e.Handled = true;
        };
        AppDomain.CurrentDomain.UnhandledException += (_, e) =>
        {
            LogCrash("AppDomain", e.ExceptionObject as Exception);
        };
        Services.Initialize();
        Services.Localization.LanguageChanged += _ => ShellIntegration.Apply();
    }

    public static void ApplyTypographyResources(AppSettings settings)
    {
        settings.NormalizeTypography();
        var fontFamily = new FontFamily(settings.BuildFontFamilyString());
        var monoFamily = new FontFamily(settings.BuildMonoFontFamilyString());
        var res = Current.Resources;

        res["ContentControlThemeFontFamily"] = fontFamily;
        res["AppDefaultFontFamily"] = fontFamily;
        res["UnitoyFontFamily"] = fontFamily;
        res["AppMonoFontFamily"] = monoFamily;
        res["ControlContentThemeFontSize"] = settings.BaseFontSize;
        res["AppBodyFontSize"] = settings.BaseFontSize;
        res["AppBodyLineHeight"] = settings.GetComputedLineHeight();
        res["AppCaptionFontSize"] = Math.Max(9.0, settings.BaseFontSize - 1.0);
        res["AppCaptionLineHeight"] = settings.GetComputedLineHeight(Math.Max(9.0, settings.BaseFontSize - 1.0));
        res["AppSectionTitleFontSize"] = settings.BaseFontSize + 2.0;
        res["AppSectionTitleLineHeight"] = settings.GetComputedLineHeight(settings.BaseFontSize + 2.0);
        res["AppPageTitleFontSize"] = settings.BaseFontSize + 7.0;
        res["AppPageTitleLineHeight"] = settings.GetComputedLineHeight(settings.BaseFontSize + 7.0);
    }

    internal static void LogCrash(string source, Exception? ex)
    {
        try
        {
            var dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Unitoy");
            Directory.CreateDirectory(dir);
            var logPath = Path.Combine(dir, "crash.log");
            File.AppendAllText(logPath, $"[{DateTime.Now:yyyy-MM-dd HH:mm:ss}] [{source}] {ex}\r\n\r\n");
        }
        catch
        {
            // Best-effort crash logging
        }
    }

    protected override async void OnLaunched(LaunchActivatedEventArgs args)
    {
        var startup = CommandLineParser.Parse(Environment.GetCommandLineArgs().Skip(1));

        // Handle elevated helper mode for saving Windows hosts file without starting UI or redirecting single-instance
        if (!string.IsNullOrWhiteSpace(startup.WriteHostsFile))
        {
            int code = 1;
            try
            {
                bool ok = HostsFileService.WriteFromStagedFile(
                    startup.WriteHostsFile,
                    createBackup: Services.Settings.Current.HostsEditor.AutoBackupOnSave);
                code = ok ? 0 : 1;
            }
            catch
            {
                code = 1;
            }
            Environment.Exit(code);
            return;
        }

        try
        {
            var mainInstance = AppInstance.FindOrRegisterForKey("Unitoy_Main");
            if (!mainInstance.IsCurrent)
            {
                // Forward this launch (including --resize / --force-delete arguments) to the running instance
                await mainInstance.RedirectActivationToAsync(AppInstance.GetCurrent().GetActivatedEventArgs());
                Exit();
                return;
            }

            mainInstance.Activated += (_, e) =>
            {
                string[] argv = Array.Empty<string>();
                if (e.Kind == ExtendedActivationKind.Launch &&
                    e.Data is Windows.ApplicationModel.Activation.ILaunchActivatedEventArgs launch)
                {
                    argv = CommandLineParser.Split(launch.Arguments).ToArray();
                }

                var request = CommandLineParser.Parse(argv);
                MainWindowInstance?.DispatcherQueue.TryEnqueue(() => MainWindowInstance?.HandleCliRequest(request));
            };
        }
        catch
        {
            // Fall back gracefully if AppLifecycle redirection is unavailable
        }

        ShellIntegration.Apply();
        ApplyTypographyResources(Services.Settings.Current);

        MainWindowInstance = new MainWindow();
        bool forceDeleteOnly = startup.ForceDeleteFiles.Count > 0 && startup.ResizeFiles.Count == 0;
        if (startup.StartMinimized || forceDeleteOnly || (Services.Settings.Current.StartMinimized && !startup.HasWork))
        {
            MainWindowInstance.AppWindow.Hide();
        }
        else
        {
            MainWindowInstance.Activate();
        }

        if (startup.HasWork)
        {
            MainWindowInstance.HandleCliRequest(startup);
        }
    }
}
