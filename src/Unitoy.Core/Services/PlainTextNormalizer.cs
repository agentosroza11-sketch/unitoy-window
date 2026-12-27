using System.Text;

namespace Unitoy.Core.Services;

public static class PlainTextNormalizer
{
    public static string Normalize(string input, bool normalizeKhmerWhitespace = true)
    {
        if (string.IsNullOrEmpty(input)) return string.Empty;

        var text = input.Replace("\r\n", "\n").Replace("\r", "\n");
        if (!normalizeKhmerWhitespace)
        {
            return text.Replace("\n", Environment.NewLine);
        }

        // Preserve Khmer zero-width space (U+200B) and zero-width non-joiner (U+200C),
        // normalize non-breaking spaces (U+00A0) and trim trailing line spaces.
        var sb = new StringBuilder(text.Length);
        var lines = text.Split('\n');
        for (int i = 0; i < lines.Length; i++)
        {
            var line = lines[i].Replace('\u00A0', ' ').TrimEnd(' ', '\t');
            sb.Append(line);
            if (i < lines.Length - 1)
            {
                sb.Append(Environment.NewLine);
            }
        }
        return sb.ToString();
    }
}
