using Microsoft.UI.Xaml;
using Microsoft.Windows.AppLifecycle;
using Unitoy.App.Services;

namespace Unitoy.App;

public partial class App : Application
{
    public static UnitoyServices Services { get; } = new();
    public static MainWindow? MainWindowInstance { get; private set; }
    public static IReadOnlyList<string> StartupResizeFiles { get; private set; } = Array.Empty<string>();
    public static bool StartMinimizedArg { get; private set; }

    public App()
    {
        InitializeComponent();
        UnhandledException += (_, e) => { e.Handled = true; };
        Services.Initialize();
    }

    protected override async void OnLaunched(LaunchActivatedEventArgs args)
    {
        try
        {
            var mainInstance = AppInstance.FindOrRegisterForKey("Unitoy_Main");
            if (!mainInstance.IsCurrent)
            {
                await mainInstance.RedirectActivationToAsync(AppInstance.GetCurrent().GetActivatedEventArgs());
                Exit();
                return;
            }
            mainInstance.Activated += (_, _) =>
            {
                MainWindowInstance?.DispatcherQueue.TryEnqueue(() => MainWindowInstance?.RestoreFromTray());
            };
        }
        catch
        {
            // Fallback gracefully if AppLifecycle redirection is unavailable
        }

        ParseCliArguments(Environment.GetCommandLineArgs().Skip(1).ToArray());

        // Ensure classic File Explorer right-click menu is always up to date
        var exePath = Environment.ProcessPath ?? Path.Combine(AppContext.BaseDirectory, "Unitoy.App.exe");
        Core.Services.StartupService.EnsureClassicExplorerMenu(exePath);

        MainWindowInstance = new MainWindow();
        if (StartMinimizedArg || (Services.Settings.Current.StartMinimized && StartupResizeFiles.Count == 0))
        {
            MainWindowInstance.AppWindow.Hide();
        }
        else
        {
            MainWindowInstance.Activate();
        }

        if (StartupResizeFiles.Count > 0)
        {
            MainWindowInstance.RestoreFromTray();
            MainWindowInstance.NavigateToImageResizer(StartupResizeFiles);
        }
    }

    private static void ParseCliArguments(string[] args)
    {
        var files = new List<string>();
        bool resizeMode = false;
        foreach (var arg in args)
        {
            if (string.Equals(arg, "--minimized", StringComparison.OrdinalIgnoreCase))
            {
                StartMinimizedArg = true;
                continue;
            }
            if (string.Equals(arg, "--resize", StringComparison.OrdinalIgnoreCase))
            {
                resizeMode = true;
                continue;
            }
            if (resizeMode && File.Exists(arg))
            {
                files.Add(arg);
            }
        }
        StartupResizeFiles = files;
    }
}
