using CommunityToolkit.Mvvm.ComponentModel;
using RapooConfig.App.Services;
using RapooConfig.Protocol.Models;
using RapooConfig.Protocol.Protocol;

namespace RapooConfig.App.ViewModels;

public sealed partial class DpiStageViewModel : ObservableObject
{
    private readonly Action _onChanged;
    private readonly IReadOnlyList<int>? _optionalDpiValues;

    public int Index { get; }
    public int StageNumber => Index + 1;
    public int MinDpi { get; }
    public int MaxDpi { get; }
    public int DpiStep { get; }

    [ObservableProperty] private int _x;
    [ObservableProperty] private int _y;
    [ObservableProperty] private bool _enabled;
    [ObservableProperty] private bool _isActive;
    [ObservableProperty] private bool _independentXY;

    public DpiStageViewModel(
        DpiStage model,
        bool isActive,
        bool independentXY,
        int minDpi,
        int maxDpi,
        int dpiStep,
        IReadOnlyList<int>? optionalDpiValues,
        Action onChanged)
    {
        Index = model.Index;
        MinDpi = Math.Max(10, minDpi);
        MaxDpi = Math.Max(MinDpi, maxDpi);
        DpiStep = Math.Max(10, dpiStep);
        _optionalDpiValues = optionalDpiValues;
        _x = SnapValue(model.X);
        _y = SnapValue(model.Y);
        _enabled = model.Enabled;
        _isActive = isActive;
        _independentXY = independentXY;
        _onChanged = onChanged;
    }

    private int SnapValue(int raw)
    {
        int clamped = Math.Clamp(raw, MinDpi, MaxDpi);
        if (_optionalDpiValues is { Count: > 0 })
            return _optionalDpiValues.MinBy(v => Math.Abs(v - clamped));
        return clamped;
    }

    partial void OnXChanged(int value)
    {
        int snapped = SnapValue(value);
        if (snapped != value)
        {
            X = snapped;
            return;
        }
        if (!IndependentXY && _y != value)
            Y = value;
        _onChanged();
    }

    partial void OnYChanged(int value)
    {
        int snapped = SnapValue(value);
        if (snapped != value)
        {
            Y = snapped;
            return;
        }
        _onChanged();
    }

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
        MouseButtonId.ForwardAlt => _loc.IsChinese ? "前进 (侧键)" : "Forward (Alt)",
        MouseButtonId.BackAlt => _loc.IsChinese ? "后退 (侧键)" : "Back (Alt)",
        MouseButtonId.DpiPlus => "DPI+",
        MouseButtonId.DpiMinus => "DPI-",
        MouseButtonId.Forward => _loc.IsChinese ? "前进 (侧键上)" : "Forward",
        MouseButtonId.Back => _loc.IsChinese ? "后退 (侧键下)" : "Back",
        MouseButtonId.Extra1 => _loc.IsChinese ? "扩展按键 1" : "Extra Button 1",
        MouseButtonId.Extra2 => _loc.IsChinese ? "扩展按键 2" : "Extra Button 2",
        MouseButtonId.ScrollUp => _loc.IsChinese ? "滚轮前滚" : "Scroll Up",
        MouseButtonId.ScrollDown => _loc.IsChinese ? "滚轮后滚" : "Scroll Down",
        MouseButtonId.ScrollRight => _loc.IsChinese ? "滚轮右摆" : "Scroll Right",
        MouseButtonId.ScrollLeft => _loc.IsChinese ? "滚轮左摆" : "Scroll Left",
        MouseButtonId.Diy => _loc.IsChinese ? "DIY 自定义键" : "DIY Button",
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

public sealed partial class KeyboardKeyViewModel : ObservableObject
{
    public int KeyIndex { get; }
    public string Label { get; }
    [ObservableProperty] private KeyBinding _binding;

    public string Summary => KeyCodecs.FormatBindingSummary(Binding, false);

    public KeyboardKeyViewModel(KeyboardKeyBinding model)
    {
        KeyIndex = model.KeyIndex;
        Label = model.Label;
        _binding = model.Binding;
    }

    public void NotifyUpdated() => OnPropertyChanged(nameof(Summary));

    public KeyboardKeyBinding ToModel() => new()
    {
        KeyIndex = KeyIndex,
        Label = Label,
        Binding = Binding.Clone()
    };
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
