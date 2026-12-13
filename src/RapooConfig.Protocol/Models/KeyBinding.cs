namespace RapooConfig.Protocol.Models;

/// <summary>
/// Logical button IDs matching Rapoo layout JSON (key field) across all mouse families.
/// </summary>
public enum MouseButtonId
{
    Left = 0,
    Right = 1,
    Middle = 2,
    ForwardAlt = 3,
    BackAlt = 4,
    DpiPlus = 5,
    DpiMinus = 6,
    Forward = 7,
    Back = 8,
    Extra1 = 9,
    Extra2 = 10,
    ScrollUp = 11,
    ScrollDown = 12,
    Diy = 13,
    ScrollRight = 142,
    ScrollLeft = 143,
}

public enum KeyFunctionType
{
    Disabled = 0,
    LeftClick = 9,
    MiddleClick = 10,
    RightClick = 11,
    Forward = 12,
    Back = 13,
    Sniper = 26,
    Fire = 27,
    Macro = 29,
    KeyboardKey = 30,
    DpiCycle = 36,
    ScrollUp = 37,
    ScrollDown = 38,
    ScrollRight = 142,
    ScrollLeft = 143,
    DpiPlus = 39,
    DpiMinus = 40,
    MacroSwitch = 41,
    ReceiverPollingSwitch = 186,

    // Consumer Media HID functions (encoded as type 0x04)
    MediaPlayer = 18,
    MediaPlayPause = 19,
    MediaStop = 20,
    MediaPrevious = 21,
    MediaNext = 22,
    MediaVolumeDown = 23,
    MediaVolumeUp = 24,
    MediaMute = 25,
    MediaEmail = 198,
    MediaCalculator = 199,
    MediaMyComputer = 200,
}

[Flags]
public enum KeyModifiers : byte
{
    None = 0,
    LeftCtrl = 1 << 0,
    LeftShift = 1 << 1,
    LeftAlt = 1 << 2,
    LeftWin = 1 << 3,
    RightCtrl = 1 << 4,
    RightShift = 1 << 5,
    RightAlt = 1 << 6,
    RightWin = 1 << 7,
}

public sealed class KeyBinding
{
    public MouseButtonId ButtonId { get; set; }
    public KeyFunctionType Function { get; set; }

    /// <summary>
    /// USB HID Usage Page 0x07 keycode when Function == KeyboardKey.
    /// </summary>
    public byte HidKeyCode { get; set; }

    /// <summary>
    /// Modifier mask when Function == KeyboardKey.
    /// </summary>
    public KeyModifiers Modifiers { get; set; }

    /// <summary>
    /// Macro flash slot (0..10) when Function == Macro.
    /// </summary>
    public int MacroSlot { get; set; }

    /// <summary>
    /// Optional human-readable macro name for UI/local storage.
    /// </summary>
    public string MacroName { get; set; } = string.Empty;

    /// <summary>
    /// Raw flash bytes preserved if an unrecognized code is read.
    /// </summary>
    public byte[]? RawBytes { get; set; }

    public KeyBinding Clone() => new()
    {
        ButtonId = ButtonId,
        Function = Function,
        HidKeyCode = HidKeyCode,
        Modifiers = Modifiers,
        MacroSlot = MacroSlot,
        MacroName = MacroName,
        RawBytes = RawBytes is null ? null : (byte[])RawBytes.Clone()
    };
}
