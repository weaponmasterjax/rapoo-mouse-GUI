namespace RapooConfig.Protocol.Models;

public sealed class KeyboardKeyBinding
{
    public int KeyIndex { get; set; }
    public string Label { get; set; } = string.Empty;
    public KeyBinding Binding { get; set; } = new();

    public KeyboardKeyBinding Clone() => new()
    {
        KeyIndex = KeyIndex,
        Label = Label,
        Binding = Binding.Clone()
    };
}

public sealed class KeyboardConfiguration
{
    public LightingConfiguration Backlight { get; set; } = new() { Mode = 1, Brightness = 8, Speed = 2 };
    public bool WinKeyLocked { get; set; }
    public List<KeyboardKeyBinding> Keys { get; set; } = [];

    public KeyboardConfiguration Clone() => new()
    {
        Backlight = Backlight.Clone(),
        WinKeyLocked = WinKeyLocked,
        Keys = Keys.Select(k => k.Clone()).ToList()
    };
}
