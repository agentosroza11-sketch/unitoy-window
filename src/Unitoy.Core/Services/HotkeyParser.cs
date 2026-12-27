using Unitoy.Core.Native;

namespace Unitoy.Core.Services;

public static class HotkeyParser
{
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
                    virtualKey = 0x20;
                    break;
                default:
                    if (token.Length == 1 && token[0] is >= 'A' and <= 'Z')
                    {
                        virtualKey = token[0];
                    }
                    else if (token.Length == 1 && token[0] is >= '0' and <= '9')
                    {
                        virtualKey = token[0];
                    }
                    else if (token.StartsWith('F') && int.TryParse(token[1..], out int fNum) && fNum is >= 1 and <= 24)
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

        return virtualKey != 0;
    }
}
