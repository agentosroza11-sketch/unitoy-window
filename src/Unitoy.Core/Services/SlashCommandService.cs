using System.Text.RegularExpressions;
using Unitoy.Core.Models;

namespace Unitoy.Core.Services;

public static partial class SlashCommandService
{
    [GeneratedRegex(@"^/[a-z0-9][a-z0-9\-_]{0,23}$", RegexOptions.Compiled)]
    private static partial Regex TriggerRegex();

    [GeneratedRegex(@"^(?:localhost(?::\d{1,5})?|(?:[A-Za-z0-9](?:[A-Za-z0-9\-]{0,61}[A-Za-z0-9])?\.)+[A-Za-z]{2,15}(?::\d{1,5})?|(?:\d{1,3}\.){3}\d{1,3}(?::\d{1,5})?)(?:/[^\s]*)?$", RegexOptions.Compiled | RegexOptions.IgnoreCase)]
    private static partial Regex BareDomainRegex();

    [GeneratedRegex(@"^(?:\d{1,3}\.){3}\d{1,3}(?::\d{1,5})?(?:/[^\s]*)?$", RegexOptions.Compiled)]
    private static partial Regex BareIpv4Regex();

    public static IReadOnlyList<SlashCommandDefinition> BuiltInCommands { get; } = new List<SlashCommandDefinition>
    {
        // Search
        new("/google",   "Google Search",        "https://www.google.com/search?q={q}",                              "Web",       "\uE774", Aliases: new[] { "g" }),

        // AI Chats
        new("/gpt",      "ChatGPT",              "https://chatgpt.com/?q={q}",                                       "AI",        "\uE99A"),
        new("/gemini",   "Google Gemini",        "https://gemini.google.com/app",                                    "AI",        "\uE945", CopyPromptToClipboard: true, AutoSubmitTitleHint: "Gemini"),
        new("/deepseek", "DeepSeek Chat",        "https://chat.deepseek.com/",                                       "AI",        "\uE99A", CopyPromptToClipboard: true, AutoSubmitTitleHint: "DeepSeek"),
        new("/claude",   "Claude AI",            "https://claude.ai/new?q={q}",                                      "AI",        "\uE99A"),
        new("/pplx",     "Perplexity AI",        "https://www.perplexity.ai/search?q={q}",                           "AI",        "\uE721", Aliases: new[] { "/perplexity" }),
        new("/grok",     "Grok AI",              "https://grok.com/?q={q}",                                          "AI",        "\uE99A"),

        // Khmer <-> English Translate
        new("/tr",       "Translate → Khmer",    "https://translate.google.com/?sl=auto&tl=km&text={q}&op=translate","Translate", "\uE8C1"),
        new("/tren",     "Translate → English",  "https://translate.google.com/?sl=auto&tl=en&text={q}&op=translate","Translate", "\uE8C1"),

        // Media & Knowledge
        new("/yt",       "YouTube",              "https://www.youtube.com/results?search_query={q}",                 "Web",       "\uE714", Aliases: new[] { "yt" }),
        new("/wiki",     "Wikipedia",            "https://en.wikipedia.org/wiki/Special:Search?search={q}",          "Web",       "\uE736", Aliases: new[] { "w" }),
        new("/maps",     "Google Maps",          "https://www.google.com/maps/search/{q}",                           "Web",       "\uE707"),
        new("/img",      "Google Images",        "https://www.google.com/search?tbm=isch&q={q}",                     "Web",       "\uEB9F"),
        new("/reddit",   "Reddit",               "https://www.reddit.com/search/?q={q}",                             "Web",       "\uE8F2"),

        // Developer Search
        new("/gh",       "GitHub",               "https://github.com/search?q={q}",                                  "Dev",       "\uE943", Aliases: new[] { "gh" }),
        new("/so",       "Stack Overflow",       "https://stackoverflow.com/search?q={q}",                           "Dev",       "\uE943"),
        new("/npm",      "npm Registry",         "https://www.npmjs.com/search?q={q}",                               "Dev",       "\uE7B8"),
        new("/nuget",    "NuGet Packages",       "https://www.nuget.org/packages?q={q}",                             "Dev",       "\uE7B8"),
        new("/mdn",      "MDN Web Docs",         "https://developer.mozilla.org/en-US/search?q={q}",                 "Dev",       "\uE82D"),

        // Quick Terminal
        new("/cmd",      "Command Prompt",       string.Empty,                                                       "Terminal",  "\uE756", Kind: SlashCommandKind.CommandPrompt),
        new("/ps",       "PowerShell",           string.Empty,                                                       "Terminal",  "\uE756", Kind: SlashCommandKind.PowerShell)
    };

