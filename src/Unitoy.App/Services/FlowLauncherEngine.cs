using System.Diagnostics;
using Unitoy.Core.Models;
using Unitoy.Core.Native;
using Unitoy.Core.Services;
using Windows.ApplicationModel.DataTransfer;

namespace Unitoy.App.Services;

public sealed class FlowLauncherEngine
{
    private volatile IReadOnlyList<(string Name, string Path)> _indexedApps = Array.Empty<(string, string)>();
    private int _indexingStarted;

    public void PreloadAppsAsync()
    {
        if (Interlocked.Exchange(ref _indexingStarted, 1) == 1) return;
        Task.Run(IndexAppsBackground);
    }

    public IReadOnlyList<LauncherItem> Query(string rawQuery)
    {
        var cfg = App.Services.Settings.Current.FlowLauncher;
        var results = new List<LauncherItem>();
        var rawStart = rawQuery?.TrimStart() ?? string.Empty;
        var q = rawStart.TrimEnd();

        if (cfg.EnableCalculatorProvider && CalculatorService.TryEvaluate(q, out var calcRes, out var calcExp))
        {
            results.Add(new LauncherItem(
                calcRes,
                $"{calcExp} ({App.Services.Localization["Launcher.EnterToCopy"]})",
                "Calculator",
                "\uE8EF",
                () =>
                {
                    try
                    {
                        var pkg = new DataPackage();
                        pkg.SetText(calcRes);
                        Clipboard.SetContent(pkg);
                        Clipboard.Flush();
                    }
                    catch
                    {
                        // Ignore transient clipboard lock
                    }
                },
                Score: 100));
        }

        if (cfg.EnableWebSearchProvider && !string.IsNullOrEmpty(q))
        {
            TryAddSlashCommandsAndUrls(rawStart, q, cfg.CustomSlashCommands, results);
        }

        // If user is actively typing a /slash command, focus the results purely on slash commands
        bool isSlashMode = q.StartsWith('/');
        if (!isSlashMode)
        {
            if (!string.IsNullOrEmpty(q))
            {
                TryAddFileOrFolder(q, results);
            }

            if (cfg.EnableUnitoyActionsProvider)
            {
                AddMatchingUnitoyActions(q, results);
            }

            if (cfg.EnableSystemCommandsProvider)
            {
                AddMatchingSystemCommands(q, results);
            }

            if (cfg.EnableAppsProvider && !string.IsNullOrEmpty(q))
            {
                PreloadAppsAsync();
                foreach (var app in _indexedApps)
                {
                    int score = ScoreMatch(app.Name, q);
                    if (score > 0)
                    {
                        var path = app.Path;
                        results.Add(new LauncherItem(
                            app.Name,
                            path,
                            "App",
                            "\uE737",
                            () => LaunchProcess(path),
                            Score: score,
                            IconSource: path));
                    }
                }
            }
        }

        int limit = isSlashMode ? Math.Max(cfg.MaxResults, 20) : Math.Max(1, cfg.MaxResults);
        return results
            .OrderByDescending(r => r.Score)
            .ThenBy(r => r.Title, StringComparer.OrdinalIgnoreCase)
            .Take(limit)
            .ToList();
    }

