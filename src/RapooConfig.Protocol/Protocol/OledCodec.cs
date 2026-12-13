using System.Buffers.Binary;

namespace RapooConfig.Protocol.Protocol;

/// <summary>
/// OLED monochrome pixel codecs (64x48 SSD1306 vertical pages for VT950/VT960 series;
/// 128x32 for VT900S) plus a crisp built-in 5x7 ASCII bitmap font renderer.
/// </summary>
public static class OledCodec
{
    public const int NordicWidth = 64;
    public const int NordicHeight = 48;
    public const int NordicPackedBytes = 384; // 6 pages * 64 cols
    public const int Vt900sWidth = 128;
    public const int Vt900sHeight = 32;
    public const int Vt900sPackedBytes = 512; // 4 pages * 128 cols

    /// <summary>
    /// Pack 64x48 1-byte/pixel bitmap into 384 bytes matching sub_117F050 / sub_117C070:
    /// 6 vertical pages (8 rows each), bit m (0..7) = row (page * 8 + m), LSB at top.
    /// </summary>
    public static byte[] Encode64x48(ReadOnlySpan<byte> pixels)
    {
        if (pixels.Length < NordicWidth * NordicHeight)
            throw new ArgumentException($"Expected at least {NordicWidth * NordicHeight} pixels.", nameof(pixels));

        var packed = new byte[NordicPackedBytes];
        for (int page = 0; page < 6; page++)
        {
            for (int x = 0; x < NordicWidth; x++)
            {
                byte col = 0;
                for (int bit = 0; bit < 8; bit++)
                {
                    int y = page * 8 + bit;
                    if (pixels[y * NordicWidth + x] != 0)
                        col |= (byte)(1 << bit);
                }
                packed[page * NordicWidth + x] = col;
            }
        }
        return packed;
    }

    public static byte[] Decode64x48(ReadOnlySpan<byte> packed)
    {
        if (packed.Length < NordicPackedBytes)
            throw new ArgumentException($"Expected at least {NordicPackedBytes} packed bytes.", nameof(packed));

        var pixels = new byte[NordicWidth * NordicHeight];
        for (int page = 0; page < 6; page++)
        {
            for (int x = 0; x < NordicWidth; x++)
            {
                byte col = packed[page * NordicWidth + x];
                for (int bit = 0; bit < 8; bit++)
                {
                    int y = page * 8 + bit;
                    pixels[y * NordicWidth + x] = (byte)((col >> bit) & 1);
                }
            }
        }
        return pixels;
    }

    /// <summary>
    /// Splits the 384-byte packed OLED bitmap into 16 x 24-byte chunks starting at 0x022000 (139264).
    /// </summary>
    public static IReadOnlyList<(uint Address, byte[] Data)> ChunkForNordicFlash(ReadOnlySpan<byte> packed384)
    {
        if (packed384.Length < NordicPackedBytes)
            throw new ArgumentException($"Expected at least {NordicPackedBytes} bytes.", nameof(packed384));

        var chunks = new List<(uint Address, byte[] Data)>(16);
        const int chunkSize = 24;
        for (int off = 0; off < NordicPackedBytes; off += chunkSize)
        {
            chunks.Add((RapooPackets.AddrOledBitmap + (uint)off, packed384.Slice(off, chunkSize).ToArray()));
        }
        return chunks;
    }

    /// <summary>
    /// Pack 128x32 pixels into 512 bytes for VT900S.
    /// </summary>
    public static byte[] Encode128x32(ReadOnlySpan<byte> pixels)
    {
        if (pixels.Length < Vt900sWidth * Vt900sHeight)
            throw new ArgumentException($"Expected at least {Vt900sWidth * Vt900sHeight} pixels.", nameof(pixels));

        var packed = new byte[Vt900sPackedBytes];
        for (int page = 0; page < 4; page++)
        {
            for (int x = 0; x < Vt900sWidth; x++)
            {
                byte col = 0;
                for (int bit = 0; bit < 8; bit++)
                {
                    int y = page * 8 + bit;
                    if (pixels[y * Vt900sWidth + x] != 0)
                        col |= (byte)(1 << bit);
                }
                packed[page * Vt900sWidth + x] = col;
            }
        }
        return packed;
    }

