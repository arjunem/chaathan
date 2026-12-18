namespace Chaathan.Core;

[Flags]
public enum HotkeyModifiers { None = 0, Alt = 1, Ctrl = 2, Shift = 4, Win = 8 }

/// <summary>A global shortcut written as text, e.g. "Ctrl+Alt+D".</summary>
/// <param name="Key">A letter, a digit or F1-F24, in upper case.</param>
public sealed record Hotkey(HotkeyModifiers Modifiers, string Key)
{
    /// <summary>Reads "Ctrl+Alt+D" (any order and case; Control, Windows also work). It needs at
    /// least one of Ctrl, Alt or Win, so a plain key can't be taken from every app.</summary>
    public static Hotkey? Parse(string? text)
    {
        if (string.IsNullOrWhiteSpace(text)) return null;
        var modifiers = HotkeyModifiers.None;
        string? key = null;
        foreach (var raw in text.Split('+', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            var part = raw.ToUpperInvariant();
            var modifier = part switch
            {
                "CTRL" or "CONTROL" => HotkeyModifiers.Ctrl,
                "ALT" => HotkeyModifiers.Alt,
                "SHIFT" => HotkeyModifiers.Shift,
                "WIN" or "WINDOWS" => HotkeyModifiers.Win,
                _ => HotkeyModifiers.None,
            };
            if (modifier != HotkeyModifiers.None)
            {
                modifiers |= modifier;
                continue;
            }
            if (key is not null || !IsKey(part)) return null;
            key = part;
        }
        if (key is null || (modifiers & (HotkeyModifiers.Ctrl | HotkeyModifiers.Alt | HotkeyModifiers.Win)) == 0)
            return null;
        return new Hotkey(modifiers, key);
    }

    public override string ToString()
    {
        var parts = new List<string>();
        if (Modifiers.HasFlag(HotkeyModifiers.Ctrl)) parts.Add("Ctrl");
        if (Modifiers.HasFlag(HotkeyModifiers.Alt)) parts.Add("Alt");
        if (Modifiers.HasFlag(HotkeyModifiers.Shift)) parts.Add("Shift");
        if (Modifiers.HasFlag(HotkeyModifiers.Win)) parts.Add("Win");
        parts.Add(Key);
        return string.Join('+', parts);
    }

    private static bool IsKey(string part) =>
        part.Length == 1 && char.IsAsciiLetterOrDigit(part[0])
        || part.Length is 2 or 3 && part[0] == 'F' && int.TryParse(part[1..], out var n) && n is >= 1 and <= 24;
}
