using System.Globalization;

namespace RapooConfig.Protocol.Models;

public readonly record struct RgbColor(byte R, byte G, byte B)
{
    public string ToHex() => $"#{R:X2}{G:X2}{B:X2}";

    public static bool TryParseHex(string? hex, out RgbColor color)
    {
        color = default;
        if (string.IsNullOrWhiteSpace(hex))
            return false;

        var s = hex.Trim();
        if (s.StartsWith('#'))
            s = s[1..];
        if (s.Length != 6)
            return false;

        if (byte.TryParse(s[0..2], NumberStyles.HexNumber, CultureInfo.InvariantCulture, out byte r) &&
            byte.TryParse(s[2..4], NumberStyles.HexNumber, CultureInfo.InvariantCulture, out byte g) &&
            byte.TryParse(s[4..6], NumberStyles.HexNumber, CultureInfo.InvariantCulture, out byte b))
        {
            color = new RgbColor(r, g, b);
            return true;
        }
        return false;
    }
}

public sealed class LightingConfiguration
{
    public int Mode { get; set; }
    public int Speed { get; set; } = 2; // 0..4
    public int Brightness { get; set; } = 5; // 1..10
    public List<RgbColor> ZoneColors { get; set; } =
    [
        new RgbColor(0, 170, 255),
        new RgbColor(255, 64, 128),
        new RgbColor(64, 255, 160),
    ];

    public LightingConfiguration Clone() => new()
    {
        Mode = Mode,
        Speed = Speed,
        Brightness = Brightness,
        ZoneColors = [.. ZoneColors]
    };
}
