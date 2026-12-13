using RapooConfig.Protocol.Models;

namespace RapooConfig.Protocol.Protocol;

/// <summary>
/// 5-byte button record encoder/decoder for Architecture B (WeiSheng & VT30 wired mice, sub_1139E40).
/// </summary>
public static class WeiShengCodecs
{
    public static readonly (int Page1Offset, MouseButtonId ButtonId)[] WeiShengSlots =
    [
        (7, MouseButtonId.Left),
        (17, MouseButtonId.Middle),
        (12, MouseButtonId.Right),
        (27, MouseButtonId.BackAlt),
        (22, MouseButtonId.ForwardAlt),
        (37, MouseButtonId.Diy),
        (47, MouseButtonId.ScrollUp),
        (52, MouseButtonId.ScrollDown),
    ];

    public static readonly (int Page1Offset, MouseButtonId ButtonId)[] Vt30Slots =
    [
        (7, MouseButtonId.Left),
        (12, MouseButtonId.Right),
        (17, MouseButtonId.Middle),
        (22, MouseButtonId.BackAlt),
        (27, MouseButtonId.ForwardAlt),
        (32, MouseButtonId.ScrollUp),
        (37, MouseButtonId.ScrollDown),
        (42, MouseButtonId.DpiMinus),
        (47, MouseButtonId.DpiPlus),
        (52, MouseButtonId.Forward),
    ];

    public static (int Page1Offset, MouseButtonId ButtonId)[] GetSlots(ushort pid) =>
        pid is 0x4167 or 0x417A or 0x417B ? Vt30Slots : WeiShengSlots;

    public static byte[] Encode(KeyBinding binding)
    {
        var rec = new byte[5];
        switch (binding.Function)
        {
            case KeyFunctionType.Disabled:
                rec[0] = 0xBF;
                break;
            case KeyFunctionType.LeftClick:
                rec[0] = 0xB0;
                break;
            case KeyFunctionType.RightClick:
                rec[0] = 0xB1;
                break;
            case KeyFunctionType.MiddleClick:
                rec[0] = 0xB2;
                break;
            case KeyFunctionType.Forward:
                rec[0] = 0xB3;
                break;
            case KeyFunctionType.Back:
                rec[0] = 0xB4;
                break;
            case KeyFunctionType.ScrollUp:
                rec[0] = 0xB5;
                break;
            case KeyFunctionType.ScrollDown:
                rec[0] = 0xB6;
                break;
            case KeyFunctionType.DpiPlus:
                rec[0] = 0xBB;
                break;
            case KeyFunctionType.DpiMinus:
                rec[0] = 0xBC;
                break;
            case KeyFunctionType.DpiCycle:
                rec[0] = 0xC1;
                break;
            case KeyFunctionType.Sniper:
                rec[0] = 0xC2;
                rec[2] = 0x04;
                rec[3] = 0x04;
                break;
            case KeyFunctionType.Fire:
                rec[0] = 0xB9;
                rec[1] = 50;
                rec[2] = 2;
                break;
            case KeyFunctionType.Macro:
                rec[0] = 0xF0;
                rec[1] = (byte)Math.Clamp(binding.MacroSlot, 0, 10);
                break;
            case KeyFunctionType.KeyboardKey:
                rec[0] = 0xFC;
                rec[1] = (byte)binding.Modifiers;
                rec[2] = binding.HidKeyCode;
                break;
            case KeyFunctionType.MediaPlayer:
                rec[0] = 0xA0;
                break;
            case KeyFunctionType.MediaPlayPause:
                rec[0] = 0x93;
                break;
            case KeyFunctionType.MediaStop:
                rec[0] = 0x94;
                break;
            case KeyFunctionType.MediaPrevious:
                rec[0] = 0x95;
                break;
            case KeyFunctionType.MediaNext:
                rec[0] = 0x96;
                break;
            case KeyFunctionType.MediaVolumeDown:
                rec[0] = 0x92;
                break;
            case KeyFunctionType.MediaVolumeUp:
                rec[0] = 0x91;
                break;
            case KeyFunctionType.MediaMute:
                rec[0] = 0x90;
                break;
            case KeyFunctionType.MediaMyComputer:
                rec[0] = 0x9D;
                break;
            case KeyFunctionType.MediaCalculator:
                rec[0] = 0x98;
                break;
            case KeyFunctionType.MediaEmail:
                rec[0] = 0x9A;
                rec[2] = 0x08;
                rec[3] = 0x07;
                break;
            default:
                if (binding.RawBytes is { Length: >= 4 })
                    binding.RawBytes.AsSpan(0, Math.Min(5, binding.RawBytes.Length)).CopyTo(rec);
                else
                    rec[0] = 0x00;
                break;
        }
        return rec;
    }

