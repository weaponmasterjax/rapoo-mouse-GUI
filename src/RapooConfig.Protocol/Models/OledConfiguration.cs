namespace RapooConfig.Protocol.Models;

public sealed record OledModeOption(byte ModeId, string Name)
{
    public override string ToString() => Name;
}

public sealed class OledConfiguration
{
    public byte Mode { get; set; } = 8;
    public int Width { get; set; } = 64;
    public int Height { get; set; } = 48;

    /// <summary>
    /// 1 byte per pixel (0 = off, non-zero = on), row-major length Width * Height.
    /// </summary>
    public byte[] Pixels { get; set; } = new byte[64 * 48];

    public OledConfiguration() { }

    public OledConfiguration(int width, int height, byte mode = 8)
    {
        Width = width;
        Height = height;
        Mode = mode;
        Pixels = new byte[width * height];
    }

    public OledConfiguration Clone() => new()
    {
        Mode = Mode,
        Width = Width,
        Height = Height,
        Pixels = (byte[])Pixels.Clone()
    };
}
