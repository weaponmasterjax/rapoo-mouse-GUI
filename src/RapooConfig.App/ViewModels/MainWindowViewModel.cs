using System.Collections.ObjectModel;
using System.Diagnostics;
using Avalonia;
using Avalonia.Media;
using Avalonia.Styling;
using Avalonia.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using RapooConfig.App.Services;
using RapooConfig.Protocol.Hid;
using RapooConfig.Protocol.Models;
using RapooConfig.Protocol.Protocol;
using RapooConfig.Protocol.Storage;

namespace RapooConfig.App.ViewModels;

public sealed partial class MainWindowViewModel : ViewModelBase, IDisposable
{
    private readonly IHidTransport _transport;
    private readonly ProfileRepository _repository;
    private readonly LinuxUPowerBridgeClient _upowerBridge = new();
    private readonly DispatcherTimer _pollTimer;
    private readonly IReadOnlyList<DeviceProfileDescriptor> _allCatalogDevices;
    private readonly List<KeyboardKeyViewModel> _allKeyboardKeys = [];
    private RapooDeviceClient? _client;
    private CancellationTokenSource? _pairingCts;
    private bool _suppressDirty;
    private bool _suppressLightingHexSync;
    private MouseConfiguration _committedConfig = new();
    private List<RgbColor> _zoneColors =
    [
        new RgbColor(0, 170, 255),
        new RgbColor(255, 64, 128),
        new RgbColor(64, 255, 160)
    ];

    public LocalizationService L { get; }

