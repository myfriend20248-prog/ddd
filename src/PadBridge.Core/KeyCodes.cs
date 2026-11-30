namespace PadBridge.Core;

/// <summary>
/// Input codes used in bindings. Keyboard keys use Windows virtual-key codes (VK_*), exactly as reported
/// by a WH_KEYBOARD_LL hook (so left/right modifiers are distinct: LShift=0xA0, RShift=0xA1, LCtrl=0xA2,
/// RCtrl=0xA3, LAlt=0xA4, RAlt=0xA5). Mouse buttons use VK_LBUTTON..VK_XBUTTON2. The wheel uses pseudo codes.
/// Names are case-insensitive. Canonical names (returned by GetName):
///   Letters "A".."Z", digits "0".."9" (alias "D0".."D9"), "F1".."F24",
///   "Space", "Enter", "Tab", "Escape" (alias "Esc"), "Backspace", "CapsLock",
///   "LShift", "RShift", "LCtrl", "RCtrl", "LAlt", "RAlt" (aliases "LeftShift", "LeftCtrl", "LControl", ...),
///   "Up", "Down", "Left", "Right", "Insert", "Delete", "Home", "End", "PageUp", "PageDown",
///   "Numpad0".."Numpad9", "NumpadAdd", "NumpadSubtract", "NumpadMultiply", "NumpadDivide", "NumpadDecimal",
///   "Semicolon", "Equals", "Comma", "Minus", "Period", "Slash", "Grave", "LBracket", "Backslash", "RBracket", "Quote",
///   "MouseLeft", "MouseRight", "MouseMiddle", "MouseX1", "MouseX2", "WheelUp", "WheelDown".
/// </summary>
public static class KeyCodes
{
    public const int MouseLeft = 0x01;
    public const int MouseRight = 0x02;
    public const int MouseMiddle = 0x04;
    public const int MouseX1 = 0x05;
    public const int MouseX2 = 0x06;
    /// <summary>Pseudo code: one wheel notch up. Treated as a short press (see InputMapper.OnWheel).</summary>
    public const int WheelUp = 0x1000;
    /// <summary>Pseudo code: one wheel notch down.</summary>
    public const int WheelDown = 0x1001;

    private static readonly Dictionary<string, int> NameToCode = new(StringComparer.OrdinalIgnoreCase);
    private static readonly Dictionary<int, string> CodeToName = new();

