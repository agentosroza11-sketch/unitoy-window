using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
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

    private static readonly Dictionary<object, Style> BaseTextStyles = new();

    public static void ApplyTypographyResources(AppSettings settings)
    {
        settings.NormalizeTypography();
        var fontFamily = new FontFamily(settings.BuildFontFamilyString());
        var monoFamily = new FontFamily(settings.BuildMonoFontFamilyString());
        var res = Current.Resources;

        double bodySize = settings.BaseFontSize;
        double bodyLh = settings.GetComputedLineHeight(bodySize);
        double captionSize = Math.Max(9.0, bodySize - 1.0);
        double captionLh = settings.GetComputedLineHeight(captionSize);
        double sectionSize = bodySize + 2.0;
        double sectionLh = settings.GetComputedLineHeight(sectionSize);
        double pageSize = bodySize + 7.0;
        double pageLh = settings.GetComputedLineHeight(pageSize);

        res["ContentControlThemeFontFamily"] = fontFamily;
        res["AppDefaultFontFamily"] = fontFamily;
        res["UnitoyFontFamily"] = fontFamily;
        res["AppMonoFontFamily"] = monoFamily;
        res["ControlContentThemeFontSize"] = bodySize;
        res["AppBodyFontSize"] = bodySize;
        res["AppBodyLineHeight"] = bodyLh;
        res["AppCaptionFontSize"] = captionSize;
        res["AppCaptionLineHeight"] = captionLh;
        res["AppSectionTitleFontSize"] = sectionSize;
        res["AppSectionTitleLineHeight"] = sectionLh;
        res["AppPageTitleFontSize"] = pageSize;
        res["AppPageTitleLineHeight"] = pageLh;

        UpdateTextStyle(res, typeof(TextBlock), fontFamily, bodySize, bodyLh);
        UpdateTextStyle(res, "AppPageTitleStyle", fontFamily, pageSize, pageLh);
        UpdateTextStyle(res, "AppSubtitleStyle", fontFamily, bodySize, bodyLh);
        UpdateTextStyle(res, "AppSectionTitleStyle", fontFamily, sectionSize, sectionLh);
        UpdateTextStyle(res, "AppFieldLabelStyle", fontFamily, bodySize, bodyLh);
        UpdateTextStyle(res, "AppCaptionStyle", fontFamily, captionSize, captionLh);
        UpdateTextStyle(res, "UnitoyCaptionTextStyle", fontFamily, captionSize, captionLh);
        UpdateTextStyle(res, "AppMonoStyle", monoFamily, bodySize, bodyLh);
    }

    private static void UpdateTextStyle(ResourceDictionary res, object key, FontFamily font, double size, double lineHeight)
    {
        if (!BaseTextStyles.TryGetValue(key, out var baseStyle))
        {
            if (res.TryGetValue(key, out var existing) && existing is Style s)
            {
                BaseTextStyles[key] = s;
                baseStyle = s;
            }
            else
            {
                return;
            }
        }

        var updated = new Style(typeof(TextBlock)) { BasedOn = baseStyle };
        updated.Setters.Add(new Setter(Microsoft.UI.Xaml.Controls.TextBlock.FontFamilyProperty, font));
        updated.Setters.Add(new Setter(Microsoft.UI.Xaml.Controls.TextBlock.FontSizeProperty, size));
        updated.Setters.Add(new Setter(Microsoft.UI.Xaml.Controls.TextBlock.LineHeightProperty, lineHeight));
        updated.Setters.Add(new Setter(Microsoft.UI.Xaml.Controls.TextBlock.LineStackingStrategyProperty, LineStackingStrategy.MaxHeight));
        res[key] = updated;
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
                    createBackup: !startup.SkipHostsBackup && Services.Settings.Current.HostsEditor.AutoBackupOnSave);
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
