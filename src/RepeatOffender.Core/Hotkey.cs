namespace RepeatOffender.Core;

// Turns "Ctrl+Alt+V" into what Windows' RegisterHotKey wants.
public static class Hotkey
{
    public const uint Alt = 1, Control = 2, Shift = 4, Win = 8;

    public static bool TryParse(string? gesture, out uint modifiers, out uint key)
    {
        modifiers = 0;
        key = 0;
        if (string.IsNullOrWhiteSpace(gesture)) return false;
        foreach (var raw in gesture.Split('+', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries))
        {
            var part = raw.ToUpperInvariant();
            var modifier = part switch { "CTRL" or "CONTROL" => Control, "ALT" => Alt, "SHIFT" => Shift, "WIN" => Win, _ => 0u };
            if (modifier != 0) { modifiers |= modifier; continue; }
            if (key != 0) return false;
            key = KeyCode(part);
            if (key == 0) return false;
        }
        // A key without a modifier would swallow ordinary typing.
        return key != 0 && modifiers != 0;
    }

    private static uint KeyCode(string part)
    {
        if (part.Length == 1 && char.IsAsciiLetterOrDigit(part[0])) return part[0];
        if (part.Length > 1 && part[0] == 'F' && int.TryParse(part[1..], out var f) && f is >= 1 and <= 24) return (uint)(0x6F + f);
        return part switch
        {
            "SPACE" => 0x20, "PAGEUP" => 0x21, "PAGEDOWN" => 0x22, "END" => 0x23, "HOME" => 0x24,
            "INSERT" or "INS" => 0x2D, "`" or "~" or "TILDE" => 0xC0,
            _ => 0
        };
    }
}
