namespace Unitoy.Core.Models;

public enum SlashCommandKind
{
    WebUrl,
    CommandPrompt,
    PowerShell
}

public sealed record SlashCommandDefinition(
    string Trigger,
    string Title,
    string UrlTemplate,
    string Category,
    string Glyph,
    bool CopyPromptToClipboard = false,
    SlashCommandKind Kind = SlashCommandKind.WebUrl,
    string[]? Aliases = null,
    bool IsCustom = false,
    string? AutoSubmitTitleHint = null);

public sealed class CustomSlashCommand
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string Trigger { get; set; } = string.Empty;
    public string Title { get; set; } = string.Empty;
    public string UrlTemplate { get; set; } = string.Empty;
    public bool CopyPromptToClipboard { get; set; } = false;
}

public sealed record SlashCommandMatch(
    SlashCommandDefinition Command,
    string QueryText,
    string ResolvedTarget,
    bool IsCompleteCommand,
    int Score);

public sealed record SlashCommandValidationResult(bool IsValid, string? ErrorKey = null, string NormalizedTrigger = "");
