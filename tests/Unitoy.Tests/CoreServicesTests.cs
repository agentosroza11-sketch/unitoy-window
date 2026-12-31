using Unitoy.Core.Models;
using Unitoy.Core.Services;
using Xunit;

namespace Unitoy.Tests;

public sealed class CoreServicesTests
{
    [Fact]
    public void ColorConverter_ComputesAllFormatsAccurately()
    {
        var info = ColorConverterService.FromRgb(245, 184, 65);
        Assert.Equal("#F5B841", info.Hex);
        Assert.Equal("rgb(245, 184, 65)", info.Rgb);
        Assert.StartsWith("hsl(", info.Hsl);
        Assert.StartsWith("hsv(", info.Hsv);
        Assert.StartsWith("cmyk(", info.Cmyk);

        Assert.True(ColorConverterService.TryParseHex("#F5B841", out var r, out var g, out var b));
        Assert.Equal((245, 184, 65), (r, g, b));
        Assert.Equal(7, ColorConverterService.GenerateShades(r, g, b).Count);
    }

    [Fact]
    public void Calculator_EvaluatesMathAndUnitConversions()
    {
        Assert.True(CalculatorService.TryEvaluate("(125 * 4) / 2 + 10", out var res, out _));
        Assert.Equal("260", res);

        Assert.True(CalculatorService.TryEvaluate("10 km to m", out var meters, out _));
        Assert.Equal("10000 m", meters);

        Assert.True(CalculatorService.TryEvaluate("100 c to f", out var fahrenheit, out _));
        Assert.Equal("212 f", fahrenheit);
    }

    [Fact]
    public void ImageResizeMath_RespectsFitFillStretchAndShrinkOnly()
    {
        var fit = ImageResizeMath.ComputeTargetSize(4000, 3000, 1920, 1080, ImageResizeMode.Fit);
        Assert.Equal((1440, 1080), fit);

        var stretch = ImageResizeMath.ComputeTargetSize(4000, 3000, 1920, 1080, ImageResizeMode.Stretch);
        Assert.Equal((1920, 1080), stretch);

        var shrink = ImageResizeMath.ComputeTargetSize(800, 600, 1920, 1080, ImageResizeMode.Fit, shrinkOnly: true);
        Assert.Equal((800, 600), shrink);
    }

    [Fact]
    public void ClipboardHistoryStore_DeduplicatesPinsAndClearsUnpinned()
    {
        var tmpDir = Path.Combine(Path.GetTempPath(), "UnitoyTests_" + Guid.NewGuid().ToString("N"));
        try
        {
            var store = new ClipboardHistoryStore(tmpDir);
            store.AddOrPromote("សួស្តី Unitoy", maxItems: 10);
            store.AddOrPromote("Second clip", maxItems: 10);
            store.AddOrPromote("សួស្តី Unitoy", maxItems: 10);

            var items = store.GetItems();
            Assert.Equal(2, items.Count);
            Assert.Equal("សួស្តី Unitoy", items[0].Content);

            store.TogglePin(items[0].Id);
            store.ClearUnpinned();

            var remaining = store.GetItems();
            Assert.Single(remaining);
            Assert.True(remaining[0].IsPinned);
        }
        finally
        {
            if (Directory.Exists(tmpDir)) Directory.Delete(tmpDir, true);
        }
    }

    [Fact]
    public void HotkeyParser_ParsesDefaultUnitoyHotkeys()
    {
        Assert.True(HotkeyParser.TryParse("Win+Ctrl+Shift+P", out _, out var vkP));
        Assert.Equal((uint)'P', vkP);

        Assert.True(HotkeyParser.TryParse("Win+Ctrl+Shift+V", out _, out var vkCv));
        Assert.Equal((uint)'V', vkCv);

        Assert.True(HotkeyParser.TryParse("Alt+Space", out _, out var vkSpace));
        Assert.Equal(0x20u, vkSpace);

        Assert.True(HotkeyParser.TryParse("F6", out _, out var vkF6));
        Assert.Equal(0x75u, vkF6);

        Assert.True(HotkeyParser.TryParse("Win+Shift+H", out _, out var vkH));
        Assert.Equal((uint)'H', vkH);

        Assert.True(HotkeyParser.TryParse("Win+Ctrl+Alt+Left", out _, out var vkLeft));
        Assert.Equal(0x25u, vkLeft);

        Assert.True(HotkeyParser.TryParse("Win+Ctrl+Alt+S", out _, out var vkS));
        Assert.Equal((uint)'S', vkS);

        // Formatting + round-trip for HotkeyPickerDialog
        Assert.True(HotkeyParser.TryFormatGesture(win: true, ctrl: false, alt: false, shift: true, virtualKey: (uint)'H', out var formatted));
        Assert.Equal("Win+Shift+H", formatted);
        Assert.Equal(new[] { "Win", "Shift", "H" }, HotkeyParser.SplitKeyCaps(formatted));

        Assert.True(HotkeyParser.TryFormatGesture(win: true, ctrl: true, alt: true, shift: false, virtualKey: 0x25, out var leftArrow));
        Assert.Equal("Win+Ctrl+Alt+Left", leftArrow);

        Assert.True(HotkeyParser.TryFormatGesture(win: false, ctrl: false, alt: false, shift: false, virtualKey: 0x76, out var f7));
        Assert.Equal("F7", f7);
    }

