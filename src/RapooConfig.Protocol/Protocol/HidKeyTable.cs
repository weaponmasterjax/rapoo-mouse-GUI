namespace RapooConfig.Protocol.Protocol;

public sealed record HidKeyEntry(byte UsageCode, string Name, string Category);

/// <summary>
/// USB HID Usage Page 0x07 Keyboard keycodes used in Rapoo flash key bindings and macros.
/// </summary>
public static class HidKeyTable
{
    public static readonly IReadOnlyList<HidKeyEntry> AllKeys =
    [
        // Letters
        new(0x04, "A", "Letters"), new(0x05, "B", "Letters"), new(0x06, "C", "Letters"),
        new(0x07, "D", "Letters"), new(0x08, "E", "Letters"), new(0x09, "F", "Letters"),
        new(0x0A, "G", "Letters"), new(0x0B, "H", "Letters"), new(0x0C, "I", "Letters"),
        new(0x0D, "J", "Letters"), new(0x0E, "K", "Letters"), new(0x0F, "L", "Letters"),
        new(0x10, "M", "Letters"), new(0x11, "N", "Letters"), new(0x12, "O", "Letters"),
        new(0x13, "P", "Letters"), new(0x14, "Q", "Letters"), new(0x15, "R", "Letters"),
        new(0x16, "S", "Letters"), new(0x17, "T", "Letters"), new(0x18, "U", "Letters"),
        new(0x19, "V", "Letters"), new(0x1A, "W", "Letters"), new(0x1B, "X", "Letters"),
        new(0x1C, "Y", "Letters"), new(0x1D, "Z", "Letters"),

        // Digits
        new(0x1E, "1", "Digits"), new(0x1F, "2", "Digits"), new(0x20, "3", "Digits"),
        new(0x21, "4", "Digits"), new(0x22, "5", "Digits"), new(0x23, "6", "Digits"),
        new(0x24, "7", "Digits"), new(0x25, "8", "Digits"), new(0x26, "9", "Digits"),
        new(0x27, "0", "Digits"),

        // Control & Editing
        new(0x28, "Enter", "Control"), new(0x29, "Esc", "Control"), new(0x2A, "Backspace", "Control"),
        new(0x2B, "Tab", "Control"), new(0x2C, "Space", "Control"),
        new(0x2D, "-", "Symbols"), new(0x2E, "=", "Symbols"),
        new(0x2F, "[", "Symbols"), new(0x30, "]", "Symbols"), new(0x31, "\\", "Symbols"),
        new(0x33, ";", "Symbols"), new(0x34, "'", "Symbols"), new(0x35, "`", "Symbols"),
        new(0x36, ",", "Symbols"), new(0x37, ".", "Symbols"), new(0x38, "/", "Symbols"),
        new(0x39, "CapsLock", "Control"),

        // Function Keys
        new(0x3A, "F1", "Function"), new(0x3B, "F2", "Function"), new(0x3C, "F3", "Function"),
        new(0x3D, "F4", "Function"), new(0x3E, "F5", "Function"), new(0x3F, "F6", "Function"),
        new(0x40, "F7", "Function"), new(0x41, "F8", "Function"), new(0x42, "F9", "Function"),
        new(0x43, "F10", "Function"), new(0x44, "F11", "Function"), new(0x45, "F12", "Function"),

        // Navigation
        new(0x46, "PrintScreen", "Navigation"), new(0x47, "ScrollLock", "Navigation"),
        new(0x48, "Pause", "Navigation"), new(0x49, "Insert", "Navigation"),
        new(0x4A, "Home", "Navigation"), new(0x4B, "PageUp", "Navigation"),
        new(0x4C, "Delete", "Navigation"), new(0x4D, "End", "Navigation"),
        new(0x4E, "PageDown", "Navigation"), new(0x4F, "Right", "Navigation"),
        new(0x50, "Left", "Navigation"), new(0x51, "Down", "Navigation"),
        new(0x52, "Up", "Navigation"),

        // Numpad
        new(0x53, "NumLock", "Numpad"), new(0x54, "Num /", "Numpad"),
        new(0x55, "Num *", "Numpad"), new(0x56, "Num -", "Numpad"),
        new(0x57, "Num +", "Numpad"), new(0x58, "Num Enter", "Numpad"),
        new(0x59, "Num 1", "Numpad"), new(0x5A, "Num 2", "Numpad"),
        new(0x5B, "Num 3", "Numpad"), new(0x5C, "Num 4", "Numpad"),
        new(0x5D, "Num 5", "Numpad"), new(0x5E, "Num 6", "Numpad"),
        new(0x5F, "Num 7", "Numpad"), new(0x60, "Num 8", "Numpad"),
        new(0x61, "Num 9", "Numpad"), new(0x62, "Num 0", "Numpad"),
        new(0x63, "Num .", "Numpad"),

        // Modifiers (for macros)
        new(0xE0, "Left Ctrl", "Modifiers"), new(0xE1, "Left Shift", "Modifiers"),
        new(0xE2, "Left Alt", "Modifiers"), new(0xE3, "Left Win", "Modifiers"),
        new(0xE4, "Right Ctrl", "Modifiers"), new(0xE5, "Right Shift", "Modifiers"),
        new(0xE6, "Right Alt", "Modifiers"), new(0xE7, "Right Win", "Modifiers"),
    ];

    private static readonly Dictionary<byte, string> CodeToName =
        AllKeys.ToDictionary(k => k.UsageCode, k => k.Name);

    public static string GetName(byte usageCode) =>
        CodeToName.TryGetValue(usageCode, out var name) ? name : $"HID(0x{usageCode:X2})";
}