    private static void TryAddSlashCommandsAndUrls(
        string rawStart,
        string q,
        IReadOnlyList<CustomSlashCommand> customCommands,
        List<LauncherItem> results)
    {
        var loc = App.Services.Localization;
        var matches = SlashCommandService.Match(rawStart, customCommands);

        foreach (var match in matches)
        {
            var cmd = match.Command;
            string autocomplete = cmd.Trigger + " ";

            if (!match.IsCompleteCommand)
            {
                // Discovery / prompt-awaiting state: Tab/Enter/Click autocompletes "/cmd " into QueryBox
                string title = $"{cmd.Trigger}  —  {cmd.Title}";
                string subtitle = cmd.CopyPromptToClipboard
                    ? loc["Launcher.Slash.HintCopy"]
                    : loc["Launcher.Slash.HintType"];

                results.Add(new LauncherItem(
                    Title: title,
                    Subtitle: subtitle,
                    Category: cmd.Category,
                    Glyph: cmd.Glyph,
                    Execute: () => ExecuteSlashCommand(match),
                    Score: match.Score,
                    AutocompleteText: autocomplete,
                    ExecuteCompletesInput: true));
            }
            else
            {
                string title = string.IsNullOrEmpty(match.QueryText)
                    ? $"{cmd.Title}"
                    : $"{cmd.Title}: {match.QueryText}";

                string subtitle = cmd.Kind switch
                {
                    SlashCommandKind.CommandPrompt => $"cmd.exe /k {match.QueryText}",
                    SlashCommandKind.PowerShell => $"powershell.exe -NoExit -Command {match.QueryText}",
                    _ when cmd.CopyPromptToClipboard && !string.IsNullOrEmpty(match.QueryText)
                        => $"{match.ResolvedTarget}  ·  {loc["Launcher.Slash.CopiesPrompt"]}",
                    _ => match.ResolvedTarget
                };

                results.Add(new LauncherItem(
                    Title: title,
                    Subtitle: subtitle,
                    Category: cmd.Category,
                    Glyph: cmd.Glyph,
                    Execute: () => ExecuteSlashCommand(match),
                    Score: match.Score,
                    AutocompleteText: autocomplete,
                    ExecuteCompletesInput: false));
            }
        }

        if (!q.StartsWith('/') && SlashCommandService.TryParseDirectUrl(q, out var url))
        {
            results.Add(new LauncherItem(
                Title: $"{loc["Launcher.OpenUrl"]}: {q}",
                Subtitle: url,
                Category: "URL",
                Glyph: "\uE774",
                Execute: () => LaunchProcess(url),
                Score: 96));
        }
    }

    private static void ExecuteSlashCommand(SlashCommandMatch match)
    {
        var cmd = match.Command;

        if (cmd.Kind == SlashCommandKind.CommandPrompt)
        {
            LaunchTerminal("cmd.exe", string.IsNullOrWhiteSpace(match.QueryText) ? string.Empty : $"/k {match.QueryText}");
            return;
        }

        if (cmd.Kind == SlashCommandKind.PowerShell)
        {
            string psArgs = string.Empty;
            if (!string.IsNullOrWhiteSpace(match.QueryText))
            {
                string encoded = Convert.ToBase64String(System.Text.Encoding.Unicode.GetBytes(match.QueryText));
                psArgs = $"-NoExit -EncodedCommand {encoded}";
            }
            LaunchTerminal("powershell.exe", psArgs);
            return;
        }

        bool hasPrompt = !string.IsNullOrWhiteSpace(match.QueryText);
        if (cmd.CopyPromptToClipboard && hasPrompt)
        {
            try
            {
                var pkg = new DataPackage();
                pkg.SetText(match.QueryText);
                Clipboard.SetContent(pkg);
                Clipboard.Flush();
            }
            catch
            {
                // Ignore transient clipboard lock
            }
        }

        LaunchProcess(match.ResolvedTarget);

        if (cmd.CopyPromptToClipboard && hasPrompt && !string.IsNullOrWhiteSpace(cmd.AutoSubmitTitleHint))
        {
            _ = AutoPasteAndSubmitInBrowserAsync(cmd.AutoSubmitTitleHint);
        }
    }

    private static readonly HashSet<string> BrowserProcesses = new(StringComparer.OrdinalIgnoreCase)
    {
        "chrome", "msedge", "firefox", "brave", "opera", "vivaldi", "arc", "zen", "waterfox", "thorium", "chromium"
    };