    [Fact]
    public async Task AutoClickerEngine_ExecutesFixedRepeatCount()
    {
        using var engine = new AutoClickerEngine();
        var cfg = new AutoClickerSettings
        {
            Hours = 0, Minutes = 0, Seconds = 0, Milliseconds = 5,
            RepeatMode = ClickRepeatMode.FixedCount,
            RepeatCount = 4
        };

        int invoked = 0;
        var done = new TaskCompletionSource<bool>();
        engine.RunningStateChanged += running =>
        {
            if (!running) done.TrySetResult(true);
        };

        engine.Start(cfg, (_, _, _, _, _) => Interlocked.Increment(ref invoked));
        await Task.WhenAny(done.Task, Task.Delay(2000));

        Assert.Equal(4, invoked);
        Assert.False(engine.IsRunning);
    }

    [Fact]
    public async Task AutoClickerEngine_ReplaysRecordedMacroSteps()
    {
        using var engine = new AutoClickerEngine();
        var cfg = new AutoClickerSettings
        {
            MacroRepeatUntilStopped = false,
            MacroRepeatCount = 2,
            RecordedSteps = new List<AutoClickerMacroStep>
            {
                new() { X = 100, Y = 200, Button = ClickMouseButton.Left, DelayMs = 5 },
                new() { X = 300, Y = 400, Button = ClickMouseButton.Right, DelayMs = 5 }
            }
        };

        var played = new List<(ClickMouseButton Btn, int X, int Y)>();
        var moved = new List<(int X, int Y)>();
        cfg.RecordedSteps.Insert(0, new AutoClickerMacroStep { X = 50, Y = 60, DelayMs = 5, IsMoveOnly = true });
        var done = new TaskCompletionSource<bool>();
        engine.MacroPlaybackStateChanged += playing =>
        {
            if (!playing) done.TrySetResult(true);
        };

        engine.StartMacroPlayback(cfg,
            clickAction: (btn, x, y) => played.Add((btn, x, y)),
            moveAction: (x, y) => moved.Add((x, y)),
            initialDelayMs: 0);
        await Task.WhenAny(done.Task, Task.Delay(2000));

        Assert.Equal(2, moved.Count);
        Assert.Equal(4, played.Count);
        Assert.Equal((ClickMouseButton.Left, 100, 200), played[0]);
        Assert.Equal((ClickMouseButton.Right, 300, 400), played[1]);
    }

    [Fact]
    public void Localization_DefaultsToKhmerAndHas14Palettes()
    {
        var loc = new LocalizationService();
        Assert.Equal(AppLanguage.Khmer, loc.CurrentLanguage);
        Assert.Equal("ខ្មែរ", loc["Lang.Short"]);

        loc.CurrentLanguage = AppLanguage.English;
        Assert.Equal("EN", loc["Lang.Short"]);

        Assert.Equal(14, BuiltInPalettes.All.Count);
    }

    [Fact]
    public void SettingsService_SavesAndReloadsRoundTrip()
    {
        var tmpDir = Path.Combine(Path.GetTempPath(), "UnitoySettings_" + Guid.NewGuid().ToString("N"));
        try
        {
            var svc = new SettingsService(tmpDir);
            svc.Current.Language = AppLanguage.English;
            svc.Current.ThemeMode = AppThemeMode.Dark;
            svc.Current.AutoClicker.Milliseconds = 250;
            svc.Save();

            var reloaded = new SettingsService(tmpDir).Load();
            Assert.Equal(AppLanguage.English, reloaded.Language);
            Assert.Equal(AppThemeMode.Dark, reloaded.ThemeMode);
            Assert.Equal(250, reloaded.AutoClicker.Milliseconds);
        }
        finally
        {
            if (Directory.Exists(tmpDir)) Directory.Delete(tmpDir, true);
        }
    }