    // Connection & Capabilities
    [ObservableProperty] private DeviceProfileDescriptor _currentDevice = DeviceCatalog.KnownDevices[0x1205];
    [ObservableProperty] private bool _isConnected;
    [ObservableProperty] private bool _isPreviewMode;
    [ObservableProperty] private bool _isBusy;
    [ObservableProperty] private bool _hasUnsavedChanges;
    [ObservableProperty] private string _deviceName = "Rapoo VT9PRO";
    [ObservableProperty] private string _connectionLabel = "Disconnected";
    [ObservableProperty] private string _devicePath = string.Empty;
    [ObservableProperty] private string _vidPidLabel = string.Empty;
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(BatteryPillText), nameof(BatteryCardText), nameof(TrayBatteryLine), nameof(TrayTooltip))]
    private int _batteryPercent = -1;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(BatteryPillText), nameof(BatteryCardText), nameof(TrayBatteryLine), nameof(TrayTooltip))]
    private bool _isCharging;

    [ObservableProperty] private int _mouseFwVersion = -1;
    [ObservableProperty] private int _dongleFwVersion = -1;
    [ObservableProperty] private bool _isWireless;
    [ObservableProperty] private bool _supports8K = true;
    [ObservableProperty] private string _statusBanner = string.Empty;
    [ObservableProperty] private bool _leftClickGuardTriggered;

    public string BatteryPillText => BatteryPercent >= 0
        ? (IsCharging ? $"⚡ {BatteryPercent}%" : $"🔋 {BatteryPercent}%")
        : "🔋 --%";
    public string BatteryCardText => BatteryPercent >= 0
        ? (IsCharging ? $"⚡ {BatteryPercent}%" : $"{BatteryPercent}%")
        : "--%";

    public bool IsMouse => CurrentDevice.DeviceKind == DeviceKind.Mouse;
    public bool IsKeyboard => CurrentDevice.DeviceKind == DeviceKind.Keyboard;
    public bool HasRgb => CurrentDevice.HasRgb;
    public bool HasOled => CurrentDevice.HasOled;
    public bool HasSensorTuning => CurrentDevice.HasSensorTuning;
    public bool HasPowerSaving => CurrentDevice.HasPowerSaving;
    public bool CanWriteLive => IsConnected && !IsPreviewMode && !IsBusy;
    public IBrush StatusDotBrush => IsConnected
        ? Brushes.LimeGreen
        : (IsPreviewMode ? Brushes.Orange : Brushes.IndianRed);
    public int DpiMin => Math.Max(10, CurrentDevice.DpiMin);
    public int DpiMax => Math.Max(DpiMin, CurrentDevice.DpiMax);
    public int DpiStep => Math.Max(10, CurrentDevice.DpiStep);
    public string DpiRangeSummary => IsMouse
        ? (CurrentDevice.DpiSecondaryMin.HasValue
            ? $"7 stages · {DpiMin}–{DpiMax} DPI (step {DpiStep} / {CurrentDevice.DpiSecondaryStep} above {CurrentDevice.DpiSecondaryMin})"
            : $"7 stages · {DpiMin}–{DpiMax} DPI (step {DpiStep})")
        : string.Empty;

    // Navigation & Diagram View
    [ObservableProperty] private int _selectedNavIndex;
    [ObservableProperty] private bool _isBottomView;

    // DPI State
    public ObservableCollection<DpiStageViewModel> DpiStages { get; } = [];
    public ObservableCollection<int> DpiPresets { get; } = [400, 800, 1200, 1600, 2400, 3200, 6400];
    [ObservableProperty] private int _activeDpiIndex = 3;
    [ObservableProperty] private bool _independentDpiXY;

    // Performance, Sensor & Power Saving State
    public ObservableCollection<int> AvailablePollingRates { get; } = [125, 250, 500, 1000, 2000, 4000, 8000];
    [ObservableProperty] private int _pollingRateHz = 1000;
    [ObservableProperty] private bool _support8K;
    [ObservableProperty] private int _lodLevel = 1; // 0..10 => 1.0..2.0mm
    [ObservableProperty] private bool _motionSync = true;
    [ObservableProperty] private bool _angleSnapping;
    [ObservableProperty] private bool _rippleControl;
    [ObservableProperty] private int _sensorAngle;
    [ObservableProperty] private bool _glassMode;
    [ObservableProperty] private int _keyDownDebounceMs = 4;
    [ObservableProperty] private int _keyUpDebounceMs = 4;
    [ObservableProperty] private int _sleepTimeMinutes = 10;
    [ObservableProperty] private int _lowBatteryThresholdPercent = 20;
    [ObservableProperty] private int _powerSavingModeIndex = 1;
    public int[] DebounceOptions { get; } = RapooPackets.DebounceOptionsMs;
    public int[] PowerSavingModes { get; } = [0, 1, 2, 3];

    public string LodLabel => $"{(10 + LodLevel) / 10.0:F1} mm";
    public string SensorAngleLabel => $"{SensorAngle:+#;-#;0}°";
    public string ActiveDpiDisplay => IsKeyboard
        ? $"{CurrentDevice.KeyboardKeyCount} Keys"
        : (ActiveDpiIndex >= 0 && ActiveDpiIndex < DpiStages.Count
            ? $"{DpiStages[ActiveDpiIndex].X} DPI"
            : "—");

    // RGB Lighting State
    public ObservableCollection<string> LightModeNames { get; } = [];
    public ObservableCollection<int> AvailableZones { get; } = [1];
    public string[] LightPresetHexColors { get; } = ["#00AAFF", "#FF2E63", "#08D9D6", "#A8FF3E", "#FFB800", "#B565FF", "#FFFFFF"];
    [ObservableProperty] private int _lightModeIndex;
    [ObservableProperty] private int _lightSpeed = 2;
    [ObservableProperty] private int _lightBrightness = 8;
    [ObservableProperty] private int _selectedZoneIndex;
    [ObservableProperty] private int _zoneColorR = 0;
    [ObservableProperty] private int _zoneColorG = 170;
    [ObservableProperty] private int _zoneColorB = 255;
    [ObservableProperty] private string _zoneColorHex = "#00AAFF";
    public IBrush ZoneColorBrush => new SolidColorBrush(Color.FromRgb((byte)ZoneColorR, (byte)ZoneColorG, (byte)ZoneColorB));

    // OLED Display State
    public ObservableCollection<OledModeOption> OledModes { get; } = [];
    public int[] OledFontScales { get; } = [1, 2];
    [ObservableProperty] private OledModeOption? _selectedOledMode;
    [ObservableProperty] private int _oledWidth = 64;
    [ObservableProperty] private int _oledHeight = 48;
    [ObservableProperty] private byte[] _oledPixels = new byte[64 * 48];
    [ObservableProperty] private int _oledPixelVersion;
    [ObservableProperty] private string _oledTextInput = "RAPOO";
    [ObservableProperty] private int _oledFontScale = 1;

    // Keyboard State
    public ObservableCollection<KeyboardKeyViewModel> FilteredKeyboardKeys { get; } = [];
    [ObservableProperty] private bool _keyboardWinKeyLocked;
    [ObservableProperty] private string _keyboardSearchText = string.Empty;
    [ObservableProperty] private KeyboardKeyViewModel? _selectedKeyboardKey;
    [ObservableProperty] private HidKeyEntry? _selectedKeyboardTargetHidKey;

    // Buttons State
    public ObservableCollection<ButtonSlotViewModel> ButtonSlots { get; } = [];
    [ObservableProperty] private ButtonSlotViewModel? _selectedButton;
    [ObservableProperty] private FunctionOption? _selectedFunctionOption;
    [ObservableProperty] private bool _isKeyboardMode;
    [ObservableProperty] private bool _isMacroMode;
    [ObservableProperty] private bool _modCtrl;
    [ObservableProperty] private bool _modShift;
    [ObservableProperty] private bool _modAlt;
    [ObservableProperty] private bool _modWin;
    [ObservableProperty] private HidKeyEntry? _selectedHidKey;
    [ObservableProperty] private int _selectedButtonMacroSlot;
    [ObservableProperty] private MacroDefinition? _selectedButtonLocalMacro;
    [ObservableProperty] private ShortcutPreset? _selectedShortcutPreset;

    public IReadOnlyList<HidKeyEntry> HidKeys => HidKeyTable.AllKeys;
    public IReadOnlyList<int> MacroSlotIndices { get; } = Enumerable.Range(0, MacroDefinition.MaxFlashSlots).ToList();
    public ObservableCollection<FunctionOption> FunctionOptions { get; } = [];
    public ObservableCollection<ShortcutPreset> ShortcutPresets { get; } = [];

    // Profiles
    public ObservableCollection<LocalProfile> Profiles { get; } = [];
    [ObservableProperty] private LocalProfile? _selectedProfile;
    [ObservableProperty] private string _newProfileName = "Gaming Profile";

    // Macros
    public ObservableCollection<MacroDefinition> Macros { get; } = [];
    [ObservableProperty] private MacroDefinition? _selectedMacro;
    [ObservableProperty] private string _editingMacroName = "New Macro";
    [ObservableProperty] private MacroRepeatMode _editingMacroRepeatMode = MacroRepeatMode.RepeatCount;
    [ObservableProperty] private int _editingMacroRepeatCount = 1;
    [ObservableProperty] private int _editingMacroTargetSlot;
    public ObservableCollection<MacroEventViewModel> EditingMacroEvents { get; } = [];
    [ObservableProperty] private MacroEventViewModel? _selectedMacroEvent;
    [ObservableProperty] private bool _isRecordingMacro;
    [ObservableProperty] private int _macroDelayModeIndex; // 0=Real, 1=Fixed, 2=None
    [ObservableProperty] private int _macroFixedDelayMs = 20;
    [ObservableProperty] private int _insertDelayMs = 50;
    [ObservableProperty] private HidKeyEntry? _insertHidKey;
    [ObservableProperty] private MacroMouseButton _insertMouseButton = MacroMouseButton.Left;
    [ObservableProperty] private short _insertMoveX = 10;
    [ObservableProperty] private short _insertMoveY;
    [ObservableProperty] private int _compiledMacroBytes;
    private readonly Stopwatch _recordSw = new();
    private long _lastRecordMs;

    public IReadOnlyList<MacroRepeatMode> MacroRepeatModes { get; } =
        [MacroRepeatMode.RepeatCount, MacroRepeatMode.WhileHeld, MacroRepeatMode.Toggle];
    public IReadOnlyList<MacroMouseButton> MacroMouseButtons { get; } =
        [MacroMouseButton.Left, MacroMouseButton.Right, MacroMouseButton.Middle, MacroMouseButton.Forward, MacroMouseButton.Back];

    // Catalog, Pairing & Diagnostics
    public ObservableCollection<DeviceProfileDescriptor> FilteredCatalogDevices { get; } = [];
    [ObservableProperty] private string _catalogSearchText = string.Empty;
    [ObservableProperty] private DeviceProfileDescriptor? _selectedCatalogDevice;
    public string CatalogCountSummary => $"{_allCatalogDevices.Count} PIDs";

    [ObservableProperty] private bool _isPairing;
    [ObservableProperty] private double _pairingProgressValue;
    [ObservableProperty] private string _pairingStatusText = string.Empty;
    [ObservableProperty] private string _rawFlashSnapshot = "Click 'Read Flash Snapshot' to inspect raw device memory.";
    [ObservableProperty] private string _enumeratedDevicesText = string.Empty;
    public string UdevRulesText { get; } =
        "# /etc/udev/rules.d/99-rapoo-mouse.rules\n" +
        "KERNEL==\"hidraw*\", ATTRS{idVendor}==\"24ae\", MODE=\"0666\", TAG+=\"uaccess\"\n" +
        "SUBSYSTEM==\"usb\", ATTRS{idVendor}==\"24ae\", MODE=\"0666\", TAG+=\"uaccess\"";

    // App Preferences
    [ObservableProperty] private string _selectedLanguage = "zh-CN";
    [ObservableProperty] private string _selectedTheme = "System";
    [ObservableProperty] private int _batteryPollSeconds = 30;
    [ObservableProperty] private bool _minimizeToTrayOnMinimize = true;
    [ObservableProperty] private bool _minimizeToTrayOnClose = true;
    [ObservableProperty] private bool _showTrayBatteryBadge = true;
    [ObservableProperty] private bool _lowBatteryNotification = true;
    [ObservableProperty] private bool _exposeBatteryToUPower = true;
    [ObservableProperty] private bool _autostartInTray;
    private int _lastNotifiedLowBatteryThreshold = int.MaxValue;
    public IReadOnlyList<string> Languages { get; } = ["zh-CN", "en-US"];
    public IReadOnlyList<string> Themes { get; } = ["System", "Dark", "Light"];

    public string TrayBatteryLine
    {
        get
        {
            if (IsConnected)
            {
                if ((IsWireless || IsCharging) && BatteryPercent >= 0)
                {
                    string prefix = IsCharging ? "⚡ " : "";
                    return $"{DeviceName} · {prefix}{string.Format(L["TrayBatteryFmt"], BatteryPercent)}";
                }
                return $"{DeviceName} · {L["Wired"]}";
            }
            if (IsPreviewMode)
                return $"{DeviceName} · {L["PreviewModeBadge"]}";
            return L["Disconnected"];
        }
    }

    public string TrayTooltip
    {
        get
        {
            if (!IsConnected)
                return IsPreviewMode ? $"{DeviceName} ({L["PreviewModeBadge"]})" : L["Disconnected"];

            string batteryPart = (IsWireless || IsCharging) && BatteryPercent >= 0
                ? $"{(IsCharging ? "⚡ " : "")}{string.Format(L["TrayBatteryFmt"], BatteryPercent)}"
                : L["Wired"];
            return IsMouse
                ? $"{DeviceName}\n{batteryPart} · {ActiveDpiDisplay} · {PollingRateHz} Hz"
                : $"{DeviceName}\n{batteryPart}";
        }
    }

    public MainWindowViewModel()
    {
        _transport = HidTransportFactory.CreateDefault();
        _repository = new ProfileRepository();
        L = new LocalizationService();
        _allCatalogDevices = DeviceCatalog.GetAll();

        var prefs = _repository.LoadPreferences();
        _selectedLanguage = prefs.Language;
        _selectedTheme = prefs.Theme;
        _batteryPollSeconds = Math.Clamp(prefs.BatteryPollSeconds, 5, 300);
        _minimizeToTrayOnMinimize = prefs.MinimizeToTrayOnMinimize;
        _minimizeToTrayOnClose = prefs.MinimizeToTrayOnClose;
        _showTrayBatteryBadge = prefs.ShowTrayBatteryBadge;
        _lowBatteryNotification = prefs.LowBatteryNotification;
        _exposeBatteryToUPower = prefs.ExposeBatteryToUPower;
        _autostartInTray = LinuxAutostartService.IsEnabled();
        L.Language = _selectedLanguage;
        ApplyTheme(_selectedTheme);

        _insertHidKey = HidKeyTable.AllKeys[0];
        _selectedHidKey = HidKeyTable.AllKeys[0];
        _selectedKeyboardTargetHidKey = HidKeyTable.AllKeys[0];

        PopulateCatalogFilter();
        PopulateFunctionCatalog();
        LoadLocalData();
        ApplyDescriptorToCapabilities(CurrentDevice);
        LoadConfigurationIntoEditor(BuildDefaultConfigurationForDescriptor(CurrentDevice), markDirty: false);

        _pollTimer = new DispatcherTimer
        {
            Interval = TimeSpan.FromSeconds(_batteryPollSeconds)
        };
        _pollTimer.Tick += async (_, _) => await PollTelemetryTickAsync();
    }

    public async Task InitializeAsync()
    {
        await RefreshDeviceAsync();
        _pollTimer.Start();
    }

    private void PopulateCatalogFilter()
    {
        var query = CatalogSearchText.Trim();
        FilteredCatalogDevices.Clear();
        foreach (var d in _allCatalogDevices)
        {
            if (string.IsNullOrEmpty(query) ||
                d.ModelName.Contains(query, StringComparison.OrdinalIgnoreCase) ||
                d.ClassName.Contains(query, StringComparison.OrdinalIgnoreCase) ||
                d.Protocol.ToString().Contains(query, StringComparison.OrdinalIgnoreCase) ||
                $"{d.Pid:X4}".Contains(query, StringComparison.OrdinalIgnoreCase))
            {
                FilteredCatalogDevices.Add(d);
            }
        }
        SelectedCatalogDevice = FilteredCatalogDevices.FirstOrDefault(d => d.Pid == CurrentDevice.Pid)
            ?? FilteredCatalogDevices.FirstOrDefault();
    }

    partial void OnCatalogSearchTextChanged(string value) => PopulateCatalogFilter();

    private void ApplyDescriptorToCapabilities(DeviceProfileDescriptor profile)
    {
        CurrentDevice = profile;
        DeviceName = profile.ModelName;
        IsWireless = profile.IsWireless;
        Supports8K = profile.Supports8K;

        AvailablePollingRates.Clear();
        foreach (var r in profile.SupportedPollingRates)
            AvailablePollingRates.Add(r);

        DpiPresets.Clear();
        if (profile.DeviceKind == DeviceKind.Mouse)
        {
            int[] basePresets = [400, 800, 1200, 1600, 2400, 3200, 6400, 12800, 26000];
            foreach (int p in basePresets.Where(v => v >= profile.DpiMin && v <= profile.DpiMax).Take(7))
                DpiPresets.Add(p);
        }

        LightModeNames.Clear();
        foreach (var m in profile.RgbModeNames)
            LightModeNames.Add(m);

        AvailableZones.Clear();
        for (int i = 1; i <= Math.Max(1, profile.RgbZoneCount); i++)
            AvailableZones.Add(i);

        OledModes.Clear();
        foreach (var om in profile.OledModes)
            OledModes.Add(om);

        OledWidth = profile.HasOled ? profile.OledWidth : 64;
        OledHeight = profile.HasOled ? profile.OledHeight : 48;

        OnPropertyChanged(nameof(IsMouse));
        OnPropertyChanged(nameof(IsKeyboard));
        OnPropertyChanged(nameof(HasRgb));
        OnPropertyChanged(nameof(HasOled));
        OnPropertyChanged(nameof(HasSensorTuning));
        OnPropertyChanged(nameof(HasPowerSaving));
        OnPropertyChanged(nameof(CanWriteLive));
        OnPropertyChanged(nameof(DpiMin));
        OnPropertyChanged(nameof(DpiMax));
        OnPropertyChanged(nameof(DpiStep));
        OnPropertyChanged(nameof(DpiRangeSummary));
        OnPropertyChanged(nameof(ActiveDpiDisplay));
    }

    private static MouseConfiguration BuildDefaultConfigurationForDescriptor(DeviceProfileDescriptor profile)
    {
        var cfg = new MouseConfiguration
        {
            PollingRateHz = profile.SupportedPollingRates.Contains(1000) ? 1000 : profile.SupportedPollingRates.FirstOrDefault(1000),
            LodLevel = 1,
            ActiveDpiIndex = 3
        };

        int[] defaults = [400, 800, 1200, 1600, 2400, 3200, Math.Min(profile.DpiMax, 6400)];
        for (int i = 0; i < cfg.DpiStages.Count; i++)
        {
            int clamped = profile.DeviceKind == DeviceKind.Mouse
                ? Math.Clamp(defaults[i], profile.DpiMin, profile.DpiMax)
                : 800;
            cfg.DpiStages[i].X = clamped;
            cfg.DpiStages[i].Y = clamped;
        }

        if (profile.SupportedButtons.Count > 0)
        {
            cfg.KeyBindings = profile.SupportedButtons
                .Select(btn => new KeyBinding
                {
                    ButtonId = btn,
                    Function = btn switch
                    {
                        MouseButtonId.Left => KeyFunctionType.LeftClick,
                        MouseButtonId.Right => KeyFunctionType.RightClick,
                        MouseButtonId.Middle => KeyFunctionType.MiddleClick,
                        MouseButtonId.DpiPlus => KeyFunctionType.DpiPlus,
                        MouseButtonId.DpiMinus => KeyFunctionType.DpiMinus,
                        MouseButtonId.Forward or MouseButtonId.ForwardAlt => KeyFunctionType.Forward,
                        MouseButtonId.Back or MouseButtonId.BackAlt => KeyFunctionType.Back,
                        MouseButtonId.ScrollUp => KeyFunctionType.ScrollUp,
                        MouseButtonId.ScrollDown => KeyFunctionType.ScrollDown,
                        MouseButtonId.Diy => KeyFunctionType.DpiCycle,
                        _ => KeyFunctionType.Disabled
                    }
                })
                .ToList();
        }
        else if (profile.DeviceKind == DeviceKind.Keyboard)
        {
            cfg.KeyBindings = [];
            cfg.Keyboard = new KeyboardConfiguration
            {
                Keys = V700KeyboardDriver.CreateDefaultKeys(profile.KeyboardKeyCount > 0 ? profile.KeyboardKeyCount : 104)
            };
        }

        if (profile.HasRgb)
            cfg.Lighting = new LightingConfiguration();
        if (profile.HasPowerSaving)
            cfg.PowerSaving = new PowerSavingConfiguration();
        if (profile.HasOled)
        {
            byte modeId = profile.OledModes.LastOrDefault()?.ModeId ?? 8;
            cfg.Oled = new OledConfiguration(profile.OledWidth, profile.OledHeight, modeId)
            {
                Pixels = OledCodec.RenderText("RAPOO", profile.OledWidth, profile.OledHeight, 1)
            };
        }

        return cfg;
    }

    partial void OnIsConnectedChanged(bool value)
    {
        OnPropertyChanged(nameof(CanWriteLive));
        OnPropertyChanged(nameof(StatusDotBrush));
    }

    partial void OnIsPreviewModeChanged(bool value)
    {
        OnPropertyChanged(nameof(CanWriteLive));
        OnPropertyChanged(nameof(StatusDotBrush));
    }

    partial void OnIsBusyChanged(bool value) => OnPropertyChanged(nameof(CanWriteLive));

    private void PopulateFunctionCatalog()
    {
        FunctionOptions.Clear();
        bool zh = L.IsChinese;
        void Add(KeyFunctionType fn, string cat, string cn, string en) =>
            FunctionOptions.Add(new FunctionOption(fn, cat, zh ? cn : en));

        Add(KeyFunctionType.LeftClick, "Mouse", "鼠标左键", "Left Click");
        Add(KeyFunctionType.RightClick, "Mouse", "鼠标右键", "Right Click");
        Add(KeyFunctionType.MiddleClick, "Mouse", "鼠标中键", "Middle Click");
        Add(KeyFunctionType.Forward, "Mouse", "前进", "Forward");
        Add(KeyFunctionType.Back, "Mouse", "后退", "Back");
        Add(KeyFunctionType.ScrollUp, "Mouse", "滚轮前滚", "Scroll Up");
        Add(KeyFunctionType.ScrollDown, "Mouse", "滚轮后滚", "Scroll Down");
        Add(KeyFunctionType.Sniper, "Mouse", "狙击键", "Sniper Button");
        Add(KeyFunctionType.Fire, "Mouse", "火力键 (连发)", "Fire Button");
        Add(KeyFunctionType.DpiCycle, "Mouse", "DPI 循环", "DPI Cycle");
        Add(KeyFunctionType.DpiPlus, "Mouse", "DPI +", "DPI +");
        Add(KeyFunctionType.DpiMinus, "Mouse", "DPI -", "DPI -");
        Add(KeyFunctionType.ReceiverPollingSwitch, "Mouse", "接收器 / 回报率切换", "Receiver / Polling Switch");
        Add(KeyFunctionType.MacroSwitch, "Mouse", "宏切换", "Macro Switch");
        Add(KeyFunctionType.KeyboardKey, "Keyboard", "键盘按键 / 组合键", "Keyboard / Shortcut");
        Add(KeyFunctionType.Macro, "Macro", "绑定宏", "Assign Macro");
        Add(KeyFunctionType.MediaPlayPause, "Media", "多媒体：播放 / 暂停", "Media: Play / Pause");
        Add(KeyFunctionType.MediaStop, "Media", "多媒体：停止", "Media: Stop");
        Add(KeyFunctionType.MediaPrevious, "Media", "多媒体：上一曲", "Media: Previous");
        Add(KeyFunctionType.MediaNext, "Media", "多媒体：下一曲", "Media: Next");
        Add(KeyFunctionType.MediaVolumeUp, "Media", "多媒体：音量 +", "Media: Volume +");
        Add(KeyFunctionType.MediaVolumeDown, "Media", "多媒体：音量 -", "Media: Volume -");
        Add(KeyFunctionType.MediaMute, "Media", "多媒体：静音", "Media: Mute");
        Add(KeyFunctionType.MediaPlayer, "Media", "多媒体：播放器", "Media: Player");
        Add(KeyFunctionType.MediaCalculator, "Media", "系统：计算器", "System: Calculator");
        Add(KeyFunctionType.MediaEmail, "Media", "系统：电子邮件", "System: Email");
        Add(KeyFunctionType.MediaMyComputer, "Media", "系统：我的电脑", "System: My Computer");
        Add(KeyFunctionType.Disabled, "Other", "禁用按键", "Disable Button");

        ShortcutPresets.Clear();
        ShortcutPresets.Add(new(zh ? "复制 (Ctrl+C)" : "Copy (Ctrl+C)", KeyModifiers.LeftCtrl, 0x06));
        ShortcutPresets.Add(new(zh ? "粘贴 (Ctrl+V)" : "Paste (Ctrl+V)", KeyModifiers.LeftCtrl, 0x19));
        ShortcutPresets.Add(new(zh ? "剪切 (Ctrl+X)" : "Cut (Ctrl+X)", KeyModifiers.LeftCtrl, 0x1B));
        ShortcutPresets.Add(new(zh ? "全选 (Ctrl+A)" : "Select All (Ctrl+A)", KeyModifiers.LeftCtrl, 0x04));
        ShortcutPresets.Add(new(zh ? "撤销 (Ctrl+Z)" : "Undo (Ctrl+Z)", KeyModifiers.LeftCtrl, 0x1D));
        ShortcutPresets.Add(new(zh ? "切换窗口 (Alt+Tab)" : "Switch App (Alt+Tab)", KeyModifiers.LeftAlt, 0x2B));
        ShortcutPresets.Add(new(zh ? "关闭窗口 (Alt+F4)" : "Close App (Alt+F4)", KeyModifiers.LeftAlt, 0x3D));
        ShortcutPresets.Add(new(zh ? "显示桌面 (Win+D)" : "Show Desktop (Win+D)", KeyModifiers.LeftWin, 0x07));
    }

    private void LoadLocalData()
    {
        Profiles.Clear();
        foreach (var p in _repository.LoadProfiles())
            Profiles.Add(p);
        SelectedProfile = Profiles.FirstOrDefault();

        Macros.Clear();
        foreach (var m in _repository.LoadMacros())
            Macros.Add(m);
        if (Macros.Count == 0)
        {
            var sample = new MacroDefinition
            {
                Name = "Double Click",
                RepeatMode = MacroRepeatMode.RepeatCount,
                RepeatCount = 1,
                Events =
                [
                    new MacroEvent { Kind = MacroEventKind.MouseDown, Code = (ushort)MacroMouseButton.Left },
                    new MacroEvent { Kind = MacroEventKind.Delay, DelayMs = 20 },
                    new MacroEvent { Kind = MacroEventKind.MouseUp, Code = (ushort)MacroMouseButton.Left },
                    new MacroEvent { Kind = MacroEventKind.Delay, DelayMs = 30 },
                    new MacroEvent { Kind = MacroEventKind.MouseDown, Code = (ushort)MacroMouseButton.Left },
                    new MacroEvent { Kind = MacroEventKind.Delay, DelayMs = 20 },
                    new MacroEvent { Kind = MacroEventKind.MouseUp, Code = (ushort)MacroMouseButton.Left },
                ]
            };
            _repository.SaveMacro(sample);
            Macros.Add(sample);
        }
        SelectedMacro = Macros.FirstOrDefault();
    }

    [RelayCommand]
    public async Task RefreshDeviceAsync()
    {
        if (IsBusy) return;
        IsPreviewMode = false;
        IsBusy = true;
        try
        {
            var devices = await Task.Run(() => _transport.EnumerateDevices());
            EnumeratedDevicesText = devices.Count == 0
                ? "No VID 0x24AE Rapoo HID interfaces found."
                : string.Join("\n", devices.Select(d =>
                    $"{d.DevicePath} | VID={d.Vid:X4} PID={d.Pid:X4} | {d.ProductName} | proto={d.MatchedProtocol} | iface={d.InterfaceNumber} | rw={d.CanOpenReadWrite} {d.AccessError}"));

            var target = devices.FirstOrDefault(d => d.CanOpenReadWrite) ?? devices.FirstOrDefault();
            if (target is null)
            {
                DisconnectClient();
                StatusBanner = L["Disconnected"];
                return;
            }

            if (!target.CanOpenReadWrite)
            {
                DisconnectClient();
                StatusBanner = target.AccessError ?? $"Cannot open {target.DevicePath}";
                return;
            }

            if (_client is null || _client.Descriptor.DevicePath != target.DevicePath)
            {
                DisconnectClient(syncUPower: false);
                var conn = await Task.Run(() => _transport.OpenDevice(target));
                _client = new RapooDeviceClient(conn);
            }

            var profile = _client.Profile;
            IsConnected = true;
            ApplyDescriptorToCapabilities(profile);
            ConnectionLabel = profile.IsWireless ? L["Wireless"] : L["Wired"];
            DevicePath = target.DevicePath;
            VidPidLabel = $"{target.Vid:X4}:{target.Pid:X4}";

            var tel = await _client.ReadTelemetryAsync();
            ApplyTelemetry(tel);

            var cfg = await _client.ReadConfigurationAsync();
            _committedConfig = cfg.Clone();
            LoadConfigurationIntoEditor(cfg, markDirty: false);
            StatusBanner = $"{DeviceName} · {ConnectionLabel} · {profile.Protocol} · FW v{MouseFwVersion}";
            NotifyTrayPropertiesChanged();
            CheckLowBatteryNotification();
            _ = SyncUPowerBatteryAsync();
        }
        catch (Exception ex)
        {
            StatusBanner = ex.Message;
        }
        finally
        {
            IsBusy = false;
        }
    }

    [RelayCommand]
    public void PreviewSelectedCatalogDevice()
    {
        if (SelectedCatalogDevice is null) return;
        IsPreviewMode = true;
        ApplyDescriptorToCapabilities(SelectedCatalogDevice);
        ConnectionLabel = L["PreviewModeBadge"];
        VidPidLabel = $"{SelectedCatalogDevice.Vid:X4}:{SelectedCatalogDevice.Pid:X4}";
        DevicePath = $"preview://{SelectedCatalogDevice.ClassName}";
        BatteryPercent = SelectedCatalogDevice.IsWireless ? 100 : -1;
        IsCharging = false;
        MouseFwVersion = 100;
        DongleFwVersion = -1;

        var previewCfg = BuildDefaultConfigurationForDescriptor(SelectedCatalogDevice);
        _committedConfig = previewCfg.Clone();
        LoadConfigurationIntoEditor(previewCfg, markDirty: false);
        StatusBanner = $"{L["PreviewModeBadge"]} · {SelectedCatalogDevice.ModelName} ({SelectedCatalogDevice.Protocol})";
        NotifyTrayPropertiesChanged();
        _ = SyncUPowerBatteryAsync();
    }

    [RelayCommand]
    public async Task ExitPreviewModeAsync()
    {
        IsPreviewMode = false;
        await RefreshDeviceAsync();
    }

    private void DisconnectClient(bool syncUPower = true)
    {
        _client?.Dispose();
        _client = null;
        IsConnected = false;
        BatteryPercent = -1;
        IsCharging = false;
        MouseFwVersion = -1;
        DongleFwVersion = -1;
        ConnectionLabel = L["Disconnected"];
        DevicePath = string.Empty;
        VidPidLabel = string.Empty;
        _lastNotifiedLowBatteryThreshold = int.MaxValue;
        NotifyTrayPropertiesChanged();
        if (syncUPower)
            _ = SyncUPowerBatteryAsync();
    }

    private async Task PollTelemetryTickAsync()
    {
        if (IsPreviewMode) return;
        if (_client is null || IsBusy || IsPairing)
        {
            if (_client is null && !IsBusy)
                await RefreshDeviceAsync();
            return;
        }

        try
        {
            var tel = await _client.ReadBatteryTelemetryAsync();
            ApplyTelemetry(tel);
            NotifyTrayPropertiesChanged();
            CheckLowBatteryNotification();
            _ = SyncUPowerBatteryAsync();
        }
        catch
        {
            // Device may have disconnected or entered deep sleep
        }
    }

    private void LoadConfigurationIntoEditor(MouseConfiguration cfg, bool markDirty)
    {
        _suppressDirty = true;
        try
        {
            DpiStages.Clear();
            foreach (var stage in cfg.DpiStages)
            {
                DpiStages.Add(new DpiStageViewModel(
                    stage,
                    stage.Index == cfg.ActiveDpiIndex,
                    cfg.IndependentDpiXY,
                    DpiMin,
                    DpiMax,
                    DpiStep,
                    CurrentDevice.OptionalDpiValues,
                    () =>
                    {
                        if (!_suppressDirty)
                            MarkDirty();
                        OnPropertyChanged(nameof(ActiveDpiDisplay));
                    }));
            }

            ActiveDpiIndex = cfg.ActiveDpiIndex;
            IndependentDpiXY = cfg.IndependentDpiXY;
            PollingRateHz = AvailablePollingRates.Contains(cfg.PollingRateHz)
                ? cfg.PollingRateHz
                : AvailablePollingRates.FirstOrDefault(1000);
            Support8K = cfg.Support8K;
            LodLevel = cfg.LodLevel;
            MotionSync = cfg.MotionSync;
            AngleSnapping = cfg.AngleSnapping;
            RippleControl = cfg.RippleControl;
            SensorAngle = cfg.SensorAngle;
            GlassMode = cfg.GlassMode;
            KeyDownDebounceMs = cfg.KeyDownDebounceMs;
            KeyUpDebounceMs = cfg.KeyUpDebounceMs;
            SleepTimeMinutes = cfg.SleepTimeMinutes;

            if (cfg.PowerSaving is { } ps)
            {
                LowBatteryThresholdPercent = ps.LowBatteryThresholdPercent;
                PowerSavingModeIndex = ps.Mode;
            }
            else
            {
                LowBatteryThresholdPercent = 20;
                PowerSavingModeIndex = 1;
            }

            // Lighting
            var light = cfg.Keyboard?.Backlight ?? cfg.Lighting ?? new LightingConfiguration();
            LightModeIndex = Math.Clamp(light.Mode, 0, Math.Max(0, LightModeNames.Count - 1));
            LightSpeed = Math.Clamp(light.Speed, 0, 4);
            LightBrightness = Math.Clamp(light.Brightness, 1, 10);
            _zoneColors = light.ZoneColors.Count > 0
                ? [.. light.ZoneColors]
                : [new RgbColor(0, 170, 255)];
            while (_zoneColors.Count < Math.Max(1, CurrentDevice.RgbZoneCount))
                _zoneColors.Add(new RgbColor(0, 170, 255));
            SelectedZoneIndex = 0;
            LoadActiveZoneColorToSliders();

            // OLED
            if (cfg.Oled is { } ol)
            {
                OledWidth = ol.Width > 0 ? ol.Width : (CurrentDevice.OledWidth > 0 ? CurrentDevice.OledWidth : 64);
                OledHeight = ol.Height > 0 ? ol.Height : (CurrentDevice.OledHeight > 0 ? CurrentDevice.OledHeight : 48);
                OledPixels = ol.Pixels.Length == OledWidth * OledHeight
                    ? (byte[])ol.Pixels.Clone()
                    : OledCodec.RenderText("RAPOO", OledWidth, OledHeight, 1);
                SelectedOledMode = OledModes.FirstOrDefault(m => m.ModeId == ol.Mode) ?? OledModes.FirstOrDefault();
            }
            else if (HasOled)
            {
                OledWidth = CurrentDevice.OledWidth > 0 ? CurrentDevice.OledWidth : 64;
                OledHeight = CurrentDevice.OledHeight > 0 ? CurrentDevice.OledHeight : 48;
                OledPixels = OledCodec.RenderText("RAPOO", OledWidth, OledHeight, 1);
                SelectedOledMode = OledModes.FirstOrDefault();
            }
            OledPixelVersion++;

            // Keyboard
            _allKeyboardKeys.Clear();
            if (cfg.Keyboard is { } kbd)
            {
                KeyboardWinKeyLocked = kbd.WinKeyLocked;
                foreach (var k in kbd.Keys)
                    _allKeyboardKeys.Add(new KeyboardKeyViewModel(k.Clone()));
            }
            FilterKeyboardKeys();

            // Mouse Buttons
            var prevBtn = SelectedButton?.ButtonId ?? MouseButtonId.Left;
            ButtonSlots.Clear();
            foreach (var kb in cfg.KeyBindings)
                ButtonSlots.Add(new ButtonSlotViewModel(kb.ButtonId, kb.Clone(), L));

            SelectedButton = ButtonSlots.FirstOrDefault(b => b.ButtonId == prevBtn) ?? ButtonSlots.FirstOrDefault();
            HasUnsavedChanges = markDirty;
            OnPropertyChanged(nameof(ActiveDpiDisplay));
            OnPropertyChanged(nameof(LodLabel));
            OnPropertyChanged(nameof(SensorAngleLabel));
        }
        finally
        {
            _suppressDirty = false;
        }
    }

    public MouseConfiguration BuildConfigurationFromEditor()
    {
        var light = BuildLightingFromEditor();
        var cfg = new MouseConfiguration
        {
            DpiStages = DpiStages.Select(s => s.ToModel()).ToList(),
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
            KeyBindings = ButtonSlots.Select(b => b.Binding.Clone()).ToList(),
            Lighting = HasRgb ? light : null,
            PowerSaving = HasPowerSaving
                ? new PowerSavingConfiguration
                {
                    LowBatteryThresholdPercent = (byte)Math.Clamp(LowBatteryThresholdPercent, 5, 100),
                    Mode = (byte)Math.Clamp(PowerSavingModeIndex, 0, 3)
                }
                : null,
            Oled = HasOled
                ? new OledConfiguration(OledWidth, OledHeight, SelectedOledMode?.ModeId ?? 8)
                {
                    Pixels = (byte[])OledPixels.Clone()
                }
                : null,
            Keyboard = IsKeyboard
                ? new KeyboardConfiguration
                {
                    Backlight = light,
                    WinKeyLocked = KeyboardWinKeyLocked,
                    Keys = _allKeyboardKeys.Select(k => k.ToModel()).ToList()
                }
                : null
        };
        return cfg;
    }

    private LightingConfiguration BuildLightingFromEditor()
    {
        SaveSlidersToActiveZoneColor();
        return new LightingConfiguration
        {
            Mode = Math.Max(0, LightModeIndex),
            Speed = Math.Clamp(LightSpeed, 0, 4),
            Brightness = Math.Clamp(LightBrightness, 1, 10),
            ZoneColors = [.. _zoneColors]
        };
    }

    private void MarkDirty()
    {
        if (!_suppressDirty)
            HasUnsavedChanges = true;
    }

    partial void OnActiveDpiIndexChanged(int value)
    {
        foreach (var s in DpiStages)
            s.IsActive = s.Index == value;
        OnPropertyChanged(nameof(ActiveDpiDisplay));
        MarkDirty();
    }

    partial void OnIndependentDpiXYChanged(bool value)
    {
        foreach (var s in DpiStages)
            s.IndependentXY = value;
        MarkDirty();
    }

    partial void OnPollingRateHzChanged(int value)
    {
        if (value > 4000 && Supports8K)
            Support8K = true;
        MarkDirty();
    }

    partial void OnSupport8KChanged(bool value) => MarkDirty();
    partial void OnLodLevelChanged(int value) { OnPropertyChanged(nameof(LodLabel)); MarkDirty(); }
    partial void OnMotionSyncChanged(bool value) => MarkDirty();
    partial void OnAngleSnappingChanged(bool value) => MarkDirty();
    partial void OnRippleControlChanged(bool value) => MarkDirty();
    partial void OnSensorAngleChanged(int value) { OnPropertyChanged(nameof(SensorAngleLabel)); MarkDirty(); }
    partial void OnGlassModeChanged(bool value) => MarkDirty();
    partial void OnKeyDownDebounceMsChanged(int value) => MarkDirty();
    partial void OnKeyUpDebounceMsChanged(int value) => MarkDirty();
    partial void OnSleepTimeMinutesChanged(int value) => MarkDirty();
    partial void OnLowBatteryThresholdPercentChanged(int value) => MarkDirty();
    partial void OnPowerSavingModeIndexChanged(int value) => MarkDirty();

    // --- RGB Lighting handlers ---
    partial void OnLightModeIndexChanged(int value) => MarkDirty();
    partial void OnLightSpeedChanged(int value) => MarkDirty();
    partial void OnLightBrightnessChanged(int value) => MarkDirty();

    partial void OnSelectedZoneIndexChanged(int value) => LoadActiveZoneColorToSliders();

    partial void OnZoneColorRChanged(int value) => SyncZoneColorFromRgbSliders();
    partial void OnZoneColorGChanged(int value) => SyncZoneColorFromRgbSliders();
    partial void OnZoneColorBChanged(int value) => SyncZoneColorFromRgbSliders();

    partial void OnZoneColorHexChanged(string value)
    {
        if (_suppressLightingHexSync) return;
        if (RgbColor.TryParseHex(value, out var color))
        {
            _suppressLightingHexSync = true;
            ZoneColorR = color.R;
            ZoneColorG = color.G;
            ZoneColorB = color.B;
            _suppressLightingHexSync = false;
            SaveSlidersToActiveZoneColor();
            OnPropertyChanged(nameof(ZoneColorBrush));
            MarkDirty();
        }
    }

    private void LoadActiveZoneColorToSliders()
    {
        int idx = Math.Clamp(SelectedZoneIndex, 0, Math.Max(0, _zoneColors.Count - 1));
        var c = idx < _zoneColors.Count ? _zoneColors[idx] : new RgbColor(0, 170, 255);
        _suppressLightingHexSync = true;
        ZoneColorR = c.R;
        ZoneColorG = c.G;
        ZoneColorB = c.B;
        ZoneColorHex = c.ToHex();
        _suppressLightingHexSync = false;
        OnPropertyChanged(nameof(ZoneColorBrush));
    }

    private void SyncZoneColorFromRgbSliders()
    {
        if (_suppressLightingHexSync) return;
        _suppressLightingHexSync = true;
        var c = new RgbColor((byte)Math.Clamp(ZoneColorR, 0, 255), (byte)Math.Clamp(ZoneColorG, 0, 255), (byte)Math.Clamp(ZoneColorB, 0, 255));
        ZoneColorHex = c.ToHex();
        _suppressLightingHexSync = false;
        SaveSlidersToActiveZoneColor();
        OnPropertyChanged(nameof(ZoneColorBrush));
        MarkDirty();
    }

    private void SaveSlidersToActiveZoneColor()
    {
        int idx = Math.Clamp(SelectedZoneIndex, 0, Math.Max(0, _zoneColors.Count - 1));
        if (idx < _zoneColors.Count)
            _zoneColors[idx] = new RgbColor((byte)Math.Clamp(ZoneColorR, 0, 255), (byte)Math.Clamp(ZoneColorG, 0, 255), (byte)Math.Clamp(ZoneColorB, 0, 255));
    }

    [RelayCommand]
    public void SelectLightPresetColor(string hex)
    {
        if (RgbColor.TryParseHex(hex, out var c))
        {
            _suppressLightingHexSync = true;
            ZoneColorR = c.R;
            ZoneColorG = c.G;
            ZoneColorB = c.B;
            ZoneColorHex = c.ToHex();
            _suppressLightingHexSync = false;
            SaveSlidersToActiveZoneColor();
            OnPropertyChanged(nameof(ZoneColorBrush));
            MarkDirty();
        }
    }

    [RelayCommand]
    public async Task ApplyLightingAsync()
    {
        if (!CanWriteLive || _client is null) return;
        IsBusy = true;
        try
        {
            bool ok = await _client.WriteLightingAsync(BuildLightingFromEditor());
            StatusBanner = ok
                ? (L.IsChinese ? "RGB 灯效已写入设备！" : "RGB lighting applied to device!")
                : (L.IsChinese ? "RGB 灯效写入失败。" : "Failed to apply RGB lighting.");
        }
        finally
        {
            IsBusy = false;
        }
    }

    // --- OLED Screen Commands ---
    partial void OnSelectedOledModeChanged(OledModeOption? value) => MarkDirty();

    public void SetOledPixel(int x, int y, bool on)
    {
        if ((uint)x >= (uint)OledWidth || (uint)y >= (uint)OledHeight) return;
        int idx = y * OledWidth + x;
        if (idx >= OledPixels.Length) return;
        byte target = on ? (byte)1 : (byte)0;
        if (OledPixels[idx] == target) return;
        OledPixels[idx] = target;
        OledPixelVersion++;
        MarkDirty();
    }

    [RelayCommand]
    public void RenderTextToOled()
    {
        OledPixels = OledCodec.RenderText(OledTextInput, OledWidth, OledHeight, OledFontScale);
        OledPixelVersion++;
        MarkDirty();
    }

    [RelayCommand]
    public void ClearOled()
    {
        OledPixels = new byte[OledWidth * OledHeight];
        OledPixelVersion++;
        MarkDirty();
    }

    [RelayCommand]
    public void InvertOled()
    {
        var inverted = new byte[OledPixels.Length];
        for (int i = 0; i < OledPixels.Length; i++)
            inverted[i] = OledPixels[i] == 0 ? (byte)1 : (byte)0;
        OledPixels = inverted;
        OledPixelVersion++;
        MarkDirty();
    }

    [RelayCommand]
    public async Task UploadOledAsync()
    {
        if (!CanWriteLive || _client is null) return;
        IsBusy = true;
        try
        {
            var cfg = new OledConfiguration(OledWidth, OledHeight, SelectedOledMode?.ModeId ?? 8)
            {
                Pixels = (byte[])OledPixels.Clone()
            };
            bool ok = await _client.WriteOledAsync(cfg);
            StatusBanner = ok
                ? (L.IsChinese ? "OLED 图像与模式已上传！" : "OLED screen uploaded!")
                : (L.IsChinese ? "OLED 上传失败。" : "Failed to upload OLED screen.");
        }
        finally
        {
            IsBusy = false;
        }
    }

    // --- Keyboard Handlers ---
    partial void OnKeyboardWinKeyLockedChanged(bool value) => MarkDirty();
    partial void OnKeyboardSearchTextChanged(string value) => FilterKeyboardKeys();

    partial void OnSelectedKeyboardKeyChanged(KeyboardKeyViewModel? value)
    {
        if (value is null) return;
        SelectedKeyboardTargetHidKey = HidKeys.FirstOrDefault(k => k.UsageCode == value.Binding.HidKeyCode) ?? HidKeys[0];
    }

    private void FilterKeyboardKeys()
    {
        var q = KeyboardSearchText.Trim();
        FilteredKeyboardKeys.Clear();
        foreach (var k in _allKeyboardKeys)
        {
            if (string.IsNullOrEmpty(q) || k.Label.Contains(q, StringComparison.OrdinalIgnoreCase) || k.Summary.Contains(q, StringComparison.OrdinalIgnoreCase))
                FilteredKeyboardKeys.Add(k);
        }
        SelectedKeyboardKey = FilteredKeyboardKeys.FirstOrDefault();
    }

    [RelayCommand]
    public async Task ApplyKeyboardKeyAsync()
    {
        if (SelectedKeyboardKey is null || SelectedKeyboardTargetHidKey is null) return;
        SelectedKeyboardKey.Binding = new KeyBinding
        {
            ButtonId = MouseButtonId.Left,
            Function = KeyFunctionType.KeyboardKey,
            HidKeyCode = SelectedKeyboardTargetHidKey.UsageCode
        };
        SelectedKeyboardKey.NotifyUpdated();
        MarkDirty();

        if (CanWriteLive && _client is not null)
        {
            IsBusy = true;
            try
            {
                bool ok = await _client.WriteKeyboardKeyAsync(SelectedKeyboardKey.ToModel());
                StatusBanner = ok
                    ? (L.IsChinese ? $"按键 {SelectedKeyboardKey.Label} 已写入！" : $"Key {SelectedKeyboardKey.Label} written!")
                    : (L.IsChinese ? "按键写入失败。" : "Failed to write key.");
            }
            finally
            {
                IsBusy = false;
            }
        }
    }

    [RelayCommand]
    public void SetActiveDpiStage(int index)
    {
        if (index >= 0 && index < DpiStages.Count)
            ActiveDpiIndex = index;
    }

    [RelayCommand]
    public void ApplyDpiPresetToActiveStage(int dpi)
    {
        if (ActiveDpiIndex >= 0 && ActiveDpiIndex < DpiStages.Count)
        {
            int clamped = Math.Clamp(dpi, DpiMin, DpiMax);
            DpiStages[ActiveDpiIndex].X = clamped;
            if (!IndependentDpiXY)
                DpiStages[ActiveDpiIndex].Y = clamped;
        }
    }

    [RelayCommand]
    public async Task ApplyToMouseAsync()
    {
        if (!CanWriteLive || _client is null) return;
        var cfg = BuildConfigurationFromEditor();
        if (IsMouse && !KeyCodecs.HasAtLeastOneLeftClick(cfg.KeyBindings))
        {
            LeftClickGuardTriggered = true;
            return;
        }

        IsBusy = true;
        LeftClickGuardTriggered = false;
        try
        {
            bool ok = await _client.ApplyFullConfigurationAsync(cfg);
            if (ok)
            {
                _committedConfig = cfg.Clone();
                HasUnsavedChanges = false;
                StatusBanner = L.IsChinese ? "配置已写入设备板载存储！" : "Configuration written to device flash!";
            }
            else
            {
                StatusBanner = L.IsChinese ? "写入设备失败，请检查连接后重试。" : "Failed to write configuration to device.";
            }
        }
        catch (Exception ex)
        {
            StatusBanner = ex.Message;
        }
        finally
        {
            IsBusy = false;
        }
    }

    [RelayCommand]
    public void RevertChanges()
    {
        LeftClickGuardTriggered = false;
        LoadConfigurationIntoEditor(_committedConfig.Clone(), markDirty: false);
    }

    public async Task RestoreFactoryDefaultsConfirmedAsync()
    {
        if (!CanWriteLive || _client is null) return;
        IsBusy = true;
        try
        {
            if (await _client.RestoreFactoryDefaultsAsync())
            {
                var cfg = await _client.ReadConfigurationAsync();
                _committedConfig = cfg.Clone();
                LoadConfigurationIntoEditor(cfg, markDirty: false);
                StatusBanner = L.IsChinese ? "已恢复出厂默认配置。" : "Factory defaults restored.";
            }
        }
        finally
        {
            IsBusy = false;
        }
    }

    // --- Button Mapping ---
    [RelayCommand]
    public void SelectButtonById(MouseButtonId id)
    {
        var slot = ButtonSlots.FirstOrDefault(b => b.ButtonId == id);
        if (slot is not null)
            SelectedButton = slot;
    }

    partial void OnSelectedButtonChanged(ButtonSlotViewModel? oldValue, ButtonSlotViewModel? newValue)
    {
        if (oldValue is not null) oldValue.IsSelected = false;
        if (newValue is null) return;
        newValue.IsSelected = true;

        _suppressDirty = true;
        try
        {
            var b = newValue.Binding;
            SelectedFunctionOption = FunctionOptions.FirstOrDefault(o => o.Function == b.Function)
                ?? FunctionOptions.FirstOrDefault();
            IsKeyboardMode = b.Function == KeyFunctionType.KeyboardKey;
            IsMacroMode = b.Function == KeyFunctionType.Macro;
            ModCtrl = b.Modifiers.HasFlag(KeyModifiers.LeftCtrl) || b.Modifiers.HasFlag(KeyModifiers.RightCtrl);
            ModShift = b.Modifiers.HasFlag(KeyModifiers.LeftShift) || b.Modifiers.HasFlag(KeyModifiers.RightShift);
            ModAlt = b.Modifiers.HasFlag(KeyModifiers.LeftAlt) || b.Modifiers.HasFlag(KeyModifiers.RightAlt);
            ModWin = b.Modifiers.HasFlag(KeyModifiers.LeftWin) || b.Modifiers.HasFlag(KeyModifiers.RightWin);
            SelectedHidKey = HidKeys.FirstOrDefault(k => k.UsageCode == b.HidKeyCode) ?? HidKeys[0];
            SelectedButtonMacroSlot = b.MacroSlot;
            LeftClickGuardTriggered = false;
        }
        finally
        {
            _suppressDirty = false;
        }
    }

    partial void OnSelectedFunctionOptionChanged(FunctionOption? value)
    {
        if (_suppressDirty || SelectedButton is null || value is null) return;
        CommitSelectedButtonEdit(value.Function);
    }

    partial void OnModCtrlChanged(bool value) => UpdateKeyboardBindingIfActive();
    partial void OnModShiftChanged(bool value) => UpdateKeyboardBindingIfActive();
    partial void OnModAltChanged(bool value) => UpdateKeyboardBindingIfActive();
    partial void OnModWinChanged(bool value) => UpdateKeyboardBindingIfActive();
    partial void OnSelectedHidKeyChanged(HidKeyEntry? value) => UpdateKeyboardBindingIfActive();
    partial void OnSelectedButtonMacroSlotChanged(int value)
    {
        if (!_suppressDirty && SelectedButton is not null && IsMacroMode)
            CommitSelectedButtonEdit(KeyFunctionType.Macro);
    }

    partial void OnSelectedShortcutPresetChanged(ShortcutPreset? value)
    {
        if (_suppressDirty || value is null || SelectedButton is null) return;
        _suppressDirty = true;
        try
        {
            ModCtrl = value.Modifiers.HasFlag(KeyModifiers.LeftCtrl);
            ModShift = value.Modifiers.HasFlag(KeyModifiers.LeftShift);
            ModAlt = value.Modifiers.HasFlag(KeyModifiers.LeftAlt);
            ModWin = value.Modifiers.HasFlag(KeyModifiers.LeftWin);
            SelectedHidKey = HidKeys.FirstOrDefault(k => k.UsageCode == value.HidKeyCode) ?? HidKeys[0];
            SelectedFunctionOption = FunctionOptions.FirstOrDefault(o => o.Function == KeyFunctionType.KeyboardKey);
        }
        finally
        {
            _suppressDirty = false;
        }
        CommitSelectedButtonEdit(KeyFunctionType.KeyboardKey);
    }

    public void CaptureShortcutForSelectedButton(KeyModifiers mods, byte hidKeyCode)
    {
        if (SelectedButton is null || hidKeyCode == 0) return;
        _suppressDirty = true;
        try
        {
            ModCtrl = mods.HasFlag(KeyModifiers.LeftCtrl);
            ModShift = mods.HasFlag(KeyModifiers.LeftShift);
            ModAlt = mods.HasFlag(KeyModifiers.LeftAlt);
            ModWin = mods.HasFlag(KeyModifiers.LeftWin);
            SelectedHidKey = HidKeys.FirstOrDefault(k => k.UsageCode == hidKeyCode) ?? HidKeys[0];
            SelectedFunctionOption = FunctionOptions.FirstOrDefault(o => o.Function == KeyFunctionType.KeyboardKey);
        }
        finally
        {
            _suppressDirty = false;
        }
        CommitSelectedButtonEdit(KeyFunctionType.KeyboardKey);
    }

    private void UpdateKeyboardBindingIfActive()
    {
        if (!_suppressDirty && SelectedButton is not null && IsKeyboardMode)
            CommitSelectedButtonEdit(KeyFunctionType.KeyboardKey);
    }

    private void CommitSelectedButtonEdit(KeyFunctionType func)
    {
        if (SelectedButton is null) return;

        if (SelectedButton.Binding.Function == KeyFunctionType.LeftClick && func != KeyFunctionType.LeftClick)
        {
            int leftCount = ButtonSlots.Count(b => b.Binding.Function == KeyFunctionType.LeftClick);
            if (leftCount <= 1)
            {
                LeftClickGuardTriggered = true;
                _suppressDirty = true;
                SelectedFunctionOption = FunctionOptions.FirstOrDefault(o => o.Function == KeyFunctionType.LeftClick);
                _suppressDirty = false;
                return;
            }
        }

        LeftClickGuardTriggered = false;
        IsKeyboardMode = func == KeyFunctionType.KeyboardKey;
        IsMacroMode = func == KeyFunctionType.Macro;

        var mods = KeyModifiers.None;
        if (ModCtrl) mods |= KeyModifiers.LeftCtrl;
        if (ModShift) mods |= KeyModifiers.LeftShift;
        if (ModAlt) mods |= KeyModifiers.LeftAlt;
        if (ModWin) mods |= KeyModifiers.LeftWin;

        SelectedButton.Binding = new KeyBinding
        {
            ButtonId = SelectedButton.ButtonId,
            Function = func,
            Modifiers = mods,
            HidKeyCode = SelectedHidKey?.UsageCode ?? 0x04,
            MacroSlot = SelectedButtonMacroSlot,
            MacroName = SelectedButtonLocalMacro?.Name ?? string.Empty
        };
        SelectedButton.NotifyDisplayChanged();
        MarkDirty();
    }

    // --- Local Profiles ---
    [RelayCommand]
    public void CreateProfile()
    {
        var name = string.IsNullOrWhiteSpace(NewProfileName) ? $"Profile {Profiles.Count + 1}" : NewProfileName.Trim();
        var profile = new LocalProfile
        {
            Name = name,
            DeviceModel = DeviceName,
            Configuration = BuildConfigurationFromEditor()
        };
        _repository.SaveProfile(profile);
        Profiles.Add(profile);
        SelectedProfile = profile;
    }

    [RelayCommand]
    public void UpdateSelectedProfileFromEditor()
    {
        if (SelectedProfile is null) return;
        SelectedProfile.Configuration = BuildConfigurationFromEditor();
        SelectedProfile.DeviceModel = DeviceName;
        _repository.SaveProfile(SelectedProfile);
        StatusBanner = L.IsChinese ? $"已保存配置方案：{SelectedProfile.Name}" : $"Saved profile: {SelectedProfile.Name}";
    }

    [RelayCommand]
    public async Task ApplySelectedProfileAsync()
    {
        if (SelectedProfile is null) return;
        LoadConfigurationIntoEditor(SelectedProfile.Configuration.Clone(), markDirty: true);
        if (CanWriteLive)
            await ApplyToMouseAsync();
    }

    [RelayCommand]
    public void DeleteSelectedProfile()
    {
        if (SelectedProfile is null) return;
        var toRemove = SelectedProfile;
        _repository.DeleteProfile(toRemove.Id);
        Profiles.Remove(toRemove);
        SelectedProfile = Profiles.FirstOrDefault();
    }

    public string? ExportSelectedProfile() =>
        SelectedProfile is null ? null : _repository.ExportProfileJson(SelectedProfile);

    public void ImportProfileFromJson(string json)
    {
        var p = _repository.ImportProfileJson(json);
        if (p is null) return;
        _repository.SaveProfile(p);
        Profiles.Add(p);
        SelectedProfile = p;
    }

    // --- Macro Editor ---
    partial void OnSelectedMacroChanged(MacroDefinition? value)
    {
        EditingMacroEvents.Clear();
        if (value is null)
        {
            CompiledMacroBytes = 0;
            return;
        }
        EditingMacroName = value.Name;
        EditingMacroRepeatMode = value.RepeatMode;
        EditingMacroRepeatCount = value.RepeatCount;
        EditingMacroTargetSlot = value.AssignedSlot;
        foreach (var ev in value.Events)
            EditingMacroEvents.Add(new MacroEventViewModel(ev.Clone()));
        RecalculateMacroBytes();
    }

    private void RecalculateMacroBytes()
    {
        try
        {
            var m = BuildMacroFromEditor();
            CompiledMacroBytes = MacroCodec.Compile(m).Length;
        }
        catch
        {
            CompiledMacroBytes = MacroDefinition.MaxBinaryBytes + 1;
        }
    }

    private MacroDefinition BuildMacroFromEditor() => new()
    {
        Id = SelectedMacro?.Id ?? Guid.NewGuid().ToString("N"),
        Name = string.IsNullOrWhiteSpace(EditingMacroName) ? "Macro" : EditingMacroName.Trim(),
        RepeatMode = EditingMacroRepeatMode,
        RepeatCount = Math.Clamp(EditingMacroRepeatCount, 1, 65535),
        AssignedSlot = Math.Clamp(EditingMacroTargetSlot, 0, MacroDefinition.MaxFlashSlots - 1),
        Events = EditingMacroEvents.Select(e => e.ToModel()).ToList()
    };

    [RelayCommand]
    public void CreateMacro()
    {
        var m = new MacroDefinition { Name = $"Macro {Macros.Count + 1}" };
        _repository.SaveMacro(m);
        Macros.Add(m);
        SelectedMacro = m;
    }

    [RelayCommand]
    public void DuplicateMacro()
    {
        if (SelectedMacro is null) return;
        var copy = SelectedMacro.Clone();
        copy.Id = Guid.NewGuid().ToString("N");
        copy.Name = $"{copy.Name} Copy";
        _repository.SaveMacro(copy);
        Macros.Add(copy);
        SelectedMacro = copy;
    }

    [RelayCommand]
    public void DeleteMacro()
    {
        if (SelectedMacro is null) return;
        var m = SelectedMacro;
        _repository.DeleteMacro(m.Id);
        Macros.Remove(m);
        SelectedMacro = Macros.FirstOrDefault();
    }

    [RelayCommand]
    public void SaveMacroLocal()
    {
        if (SelectedMacro is null) return;
        var updated = BuildMacroFromEditor();
        int idx = Macros.IndexOf(SelectedMacro);
        _repository.SaveMacro(updated);
        if (idx >= 0)
        {
            Macros[idx] = updated;
            SelectedMacro = updated;
        }
        StatusBanner = L.IsChinese ? $"宏已保存到本地：{updated.Name}" : $"Macro saved locally: {updated.Name}";
    }

    [RelayCommand]
    public async Task UploadMacroToMouseAsync()
    {
        if (!CanWriteLive || _client is null) return;
        SaveMacroLocal();
        var macro = BuildMacroFromEditor();
        IsBusy = true;
        try
        {
            bool ok = await _client.WriteMacroAsync(macro, macro.AssignedSlot);
            StatusBanner = ok
                ? (L.IsChinese ? $"宏已写入槽位 #{macro.AssignedSlot + 1}！" : $"Macro written to slot #{macro.AssignedSlot + 1}!")
                : (L.IsChinese ? "宏写入设备失败。" : "Failed to upload macro.");
        }
        catch (Exception ex)
        {
            StatusBanner = ex.Message;
        }
        finally
        {
            IsBusy = false;
        }
    }

    [RelayCommand]
    public void ToggleMacroRecording()
    {
        if (IsRecordingMacro)
        {
            IsRecordingMacro = false;
            _recordSw.Stop();
            RecalculateMacroBytes();
        }
        else
        {
            IsRecordingMacro = true;
            _recordSw.Restart();
            _lastRecordMs = 0;
        }
    }

    public void RecordMacroEvent(MacroEventKind kind, ushort code)
    {
        if (!IsRecordingMacro) return;
        long now = _recordSw.ElapsedMilliseconds;
        if (EditingMacroEvents.Count > 0 && MacroDelayModeIndex != 2)
        {
            int delay = MacroDelayModeIndex == 1
                ? Math.Clamp(MacroFixedDelayMs, 1, 30000)
                : (int)Math.Clamp(now - _lastRecordMs, 1, 30000);
            EditingMacroEvents.Add(new MacroEventViewModel(new MacroEvent { Kind = MacroEventKind.Delay, DelayMs = delay }));
        }
        _lastRecordMs = now;
        EditingMacroEvents.Add(new MacroEventViewModel(new MacroEvent { Kind = kind, Code = code }));
        RecalculateMacroBytes();
    }

    [RelayCommand]
    public void AddDelayStep()
    {
        EditingMacroEvents.Add(new MacroEventViewModel(new MacroEvent { Kind = MacroEventKind.Delay, DelayMs = Math.Clamp(InsertDelayMs, 1, 30000) }));
        RecalculateMacroBytes();
    }

    [RelayCommand]
    public void AddKeyPairStep()
    {
        if (InsertHidKey is null) return;
        EditingMacroEvents.Add(new MacroEventViewModel(new MacroEvent { Kind = MacroEventKind.KeyDown, Code = InsertHidKey.UsageCode }));
        EditingMacroEvents.Add(new MacroEventViewModel(new MacroEvent { Kind = MacroEventKind.Delay, DelayMs = Math.Clamp(InsertDelayMs, 1, 30000) }));
        EditingMacroEvents.Add(new MacroEventViewModel(new MacroEvent { Kind = MacroEventKind.KeyUp, Code = InsertHidKey.UsageCode }));
        RecalculateMacroBytes();
    }

    [RelayCommand]
    public void AddMousePairStep()
    {
        EditingMacroEvents.Add(new MacroEventViewModel(new MacroEvent { Kind = MacroEventKind.MouseDown, Code = (ushort)InsertMouseButton }));
        EditingMacroEvents.Add(new MacroEventViewModel(new MacroEvent { Kind = MacroEventKind.Delay, DelayMs = Math.Clamp(InsertDelayMs, 1, 30000) }));
        EditingMacroEvents.Add(new MacroEventViewModel(new MacroEvent { Kind = MacroEventKind.MouseUp, Code = (ushort)InsertMouseButton }));
        RecalculateMacroBytes();
    }

    [RelayCommand]
    public void AddMoveStep()
    {
        EditingMacroEvents.Add(new MacroEventViewModel(new MacroEvent { Kind = MacroEventKind.MouseMove, DeltaX = InsertMoveX, DeltaY = InsertMoveY }));
        RecalculateMacroBytes();
    }

    [RelayCommand]
    public void MoveMacroStepUp()
    {
        if (SelectedMacroEvent is null) return;
        int idx = EditingMacroEvents.IndexOf(SelectedMacroEvent);
        if (idx > 0)
            EditingMacroEvents.Move(idx, idx - 1);
    }

    [RelayCommand]
    public void MoveMacroStepDown()
    {
        if (SelectedMacroEvent is null) return;
        int idx = EditingMacroEvents.IndexOf(SelectedMacroEvent);
        if (idx >= 0 && idx < EditingMacroEvents.Count - 1)
            EditingMacroEvents.Move(idx, idx + 1);
    }

    [RelayCommand]
    public void RemoveMacroStep()
    {
        if (SelectedMacroEvent is null) return;
        EditingMacroEvents.Remove(SelectedMacroEvent);
        RecalculateMacroBytes();
    }

    // --- Pairing & Diagnostics ---
    [RelayCommand]
    public async Task StartPairingAsync()
    {
        if (!CanWriteLive || _client is null || IsPairing) return;
        IsPairing = true;
        _pairingCts = new CancellationTokenSource();
        var progress = new Progress<PairingProgress>(p =>
        {
            PairingProgressValue = p.Fraction * 100.0;
            PairingStatusText = p.Message;
        });

        try
        {
            bool ok = await _client.RunPairingAsync(progress, _pairingCts.Token);
            if (ok)
                await RefreshDeviceAsync();
        }
        catch (OperationCanceledException)
        {
            PairingStatusText = L.IsChinese ? "对码已取消。" : "Pairing cancelled.";
        }
        finally
        {
            IsPairing = false;
            _pairingCts?.Dispose();
            _pairingCts = null;
        }
    }

    [RelayCommand]
    public void CancelPairing() => _pairingCts?.Cancel();

    [RelayCommand]
    public async Task ReadFlashSnapshotAsync()
    {
        if (_client is null || IsBusy || IsPreviewMode) return;
        IsBusy = true;
        try
        {
            var blocks = new (string Label, uint Addr, int Len)[]
            {
                ("0x0880 (Poll/LOD/DPI_X)", 0x0880, 24),
                ("0x0898 (DPI/RGB/PS)", 0x0898, 12),
                ("0x08B8 (RGB Colors)", 0x08B8, 8),
                ("0x08C0 (Sys/Angle/DPI_Y)", 0x08C0, 24),
                ("0x0600 (Keys 0..5)", 0x0600, 24),
                ("0x0618 (Keys 6..11)", 0x0618, 24),
                ("0x0630 (Keys 12..14)", 0x0630, 12),
            };

            var lines = new List<string>();
            foreach (var (label, addr, len) in blocks)
            {
                var bytes = await _client.ReadFlashAsync(addr, len);
                string hex = bytes is null ? "<error>" : BitConverter.ToString(bytes).Replace('-', ' ');
                lines.Add($"{label,-26}: {hex}");
            }
            RawFlashSnapshot = string.Join("\n", lines);
        }
        finally
        {
            IsBusy = false;
        }
    }

    // --- Settings ---
    partial void OnSelectedLanguageChanged(string value)
    {
        L.Language = value;
        SavePrefs();
        PopulateFunctionCatalog();
        foreach (var b in ButtonSlots) b.NotifyDisplayChanged();
        ConnectionLabel = IsPreviewMode ? L["PreviewModeBadge"] : (IsConnected ? (IsWireless ? L["Wireless"] : L["Wired"]) : L["Disconnected"]);
        NotifyTrayPropertiesChanged();
    }

    partial void OnSelectedThemeChanged(string value)
    {
        ApplyTheme(value);
        SavePrefs();
    }

    partial void OnBatteryPollSecondsChanged(int value)
    {
        _pollTimer.Interval = TimeSpan.FromSeconds(Math.Clamp(value, 5, 300));
        SavePrefs();
    }

    partial void OnMinimizeToTrayOnMinimizeChanged(bool value) => SavePrefs();

    partial void OnMinimizeToTrayOnCloseChanged(bool value) => SavePrefs();

    partial void OnShowTrayBatteryBadgeChanged(bool value)
    {
        SavePrefs();
        NotifyTrayPropertiesChanged();
    }

    partial void OnLowBatteryNotificationChanged(bool value) => SavePrefs();

    partial void OnExposeBatteryToUPowerChanged(bool value)
    {
        SavePrefs();
        _ = SyncUPowerBatteryAsync();
    }

    partial void OnAutostartInTrayChanged(bool value)
    {
        try
        {
            LinuxAutostartService.SetEnabled(value);
        }
        catch
        {
            // Ignore filesystem errors in restricted environments
        }
    }

    private void ApplyTelemetry(DeviceTelemetry tel)
    {
        BatteryPercent = tel.BatteryPercent;
        IsCharging = tel.IsCharging;
        if (tel.MouseFirmwareVersion >= 0)
            MouseFwVersion = tel.MouseFirmwareVersion;
        if (tel.DongleFirmwareVersion >= 0)
            DongleFwVersion = tel.DongleFirmwareVersion;
    }

    private Task SyncUPowerBatteryAsync()
    {
        bool active = ExposeBatteryToUPower && IsConnected && !IsPreviewMode;
        return _upowerBridge.SyncBatteryAsync(CurrentDevice, active, BatteryPercent, IsCharging);
    }

    private void NotifyTrayPropertiesChanged()
    {
        OnPropertyChanged(nameof(TrayBatteryLine));
        OnPropertyChanged(nameof(TrayTooltip));
    }

    private void CheckLowBatteryNotification()
    {
        if (!LowBatteryNotification || !IsConnected || !IsWireless || IsCharging || BatteryPercent < 0)
            return;

        int warnThreshold = Math.Clamp(LowBatteryThresholdPercent, 5, 50);
        if (BatteryPercent > warnThreshold + 5)
        {
            _lastNotifiedLowBatteryThreshold = int.MaxValue;
            return;
        }

        int criticalThreshold = Math.Min(10, warnThreshold);
        if (BatteryPercent <= criticalThreshold && _lastNotifiedLowBatteryThreshold > criticalThreshold)
        {
            _lastNotifiedLowBatteryThreshold = criticalThreshold;
            _ = DesktopNotificationService.SendAsync(
                L["LowBatteryTitle"],
                string.Format(L["LowBatteryBody"], DeviceName, BatteryPercent),
                critical: true,
                replaceId: 1002);
        }
        else if (BatteryPercent <= warnThreshold && _lastNotifiedLowBatteryThreshold > warnThreshold)
        {
            _lastNotifiedLowBatteryThreshold = warnThreshold;
            _ = DesktopNotificationService.SendAsync(
                L["LowBatteryTitle"],
                string.Format(L["LowBatteryBody"], DeviceName, BatteryPercent),
                critical: false,
                replaceId: 1002);
        }
    }

    public Task NotifyCurrentBatteryStatusAsync()
    {
        string title;
        string body;
        if (!IsConnected)
        {
            title = L["AppTitle"];
            body = L["Disconnected"];
        }
        else if (IsWireless && BatteryPercent >= 0)
        {
            title = string.Format(L["BatteryStatusTitle"], DeviceName);
            body = string.Format(L["BatteryStatusBody"], BatteryPercent, L["Wireless"], PollingRateHz);
        }
        else
        {
            title = string.Format(L["BatteryStatusTitle"], DeviceName);
            body = string.Format(L["BatteryWiredBody"], PollingRateHz);
        }

        return DesktopNotificationService.SendAsync(title, body, critical: false, replaceId: 1001);
    }

    private void SavePrefs()
    {
        _repository.SavePreferences(new AppPreferences
        {
            Language = SelectedLanguage,
            Theme = SelectedTheme,
            BatteryPollSeconds = BatteryPollSeconds,
            MinimizeToTrayOnMinimize = MinimizeToTrayOnMinimize,
            MinimizeToTrayOnClose = MinimizeToTrayOnClose,
            ShowTrayBatteryBadge = ShowTrayBatteryBadge,
            LowBatteryNotification = LowBatteryNotification,
            ExposeBatteryToUPower = ExposeBatteryToUPower
        });
    }

    private static void ApplyTheme(string theme)
    {
        if (Application.Current is null) return;
        Application.Current.RequestedThemeVariant = theme switch
        {
            "Dark" => ThemeVariant.Dark,
            "Light" => ThemeVariant.Light,
            _ => ThemeVariant.Default
        };
    }

    public void Dispose()
    {
        _pollTimer.Stop();
        _pairingCts?.Cancel();
        _upowerBridge.Dispose();
        _client?.Dispose();
    }
}