    public static IReadOnlyList<SlashCommandDefinition> GetAllCommands(IEnumerable<CustomSlashCommand>? customCommands = null)
    {
        if (customCommands is null) return BuiltInCommands;

        var map = new Dictionary<string, SlashCommandDefinition>(StringComparer.OrdinalIgnoreCase);
        var order = new List<string>();

        foreach (var builtIn in BuiltInCommands)
        {
            map[builtIn.Trigger] = builtIn;
            order.Add(builtIn.Trigger);
        }

        foreach (var c in customCommands)
        {
            var trig = NormalizeTrigger(c.Trigger);
            if (!TriggerRegex().IsMatch(trig) || string.IsNullOrWhiteSpace(c.UrlTemplate)) continue;

            var def = new SlashCommandDefinition(
                Trigger: trig,
                Title: string.IsNullOrWhiteSpace(c.Title) ? trig : c.Title.Trim(),
                UrlTemplate: c.UrlTemplate.Trim(),
                Category: "Web",
                Glyph: "\uE774",
                CopyPromptToClipboard: c.CopyPromptToClipboard,
                Kind: SlashCommandKind.WebUrl,
                IsCustom: true);

            if (!map.ContainsKey(trig)) order.Add(trig);
            map[trig] = def;
        }

        return order.Select(k => map[k]).ToList();
    }

    public static IReadOnlyList<SlashCommandMatch> Match(string? rawQuery, IEnumerable<CustomSlashCommand>? customCommands = null)
    {
        var results = new List<SlashCommandMatch>();
        if (string.IsNullOrWhiteSpace(rawQuery)) return results;

        var trimmedStart = rawQuery.TrimStart();
        var commands = GetAllCommands(customCommands);

        // 1. Slash command syntax: /trigger [query]
        if (trimmedStart.StartsWith('/'))
        {
            int spaceIdx = trimmedStart.IndexOf(' ');
            if (spaceIdx < 0)
            {
                // Discovery / filter mode: "/" or "/g" or "/deep"
                var prefix = trimmedStart.ToLowerInvariant();
                foreach (var cmd in commands)
                {
                    int score = ScoreSlashPrefix(cmd, prefix);
                    if (score > 0)
                    {
                        var target = ResolveTarget(cmd, string.Empty);
                        // Exact terminal commands (/cmd, /ps) can launch immediately on Enter even without trailing args
                        bool exactTerminal = cmd.Kind != SlashCommandKind.WebUrl &&
                            cmd.Trigger.Equals(prefix, StringComparison.OrdinalIgnoreCase);
                        results.Add(new SlashCommandMatch(cmd, string.Empty, target, IsCompleteCommand: exactTerminal, Score: score));
                    }
                }
                return results.OrderByDescending(r => r.Score).ThenBy(r => r.Command.Trigger, StringComparer.OrdinalIgnoreCase).ToList();
            }

            string token = trimmedStart[..spaceIdx];
            string arg = trimmedStart[(spaceIdx + 1)..].Trim();

            var exact = commands.FirstOrDefault(c =>
                c.Trigger.Equals(token, StringComparison.OrdinalIgnoreCase) ||
                (c.Aliases is not null && c.Aliases.Any(a => a.StartsWith('/') && a.Equals(token, StringComparison.OrdinalIgnoreCase))));

            if (exact is not null)
            {
                string resolved = ResolveTarget(exact, arg);
                bool isComplete = !string.IsNullOrEmpty(arg) || exact.Kind != SlashCommandKind.WebUrl;
                results.Add(new SlashCommandMatch(exact, arg, resolved, IsCompleteCommand: isComplete, Score: 120));
            }

            return results;
        }

        // 2. Legacy non-slash shorthand prefixes (g, yt, gh, w) followed by a space and query
        int firstSpace = trimmedStart.IndexOf(' ');
        if (firstSpace > 0)
        {
            string head = trimmedStart[..firstSpace];
            string arg = trimmedStart[(firstSpace + 1)..].Trim();
            if (!string.IsNullOrEmpty(arg))
            {
                var legacy = commands.FirstOrDefault(c =>
                    c.Aliases is not null &&
                    c.Aliases.Any(a => !a.StartsWith('/') && a.Equals(head, StringComparison.OrdinalIgnoreCase)));

                if (legacy is not null)
                {
                    results.Add(new SlashCommandMatch(legacy, arg, ResolveTarget(legacy, arg), IsCompleteCommand: true, Score: 105));
                }
            }
        }

        return results;
    }