    public static byte[] Decode128x32(ReadOnlySpan<byte> packed)
    {
        if (packed.Length < Vt900sPackedBytes)
            throw new ArgumentException($"Expected at least {Vt900sPackedBytes} bytes.", nameof(packed));

        var pixels = new byte[Vt900sWidth * Vt900sHeight];
        for (int page = 0; page < 4; page++)
        {
            for (int x = 0; x < Vt900sWidth; x++)
            {
                byte col = packed[page * Vt900sWidth + x];
                for (int bit = 0; bit < 8; bit++)
                {
                    int y = page * 8 + bit;
                    pixels[y * Vt900sWidth + x] = (byte)((col >> bit) & 1);
                }
            }
        }
        return pixels;
    }

    /// <summary>
    /// Builds 1031-byte VT900S OLED Report 0x06 packet (sub_111C3E0: [0x05, 0x80, 0x00, 0x04, 0x00, 0x00, 0x00, data1024...]).
    /// </summary>
    public static byte[] BuildVt900sImageReport(ReadOnlySpan<byte> packed512)
    {
        if (packed512.Length < Vt900sPackedBytes)
            throw new ArgumentException($"Expected at least {Vt900sPackedBytes} bytes.", nameof(packed512));

        var report = new byte[0x407]; // 1031 bytes
        report[0] = 0x05;
        report[1] = 0x80;
        BinaryPrimitives.WriteUInt16LittleEndian(report.AsSpan(2, 2), 1024);
        report[4] = 0x00;
        report[5] = 0x00;
        report[6] = 0x00;
        packed512[..Vt900sPackedBytes].CopyTo(report.AsSpan(7, Vt900sPackedBytes));
        packed512[..Vt900sPackedBytes].CopyTo(report.AsSpan(7 + Vt900sPackedBytes, Vt900sPackedBytes));
        return report;
    }

    /// <summary>
    /// Renders ASCII text centered into a monochrome 1-byte-per-pixel bitmap using a 5x7 font.
    /// </summary>
    public static byte[] RenderText(string text, int width, int height, int scale = 1)
    {
        scale = Math.Clamp(scale, 1, 4);
        var buf = new byte[width * height];
        if (string.IsNullOrEmpty(text))
            return buf;

        var lines = text.Replace("\r\n", "\n").Split('\n');
        int charW = 5 * scale;
        int charH = 7 * scale;
        int charSpacing = 1 * scale;
        int lineSpacing = 2 * scale;

        int totalH = lines.Length * charH + Math.Max(0, lines.Length - 1) * lineSpacing;
        int startY = (height - totalH) / 2;

        for (int li = 0; li < lines.Length; li++)
        {
            string line = lines[li];
            int lineW = line.Length > 0
                ? line.Length * charW + (line.Length - 1) * charSpacing
                : 0;
            int startX = (width - lineW) / 2;
            int y0 = startY + li * (charH + lineSpacing);

            for (int ci = 0; ci < line.Length; ci++)
            {
                byte[] cols = GetGlyphColumns(line[ci]);
                int cx0 = startX + ci * (charW + charSpacing);
                for (int colIdx = 0; colIdx < 5; colIdx++)
                {
                    byte colBits = cols[colIdx];
                    for (int row = 0; row < 7; row++)
                    {
                        if (((colBits >> row) & 1) == 0)
                            continue;
                        for (int sy = 0; sy < scale; sy++)
                        {
                            for (int sx = 0; sx < scale; sx++)
                            {
                                int px = cx0 + colIdx * scale + sx;
                                int py = y0 + row * scale + sy;
                                if ((uint)px < (uint)width && (uint)py < (uint)height)
                                    buf[py * width + px] = 1;
                            }
                        }
                    }
                }
            }
        }

        return buf;
    }

