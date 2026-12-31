using System.Globalization;
using Unitoy.Core.Native;

namespace Unitoy.Core.Services;

public static class HotkeyParser
{
    public static bool IsFunctionKey(uint virtualKey) => virtualKey is >= 0x70 and <= 0x87;

    public static bool TryParse(string gesture, out uint modifiers, out uint virtualKey)
    {
        modifiers = Win32Interop.MOD_NOREPEAT;
        virtualKey = 0;

        if (string.IsNullOrWhiteSpace(gesture)) return false;

        var parts = gesture.Split('+', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        if (parts.Length == 0) return false;

        foreach (var raw in parts)
        {
            var token = raw.ToUpperInvariant();
            switch (token)
            {
                case "CTRL":
                case "CONTROL":
                    modifiers |= Win32Interop.MOD_CONTROL;
                    break;
                case "ALT":
                    modifiers |= Win32Interop.MOD_ALT;
                    break;
                case "SHIFT":
                    modifiers |= Win32Interop.MOD_SHIFT;
                    break;
                case "WIN":
                case "WINDOWS":
                    modifiers |= Win32Interop.MOD_WIN;
                    break;
                case "SPACE":
                    if (virtualKey != 0) return false;
                    virtualKey = 0x20;
                    break;
                case "LEFT":
                    if (virtualKey != 0) return false;
                    virtualKey = 0x25;
                    break;
                case "UP":
                    if (virtualKey != 0) return false;
                    virtualKey = 0x26;
                    break;
                case "RIGHT":
                    if (virtualKey != 0) return false;
                    virtualKey = 0x27;
                    break;
                case "DOWN":
                    if (virtualKey != 0) return false;
                    virtualKey = 0x28;
                    break;
                case "TAB":
                    if (virtualKey != 0) return false;
                    virtualKey = 0x09;
                    break;
                case "ENTER":
                    if (virtualKey != 0) return false;
                    virtualKey = 0x0D;
                    break;
                case "ESC":
                case "ESCAPE":
                    if (virtualKey != 0) return false;
                    virtualKey = 0x1B;
                    break;
                default:
                    if (virtualKey != 0) return false;
                    if (token.Length == 1 && token[0] is >= 'A' and <= 'Z')
                    {
                        virtualKey = token[0];
                    }
                    else if (token.Length == 1 && token[0] is >= '0' and <= '9')
                    {
                        virtualKey = token[0];
                    }
                    else if (token.StartsWith('F') &&
                             int.TryParse(token[1..], NumberStyles.None, CultureInfo.InvariantCulture, out int fNum) &&
                             fNum is >= 1 and <= 24)
                    {
                        virtualKey = (uint)(0x70 + (fNum - 1));
                    }
                    else
                    {
                        return false;
                    }
                    break;
            }
        }

        if (virtualKey == 0) return false;

        // Require at least one non-Shift modifier (Ctrl/Alt/Win) for regular keys so bare letters,
        // Space, Enter, Tab, or Shift+letter never hijack global Windows typing. Bare F1-F24 are allowed.
        bool hasPrimaryModifier = (modifiers & (Win32Interop.MOD_CONTROL | Win32Interop.MOD_ALT | Win32Interop.MOD_WIN)) != 0;
        if (!IsFunctionKey(virtualKey) && !hasPrimaryModifier)
        {
            return false;
        }

        return true;
    }

    /// <summary>
    /// Maps a Windows virtual-key code (non-modifier) to its canonical Unitoy hotkey token.
    /// </summary>
    public static bool TryGetKeyName(uint virtualKey, out string keyName)
    {
        if (virtualKey is >= (uint)'A' and <= (uint)'Z')
        {
            keyName = ((char)virtualKey).ToString();
            return true;
        }

        if (virtualKey is >= (uint)'0' and <= (uint)'9')
        {
            keyName = ((char)virtualKey).ToString();
            return true;
        }

        if (virtualKey is >= 0x70 and <= 0x87)
        {
            keyName = $"F{virtualKey - 0x70 + 1}";
            return true;
        }

        keyName = virtualKey switch
        {
            0x20 => "Space",
            0x25 => "Left",
            0x26 => "Up",
            0x27 => "Right",
            0x28 => "Down",
            0x09 => "Tab",
            0x0D => "Enter",
            _ => string.Empty
        };

        return keyName.Length > 0;
    }

    /// <summary>
    /// Formats captured modifiers and a virtual key into a canonical gesture string
    /// (e.g. "Win+Ctrl+Shift+H") guaranteed to round-trip through TryParse.
    /// </summary>
    public static bool TryFormatGesture(bool win, bool ctrl, bool alt, bool shift, uint virtualKey, out string gesture)
    {
        gesture = string.Empty;
        if (!TryGetKeyName(virtualKey, out var keyName))
            return false;

        var parts = new List<string>(5);
        if (win) parts.Add("Win");
        if (ctrl) parts.Add("Ctrl");
        if (alt) parts.Add("Alt");
        if (shift) parts.Add("Shift");
        parts.Add(keyName);

        gesture = string.Join('+', parts);
        return TryParse(gesture, out _, out _);
    }

    /// <summary>
    /// Splits a gesture string into display keycap tokens (e.g. ["Win", "Shift", "H"]).
    /// </summary>
    public static IReadOnlyList<string> SplitKeyCaps(string? gesture)
    {
        if (string.IsNullOrWhiteSpace(gesture)) return Array.Empty<string>();
        return gesture.Split('+', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
    }
}
