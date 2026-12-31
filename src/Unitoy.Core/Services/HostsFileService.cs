using System.Net;
using System.Text;
using System.Text.RegularExpressions;
using Unitoy.Core.Models;

namespace Unitoy.Core.Services;

public static partial class HostsFileService
{
    public static string DefaultHostsPath =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System), "drivers", "etc", "hosts");

    public static string DefaultBackupDirectory =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Unitoy", "HostsBackups");

    [GeneratedRegex(@"^[A-Za-z0-9](?:[A-Za-z0-9\-_]{0,61}[A-Za-z0-9])?(?:\.[A-Za-z0-9](?:[A-Za-z0-9\-_]{0,61}[A-Za-z0-9])?)*\.?$", RegexOptions.Compiled)]
    private static partial Regex HostnameRegex();

    public static List<HostEntry> Parse(string content)
    {
        var result = new List<HostEntry>();
        if (content is null) return result;

        var normalized = content.Replace("\r\n", "\n").Replace("\r", "\n");
        var lines = normalized.Split('\n');

        // Trim a single trailing empty line introduced by trailing newline so we don't duplicate blank lines on round-trip
        int count = lines.Length;
        if (count > 0 && lines[count - 1].Length == 0)
        {
            count--;
        }

        for (int i = 0; i < count; i++)
        {
            var raw = lines[i];
            if (TryParseEntryLine(raw, out var entry))
            {
                result.Add(entry);
            }
            else
            {
                result.Add(new HostEntry
                {
                    Kind = HostLineKind.CommentOrBlank,
                    Enabled = false,
                    RawLine = raw
                });
            }
        }

        return result;
    }

    private static bool TryParseEntryLine(string raw, out HostEntry entry)
    {
        entry = default!;
        var trimmed = raw.Trim();
        if (string.IsNullOrEmpty(trimmed)) return false;

        bool enabled = true;
        string working = trimmed;

        if (working.StartsWith('#'))
        {
            enabled = false;
            working = working[1..].TrimStart();
            if (string.IsNullOrEmpty(working) || working.StartsWith('#')) return false;
        }

        string comment = string.Empty;
        int commentIdx = working.IndexOf('#');
        if (commentIdx >= 0)
        {
            comment = working[(commentIdx + 1)..].Trim();
            working = working[..commentIdx].TrimEnd();
        }

        var tokens = working.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
        if (tokens.Length < 2) return false;

        string address = tokens[0];
        if (!IsValidIpAddress(address)) return false;

        // Every hostname token must look like a valid hostname (so commented prose like "# 127.0.0.1 is the loopback" is not misclassified)
        for (int i = 1; i < tokens.Length; i++)
        {
            if (!IsValidHostToken(tokens[i]))
            {
                return false;
            }
        }

        // For disabled lines, avoid misclassifying standard Windows sample prose such as "# 127.0.0.1 localhost" is fine,
        // while "# 102.54.94.97 rhino.acme.com # source server" is also a valid disabled entry.
        var hosts = string.Join(' ', tokens.Skip(1));

        entry = new HostEntry
        {
            Kind = HostLineKind.Entry,
            Enabled = enabled,
            Address = address,
            Hosts = hosts,
            Comment = comment,
            RawLine = raw
        };
        return true;
    }

    public static string Serialize(IEnumerable<HostEntry> entries)
    {
        var sb = new StringBuilder();
        foreach (var item in entries)
        {
            if (item.Kind == HostLineKind.CommentOrBlank)
            {
                sb.Append(item.RawLine).Append("\r\n");
            }
            else
            {
                var line = FormatEntry(item);
                sb.Append(line).Append("\r\n");
            }
        }
        return sb.ToString();
    }

    public static string FormatEntry(HostEntry entry)
    {
        var prefix = entry.Enabled ? string.Empty : "# ";
        var addr = entry.Address.Trim();
        var hosts = string.Join(' ', entry.GetHostNames());
        var comment = (entry.Comment ?? string.Empty)
            .Replace("\r\n", " ")
            .Replace("\r", " ")
            .Replace("\n", " ")
            .Trim();

        string body = addr.Length < 16
            ? $"{addr.PadRight(16)}{hosts}"
            : $"{addr} {hosts}";

        return string.IsNullOrEmpty(comment)
            ? $"{prefix}{body}"
            : $"{prefix}{body} # {comment}";
    }

    public static bool IsValidIpAddress(string? address)
    {
        if (string.IsNullOrWhiteSpace(address)) return false;
        var trimmed = address.Trim();
        if (trimmed.Contains(':'))
        {
            return IPAddress.TryParse(trimmed, out var ip6) &&
                   ip6.AddressFamily == System.Net.Sockets.AddressFamily.InterNetworkV6;
        }

        // Strict dotted-quad IPv4 check so shorthand like "2.0" or "127.1" (common in comments like "# 2.0 release")
        // is not accepted as an IP address by IPAddress.TryParse.
        var octets = trimmed.Split('.');
        if (octets.Length != 4) return false;
        foreach (var part in octets)
        {
            if (part.Length is 0 or > 3) return false;
            foreach (char ch in part)
            {
                if (ch is < '0' or > '9') return false;
            }
            if (!byte.TryParse(part, System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out _))
                return false;
        }

        return IPAddress.TryParse(trimmed, out var ip4) &&
               ip4.AddressFamily == System.Net.Sockets.AddressFamily.InterNetwork;
    }

    public static bool IsValidHostToken(string? token)
    {
        if (string.IsNullOrWhiteSpace(token)) return false;
        if (token.Length > 253) return false;
        return HostnameRegex().IsMatch(token);
    }

    public static HostValidationResult ValidateEntry(string? address, string? hosts)
    {
        if (!IsValidIpAddress(address))
            return new HostValidationResult(false, "Hosts.Error.InvalidIp");

        if (string.IsNullOrWhiteSpace(hosts))
            return new HostValidationResult(false, "Hosts.Error.EmptyHosts");

        var tokens = hosts.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        if (tokens.Length == 0)
            return new HostValidationResult(false, "Hosts.Error.EmptyHosts");

        foreach (var token in tokens)
        {
            if (!IsValidHostToken(token))
                return new HostValidationResult(false, "Hosts.Error.InvalidHost");
        }

        return new HostValidationResult(true);
    }

    public static HashSet<string> FindDuplicateHosts(IEnumerable<HostEntry> entries)
    {
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var duplicates = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var entry in entries)
        {
            if (entry.Kind != HostLineKind.Entry || !entry.Enabled) continue;
            foreach (var host in entry.GetHostNames())
            {
                if (!seen.Add(host))
                {
                    duplicates.Add(host);
                }
            }
        }

        return duplicates;
    }

    public static List<HostEntry> LoadFromDisk(string? path = null)
    {
        var target = path ?? DefaultHostsPath;
        if (!File.Exists(target))
            return new List<HostEntry>();

        var content = File.ReadAllText(target, Encoding.UTF8);
        return Parse(content);
    }

    public static string? CreateBackup(string? sourcePath = null, string? backupDir = null)
    {
        var src = sourcePath ?? DefaultHostsPath;
        if (!File.Exists(src)) return null;

        var dir = backupDir ?? DefaultBackupDirectory;
        Directory.CreateDirectory(dir);
        var stamp = DateTime.Now.ToString("yyyyMMdd-HHmmss-fff");
        var dest = Path.Combine(dir, $"hosts-{stamp}.bak");
        File.Copy(src, dest, overwrite: true);
        return dest;
    }

    public static void SaveDirect(string content, string? targetPath = null, bool createBackup = true, string? backupDir = null)
    {
        var target = targetPath ?? DefaultHostsPath;
        if (createBackup && File.Exists(target))
        {
            try { CreateBackup(target, backupDir); } catch { }
        }

        // Clear ReadOnly attribute if set by security/AV software so write succeeds
        if (File.Exists(target))
        {
            try
            {
                var attrs = File.GetAttributes(target);
                if ((attrs & FileAttributes.ReadOnly) != 0)
                {
                    File.SetAttributes(target, attrs & ~FileAttributes.ReadOnly);
                }
            }
            catch
            {
                // Best effort; let WriteAllText report real permission errors
            }
        }

        // Write with UTF-8 without BOM (standard Windows hosts format)
        File.WriteAllText(target, content, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
    }

    public static bool WriteFromStagedFile(string stagedPath, string? targetPath = null, bool createBackup = true, string? backupDir = null)
    {
        if (string.IsNullOrWhiteSpace(stagedPath) || !File.Exists(stagedPath))
            return false;

        // Safety check: only accept our unitoy-hosts-*.tmp file from a Temp directory
        // (handles cross-user UAC elevation where the admin account has a different %TEMP% path)
        string fullStaged = Path.GetFullPath(stagedPath);
        string fileName = Path.GetFileName(fullStaged);
        if (!fileName.StartsWith("unitoy-hosts-", StringComparison.OrdinalIgnoreCase) ||
            !fileName.EndsWith(".tmp", StringComparison.OrdinalIgnoreCase))
            return false;

        string fullTemp = Path.GetFullPath(Path.GetTempPath()).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        string? stagedDir = Path.GetDirectoryName(fullStaged)?.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        if (string.IsNullOrEmpty(stagedDir))
            return false;

        string winTemp = Path.GetFullPath(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "Temp"))
            .TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);

        bool inCurrentTemp = string.Equals(stagedDir, fullTemp, StringComparison.OrdinalIgnoreCase);
        bool inWinTemp = string.Equals(stagedDir, winTemp, StringComparison.OrdinalIgnoreCase);
        bool inUserTemp = IsUserLocalTempDirectory(stagedDir);
        if (!inCurrentTemp && !inWinTemp && !inUserTemp)
            return false;

        var content = File.ReadAllText(fullStaged, Encoding.UTF8);
        SaveDirect(content, targetPath, createBackup, backupDir);

        try { File.Delete(fullStaged); } catch { }
        return true;
    }

    private static bool IsUserLocalTempDirectory(string dir)
    {
        // Matches e.g. C:\Users\<user>\AppData\Local\Temp (cross-user UAC elevation)
        const string suffix = @"\AppData\Local\Temp";
        if (!dir.EndsWith(suffix, StringComparison.OrdinalIgnoreCase))
            return false;

        string profilePrefix = dir[..^suffix.Length];
        string? usersRoot = Path.GetDirectoryName(profilePrefix);
        string? driveRoot = Path.GetPathRoot(dir)?.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        if (string.IsNullOrEmpty(usersRoot) || string.IsNullOrEmpty(driveRoot))
            return false;

        return string.Equals(usersRoot, driveRoot + @"\Users", StringComparison.OrdinalIgnoreCase);
    }
}