    // Standard 5x7 column-major ASCII font (0x20..0x7E)
    private static readonly Dictionary<char, byte[]> Font5x7 = new()
    {
        [' '] = [0x00, 0x00, 0x00, 0x00, 0x00],
        ['!'] = [0x00, 0x00, 0x5F, 0x00, 0x00],
        ['"'] = [0x00, 0x07, 0x00, 0x07, 0x00],
        ['#'] = [0x14, 0x7F, 0x14, 0x7F, 0x14],
        ['$'] = [0x24, 0x2A, 0x7F, 0x2A, 0x12],
        ['%'] = [0x23, 0x13, 0x08, 0x64, 0x62],
        ['&'] = [0x36, 0x49, 0x55, 0x22, 0x50],
        ['\''] = [0x00, 0x05, 0x03, 0x00, 0x00],
        ['('] = [0x00, 0x1C, 0x22, 0x41, 0x00],
        [')'] = [0x00, 0x41, 0x22, 0x1C, 0x00],
        ['*'] = [0x14, 0x08, 0x3E, 0x08, 0x14],
        ['+'] = [0x08, 0x08, 0x3E, 0x08, 0x08],
        [','] = [0x00, 0x50, 0x30, 0x00, 0x00],
        ['-'] = [0x08, 0x08, 0x08, 0x08, 0x08],
        ['.'] = [0x00, 0x60, 0x60, 0x00, 0x00],
        ['/'] = [0x20, 0x10, 0x08, 0x04, 0x02],
        ['0'] = [0x3E, 0x51, 0x49, 0x45, 0x3E],
        ['1'] = [0x00, 0x42, 0x7F, 0x40, 0x00],
        ['2'] = [0x42, 0x61, 0x51, 0x49, 0x46],
        ['3'] = [0x21, 0x41, 0x45, 0x4B, 0x31],
        ['4'] = [0x18, 0x14, 0x12, 0x7F, 0x10],
        ['5'] = [0x27, 0x45, 0x45, 0x45, 0x39],
        ['6'] = [0x3C, 0x4A, 0x49, 0x49, 0x30],
        ['7'] = [0x01, 0x71, 0x09, 0x05, 0x03],
        ['8'] = [0x36, 0x49, 0x49, 0x49, 0x36],
        ['9'] = [0x06, 0x49, 0x49, 0x29, 0x1E],
        [':'] = [0x00, 0x36, 0x36, 0x00, 0x00],
        [';'] = [0x00, 0x56, 0x36, 0x00, 0x00],
        ['<'] = [0x08, 0x14, 0x22, 0x41, 0x00],
        ['='] = [0x14, 0x14, 0x14, 0x14, 0x14],
        ['>'] = [0x00, 0x41, 0x22, 0x14, 0x08],
        ['?'] = [0x02, 0x01, 0x51, 0x09, 0x06],
        ['@'] = [0x32, 0x49, 0x79, 0x41, 0x3E],
        ['A'] = [0x7E, 0x11, 0x11, 0x11, 0x7E],
        ['B'] = [0x7F, 0x49, 0x49, 0x49, 0x36],
        ['C'] = [0x3E, 0x41, 0x41, 0x41, 0x22],
        ['D'] = [0x7F, 0x41, 0x41, 0x22, 0x1C],
        ['E'] = [0x7F, 0x49, 0x49, 0x49, 0x41],
        ['F'] = [0x7F, 0x09, 0x09, 0x09, 0x01],
        ['G'] = [0x3E, 0x41, 0x49, 0x49, 0x7A],
        ['H'] = [0x7F, 0x08, 0x08, 0x08, 0x7F],
        ['I'] = [0x00, 0x41, 0x7F, 0x41, 0x00],
        ['J'] = [0x20, 0x40, 0x41, 0x3F, 0x01],
        ['K'] = [0x7F, 0x08, 0x14, 0x22, 0x41],
        ['L'] = [0x7F, 0x40, 0x40, 0x40, 0x40],
        ['M'] = [0x7F, 0x02, 0x0C, 0x02, 0x7F],
        ['N'] = [0x7F, 0x04, 0x08, 0x10, 0x7F],
        ['O'] = [0x3E, 0x41, 0x41, 0x41, 0x3E],
        ['P'] = [0x7F, 0x09, 0x09, 0x09, 0x06],
        ['Q'] = [0x3E, 0x41, 0x51, 0x21, 0x5E],
        ['R'] = [0x7F, 0x09, 0x19, 0x29, 0x46],
        ['S'] = [0x46, 0x49, 0x49, 0x49, 0x31],
        ['T'] = [0x01, 0x01, 0x7F, 0x01, 0x01],
        ['U'] = [0x3F, 0x40, 0x40, 0x40, 0x3F],
        ['V'] = [0x1F, 0x20, 0x40, 0x20, 0x1F],
        ['W'] = [0x3F, 0x40, 0x38, 0x40, 0x3F],
        ['X'] = [0x63, 0x14, 0x08, 0x14, 0x63],
        ['Y'] = [0x07, 0x08, 0x70, 0x08, 0x07],
        ['Z'] = [0x61, 0x51, 0x49, 0x45, 0x43],
        ['['] = [0x00, 0x7F, 0x41, 0x41, 0x00],
        ['\\'] = [0x02, 0x04, 0x08, 0x10, 0x20],
        [']'] = [0x00, 0x41, 0x41, 0x7F, 0x00],
        ['^'] = [0x04, 0x02, 0x01, 0x02, 0x04],
        ['_'] = [0x40, 0x40, 0x40, 0x40, 0x40],
        ['`'] = [0x00, 0x01, 0x02, 0x04, 0x00],
        ['a'] = [0x20, 0x54, 0x54, 0x54, 0x78],
        ['b'] = [0x7F, 0x48, 0x44, 0x44, 0x38],
        ['c'] = [0x38, 0x44, 0x44, 0x44, 0x20],
        ['d'] = [0x38, 0x44, 0x44, 0x48, 0x7F],
        ['e'] = [0x38, 0x54, 0x54, 0x54, 0x18],
        ['f'] = [0x08, 0x7E, 0x09, 0x01, 0x02],
        ['g'] = [0x0C, 0x52, 0x52, 0x52, 0x3E],
        ['h'] = [0x7F, 0x08, 0x04, 0x04, 0x78],
        ['i'] = [0x00, 0x44, 0x7D, 0x40, 0x00],
        ['j'] = [0x20, 0x40, 0x44, 0x3D, 0x00],
        ['k'] = [0x7F, 0x10, 0x28, 0x44, 0x00],
        ['l'] = [0x00, 0x41, 0x7F, 0x40, 0x00],
        ['m'] = [0x7C, 0x04, 0x18, 0x04, 0x78],
        ['n'] = [0x7C, 0x08, 0x04, 0x04, 0x78],
        ['o'] = [0x38, 0x44, 0x44, 0x44, 0x38],
        ['p'] = [0x7C, 0x14, 0x14, 0x14, 0x08],
        ['q'] = [0x08, 0x14, 0x14, 0x18, 0x7C],
        ['r'] = [0x7C, 0x08, 0x04, 0x04, 0x08],
        ['s'] = [0x48, 0x54, 0x54, 0x54, 0x20],
        ['t'] = [0x04, 0x3F, 0x44, 0x40, 0x20],
        ['u'] = [0x3C, 0x40, 0x40, 0x20, 0x7C],
        ['v'] = [0x1C, 0x20, 0x40, 0x20, 0x1C],
        ['w'] = [0x3C, 0x40, 0x30, 0x40, 0x3C],
        ['x'] = [0x44, 0x28, 0x10, 0x28, 0x44],
        ['y'] = [0x0C, 0x50, 0x50, 0x50, 0x3C],
        ['z'] = [0x44, 0x64, 0x54, 0x4C, 0x44],
        ['{'] = [0x00, 0x08, 0x36, 0x41, 0x00],
        ['|'] = [0x00, 0x00, 0x7F, 0x00, 0x00],
        ['}'] = [0x00, 0x41, 0x36, 0x08, 0x00],
        ['~'] = [0x10, 0x08, 0x08, 0x10, 0x08],
    };

    private static byte[] GetGlyphColumns(char c)
    {
        if (Font5x7.TryGetValue(c, out var cols))
            return cols;
        if (Font5x7.TryGetValue(char.ToUpperInvariant(c), out cols))
            return cols;
        return Font5x7[' '];
    }
}