    [Fact]
    public void PlainTextNormalizer_PreservesKhmerAndCleansNonBreakingSpaces()
    {
        var raw = "សួស្តី\u00A0កម្ពុជា   \r\nបន្ទាត់ទី២\t ";
        var normalized = PlainTextNormalizer.Normalize(raw, normalizeKhmerWhitespace: true);
        Assert.Equal($"សួស្តី កម្ពុជា{Environment.NewLine}បន្ទាត់ទី២", normalized);
    }

    [Fact]
    public void AutoClickerEngine_ComputesIntervalAcrossAllUnits()
    {
        var cfg = new AutoClickerSettings { Hours = 1, Minutes = 2, Seconds = 3, Milliseconds = 45 };
        Assert.Equal(3_723_045, AutoClickerEngine.ComputeIntervalMs(cfg));
    }

    [Fact]
    public void Calculator_ConvertsDataUnits()
    {
        Assert.True(CalculatorService.TryEvaluate("2 gb to mb", out var mb, out _));
        Assert.Equal("2048 mb", mb);
    }

    [Fact]
    public void Win32Interop_NormalizedToAbsoluteMapsDpiIndependentCoordinates()
    {
        Assert.Equal((0, 0), Core.Native.Win32Interop.NormalizedToAbsolute(0.0, 0.0));
        Assert.Equal((65535, 65535), Core.Native.Win32Interop.NormalizedToAbsolute(1.0, 1.0));
        Assert.Equal((32768, 32768), Core.Native.Win32Interop.NormalizedToAbsolute(0.5, 0.5));
    }

    [Fact]
    public void Localization_KhmerAndEnglishHaveExactSameKeys()
    {
        var kmKeys = LocalizationService.KhmerStrings.Keys.OrderBy(k => k).ToList();
        var enKeys = LocalizationService.EnglishStrings.Keys.OrderBy(k => k).ToList();
        Assert.Equal(enKeys, kmKeys);
        Assert.DoesNotContain("Nav.PastePlainText", enKeys);
        Assert.Contains("Nav.MouseUtilities", enKeys);
        Assert.Contains("Nav.WindowSnap", enKeys);
        Assert.Contains("Nav.HostsEditor", enKeys);
    }