    public static KeyBinding Decode(MouseButtonId buttonId, ReadOnlySpan<byte> raw)
    {
        var copy = raw.Length >= 4 ? raw[..Math.Min(5, raw.Length)].ToArray() : new byte[5];
        byte b0 = copy[0];
        KeyFunctionType func = b0 switch
        {
            0xBF or 0x00 => KeyFunctionType.Disabled,
            0xB0 => KeyFunctionType.LeftClick,
            0xB1 => KeyFunctionType.RightClick,
            0xB2 => KeyFunctionType.MiddleClick,
            0xB3 => KeyFunctionType.Forward,
            0xB4 => KeyFunctionType.Back,
            0xB5 => KeyFunctionType.ScrollUp,
            0xB6 => KeyFunctionType.ScrollDown,
            0xBB => KeyFunctionType.DpiPlus,
            0xBC => KeyFunctionType.DpiMinus,
            0xC1 => KeyFunctionType.DpiCycle,
            0xC2 => KeyFunctionType.Sniper,
            0xB9 => KeyFunctionType.Fire,
            0xF0 or 0xF1 or 0xF3 => KeyFunctionType.Macro,
            0xFC => KeyFunctionType.KeyboardKey,
            0xA0 => KeyFunctionType.MediaPlayer,
            0x93 => KeyFunctionType.MediaPlayPause,
            0x94 => KeyFunctionType.MediaStop,
            0x95 => KeyFunctionType.MediaPrevious,
            0x96 => KeyFunctionType.MediaNext,
            0x92 => KeyFunctionType.MediaVolumeDown,
            0x91 => KeyFunctionType.MediaVolumeUp,
            0x90 => KeyFunctionType.MediaMute,
            0x9D => KeyFunctionType.MediaMyComputer,
            0x98 => KeyFunctionType.MediaCalculator,
            _ => KeyFunctionType.Disabled
        };

        return new KeyBinding
        {
            ButtonId = buttonId,
            Function = func,
            Modifiers = b0 == 0xFC ? (KeyModifiers)copy[1] : KeyModifiers.None,
            HidKeyCode = b0 == 0xFC ? copy[2] : (byte)0,
            MacroSlot = b0 is 0xF0 or 0xF1 or 0xF3 ? copy[1] : 0,
            RawBytes = copy
        };
    }

    public static byte EncodeDpiCode(int dpi, IReadOnlyList<int>? optionalValues)
    {
        if (optionalValues is { Count: > 0 })
        {
            int bestIdx = 0;
            int bestDiff = int.MaxValue;
            for (int i = 0; i < optionalValues.Count; i++)
            {
                int diff = Math.Abs(optionalValues[i] - dpi);
                if (diff < bestDiff)
                {
                    bestDiff = diff;
                    bestIdx = i;
                }
            }
            return (byte)bestIdx;
        }
        return (byte)Math.Clamp((dpi - 200) / 100, 0, 60);
    }

    public static int DecodeDpiCode(byte code, IReadOnlyList<int>? optionalValues)
    {
        if (optionalValues is { Count: > 0 })
            return optionalValues[Math.Clamp((int)code, 0, optionalValues.Count - 1)];
        return 200 + code * 100;
    }

    public static int DecodePollingHz(byte code) => code switch
    {
        0 => 125,
        1 => 250,
        2 => 500,
        3 => 1000,
        _ => 1000
    };

    public static byte EncodePollingCode(int hz) => hz switch
    {
        <= 125 => 0,
        <= 250 => 1,
        <= 500 => 2,
        _ => 3
    };
}