    private static async Task AutoPasteAndSubmitInBrowserAsync(string titleHint)
    {
        try
        {
            // Give the OS time to hand the URL to the browser and open the new tab
            await Task.Delay(500);

            long deadline = Environment.TickCount64 + 8500;
            nint matchedBrowser = 0;

            while (Environment.TickCount64 < deadline)
            {
                if (Win32Interop.IsKeyDown(Win32Interop.VK_ESCAPE))
                    return;

                nint fg = Win32Interop.GetForegroundWindow();
                if (fg != 0 && BrowserProcesses.Contains(Win32Interop.GetWindowProcessName(fg)))
                {
                    string title = Win32Interop.GetWindowTitle(fg);
                    if (title.Contains(titleHint, StringComparison.OrdinalIgnoreCase))
                    {
                        matchedBrowser = fg;
                        break;
                    }
                }

                await Task.Delay(150);
            }

            if (matchedBrowser == 0) return;

            // Let the web app finish hydrating and auto-focusing its chat prompt box
            await Task.Delay(1100);

            if (Win32Interop.IsKeyDown(Win32Interop.VK_ESCAPE)) return;
            if (Win32Interop.GetForegroundWindow() != matchedBrowser) return;
            if (!Win32Interop.GetWindowTitle(matchedBrowser).Contains(titleHint, StringComparison.OrdinalIgnoreCase)) return;

            Win32Interop.SendCtrlV();
            await Task.Delay(260);

            if (Win32Interop.GetForegroundWindow() != matchedBrowser) return;
            Win32Interop.SendEnter();
        }
        catch
        {
            // Prompt remains on clipboard as safe fallback
        }
    }

    private static void LaunchTerminal(string exe, string arguments)
    {
        try
        {
            Process.Start(new ProcessStartInfo(exe, arguments) { UseShellExecute = true });
        }
        catch
        {
            // Ignore launch failures
        }
    }