    static KeyCodes()
    {
        // Letters A..Z (VK 0x41..0x5A)
        for (var c = 'A'; c <= 'Z'; c++) Add(c.ToString(), c);
        // Digits 0..9 (VK 0x30..0x39), alias D0..D9
        for (var d = 0; d <= 9; d++)
        {
            Add(d.ToString(), 0x30 + d);
            Alias("D" + d, 0x30 + d);
        }
        // Function keys F1..F24 (VK 0x70..0x87)
        for (var f = 1; f <= 24; f++) Add("F" + f, 0x70 + f - 1);
        // Numpad 0..9 (VK 0x60..0x69)
        for (var n = 0; n <= 9; n++) Add("Numpad" + n, 0x60 + n);

        Add("Space", 0x20);
        Add("Enter", 0x0D); Alias("Return", 0x0D);
        Add("Tab", 0x09);
        Add("Escape", 0x1B); Alias("Esc", 0x1B);
        Add("Backspace", 0x08);
        Add("CapsLock", 0x14); Alias("Capital", 0x14);

        Add("LShift", 0xA0); Alias("LeftShift", 0xA0); Alias("Shift", 0xA0);
        Add("RShift", 0xA1); Alias("RightShift", 0xA1);
        Add("LCtrl", 0xA2); Alias("LeftCtrl", 0xA2); Alias("LControl", 0xA2); Alias("LeftControl", 0xA2); Alias("Ctrl", 0xA2); Alias("Control", 0xA2);
        Add("RCtrl", 0xA3); Alias("RightCtrl", 0xA3); Alias("RControl", 0xA3); Alias("RightControl", 0xA3);
        Add("LAlt", 0xA4); Alias("LeftAlt", 0xA4); Alias("LMenu", 0xA4); Alias("Alt", 0xA4);
        Add("RAlt", 0xA5); Alias("RightAlt", 0xA5); Alias("RMenu", 0xA5); Alias("AltGr", 0xA5);

        Add("Up", 0x26); Alias("ArrowUp", 0x26);
        Add("Down", 0x28); Alias("ArrowDown", 0x28);
        Add("Left", 0x25); Alias("ArrowLeft", 0x25);
        Add("Right", 0x27); Alias("ArrowRight", 0x27);
        Add("Insert", 0x2D); Alias("Ins", 0x2D);
        Add("Delete", 0x2E); Alias("Del", 0x2E);
        Add("Home", 0x24);
        Add("End", 0x23);
        Add("PageUp", 0x21); Alias("PgUp", 0x21); Alias("Prior", 0x21);
        Add("PageDown", 0x22); Alias("PgDn", 0x22); Alias("Next", 0x22);

        Add("NumpadMultiply", 0x6A); Alias("Multiply", 0x6A);
        Add("NumpadAdd", 0x6B); Alias("Add", 0x6B);
        Add("NumpadSubtract", 0x6D); Alias("Subtract", 0x6D);
        Add("NumpadDecimal", 0x6E); Alias("Decimal", 0x6E);
        Add("NumpadDivide", 0x6F); Alias("Divide", 0x6F);

        Add("Semicolon", 0xBA); Alias(";", 0xBA); Alias("Oem1", 0xBA);
        Add("Equals", 0xBB); Alias("=", 0xBB); Alias("Plus", 0xBB); Alias("OemPlus", 0xBB);
        Add("Comma", 0xBC); Alias(",", 0xBC); Alias("OemComma", 0xBC);
        Add("Minus", 0xBD); Alias("-", 0xBD); Alias("OemMinus", 0xBD);
        Add("Period", 0xBE); Alias(".", 0xBE); Alias("OemPeriod", 0xBE);
        Add("Slash", 0xBF); Alias("/", 0xBF); Alias("Oem2", 0xBF);
        Add("Grave", 0xC0); Alias("`", 0xC0); Alias("Tilde", 0xC0); Alias("Oem3", 0xC0);
        Add("LBracket", 0xDB); Alias("[", 0xDB); Alias("Oem4", 0xDB);
        Add("Backslash", 0xDC); Alias("\\", 0xDC); Alias("Oem5", 0xDC);
        Add("RBracket", 0xDD); Alias("]", 0xDD); Alias("Oem6", 0xDD);
        Add("Quote", 0xDE); Alias("'", 0xDE); Alias("Apostrophe", 0xDE); Alias("Oem7", 0xDE);

        Add("MouseLeft", MouseLeft); Alias("Mouse1", MouseLeft); Alias("LButton", MouseLeft); Alias("LMB", MouseLeft);
        Add("MouseRight", MouseRight); Alias("Mouse2", MouseRight); Alias("RButton", MouseRight); Alias("RMB", MouseRight);
        Add("MouseMiddle", MouseMiddle); Alias("Mouse3", MouseMiddle); Alias("MButton", MouseMiddle); Alias("MMB", MouseMiddle);
        Add("MouseX1", MouseX1); Alias("Mouse4", MouseX1); Alias("XButton1", MouseX1);
        Add("MouseX2", MouseX2); Alias("Mouse5", MouseX2); Alias("XButton2", MouseX2);
        Add("WheelUp", WheelUp); Alias("MouseWheelUp", WheelUp);
        Add("WheelDown", WheelDown); Alias("MouseWheelDown", WheelDown);
    }

    private static void Add(string name, int code)
    {
        NameToCode[name] = code;
        CodeToName[code] = name;
    }

    private static void Alias(string name, int code) => NameToCode.TryAdd(name, code);

    /// <summary>Parses a key name (case-insensitive, aliases allowed). Returns false for unknown names.</summary>
    public static bool TryParse(string? name, out int code)
    {
        code = 0;
        if (string.IsNullOrWhiteSpace(name)) return false;
        var trimmed = name.Trim();
        if (NameToCode.TryGetValue(trimmed, out code)) return true;

        // Raw "VK_0x41" / "0x41" form (what GetName returns for unnamed codes).
        var hex = trimmed;
        if (hex.StartsWith("VK_", StringComparison.OrdinalIgnoreCase)) hex = hex[3..];
        if (hex.StartsWith("0x", StringComparison.OrdinalIgnoreCase)
            && int.TryParse(hex[2..], System.Globalization.NumberStyles.HexNumber, null, out var raw)
            && raw is > 0 and <= 0xFE)
        {
            code = raw;
            return true;
        }

        code = 0;
        return false;
    }

    /// <summary>Canonical name for a code, or "VK_0x.." (hex) for codes without a name.</summary>
    public static string GetName(int code) =>
        CodeToName.TryGetValue(code, out var name) ? name : $"VK_0x{code:X2}";

    /// <summary>All canonical names (for UI pickers / docs).</summary>
    public static IReadOnlyCollection<string> CanonicalNames => CodeToName.Values;

    public static bool IsMouseButton(int code) => code is MouseLeft or MouseRight or MouseMiddle or MouseX1 or MouseX2;
    public static bool IsWheel(int code) => code is WheelUp or WheelDown;
}
