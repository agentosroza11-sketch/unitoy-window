namespace Unitoy.Core.Models;

public enum HostLineKind
{
    Entry,
    CommentOrBlank
}

public sealed class HostEntry
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public HostLineKind Kind { get; set; } = HostLineKind.Entry;
    public bool Enabled { get; set; } = true;
    public string Address { get; set; } = string.Empty;
    public string Hosts { get; set; } = string.Empty;
    public string Comment { get; set; } = string.Empty;
    public string RawLine { get; set; } = string.Empty;

    public IReadOnlyList<string> GetHostNames()
    {
        if (Kind != HostLineKind.Entry || string.IsNullOrWhiteSpace(Hosts))
            return Array.Empty<string>();

        return Hosts.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
    }
}

public sealed record HostValidationResult(bool IsValid, string? ErrorKey = null);
