using Microsoft.UI.Xaml;
using Microsoft.Windows.AppLifecycle;
using Unitoy.App.Services;
using Unitoy.Core.Services;

namespace Unitoy.App;

public partial class App : Application
{
    public static UnitoyServices Services { get; } = new();
    public static MainWindow? MainWindowInstance { get; private set; }

    public App()
    {
        InitializeComponent();
        UnhandledException += (_, e) => { e.Handled = true; };
        Services.Initialize();
        Services.Localization.LanguageChanged += _ => ShellIntegration.Apply();
    }

    protected override async void OnLaunched(LaunchActivatedEventArgs args)
    {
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

        var startup = CommandLineParser.Parse(Environment.GetCommandLineArgs().Skip(1));

        ShellIntegration.Apply();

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
