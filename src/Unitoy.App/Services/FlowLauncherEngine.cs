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
        var q = rawQuery?.Trim() ?? string.Empty;

        if (cfg.EnableCalculatorProvider && CalculatorService.TryEvaluate(q, out var calcRes, out var calcExp))
        {
            results.Add(new LauncherItem(
                calcRes,
                $"{calcExp} ({App.Services.Localization["Launcher.EnterToCopy"]})",
                "Calculator",
                "\uE8EF",
                () =>
                {
                    var pkg = new DataPackage();
                    pkg.SetText(calcRes);
                    Clipboard.SetContent(pkg);
                },
                Score: 100));
        }

        if (cfg.EnableWebSearchProvider && !string.IsNullOrEmpty(q))
        {
            TryAddWebSearch(q, results);
        }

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

        return results
            .OrderByDescending(r => r.Score)
            .ThenBy(r => r.Title, StringComparer.OrdinalIgnoreCase)
            .Take(Math.Max(1, cfg.MaxResults))
            .ToList();
    }

    private static void TryAddWebSearch(string q, List<LauncherItem> results)
    {
        (string prefix, string engine, string urlTemplate)[] engines =
        {
            ("g ", "Google Search", "https://www.google.com/search?q={0}"),
            ("yt ", "YouTube Search", "https://www.youtube.com/results?search_query={0}"),
            ("gh ", "GitHub Search", "https://github.com/search?q={0}"),
            ("w ", "Wikipedia Search", "https://en.wikipedia.org/wiki/Special:Search?search={0}")
        };

        foreach (var (prefix, engine, template) in engines)
        {
            if (q.StartsWith(prefix, StringComparison.OrdinalIgnoreCase) && q.Length > prefix.Length)
            {
                var term = q[prefix.Length..].Trim();
                var url = string.Format(template, Uri.EscapeDataString(term));
                results.Add(new LauncherItem(
                    $"{engine}: {term}",
                    url,
                    "Web",
                    "\uE774",
                    () => LaunchProcess(url),
                    Score: 95));
            }
        }
    }

    private static void TryAddFileOrFolder(string q, List<LauncherItem> results)
    {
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
            ($"Unitoy: {loc["Nav.PastePlainText"]}", "plain text paste strip formatting អត្ថបទធម្មតា", "\uE8D2", () => App.Services.TriggerPastePlainText()),
            ($"Unitoy: {loc["Nav.AutoClicker"]}", "autoclicker clicker macro record play f7 f8 ចុច", "\uE962", () => App.Services.TriggerAutoClickerPage()),
            ($"Unitoy: {loc["Nav.ForceDelete"]}", "force delete locked process remove លុប", "\uE74D", () => App.Services.TriggerForceDeletePage())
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
        foreach (var root in dirs.Where(d => !string.IsNullOrEmpty(d) && Directory.Exists(d)))
        {
            try
            {
                foreach (var file in Directory.EnumerateFiles(root, "*.lnk", SearchOption.AllDirectories))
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