    private static void TryAddFileOrFolder(string q, List<LauncherItem> results)
    {
        // Avoid synchronous UNC network path probing on the UI thread (can block 10-30s on unreachable shares)
        if (q.StartsWith(@"\\", StringComparison.Ordinal) || q.StartsWith("//", StringComparison.Ordinal))
            return;

        var expanded = q.StartsWith('~')
            ? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), q[1..].TrimStart('\\', '/'))
            : q;

        if (Directory.Exists(expanded) || File.Exists(expanded))
        {
            var loc = App.Services.Localization;
            results.Add(new LauncherItem(
                expanded,
                Directory.Exists(expanded) ? loc["Launcher.OpenFolder"] : loc["Launcher.OpenFile"],
                "Path",
                "\uE8B7",
                () => LaunchProcess(expanded),
                Score: 98,
                IconSource: expanded));
            return;
        }

        var quickFolders = new (string Name, string Path)[]
        {
            ("Desktop Folder", Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory)),
            ("Documents Folder", Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments)),
            ("Downloads Folder", Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Downloads"))
        };

        foreach (var f in quickFolders)
        {
            int score = ScoreMatch(f.Name, q);
            if (score > 0 && Directory.Exists(f.Path))
            {
                var p = f.Path;
                results.Add(new LauncherItem(f.Name, p, "Folder", "\uE8B7", () => LaunchProcess(p), Score: score + 5, IconSource: p));
            }
        }
    }

    private static void AddMatchingUnitoyActions(string q, List<LauncherItem> results)
    {
        var loc = App.Services.Localization;
        var actions = new (string Name, string Keywords, string Glyph, Action Run)[]
        {
            ($"Unitoy: {loc["Nav.ColorPicker"]}", "color picker hex rgb loupe ពណ៌", "\uEF3C", () => App.Services.TriggerColorPicker()),
            ($"Unitoy: {loc["Nav.ImageResizer"]}", "image resizer resize photo png jpg រូបភាព", "\uEB9F", () => App.Services.TriggerImageResizer()),
            ($"Unitoy: {loc["Nav.ClipboardManager"]}", "clipboard history copy paste ប្រវត្តិ", "\uE77F", () => App.Services.TriggerClipboardPopup()),
            ($"Unitoy: {loc["Nav.AutoClicker"]}", "autoclicker clicker macro record play f7 f8 ចុច", "\uE962", () => App.Services.TriggerAutoClickerPage()),
            ($"Unitoy: {loc["Nav.ForceDelete"]}", "force delete locked process remove លុប", "\uE74D", () => App.Services.TriggerForceDeletePage()),
            ($"Unitoy: {loc["Nav.MouseUtilities"]}", "mouse utilities spotlight find highlighter crosshairs cursor កណ្តុរ", "\uE7C4", () => App.Services.TriggerMouseUtilitiesPage()),
            ($"Unitoy: {loc["MouseUtils.FindTitle"]}", "find my mouse spotlight ctrl cursor រកកណ្តុរ", "\uE7C4", () => App.Services.TriggerFindMyMouse()),
            ($"Unitoy: {loc["Nav.WindowSnap"]}", "window snap layout split half third center fancyzones បង្អួច", "\uE737", () => App.Services.TriggerWindowSnapPicker()),
            ($"Unitoy: {loc["Nav.HostsEditor"]}", "hosts file editor dns ip domain ឯកសារ hosts", "\uE774", () => App.Services.TriggerHostsEditorPage())
        };

        foreach (var act in actions)
        {
            int score = string.IsNullOrEmpty(q) ? 50 : Math.Max(ScoreMatch(act.Name, q), ScoreMatch(act.Keywords, q));
            if (score > 0)
            {
                results.Add(new LauncherItem(act.Name, loc["Launcher.UnitoyTool"], "Unitoy", act.Glyph, act.Run, Score: score + 20));
            }
        }
    }

    private static void AddMatchingSystemCommands(string q, List<LauncherItem> results)
    {
        var commands = new (string Name, string Subtitle, string Glyph, Action Run)[]
        {
            ("Lock PC", "Lock Windows workstation", "\uE72E", () => Win32Interop.LockWorkStation()),
            ("Empty Recycle Bin", "Clear deleted files from Recycle Bin", "\uE74D", () => Win32Interop.SHEmptyRecycleBinW(0, null, 0x00000007)),
            ("Windows Settings", "Open ms-settings:", "\uE713", () => LaunchProcess("ms-settings:")),
            ("Notepad", "Launch notepad.exe", "\uE70F", () => LaunchProcess("notepad.exe")),
            ("PowerShell", "Launch Windows PowerShell", "\uE756", () => LaunchProcess("powershell.exe"))
        };

        foreach (var cmd in commands)
        {
            if (string.IsNullOrEmpty(q)) continue;
            int score = ScoreMatch(cmd.Name, q);
            if (score > 0)
            {
                results.Add(new LauncherItem(cmd.Name, cmd.Subtitle, "System", cmd.Glyph, cmd.Run, Score: score + 10));
            }
        }
    }

    private void IndexAppsBackground()
    {
        var dirs = new[]
        {
            Environment.GetFolderPath(Environment.SpecialFolder.CommonStartMenu),
            Environment.GetFolderPath(Environment.SpecialFolder.StartMenu)
        };

        var list = new List<(string Name, string Path)>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var options = new EnumerationOptions
        {
            RecurseSubdirectories = true,
            IgnoreInaccessible = true
        };
        foreach (var root in dirs.Where(d => !string.IsNullOrEmpty(d) && Directory.Exists(d)))
        {
            try
            {
                foreach (var file in Directory.EnumerateFiles(root, "*.lnk", options))
                {
                    var name = Path.GetFileNameWithoutExtension(file);
                    if (!string.IsNullOrWhiteSpace(name) && seen.Add(name))
                    {
                        list.Add((name, file));
                    }
                }
            }
            catch
            {
                // Skip protected folders
            }
        }
        _indexedApps = list;
    }

    private static int ScoreMatch(string target, string query)
    {
        if (string.Equals(target, query, StringComparison.OrdinalIgnoreCase)) return 90;
        if (target.StartsWith(query, StringComparison.OrdinalIgnoreCase)) return 75;
        if (target.Contains(query, StringComparison.OrdinalIgnoreCase)) return 55;
        return 0;
    }

    private static void LaunchProcess(string target)
    {
        try
        {
            Process.Start(new ProcessStartInfo(target) { UseShellExecute = true });
        }
        catch
        {
            // Ignore launch failures
        }
    }
}
