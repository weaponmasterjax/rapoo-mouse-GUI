using RapooConfig.Protocol.Models;

namespace RapooConfig.Protocol.Protocol;

public static class KeyCodecs
{
    public sealed record ButtonFlashSlot(int SlotIndex, MouseButtonId? ButtonId)
    {
        public uint FlashAddress => RapooPackets.AddrKeyMapBase + (uint)(SlotIndex * 4);
    }

    /// <summary>
    /// Exact 15-slot flash key map ordering from FDeviceVT9PROHSDM::readKey (0x1125F1A).
    /// </summary>
    public static readonly IReadOnlyList<ButtonFlashSlot> FlashSlots =
    [
        new(0, MouseButtonId.Left),       // 0x0600
        new(1, MouseButtonId.Middle),     // 0x0604
        new(2, MouseButtonId.Right),      // 0x0608
        new(3, MouseButtonId.DpiPlus),    // 0x060C
        new(4, MouseButtonId.DpiMinus),   // 0x0610
        new(5, MouseButtonId.Forward),    // 0x0614
        new(6, MouseButtonId.Back),       // 0x0618
        new(7, null),                     // 0x061C (unused)
        new(8, null),                     // 0x0620 (key 10)
        new(9, MouseButtonId.ScrollUp),   // 0x0624
        new(10, MouseButtonId.ScrollDown),// 0x0628
        new(11, null),                    // 0x062C (key 142)
        new(12, null),                    // 0x0630 (key 143)
        new(13, MouseButtonId.Diy),       // 0x0634
        new(14, null),                    // 0x0638 (key 9)
    ];

    public static int GetSlotIndex(MouseButtonId buttonId)
    {
        foreach (var slot in FlashSlots)
        {
            if (slot.ButtonId == buttonId)
                return slot.SlotIndex;
        }
        throw new ArgumentOutOfRangeException(nameof(buttonId), $"Unsupported button id: {buttonId}");
    }

    public static byte[] Encode(KeyBinding binding, bool isLeftClickFlag = false)
    {
        byte leftFlag = isLeftClickFlag ? (byte)1 : (byte)0;

        return binding.Function switch
        {
            KeyFunctionType.Disabled => [0x00, 0x00, binding.HidKeyCode, 0x00],

            KeyFunctionType.LeftClick => [0x03, leftFlag, 0x01, 0x00],
            KeyFunctionType.RightClick => [0x03, leftFlag, 0x02, 0x00],
            KeyFunctionType.MiddleClick => [0x03, leftFlag, 0x04, 0x00],
            KeyFunctionType.Back => [0x03, leftFlag, 0x08, 0x00],
            KeyFunctionType.Forward => [0x03, leftFlag, 0x10, 0x00],
            KeyFunctionType.Fire => [0x03, leftFlag, 0x01, 0x01],

            KeyFunctionType.Sniper => [0x09, 0x00, 0x01, 0x00],
            KeyFunctionType.MacroSwitch => [0x09, 0x00, 0x03, 0x00],

            KeyFunctionType.DpiCycle => [0x08, leftFlag, 0x03, 0x00],
            KeyFunctionType.DpiPlus => [0x08, leftFlag, 0x05, 0x00],
            KeyFunctionType.DpiMinus => [0x08, leftFlag, 0x06, 0x00],

            KeyFunctionType.ReceiverPollingSwitch => [0x0A, leftFlag, 0x00, 0x00],

            KeyFunctionType.ScrollUp or KeyFunctionType.ScrollDown => [0xFF, 0xFF, 0xFF, 0xFF],

            KeyFunctionType.Macro => [0x05, 0x00, (byte)Math.Clamp(binding.MacroSlot, 0, 10), 0x00],

            KeyFunctionType.KeyboardKey => [0x02, 0x00, (byte)binding.Modifiers, binding.HidKeyCode],

            KeyFunctionType.MediaPlayer => [0x04, 0x00, 0x01, 0x83],
            KeyFunctionType.MediaPlayPause => [0x04, 0x00, 0x00, 0xCD],
            KeyFunctionType.MediaStop => [0x04, 0x00, 0x00, 0xB7],
            KeyFunctionType.MediaPrevious => [0x04, 0x00, 0x00, 0xB6],
            KeyFunctionType.MediaNext => [0x04, 0x00, 0x00, 0xB5],
            KeyFunctionType.MediaVolumeDown => [0x04, 0x00, 0x00, 0xEA],
            KeyFunctionType.MediaVolumeUp => [0x04, 0x00, 0x00, 0xE9],
            KeyFunctionType.MediaMute => [0x04, 0x00, 0x00, 0xE2],
            KeyFunctionType.MediaEmail => [0x04, 0x00, 0x01, 0x8A],
            KeyFunctionType.MediaCalculator => [0x04, 0x00, 0x01, 0x92],
            KeyFunctionType.MediaMyComputer => [0x04, 0x00, 0x01, 0x94],

            _ => binding.RawBytes is { Length: 4 } ? (byte[])binding.RawBytes.Clone() : [0x00, 0x00, 0x00, 0x00]
        };
    }

