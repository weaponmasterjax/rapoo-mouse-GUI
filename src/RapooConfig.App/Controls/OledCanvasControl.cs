using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using RapooConfig.App.ViewModels;

namespace RapooConfig.App.Controls;

public sealed class OledCanvasControl : Control
{
    public static readonly StyledProperty<byte[]?> PixelsProperty =
        AvaloniaProperty.Register<OledCanvasControl, byte[]?>(nameof(Pixels));

    public static readonly StyledProperty<int> PixelWidthProperty =
        AvaloniaProperty.Register<OledCanvasControl, int>(nameof(PixelWidth), 64);

    public static readonly StyledProperty<int> PixelHeightProperty =
        AvaloniaProperty.Register<OledCanvasControl, int>(nameof(PixelHeight), 48);

    public static readonly StyledProperty<int> PixelVersionProperty =
        AvaloniaProperty.Register<OledCanvasControl, int>(nameof(PixelVersion));

    private static readonly IBrush BgBrush = new SolidColorBrush(Color.FromRgb(14, 18, 26));
    private static readonly IBrush GridBrush = new SolidColorBrush(Color.FromRgb(32, 38, 52));
    private static readonly IBrush PixelOnBrush = new SolidColorBrush(Color.FromRgb(115, 226, 255));
    private bool? _dragDrawValue;

    public byte[]? Pixels
    {
        get => GetValue(PixelsProperty);
        set => SetValue(PixelsProperty, value);
    }

    public int PixelWidth
    {
        get => GetValue(PixelWidthProperty);
        set => SetValue(PixelWidthProperty, value);
    }

    public int PixelHeight
    {
        get => GetValue(PixelHeightProperty);
        set => SetValue(PixelHeightProperty, value);
    }

    public int PixelVersion
    {
        get => GetValue(PixelVersionProperty);
        set => SetValue(PixelVersionProperty, value);
    }

    static OledCanvasControl()
    {
        AffectsRender<OledCanvasControl>(PixelsProperty, PixelWidthProperty, PixelHeightProperty, PixelVersionProperty);
        AffectsMeasure<OledCanvasControl>(PixelWidthProperty, PixelHeightProperty);
    }

    protected override Size MeasureOverride(Size availableSize)
    {
        int w = Math.Max(16, PixelWidth);
        int h = Math.Max(16, PixelHeight);
        int cell = GetCellSize(w);
        return new Size(w * cell, h * cell);
    }

    private static int GetCellSize(int pixelWidth) => pixelWidth >= 128 ? 5 : 8;

    public override void Render(DrawingContext context)
    {
        int w = Math.Max(16, PixelWidth);
        int h = Math.Max(16, PixelHeight);
        int cell = GetCellSize(w);
        double totalW = w * cell;
        double totalH = h * cell;

        context.FillRectangle(BgBrush, new Rect(0, 0, totalW, totalH));

        var pixels = Pixels;
        for (int y = 0; y < h; y++)
        {
            for (int x = 0; x < w; x++)
            {
                int idx = y * w + x;
                bool isOn = pixels is not null && idx < pixels.Length && pixels[idx] != 0;
                var rect = new Rect(x * cell + 0.5, y * cell + 0.5, cell - 1.0, cell - 1.0);
                context.FillRectangle(isOn ? PixelOnBrush : GridBrush, rect);
            }
        }
    }

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        var props = e.GetCurrentPoint(this).Properties;
        _dragDrawValue = !props.IsRightButtonPressed;
        ApplyPointer(e.GetPosition(this), _dragDrawValue.Value);
    }

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);
        if (_dragDrawValue is { } draw)
            ApplyPointer(e.GetPosition(this), draw);
    }

    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        base.OnPointerReleased(e);
        _dragDrawValue = null;
    }

    private void ApplyPointer(Point pos, bool on)
    {
        int w = Math.Max(16, PixelWidth);
        int h = Math.Max(16, PixelHeight);
        int cell = GetCellSize(w);
        int px = (int)(pos.X / cell);
        int py = (int)(pos.Y / cell);
        if ((uint)px < (uint)w && (uint)py < (uint)h && DataContext is MainWindowViewModel vm)
        {
            vm.SetOledPixel(px, py, on);
        }
    }
}
