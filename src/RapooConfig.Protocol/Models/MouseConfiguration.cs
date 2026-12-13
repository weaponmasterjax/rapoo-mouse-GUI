namespace RapooConfig.Protocol.Models;

public sealed class DpiStage
{
    public int Index { get; set; }
    public int X { get; set; } = 1600;
    public int Y { get; set; } = 1600;
    public bool Enabled { get; set; } = true;

    public DpiStage Clone() => new()
    {
        Index = Index,
        X = X,
        Y = Y,
        Enabled = Enabled
    };
}

public sealed class MouseConfiguration
{
    public const int MaxDpiStages = 7;
    public const int MinDpi = 50;
    public const int MaxDpi = 26000;
    public const int DpiStep = 50;

    public List<DpiStage> DpiStages { get; set; } = CreateDefaultDpiStages();
    public int ActiveDpiIndex { get; set; } = 3;
    public bool IndependentDpiXY { get; set; }
    public int PollingRateHz { get; set; } = 1000;
    public bool Support8K { get; set; }

    /// <summary>
    /// 0..10 for 11-step fine LOD (1.0mm .. 2.0mm in 0.1mm steps), or 0..1 for 2-step (1mm / 2mm).
    /// Stored in flash 0x0884 as LodLevel + 1.
    /// </summary>
    public int LodLevel { get; set; } = 1;

    public bool MotionSync { get; set; } = true;
    public bool AngleSnapping { get; set; }
    public bool RippleControl { get; set; }
    public int SensorAngle { get; set; }
    public bool GlassMode { get; set; }
    public int KeyDownDebounceMs { get; set; } = 4;
    public int KeyUpDebounceMs { get; set; } = 4;
    public int SleepTimeMinutes { get; set; } = 10;

    public List<KeyBinding> KeyBindings { get; set; } = CreateDefaultKeyBindings();

    public LightingConfiguration? Lighting { get; set; }
    public OledConfiguration? Oled { get; set; }
    public PowerSavingConfiguration? PowerSaving { get; set; }
    public KeyboardConfiguration? Keyboard { get; set; }

    public MouseConfiguration Clone() => new()
    {
        DpiStages = DpiStages.Select(s => s.Clone()).ToList(),
        ActiveDpiIndex = ActiveDpiIndex,
        IndependentDpiXY = IndependentDpiXY,
        PollingRateHz = PollingRateHz,
        Support8K = Support8K,
        LodLevel = LodLevel,
        MotionSync = MotionSync,
        AngleSnapping = AngleSnapping,
        RippleControl = RippleControl,
        SensorAngle = SensorAngle,
        GlassMode = GlassMode,
        KeyDownDebounceMs = KeyDownDebounceMs,
        KeyUpDebounceMs = KeyUpDebounceMs,
        SleepTimeMinutes = SleepTimeMinutes,
        KeyBindings = KeyBindings.Select(k => k.Clone()).ToList(),
        Lighting = Lighting?.Clone(),
        Oled = Oled?.Clone(),
        PowerSaving = PowerSaving?.Clone(),
        Keyboard = Keyboard?.Clone(),
    };

    public static List<DpiStage> CreateDefaultDpiStages() =>
    [
        new DpiStage { Index = 0, X = 400, Y = 400, Enabled = true },
        new DpiStage { Index = 1, X = 800, Y = 800, Enabled = true },
        new DpiStage { Index = 2, X = 1200, Y = 1200, Enabled = true },
        new DpiStage { Index = 3, X = 1600, Y = 1600, Enabled = true },
        new DpiStage { Index = 4, X = 3200, Y = 3200, Enabled = true },
        new DpiStage { Index = 5, X = 6400, Y = 6400, Enabled = true },
        new DpiStage { Index = 6, X = 26000, Y = 26000, Enabled = true },
    ];

    public static List<KeyBinding> CreateDefaultKeyBindings() =>
    [
        new KeyBinding { ButtonId = MouseButtonId.Left, Function = KeyFunctionType.LeftClick },
        new KeyBinding { ButtonId = MouseButtonId.Right, Function = KeyFunctionType.RightClick },
        new KeyBinding { ButtonId = MouseButtonId.Middle, Function = KeyFunctionType.MiddleClick },
        new KeyBinding { ButtonId = MouseButtonId.DpiPlus, Function = KeyFunctionType.DpiPlus },
        new KeyBinding { ButtonId = MouseButtonId.DpiMinus, Function = KeyFunctionType.DpiMinus },
        new KeyBinding { ButtonId = MouseButtonId.Forward, Function = KeyFunctionType.Forward },
        new KeyBinding { ButtonId = MouseButtonId.Back, Function = KeyFunctionType.Back },
        new KeyBinding { ButtonId = MouseButtonId.ScrollUp, Function = KeyFunctionType.ScrollUp },
        new KeyBinding { ButtonId = MouseButtonId.ScrollDown, Function = KeyFunctionType.ScrollDown },
        new KeyBinding { ButtonId = MouseButtonId.Diy, Function = KeyFunctionType.ReceiverPollingSwitch },
    ];
}