    [Fact]
    public void ForceDeleteService_ProtectsSystemPathsAndDeletesTempFile()
    {
        Assert.True(ForceDeleteService.IsProtectedPath(@"C:\"));
        Assert.True(ForceDeleteService.IsProtectedPath(Environment.GetFolderPath(Environment.SpecialFolder.Windows)));
        Assert.True(ForceDeleteService.IsProtectedPath(Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory)));

        var tmpFile = Path.Combine(Path.GetTempPath(), $"unitoy_fd_{Guid.NewGuid():N}.txt");
        File.WriteAllText(tmpFile, "test");
        Assert.False(ForceDeleteService.IsProtectedPath(tmpFile));

        var result = ForceDeleteService.Delete(tmpFile, closeLockingProcesses: false);
        Assert.Equal(ForceDeleteStatus.Deleted, result.Status);
        Assert.False(File.Exists(tmpFile));
    }

    [Fact]
    public void CommandLineParser_ParsesForceDeleteResizeAndMinimized()
    {
        var tmpFile = Path.Combine(Path.GetTempPath(), $"unitoy_cli_{Guid.NewGuid():N}.txt");
        File.WriteAllText(tmpFile, "hi");
        try
        {
            var tokens = CommandLineParser.Split($"--minimized --force-delete \"{tmpFile}\"");
            var req = CommandLineParser.Parse(tokens);
            Assert.True(req.StartMinimized);
            Assert.Single(req.ForceDeleteFiles);
            Assert.Equal(tmpFile, req.ForceDeleteFiles[0]);
            Assert.Empty(req.ResizeFiles);
        }
        finally
        {
            if (File.Exists(tmpFile)) File.Delete(tmpFile);
        }
    }

    [Fact]
    public void AppInfo_VersionIs1_6_0()
    {
        Assert.Equal("1.6.0", Core.AppInfo.Version);
    }

    [Fact]
    public void WindowSnapService_ComputesZonesAcrossPrimaryAndNegativeMonitor()
    {
        var primary = new RectInt(0, 0, 1920, 1040);

        var leftHalf = WindowSnapService.ComputeTargetRect(primary, WindowSnapPreset.LeftHalf, gapPx: 10);
        var rightHalf = WindowSnapService.ComputeTargetRect(primary, WindowSnapPreset.RightHalf, gapPx: 10);
        Assert.Equal(10, leftHalf.Left);
        Assert.Equal(10, leftHalf.Top);
        Assert.Equal(1020, leftHalf.Height);
        Assert.Equal(rightHalf.Left, leftHalf.Right + 10);
        Assert.Equal(1910, rightHalf.Right);

        var t1 = WindowSnapService.ComputeTargetRect(primary, WindowSnapPreset.LeftThird, gapPx: 0);
        var t2 = WindowSnapService.ComputeTargetRect(primary, WindowSnapPreset.CenterThird, gapPx: 0);
        var t3 = WindowSnapService.ComputeTargetRect(primary, WindowSnapPreset.RightThird, gapPx: 0);
        Assert.Equal(640, t1.Width);
        Assert.Equal(640, t2.Left);
        Assert.Equal(1280, t3.Left);
        Assert.Equal(1920, t3.Right);

        // Secondary monitor to the left (negative X)
        var leftMon = new RectInt(-1920, 0, 1920, 1080);
        var centered = WindowSnapService.ComputeTargetRect(leftMon, WindowSnapPreset.Center, gapPx: 0, centerWidthPercent: 50, centerHeightPercent: 50);
        Assert.Equal(960, centered.Width);
        Assert.Equal(540, centered.Height);
        Assert.Equal(-1440, centered.Left);
        Assert.Equal(270, centered.Top);
    }

    [Fact]
    public void HostsFileService_ParsesValidatesDetectsDuplicatesAndRoundTrips()
    {
        var sample =
            "# Copyright Microsoft\r\n" +
            "\r\n" +
            "127.0.0.1       localhost # loopback\r\n" +
            "# 127.0.0.1     dev.local api.dev.local # disabled entry\r\n" +
            "::1             localhost\r\n";

        var lines = HostsFileService.Parse(sample);
        Assert.Equal(5, lines.Count);
        Assert.Equal(HostLineKind.CommentOrBlank, lines[0].Kind);
        Assert.Equal("# Copyright Microsoft", lines[0].RawLine);
        Assert.Equal(HostLineKind.CommentOrBlank, lines[1].Kind);

        Assert.Equal(HostLineKind.Entry, lines[2].Kind);
        Assert.True(lines[2].Enabled);
        Assert.Equal("127.0.0.1", lines[2].Address);
        Assert.Equal("localhost", lines[2].Hosts);
        Assert.Equal("loopback", lines[2].Comment);

        Assert.Equal(HostLineKind.Entry, lines[3].Kind);
        Assert.False(lines[3].Enabled);
        Assert.Equal("dev.local api.dev.local", lines[3].Hosts);

        Assert.Equal(HostLineKind.Entry, lines[4].Kind);
        Assert.True(lines[4].Enabled);
        Assert.Equal("::1", lines[4].Address);

        var dupes = HostsFileService.FindDuplicateHosts(lines);
        Assert.Contains("localhost", dupes);
        Assert.DoesNotContain("dev.local", dupes);

        // Enable disabled line and serialize
        lines[3].Enabled = true;
        var output = HostsFileService.Serialize(lines);
        Assert.Contains("# Copyright Microsoft\r\n\r\n", output);
        Assert.Contains("127.0.0.1       dev.local api.dev.local # disabled entry", output);

        // Validation checks
        Assert.True(HostsFileService.ValidateEntry("127.0.0.1", "my-app.local").IsValid);
        Assert.True(HostsFileService.ValidateEntry("::1", "ipv6.local").IsValid);
        Assert.False(HostsFileService.ValidateEntry("999.1.1.1", "bad.local").IsValid);
        Assert.False(HostsFileService.ValidateEntry("12345", "bad.local").IsValid);
        Assert.False(HostsFileService.ValidateEntry("127.0.0.1", "").IsValid);
        Assert.False(HostsFileService.ValidateEntry("127.0.0.1", "bad host!").IsValid);
    }

    [Fact]
    public void CommandLineParser_ParsesWriteHostsAndStagedWriteCreatesBackup()
    {
        var tmpDir = Path.Combine(Path.GetTempPath(), "UnitoyHostsTest_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(tmpDir);
        var staged = Path.Combine(Path.GetTempPath(), $"unitoy-hosts-test-{Guid.NewGuid():N}.tmp");
        var target = Path.Combine(tmpDir, "hosts");
        var backups = Path.Combine(tmpDir, "backups");
        try
        {
            File.WriteAllText(target, "127.0.0.1 localhost\r\n");
            File.WriteAllText(staged, "127.0.0.1 localhost\r\n127.0.0.1 unitoy.local\r\n");

            var req = CommandLineParser.Parse(CommandLineParser.Split($"--write-hosts \"{staged}\""));
            Assert.Equal(staged, req.WriteHostsFile);

            Assert.True(HostsFileService.WriteFromStagedFile(staged, target, createBackup: true, backupDir: backups));
            Assert.Contains("unitoy.local", File.ReadAllText(target));
            Assert.False(File.Exists(staged));
            Assert.Single(Directory.GetFiles(backups, "hosts-*.bak"));

            // Safety check: reject arbitrary files outside temp or with unexpected names
            var badName = Path.Combine(Path.GetTempPath(), $"other-{Guid.NewGuid():N}.tmp");
            var fakeTempDir = Path.Combine(tmpDir, "Windows", "Temp");
            Directory.CreateDirectory(fakeTempDir);
            var fakeStaged = Path.Combine(fakeTempDir, "unitoy-hosts-spoof.tmp");
            try
            {
                File.WriteAllText(badName, "127.0.0.1 evil.local\r\n");
                File.WriteAllText(fakeStaged, "127.0.0.1 evil.local\r\n");
                Assert.False(HostsFileService.WriteFromStagedFile(badName, target, createBackup: false));
                Assert.False(HostsFileService.WriteFromStagedFile(fakeStaged, target, createBackup: false));
                Assert.DoesNotContain("evil.local", File.ReadAllText(target));
            }
            finally
            {
                if (File.Exists(badName)) File.Delete(badName);
            }
        }
        finally
        {
            if (File.Exists(staged)) File.Delete(staged);
            if (Directory.Exists(tmpDir)) Directory.Delete(tmpDir, true);
        }
    }

    [Fact]
    public void SettingsService_SavesAndReloadsNewToolsRoundTrip()
    {
        var tmpDir = Path.Combine(Path.GetTempPath(), "UnitoySettingsNew_" + Guid.NewGuid().ToString("N"));
        try
        {
            var svc = new SettingsService(tmpDir);
            svc.Current.MouseUtilities.SpotlightRadius = 150;
            svc.Current.WindowSnap.GapPx = 12;
            svc.Current.HostsEditor.AutoBackupOnSave = false;
            svc.Current.ClipboardManager.NormalizeKhmerWhitespace = false;
            svc.Save();

            var reloaded = new SettingsService(tmpDir).Load();
            Assert.Equal(150, reloaded.MouseUtilities.SpotlightRadius);
            Assert.Equal(12, reloaded.WindowSnap.GapPx);
            Assert.False(reloaded.HostsEditor.AutoBackupOnSave);
            Assert.False(reloaded.ClipboardManager.NormalizeKhmerWhitespace);
        }
        finally
        {
            if (Directory.Exists(tmpDir)) Directory.Delete(tmpDir, true);
        }
    }

    [Fact]
    public void SlashCommandService_ResolvesRequestedBuiltInAiSearchTranslateDevAndTerminalCommands()
    {
        var google = SlashCommandService.Match("/google winui 3");
        Assert.Single(google);
        Assert.True(google[0].IsCompleteCommand);
        Assert.Equal("https://www.google.com/search?q=winui%203", google[0].ResolvedTarget);

        var gpt = SlashCommandService.Match("/gpt explain async");
        Assert.Single(gpt);
        Assert.Equal("https://chatgpt.com/?q=explain%20async", gpt[0].ResolvedTarget);
        Assert.False(gpt[0].Command.CopyPromptToClipboard);

        var gemini = SlashCommandService.Match("/gemini write a poem");
        Assert.Single(gemini);
        Assert.Equal("https://gemini.google.com/app", gemini[0].ResolvedTarget);
        Assert.Equal("write a poem", gemini[0].QueryText);
        Assert.True(gemini[0].Command.CopyPromptToClipboard);

        var deepseek = SlashCommandService.Match("/deepseek solve dp");
        Assert.Single(deepseek);
        Assert.Equal("https://chat.deepseek.com/", deepseek[0].ResolvedTarget);
        Assert.True(deepseek[0].Command.CopyPromptToClipboard);

        var claude = SlashCommandService.Match("/claude refactor");
        Assert.Single(claude);
        Assert.Equal("https://claude.ai/new?q=refactor", claude[0].ResolvedTarget);

        var pplx = SlashCommandService.Match("/pplx latest dotnet");
        Assert.Single(pplx);
        Assert.Equal("https://www.perplexity.ai/search?q=latest%20dotnet", pplx[0].ResolvedTarget);

        var trKm = SlashCommandService.Match("/tr hello world");
        Assert.Single(trKm);
        Assert.Contains("tl=km", trKm[0].ResolvedTarget);

        var trEn = SlashCommandService.Match("/tren សួស្តី");
        Assert.Single(trEn);
        Assert.Contains("tl=en", trEn[0].ResolvedTarget);

        var ps = SlashCommandService.Match("/ps Get-Date");
        Assert.Single(ps);
        Assert.Equal(SlashCommandKind.PowerShell, ps[0].Command.Kind);
        Assert.Equal("Get-Date", ps[0].ResolvedTarget);

        var cmd = SlashCommandService.Match("/cmd ipconfig");
        Assert.Single(cmd);
        Assert.Equal(SlashCommandKind.CommandPrompt, cmd[0].Command.Kind);
        Assert.Equal("ipconfig", cmd[0].ResolvedTarget);

        // Legacy shorthand aliases continue to work
        var legacy = SlashCommandService.Match("g unitoy");
        Assert.Single(legacy);
        Assert.Equal("https://www.google.com/search?q=unitoy", legacy[0].ResolvedTarget);
    }

    [Fact]
    public void SlashCommandService_DiscoveryDirectUrlsAndCustomCommandsWork()
    {
        // Discovery when typing "/" or "/g"
        var all = SlashCommandService.Match("/");
        Assert.True(all.Count >= 20);
        Assert.All(all, m => Assert.False(m.IsCompleteCommand));

        var gFiltered = SlashCommandService.Match("/g");
        Assert.Contains(gFiltered, m => m.Command.Trigger == "/google");
        Assert.Contains(gFiltered, m => m.Command.Trigger == "/gpt");
        Assert.Contains(gFiltered, m => m.Command.Trigger == "/gemini");
        Assert.Contains(gFiltered, m => m.Command.Trigger == "/grok");
        Assert.Contains(gFiltered, m => m.Command.Trigger == "/gh");

        // Direct URL detection
        Assert.True(SlashCommandService.TryParseDirectUrl("github.com/microsoft/powertoys", out var ghUrl));
        Assert.Equal("https://github.com/microsoft/powertoys", ghUrl);
        Assert.True(SlashCommandService.TryParseDirectUrl("localhost:5000/api", out var localUrl));
        Assert.Equal("http://localhost:5000/api", localUrl);
        Assert.False(SlashCommandService.TryParseDirectUrl("3.14", out _));
        Assert.False(SlashCommandService.TryParseDirectUrl("notepad", out _));

        // Custom slash command validation & matching
        var valid = SlashCommandService.ValidateCustomCommand("jira", "Jira", "https://jira.example.com/search?q={q}");
        Assert.True(valid.IsValid);
        Assert.Equal("/jira", valid.NormalizedTrigger);
        Assert.False(SlashCommandService.ValidateCustomCommand("/bad space", "Bad", "https://example.com").IsValid);
        Assert.False(SlashCommandService.ValidateCustomCommand("/ok", "BadUrl", "ftp://example.com").IsValid);

        var custom = new[]
        {
            new CustomSlashCommand { Trigger = "/jira", Title = "Jira", UrlTemplate = "https://jira.example.com/search?q={q}" }
        };
        var matched = SlashCommandService.Match("/jira BUG-42", custom);
        Assert.Single(matched);
        Assert.Equal("https://jira.example.com/search?q=BUG-42", matched[0].ResolvedTarget);
    }
}