    public static KeyBinding Decode(MouseButtonId buttonId, ReadOnlySpan<byte> raw)
    {
        if (raw.Length < 4)
            throw new ArgumentException("Key record must be 4 bytes.", nameof(raw));

        var copy = raw[..4].ToArray();
        byte b0 = raw[0];
        byte b1 = raw[1];
        byte b2 = raw[2];
        byte b3 = raw[3];

        KeyFunctionType func = b0 switch
        {
            0x00 => KeyFunctionType.Disabled,
            0x07 => KeyFunctionType.Disabled,
            0x02 => KeyFunctionType.KeyboardKey,
            0x03 => DecodeMouseFunction(b2, b3),
            0x04 => DecodeMediaFunction(b2, b3),
            0x05 => KeyFunctionType.Macro,
            0x08 => b2 switch
            {
                3 => KeyFunctionType.DpiCycle,
                5 => KeyFunctionType.DpiPlus,
                6 => KeyFunctionType.DpiMinus,
                _ => KeyFunctionType.DpiCycle
            },
            0x09 => b2 switch
            {
                1 => KeyFunctionType.Sniper,
                2 => KeyFunctionType.Fire,
                3 => KeyFunctionType.MacroSwitch,
                _ => KeyFunctionType.Sniper
            },
            0x0A => KeyFunctionType.ReceiverPollingSwitch,
            0xFF when b1 == 0xFF && b2 == 0xFF && b3 == 0xFF => buttonId == MouseButtonId.ScrollDown
                ? KeyFunctionType.ScrollDown
                : KeyFunctionType.ScrollUp,
            _ => KeyFunctionType.Disabled
        };

        return new KeyBinding
        {
            ButtonId = buttonId,
            Function = func,
            Modifiers = b0 == 0x02 ? (KeyModifiers)b2 : KeyModifiers.None,
            HidKeyCode = b0 == 0x02 ? b3 : (byte)0,
            MacroSlot = b0 == 0x05 ? b2 : 0,
            RawBytes = copy
        };
    }

    private static KeyFunctionType DecodeMouseFunction(byte mask, byte fireFlag) => mask switch
    {
        0x01 when fireFlag == 0x01 => KeyFunctionType.Fire,
        0x01 => KeyFunctionType.LeftClick,
        0x02 => KeyFunctionType.RightClick,
        0x04 => KeyFunctionType.MiddleClick,
        0x08 => KeyFunctionType.Back,
        0x10 => KeyFunctionType.Forward,
        _ => KeyFunctionType.LeftClick
    };

    private static KeyFunctionType DecodeMediaFunction(byte hi, byte lo) => (hi, lo) switch
    {
        (0x01, 0x83) => KeyFunctionType.MediaPlayer,
        (0x01, 0x8A) => KeyFunctionType.MediaEmail,
        (0x01, 0x92) => KeyFunctionType.MediaCalculator,
        (0x01, 0x94) => KeyFunctionType.MediaMyComputer,
        (0x00, 0xCD) => KeyFunctionType.MediaPlayPause,
        (0x00, 0xB7) => KeyFunctionType.MediaStop,
        (0x00, 0xB6) => KeyFunctionType.MediaPrevious,
        (0x00, 0xB5) => KeyFunctionType.MediaNext,
        (0x00, 0xEA) => KeyFunctionType.MediaVolumeDown,
        (0x00, 0xE9) => KeyFunctionType.MediaVolumeUp,
        (0x00, 0xE2) => KeyFunctionType.MediaMute,
        _ => KeyFunctionType.MediaPlayPause
    };

