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

        Assert.True(HotkeyParser.TryParse("Win+Alt+Shift+V", out _, out var vkV));
        Assert.Equal((uint)'V', vkV);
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
    public void AppInfo_VersionIs1_3_0()
    {
        Assert.Equal("1.3.0", Core.AppInfo.Version);
    }
}