    public static string ResolveTarget(SlashCommandDefinition cmd, string queryText)
    {
        if (cmd.Kind != SlashCommandKind.WebUrl)
        {
            return queryText;
        }

        if (string.IsNullOrWhiteSpace(queryText))
        {
            // Strip query placeholders when opening the home page directly
            string stripped = cmd.UrlTemplate
                .Replace("{q}", "", StringComparison.OrdinalIgnoreCase)
                .Replace("{0}", "", StringComparison.Ordinal);
            if (Uri.TryCreate(stripped, UriKind.Absolute, out var uri))
            {
                string path = uri.AbsolutePath.TrimEnd('/');
                string cleanPath = path is "/search" or "/results" ? "/" : uri.AbsolutePath;
                return $"{uri.Scheme}://{uri.Authority}{cleanPath}";
            }
            return cmd.UrlTemplate;
        }

        string encoded = Uri.EscapeDataString(queryText);
        if (cmd.UrlTemplate.Contains("{q}", StringComparison.OrdinalIgnoreCase))
            return cmd.UrlTemplate.Replace("{q}", encoded, StringComparison.OrdinalIgnoreCase);
        if (cmd.UrlTemplate.Contains("{0}", StringComparison.Ordinal))
            return cmd.UrlTemplate.Replace("{0}", encoded, StringComparison.Ordinal);

        return cmd.UrlTemplate;
    }

    public static bool TryParseDirectUrl(string? rawQuery, out string normalizedUrl)
    {
        normalizedUrl = string.Empty;
        if (string.IsNullOrWhiteSpace(rawQuery)) return false;

        var q = rawQuery.Trim();
        if (q.Contains(' ') || q.StartsWith('/') || q.Contains('\\')) return false;

        if (q.StartsWith("http://", StringComparison.OrdinalIgnoreCase) ||
            q.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
        {
            if (Uri.TryCreate(q, UriKind.Absolute, out var abs) && !string.IsNullOrWhiteSpace(abs.Host))
            {
                normalizedUrl = abs.AbsoluteUri;
                return true;
            }
            return false;
        }

        if (BareDomainRegex().IsMatch(q))
        {
            string scheme = q.StartsWith("localhost", StringComparison.OrdinalIgnoreCase) ||
                            BareIpv4Regex().IsMatch(q)
                ? "http://"
                : "https://";

            if (Uri.TryCreate(scheme + q, UriKind.Absolute, out var uri))
            {
                normalizedUrl = uri.AbsoluteUri;
                return true;
            }
        }

        return false;
    }

    public static string NormalizeTrigger(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw)) return string.Empty;
        var t = raw.Trim().ToLowerInvariant();
        if (!t.StartsWith('/')) t = "/" + t;
        return t;
    }

    public static SlashCommandValidationResult ValidateCustomCommand(string? trigger, string? title, string? urlTemplate)
    {
        var norm = NormalizeTrigger(trigger);
        if (!TriggerRegex().IsMatch(norm))
            return new SlashCommandValidationResult(false, "Launcher.Custom.ErrTrigger", norm);

        if (string.IsNullOrWhiteSpace(title))
            return new SlashCommandValidationResult(false, "Launcher.Custom.ErrTitle", norm);

        if (string.IsNullOrWhiteSpace(urlTemplate))
            return new SlashCommandValidationResult(false, "Launcher.Custom.ErrUrl", norm);

        var testUrl = urlTemplate.Trim()
            .Replace("{q}", "test", StringComparison.OrdinalIgnoreCase)
            .Replace("{0}", "test", StringComparison.Ordinal);

        if (!Uri.TryCreate(testUrl, UriKind.Absolute, out var uri) ||
            (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps))
        {
            return new SlashCommandValidationResult(false, "Launcher.Custom.ErrUrl", norm);
        }

        return new SlashCommandValidationResult(true, null, norm);
    }

    private static int ScoreSlashPrefix(SlashCommandDefinition cmd, string prefix)
    {
        if (prefix == "/") return 110;
        if (cmd.Trigger.Equals(prefix, StringComparison.OrdinalIgnoreCase)) return 118;
        if (cmd.Trigger.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)) return 114;
        if (cmd.Aliases is not null && cmd.Aliases.Any(a => a.StartsWith('/') && a.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))) return 112;

        string bare = prefix.TrimStart('/');
        if (cmd.Title.Contains(bare, StringComparison.OrdinalIgnoreCase)) return 106;
        if (cmd.Category.Contains(bare, StringComparison.OrdinalIgnoreCase)) return 102;
        return 0;
    }
}
