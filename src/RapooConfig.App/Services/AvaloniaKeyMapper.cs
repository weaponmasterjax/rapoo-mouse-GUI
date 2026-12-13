using Avalonia.Input;
using RapooConfig.Protocol.Models;

namespace RapooConfig.App.Services;

public static class AvaloniaKeyMapper
{
    public static byte ToHidUsage(Key key) => key switch
    {
        >= Key.A and <= Key.Z => (byte)(0x04 + (key - Key.A)),
        >= Key.D1 and <= Key.D9 => (byte)(0x1E + (key - Key.D1)),
        Key.D0 => 0x27,
        Key.Return => 0x28,
        Key.Escape => 0x29,
        Key.Back => 0x2A,
        Key.Tab => 0x2B,
        Key.Space => 0x2C,
        Key.OemMinus => 0x2D,
        Key.OemPlus => 0x2E,
        Key.OemOpenBrackets => 0x2F,
        Key.OemCloseBrackets => 0x30,
        Key.OemPipe => 0x31,
        Key.OemSemicolon => 0x33,
        Key.OemQuotes => 0x34,
        Key.OemTilde => 0x35,
        Key.OemComma => 0x36,
        Key.OemPeriod => 0x37,
        Key.OemQuestion => 0x38,
        Key.CapsLock => 0x39,
        >= Key.F1 and <= Key.F12 => (byte)(0x3A + (key - Key.F1)),
        Key.PrintScreen => 0x46,
        Key.Scroll => 0x47,
        Key.Pause => 0x48,
        Key.Insert => 0x49,
        Key.Home => 0x4A,
        Key.PageUp => 0x4B,
        Key.Delete => 0x4C,
        Key.End => 0x4D,
        Key.PageDown => 0x4E,
        Key.Right => 0x4F,
        Key.Left => 0x50,
        Key.Down => 0x51,
        Key.Up => 0x52,
        Key.NumLock => 0x53,
        Key.Divide => 0x54,
        Key.Multiply => 0x55,
        Key.Subtract => 0x56,
        Key.Add => 0x57,
        >= Key.NumPad1 and <= Key.NumPad9 => (byte)(0x59 + (key - Key.NumPad1)),
        Key.NumPad0 => 0x62,
        Key.Decimal => 0x63,
        Key.LeftCtrl => 0xE0,
        Key.LeftShift => 0xE1,
        Key.LeftAlt => 0xE2,
        Key.LWin => 0xE3,
        Key.RightCtrl => 0xE4,
        Key.RightShift => 0xE5,
        Key.RightAlt => 0xE6,
        Key.RWin => 0xE7,
        _ => 0
    };

    public static bool IsModifierOnly(Key key) => key is
        Key.LeftCtrl or Key.RightCtrl or
        Key.LeftShift or Key.RightShift or
        Key.LeftAlt or Key.RightAlt or
        Key.LWin or Key.RWin;

    public static RapooConfig.Protocol.Models.KeyModifiers ToRapooModifiers(Avalonia.Input.KeyModifiers mods)
    {
        var result = RapooConfig.Protocol.Models.KeyModifiers.None;
        if (mods.HasFlag(Avalonia.Input.KeyModifiers.Control)) result |= RapooConfig.Protocol.Models.KeyModifiers.LeftCtrl;
        if (mods.HasFlag(Avalonia.Input.KeyModifiers.Shift)) result |= RapooConfig.Protocol.Models.KeyModifiers.LeftShift;
        if (mods.HasFlag(Avalonia.Input.KeyModifiers.Alt)) result |= RapooConfig.Protocol.Models.KeyModifiers.LeftAlt;
        if (mods.HasFlag(Avalonia.Input.KeyModifiers.Meta)) result |= RapooConfig.Protocol.Models.KeyModifiers.LeftWin;
        return result;
    }
}
