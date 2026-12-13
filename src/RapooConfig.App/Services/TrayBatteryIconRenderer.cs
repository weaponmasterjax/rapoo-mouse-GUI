using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform;

namespace RapooConfig.App.Services;

/// <summary>
/// Renders dynamic, high-contrast battery status icons for Linux (KDE StatusNotifierItem / GNOME AppIndicator)
/// and Windows system trays.
/// </summary>
public static class TrayBatteryIconRenderer
{
    private static readonly Uri DefaultAppIconUri = new("avares://RapooConfig/Assets/app-icon.png");

    public static WindowIcon CreateIcon(bool isConnected, bool isWireless, int batteryPercent, bool showBatteryBadge, bool isCharging = false)
    {
        try
        {
            if (showBatteryBadge && isConnected && (isWireless || isCharging) && batteryPercent >= 0)
            {
                return RenderBatteryBadgeIcon(Math.Clamp(batteryPercent, 0, 100), isCharging);
            }

            if (showBatteryBadge && isConnected && !isWireless)
            {
                return RenderAppIconWithStatusDot(Color.Parse("#38BDF8"));
            }
        }
        catch
        {
            // Fallback cleanly to static app icon if offscreen bitmap rendering is unavailable
        }

        using var stream = AssetLoader.Open(DefaultAppIconUri);
        return new WindowIcon(stream);
    }

    private static WindowIcon RenderBatteryBadgeIcon(int percent, bool isCharging)
    {
        const int size = 64;
        var accent = isCharging ? Color.Parse("#22C55E") : GetBatteryColor(percent);
        var bgBrush = new SolidColorBrush(Color.Parse("#0F172A"));
        var borderPen = new Pen(new SolidColorBrush(accent), 3.5);
        var trackBrush = new SolidColorBrush(Color.Parse("#1E293B"));
        var fillBrush = new SolidColorBrush(accent);
        var textBrush = Brushes.White;

        var pixelSize = new PixelSize(size, size);
        using var rtb = new RenderTargetBitmap(pixelSize, new Vector(96, 96));
        using (var ctx = rtb.CreateDrawingContext())
        {
            // Rounded badge background with battery-colored border
            var badgeRect = new RoundedRect(new Rect(3, 3, size - 6, size - 6), 14);
            ctx.DrawRectangle(bgBrush, borderPen, badgeRect);

            // Large bold battery percentage text
            string label = percent >= 100 ? "100" : (percent < 10 ? $"{percent}%" : $"{percent}");
            double fontSize = percent >= 100 ? 23 : (percent < 10 ? 27 : 31);
            var typeface = new Typeface(FontFamily.Default, FontStyle.Normal, FontWeight.Bold);
            var ft = new FormattedText(
                label,
                CultureInfo.InvariantCulture,
                FlowDirection.LeftToRight,
                typeface,
                fontSize,
                textBrush);

            double textX = (size - ft.Width) / 2.0;
            double textY = Math.Max(4, (44 - ft.Height) / 2.0 + 2);
            ctx.DrawText(ft, new Point(textX, textY));

            // Bottom battery level progress bar
            var trackRect = new RoundedRect(new Rect(10, 46, 44, 9), 4.5);
            ctx.DrawRectangle(trackBrush, null, trackRect);

            double fillWidth = Math.Max(5.0, 44.0 * percent / 100.0);
            var fillRect = new RoundedRect(new Rect(10, 46, fillWidth, 9), 4.5);
            ctx.DrawRectangle(fillBrush, null, fillRect);
        }

        using var ms = new MemoryStream();
        rtb.Save(ms);
        ms.Position = 0;
        return new WindowIcon(ms);
    }

    private static WindowIcon RenderAppIconWithStatusDot(Color dotColor)
    {
        const int size = 64;
        using var baseStream = AssetLoader.Open(DefaultAppIconUri);
        using var baseBmp = new Bitmap(baseStream);

        var pixelSize = new PixelSize(size, size);
        using var rtb = new RenderTargetBitmap(pixelSize, new Vector(96, 96));
        using (var ctx = rtb.CreateDrawingContext())
        {
            ctx.DrawImage(baseBmp, new Rect(0, 0, size, size));
            var center = new Point(51, 51);
            ctx.DrawEllipse(new SolidColorBrush(Color.Parse("#0B1324")), null, center, 10, 10);
            ctx.DrawEllipse(new SolidColorBrush(dotColor), null, center, 7, 7);
        }

        using var ms = new MemoryStream();
        rtb.Save(ms);
        ms.Position = 0;
        return new WindowIcon(ms);
    }

    private static Color GetBatteryColor(int percent) => percent switch
    {
        >= 60 => Color.Parse("#22C55E"),
        >= 30 => Color.Parse("#38BDF8"),
        >= 16 => Color.Parse("#F59E0B"),
        _ => Color.Parse("#EF4444")
    };
}
