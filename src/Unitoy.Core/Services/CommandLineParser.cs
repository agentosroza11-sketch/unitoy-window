using System.Text;

namespace Unitoy.Core.Services;

public sealed record CliRequest(
    IReadOnlyList<string> ResizeFiles,
    IReadOnlyList<string> ForceDeleteFiles,
    bool StartMinimized,
    string? WriteHostsFile = null,
    bool SkipHostsBackup = false)
{
    public bool HasWork => ResizeFiles.Count > 0 || ForceDeleteFiles.Count > 0;
}

public static class CommandLineParser
{
    /// <summary>Splits a raw command-line string into tokens, honoring double quotes.</summary>
    public static IReadOnlyList<string> Split(string? commandLine)
    {
        var tokens = new List<string>();
        if (string.IsNullOrWhiteSpace(commandLine)) return tokens;

        var sb = new StringBuilder();
        bool inQuotes = false;
        bool hasToken = false;

        for (int i = 0; i < commandLine.Length; i++)
        {
            char c = commandLine[i];
            if (c == '\\' && i + 1 < commandLine.Length && commandLine[i + 1] == '"')
            {
                sb.Append('"');
                i++;
                hasToken = true;
            }
            else if (c == '"')
            {
                inQuotes = !inQuotes;
                hasToken = true;
            }
            else if (char.IsWhiteSpace(c) && !inQuotes)
            {
                if (hasToken)
                {
                    tokens.Add(sb.ToString());
                    sb.Clear();
                    hasToken = false;
                }
            }
            else
            {
                sb.Append(c);
                hasToken = true;
            }
        }

        if (hasToken) tokens.Add(sb.ToString());
        return tokens;
    }

    /// <summary>
    /// Parses: --minimized, --resize &lt;files...&gt;, --force-delete &lt;paths...&gt;, --write-hosts &lt;stagedFile&gt; [--no-backup].
    /// Tokens before the first flag (such as the executable path) are ignored.
    /// </summary>
    public static CliRequest Parse(IEnumerable<string> args)
    {
        var resize = new List<string>();
        var delete = new List<string>();
        bool minimized = false;
        string? writeHostsFile = null;
        bool skipHostsBackup = false;
        string? mode = null;

        foreach (var arg in args)
        {
            if (arg.Equals("--minimized", StringComparison.OrdinalIgnoreCase))
            {
                minimized = true;
                mode = null;
            }
            else if (arg.Equals("--resize", StringComparison.OrdinalIgnoreCase))
            {
                mode = "resize";
            }
            else if (arg.Equals("--force-delete", StringComparison.OrdinalIgnoreCase))
            {
                mode = "delete";
            }
            else if (arg.Equals("--write-hosts", StringComparison.OrdinalIgnoreCase))
            {
                mode = "write-hosts";
            }
            else if (arg.Equals("--no-backup", StringComparison.OrdinalIgnoreCase))
            {
                skipHostsBackup = true;
                mode = null;
            }
            else if (arg.StartsWith("--", StringComparison.Ordinal))
            {
                mode = null;
            }
            else if (mode == "resize" && File.Exists(arg))
            {
                resize.Add(arg);
            }
            else if (mode == "delete" && (File.Exists(arg) || Directory.Exists(arg)))
            {
                delete.Add(arg);
            }
            else if (mode == "write-hosts" && writeHostsFile is null)
            {
                writeHostsFile = arg;
                mode = null;
            }
        }

        return new CliRequest(resize, delete, minimized, writeHostsFile, skipHostsBackup);
    }
}
