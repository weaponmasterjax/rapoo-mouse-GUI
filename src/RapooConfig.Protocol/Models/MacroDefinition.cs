namespace RapooConfig.Protocol.Models;

public enum MacroEventKind
{
    KeyDown,
    KeyUp,
    MouseDown,
    MouseUp,
    Delay,
    MouseMove
}

public enum MacroMouseButton : byte
{
    Left = 1,
    Right = 2,
    Middle = 3,
    Back = 4,
    Forward = 5
}

public enum MacroRepeatMode
{
    RepeatCount = 1,
    WhileHeld = 2,
    Toggle = 3
}

public sealed class MacroEvent
{
    public MacroEventKind Kind { get; set; }

    /// <summary>
    /// USB HID Usage 0x07 keycode (for KeyDown/KeyUp), or MacroMouseButton (1..5) for MouseDown/MouseUp.
    /// </summary>
    public ushort Code { get; set; }

    /// <summary>
    /// Delay in ms (for Delay events).
    /// </summary>
    public int DelayMs { get; set; }

    /// <summary>
    /// Relative X/Y delta for MouseMove events (-2048..2047).
    /// </summary>
    public short DeltaX { get; set; }
    public short DeltaY { get; set; }

    public MacroEvent Clone() => new()
    {
        Kind = Kind,
        Code = Code,
        DelayMs = DelayMs,
        DeltaX = DeltaX,
        DeltaY = DeltaY
    };
}

public sealed class MacroDefinition
{
    public const int MaxBinaryBytes = 2720;
    public const int MaxFlashSlots = 11;

    public string Id { get; set; } = Guid.NewGuid().ToString("N");
    public string Name { get; set; } = "New Macro";
    public MacroRepeatMode RepeatMode { get; set; } = MacroRepeatMode.RepeatCount;
    public int RepeatCount { get; set; } = 1;
    public int AssignedSlot { get; set; }
    public List<MacroEvent> Events { get; set; } = [];

    public MacroDefinition Clone() => new()
    {
        Id = Id,
        Name = Name,
        RepeatMode = RepeatMode,
        RepeatCount = RepeatCount,
        AssignedSlot = AssignedSlot,
        Events = Events.Select(e => e.Clone()).ToList()
    };
}
