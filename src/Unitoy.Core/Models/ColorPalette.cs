namespace Unitoy.Core.Models;

public sealed record ColorPalette(
    string Id,
    string DisplayName,
    bool IsLight,
    string AccentHex,
    string SurfaceHex,
    string SecondaryHex,
    string[] Swatches
);

public static class BuiltInPalettes
{
    public static IReadOnlyList<ColorPalette> All { get; } = new List<ColorPalette>
    {
        new("dark", "Unitoy Dark", false, "#60CDFF", "#202020", "#2C2C2C",
            new[] { "#202020", "#60CDFF", "#6CCB5F", "#FCE100", "#FF99A4", "#C586C0", "#4EC9B0", "#F3F3F3" }),
        new("angkor-night", "Angkor Night (Khmer Gold)", false, "#F5B841", "#16141F", "#221E30",
            new[] { "#16141F", "#F5B841", "#E07A5F", "#81B29A", "#F2CC8F", "#B5838D", "#6D9DC5", "#F4F1DE" }),
        new("catppuccin-mocha", "Catppuccin Mocha", false, "#CBA6F7", "#1E1E2E", "#313244",
            new[] { "#1E1E2E", "#F38BA8", "#A6E3A1", "#F9E2AF", "#89B4FA", "#CBA6F7", "#94E2D5", "#CDD6F4" }),
        new("catppuccin-latte", "Catppuccin Latte", true, "#8839EF", "#EFF1F5", "#E6E9EF",
            new[] { "#EFF1F5", "#D20F39", "#40A02B", "#DF8E1D", "#1E66F5", "#8839EF", "#179299", "#4C4F69" }),
        new("gruvbox-dark", "Gruvbox Dark", false, "#FABD2F", "#282828", "#3C3836",
            new[] { "#282828", "#FB4934", "#B8BB26", "#FABD2F", "#83A598", "#D3869B", "#8EC07C", "#EBDBB2" }),
        new("tokyo-night", "Tokyo Night", false, "#7AA2F7", "#1A1B26", "#24283B",
            new[] { "#1A1B26", "#F7768E", "#9ECE6A", "#E0AF68", "#7AA2F7", "#BB9AF7", "#7DCFFF", "#C0CAF5" }),
        new("rose-pine", "Rosé Pine", false, "#EBBCBA", "#191724", "#26233A",
            new[] { "#191724", "#EB6F92", "#9CCFD8", "#F6C177", "#31748F", "#C4A7E7", "#EBBCBA", "#E0DEF4" }),
        new("dracula", "Dracula", false, "#BD93F9", "#282A36", "#44475A",
            new[] { "#282A36", "#FF5555", "#50FA7B", "#F1FA8C", "#BD93F9", "#FF79C6", "#8BE9FD", "#F8F8F2" }),
        new("nord", "Nord", false, "#88C0D0", "#2E3440", "#3B4252",
            new[] { "#2E3440", "#BF616A", "#A3BE8C", "#EBCB8B", "#81A1C1", "#B48EAD", "#88C0D0", "#ECEFF4" }),
        new("one-dark", "One Dark", false, "#61AFEF", "#282C34", "#353B45",
            new[] { "#282C34", "#E06C75", "#98C379", "#E5C07B", "#61AFEF", "#C678DD", "#56B6C2", "#ABB2BF" }),
        new("night-owl", "Night Owl", false, "#82AAFF", "#011627", "#0B2942",
            new[] { "#011627", "#EF5350", "#22DA6E", "#ADDB67", "#82AAFF", "#C792EA", "#21C7A8", "#D6DEEB" }),
        new("solarized-dark", "Solarized Dark", false, "#268BD2", "#002B36", "#073642",
            new[] { "#002B36", "#DC322F", "#859900", "#B58900", "#268BD2", "#D33682", "#2AA198", "#EEE8D5" }),
        new("solarized-light", "Solarized Light", true, "#268BD2", "#FDF6E3", "#EEE8D5",
            new[] { "#FDF6E3", "#DC322F", "#859900", "#B58900", "#268BD2", "#D33682", "#2AA198", "#073642" }),
        new("light", "Unitoy Light", true, "#0067C0", "#F3F3F3", "#FFFFFF",
            new[] { "#F3F3F3", "#0067C0", "#0F7B0F", "#9D5D00", "#C42B1C", "#881798", "#0078D4", "#1B1B1B" })
    };

    public static ColorPalette GetById(string? id)
        => All.FirstOrDefault(p => string.Equals(p.Id, id, StringComparison.OrdinalIgnoreCase))
           ?? All[1]; // Angkor Night default
}