    public static bool HasAtLeastOneLeftClick(IEnumerable<KeyBinding> bindings) =>
        bindings.Any(b => b.Function == KeyFunctionType.LeftClick);

    public static string FormatBindingSummary(KeyBinding binding, bool zhCn = false)
    {
        return binding.Function switch
        {
            KeyFunctionType.Disabled => zhCn ? "禁用" : "Disabled",
            KeyFunctionType.LeftClick => zhCn ? "左键" : "Left Click",
            KeyFunctionType.RightClick => zhCn ? "右键" : "Right Click",
            KeyFunctionType.MiddleClick => zhCn ? "中键" : "Middle Click",
            KeyFunctionType.Forward => zhCn ? "前进" : "Forward",
            KeyFunctionType.Back => zhCn ? "后退" : "Back",
            KeyFunctionType.Sniper => zhCn ? "狙击键" : "Sniper",
            KeyFunctionType.Fire => zhCn ? "火力键 (连发)" : "Fire Button",
            KeyFunctionType.DpiCycle => zhCn ? "DPI 循环" : "DPI Cycle",
            KeyFunctionType.DpiPlus => "DPI+",
            KeyFunctionType.DpiMinus => "DPI-",
            KeyFunctionType.ScrollUp => zhCn ? "滚轮前滚" : "Scroll Up",
            KeyFunctionType.ScrollDown => zhCn ? "滚轮后滚" : "Scroll Down",
            KeyFunctionType.MacroSwitch => zhCn ? "宏切换" : "Macro Switch",
            KeyFunctionType.ReceiverPollingSwitch => zhCn ? "接收器/回报率切换" : "Receiver Switch",
            KeyFunctionType.Macro => string.IsNullOrWhiteSpace(binding.MacroName)
                ? (zhCn ? $"宏 #{binding.MacroSlot + 1}" : $"Macro #{binding.MacroSlot + 1}")
                : $"{binding.MacroName} (#{binding.MacroSlot + 1})",
            KeyFunctionType.KeyboardKey => FormatKeyboardCombo(binding.Modifiers, binding.HidKeyCode),
            KeyFunctionType.MediaPlayer => zhCn ? "媒体播放器" : "Media Player",
            KeyFunctionType.MediaPlayPause => zhCn ? "播放/暂停" : "Play / Pause",
            KeyFunctionType.MediaStop => zhCn ? "停止" : "Stop",
            KeyFunctionType.MediaPrevious => zhCn ? "上一曲" : "Previous Track",
            KeyFunctionType.MediaNext => zhCn ? "下一曲" : "Next Track",
            KeyFunctionType.MediaVolumeDown => zhCn ? "音量-" : "Volume -",
            KeyFunctionType.MediaVolumeUp => zhCn ? "音量+" : "Volume +",
            KeyFunctionType.MediaMute => zhCn ? "静音" : "Mute",
            KeyFunctionType.MediaEmail => zhCn ? "电子邮件" : "Email",
            KeyFunctionType.MediaCalculator => zhCn ? "计算器" : "Calculator",
            KeyFunctionType.MediaMyComputer => zhCn ? "我的电脑" : "My Computer",
            _ => binding.Function.ToString()
        };
    }

    public static string FormatKeyboardCombo(KeyModifiers modifiers, byte hidKeyCode)
    {
        var parts = new List<string>();
        if (modifiers.HasFlag(KeyModifiers.LeftCtrl) || modifiers.HasFlag(KeyModifiers.RightCtrl)) parts.Add("Ctrl");
        if (modifiers.HasFlag(KeyModifiers.LeftShift) || modifiers.HasFlag(KeyModifiers.RightShift)) parts.Add("Shift");
        if (modifiers.HasFlag(KeyModifiers.LeftAlt) || modifiers.HasFlag(KeyModifiers.RightAlt)) parts.Add("Alt");
        if (modifiers.HasFlag(KeyModifiers.LeftWin) || modifiers.HasFlag(KeyModifiers.RightWin)) parts.Add("Win");
        if (hidKeyCode != 0)
            parts.Add(HidKeyTable.GetName(hidKeyCode));
        return parts.Count == 0 ? "None" : string.Join("+", parts);
    }
}
