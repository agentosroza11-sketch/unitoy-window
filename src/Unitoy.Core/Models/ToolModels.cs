namespace Unitoy.Core.Models;

public sealed class ClipboardItem
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N");
    public string Content { get; set; } = string.Empty;
    public string Preview
    {
        get
        {
            if (string.IsNullOrEmpty(Content)) return string.Empty;
            string slice;
            bool truncated = false;
            if (Content.Length <= 140)
            {
                slice = Content;
            }
            else
            {
                int cut = 140;
                if (char.IsHighSurrogate(Content[cut - 1])) cut--;
                slice = Content[..cut];
                truncated = true;
            }

            string normalized = slice.Replace("\r\n", " ↵ ").Replace("\r", " ↵ ").Replace("\n", " ↵ ");
            return truncated ? normalized + "…" : normalized;
        }
    }
    public DateTimeOffset CapturedAt { get; set; } = DateTimeOffset.Now;
    public bool IsPinned { get; set; }
    public string SourceApp { get; set; } = string.Empty;
}

public sealed record ImageResizePreset(string Name, int Width, int Height);

public static class DefaultImagePresets
{
    public static IReadOnlyList<ImageResizePreset> All { get; } = new List<ImageResizePreset>
    {
        new("Icon 32×32", 32, 32),
        new("Icon 64×64", 64, 64),
        new("Icon 128×128", 128, 128),
        new("Icon 256×256", 256, 256),
        new("Icon 512×512", 512, 512),
        new("Square 1080×1080", 1080, 1080),
        new("Small", 854, 480),
        new("Medium", 1366, 768),
        new("Large", 1920, 1080),
        new("Phone", 320, 568),
        new("4K UHD", 3840, 2160)
    };
}

public sealed record LauncherItem(
    string Title,
    string Subtitle,
    string Category,
    string Glyph,
    Action Execute,
    int Score = 0,
    string? IconSource = null,
    string? AutocompleteText = null,
    bool ExecuteCompletesInput = false
);

public sealed record ColorFormatInfo(
    string Hex,
    string Rgb,
    string Hsl,
    string Hsv,
    string Cmyk,
    byte R,
    byte G,
    byte B
);

public sealed class AutoClickerMacroStep
{
    public int X { get; set; }
    public int Y { get; set; }
    public double NormX { get; set; } = -1;
    public double NormY { get; set; } = -1;
    public ClickMouseButton Button { get; set; } = ClickMouseButton.Left;
    public int DelayMs { get; set; } = 100;
    public bool IsMoveOnly { get; set; } = false;
}
