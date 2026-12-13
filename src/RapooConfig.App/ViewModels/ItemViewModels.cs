using CommunityToolkit.Mvvm.ComponentModel;
using RapooConfig.App.Services;
using RapooConfig.Protocol.Models;
using RapooConfig.Protocol.Protocol;

namespace RapooConfig.App.ViewModels;

public sealed partial class DpiStageViewModel : ObservableObject
{
    private readonly Action _onChanged;

    public int Index { get; }
    public int StageNumber => Index + 1;

    [ObservableProperty] private int _x;
    [ObservableProperty] private int _y;
    [ObservableProperty] private bool _enabled;
    [ObservableProperty] private bool _isActive;
    [ObservableProperty] private bool _independentXY;

    public DpiStageViewModel(DpiStage model, bool isActive, bool independentXY, Action onChanged)
    {
        Index = model.Index;
        _x = model.X;
        _y = model.Y;
        _enabled = model.Enabled;
        _isActive = isActive;
        _independentXY = independentXY;
        _onChanged = onChanged;
    }

    partial void OnXChanged(int value)
    {
        if (!IndependentXY && _y != value)
            Y = value;
        _onChanged();
    }

    partial void OnYChanged(int value) => _onChanged();
    partial void OnEnabledChanged(bool value) => _onChanged();

    public DpiStage ToModel() => new() { Index = Index, X = X, Y = IndependentXY ? Y : X, Enabled = Enabled };
}

public sealed partial class ButtonSlotViewModel : ObservableObject
{
    private readonly LocalizationService _loc;
    public MouseButtonId ButtonId { get; }

    [ObservableProperty] private KeyBinding _binding;
    [ObservableProperty] private bool _isSelected;

    public string ButtonDisplayName => ButtonId switch
    {
        MouseButtonId.Left => _loc.IsChinese ? "左键 (Left)" : "Left Button",
        MouseButtonId.Right => _loc.IsChinese ? "右键 (Right)" : "Right Button",
        MouseButtonId.Middle => _loc.IsChinese ? "中键 (Middle)" : "Middle Button",
        MouseButtonId.DpiPlus => "DPI+",
        MouseButtonId.DpiMinus => "DPI-",
        MouseButtonId.Forward => _loc.IsChinese ? "前进 (侧键上)" : "Forward",
        MouseButtonId.Back => _loc.IsChinese ? "后退 (侧键下)" : "Back",
        MouseButtonId.ScrollUp => _loc.IsChinese ? "滚轮前滚" : "Scroll Up",
        MouseButtonId.ScrollDown => _loc.IsChinese ? "滚轮后滚" : "Scroll Down",
        MouseButtonId.Diy => _loc.IsChinese ? "底部 DIY 键" : "Bottom DIY Button",
        _ => ButtonId.ToString()
    };

    public string Summary => KeyCodecs.FormatBindingSummary(Binding, _loc.IsChinese);

    public ButtonSlotViewModel(MouseButtonId buttonId, KeyBinding binding, LocalizationService loc)
    {
        ButtonId = buttonId;
        _binding = binding;
        _loc = loc;
    }

    public void NotifyDisplayChanged()
    {
        OnPropertyChanged(nameof(ButtonDisplayName));
        OnPropertyChanged(nameof(Summary));
    }
}

public sealed partial class MacroEventViewModel : ObservableObject
{
    [ObservableProperty] private MacroEventKind _kind;
    [ObservableProperty] private ushort _code;
    [ObservableProperty] private int _delayMs;
    [ObservableProperty] private short _deltaX;
    [ObservableProperty] private short _deltaY;

    public string KindLabel => Kind switch
    {
        MacroEventKind.KeyDown => "Key Down",
        MacroEventKind.KeyUp => "Key Up",
        MacroEventKind.MouseDown => "Mouse Down",
        MacroEventKind.MouseUp => "Mouse Up",
        MacroEventKind.Delay => "Delay",
        MacroEventKind.MouseMove => "Move",
        _ => Kind.ToString()
    };

    public string DetailLabel => Kind switch
    {
        MacroEventKind.KeyDown or MacroEventKind.KeyUp => HidKeyTable.GetName((byte)Code),
        MacroEventKind.MouseDown or MacroEventKind.MouseUp => ((MacroMouseButton)Code).ToString(),
        MacroEventKind.Delay => $"{DelayMs} ms",
        MacroEventKind.MouseMove => $"dX={DeltaX}, dY={DeltaY}",
        _ => string.Empty
    };

    public MacroEventViewModel(MacroEvent ev)
    {
        _kind = ev.Kind;
        _code = ev.Code;
        _delayMs = ev.DelayMs;
        _deltaX = ev.DeltaX;
        _deltaY = ev.DeltaY;
    }

    partial void OnDelayMsChanged(int value) => OnPropertyChanged(nameof(DetailLabel));

    public MacroEvent ToModel() => new()
    {
        Kind = Kind,
        Code = Code,
        DelayMs = DelayMs,
        DeltaX = DeltaX,
        DeltaY = DeltaY
    };
}

public sealed record FunctionOption(KeyFunctionType Function, string Category, string DisplayName)
{
    public override string ToString() => DisplayName;
}

public sealed record ShortcutPreset(string DisplayName, KeyModifiers Modifiers, byte HidKeyCode)
{
    public override string ToString() => DisplayName;
}
