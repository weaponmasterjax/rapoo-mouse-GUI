using System.Buffers.Binary;
using RapooConfig.Protocol.Models;

namespace RapooConfig.Protocol.Protocol;

/// <summary>
/// Binary macro encoder matching FDeviceVT9PRO::writeMacro (sub_117A8F0).
/// Layout:
///   [0..1] uint16 LE total encoded length
///   [2..3] uint16 LE repeat count (1..65535), 0xFFFE = while held, 0xFFFF = toggle
///   [4..]  3-byte key/mouse records: [delay16 LE (bit0 = !down), hidCode]
///          6-byte move records:      [delay16 LE, 0xF7, packedHighNibbles, dxLo, negDyLo]
/// </summary>
public static class MacroCodec
{
    public static byte[] Compile(MacroDefinition macro)
    {
        var buf = new byte[4096];
        int offset = 1; // Matches var_1038 = 1 in sub_117A8F0

        ushort repeatVal = macro.RepeatMode switch
        {
            MacroRepeatMode.RepeatCount => (ushort)Math.Clamp(macro.RepeatCount, 1, 65535),
            MacroRepeatMode.WhileHeld => 0xFFFE,
            MacroRepeatMode.Toggle => 0xFFFF,
            _ => 1
        };
        BinaryPrimitives.WriteUInt16LittleEndian(buf.AsSpan(2, 2), repeatVal);

        int lastKind = 0;
        bool lastWasMove = false;
        bool pendingDown = false; // matches *(this + 1580): 1 = key/mouse down, 0 = up

        foreach (var ev in macro.Events)
        {
            switch (ev.Kind)
            {
                case MacroEventKind.KeyDown:
                case MacroEventKind.KeyUp:
                {
                    bool isDown = ev.Kind == MacroEventKind.KeyDown;
                    lastKind = 0;
                    offset += lastWasMove ? 6 : 3;
                    lastWasMove = false;

                    if (!isDown)
                    {
                        buf[offset] = 1;
                        buf[offset + 1] = 0;
                    }
                    buf[offset + 2] = (byte)ev.Code;
                    pendingDown = isDown;
                    break;
                }

                case MacroEventKind.MouseDown:
                case MacroEventKind.MouseUp:
                {
                    bool isDown = ev.Kind == MacroEventKind.MouseDown;
                    lastKind = 1;
                    offset += lastWasMove ? 6 : 3;
                    lastWasMove = false;

                    if (!isDown)
                    {
                        buf[offset] = 1;
                        buf[offset + 1] = 0;
                    }

                    byte mouseCode = (MacroMouseButton)ev.Code switch
                    {
                        MacroMouseButton.Left => 0xF0,
                        MacroMouseButton.Right => 0xF2,
                        MacroMouseButton.Middle => 0xF1,
                        MacroMouseButton.Back => 0xF4,
                        MacroMouseButton.Forward => 0xF3,
                        _ => 0xF0
                    };
                    buf[offset + 2] = mouseCode;
                    pendingDown = isDown;
                    break;
                }

                case MacroEventKind.Delay:
                {
                    int delayMs = Math.Clamp(ev.DelayMs, 0, 30000);
                    lastKind = 2;
                    if (offset == 1)
                    {
                        ushort rawDelay = (ushort)(2 * delayMs);
                        offset += 3;
                        BinaryPrimitives.WriteUInt16LittleEndian(buf.AsSpan(offset, 2), rawDelay);
                    }
                    else
                    {
                        ushort rawDelay = pendingDown
                            ? (ushort)(2 * delayMs)
                            : (ushort)((2 * delayMs) | 1);
                        BinaryPrimitives.WriteUInt16LittleEndian(buf.AsSpan(offset, 2), rawDelay);
                    }
                    break;
                }

                case MacroEventKind.MouseMove:
                {
                    if (ev.DeltaX != 0 || ev.DeltaY != 0)
                    {
                        lastKind = 3;
                        offset += lastWasMove ? 6 : 3;
                        buf[offset + 2] = 0xF7;
                        short negY = (short)(-ev.DeltaY);
                        byte nyHi = (byte)((((ushort)negY) >> 8) & 0x0F);
                        byte dxHi = (byte)((((ushort)ev.DeltaX) >> 8) & 0x0F);
                        buf[offset + 3] = (byte)(nyHi + (16 * dxHi));
                        buf[offset + 4] = (byte)(ev.DeltaX & 0xFF);
                        buf[offset + 5] = (byte)(negY & 0xFF);
                        lastWasMove = true;
                    }
                    break;
                }
            }
        }

        if (lastKind == 3)
        {
            BinaryPrimitives.WriteUInt16LittleEndian(buf.AsSpan(offset, 2), 3);
            offset += 3;
        }
        else if (lastKind == 2 && lastWasMove)
        {
            offset += 3;
        }

        offset += 3;
        BinaryPrimitives.WriteUInt16LittleEndian(buf.AsSpan(0, 2), (ushort)offset);

        if (offset > MacroDefinition.MaxBinaryBytes)
            throw new InvalidOperationException($"Compiled macro size ({offset} bytes) exceeds device limit ({MacroDefinition.MaxBinaryBytes} bytes).");

        return buf[..offset];
    }
}
