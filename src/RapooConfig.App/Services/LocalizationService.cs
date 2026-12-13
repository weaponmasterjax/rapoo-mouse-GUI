using System.ComponentModel;

namespace RapooConfig.App.Services;

public sealed class LocalizationService : INotifyPropertyChanged
{
    public event PropertyChangedEventHandler? PropertyChanged;

    private string _language = "zh-CN";
    public string Language
    {
        get => _language;
        set
        {
            if (_language == value) return;
            _language = value;
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Language)));
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs("Item[]"));
        }
    }

    public bool IsChinese => _language.StartsWith("zh", StringComparison.OrdinalIgnoreCase);

    public string this[string key] => Get(key);

    public string Get(string key)
    {
        var table = IsChinese ? ZhCn : EnUs;
        if (table.TryGetValue(key, out var val))
            return val;
        return EnUs.TryGetValue(key, out var fallback) ? fallback : key;
    }

    private static readonly Dictionary<string, string> ZhCn = new()
    {
        ["AppTitle"] = "Rapoo VT9PRO 配置中心",
        ["Subtitle"] = "开源跨平台驱动 · Linux / Windows",
        ["NavDashboard"] = "概览与配置",
        ["NavDpi"] = "DPI 设置",
        ["NavButtons"] = "按键自定义",
        ["NavPerformance"] = "性能与传感器",
        ["NavMacros"] = "宏编辑器",
        ["NavTools"] = "对码与诊断",

        ["Connected"] = "已连接",
        ["Disconnected"] = "未检测到设备",
        ["Wired"] = "有线模式",
        ["Wireless"] = "无线模式",
        ["Battery"] = "电量",
        ["MouseFw"] = "鼠标固件",
        ["DongleFw"] = "接收器固件",
        ["Refresh"] = "重新读取",
        ["UnsavedTitle"] = "有未写入鼠标的更改",
        ["UnsavedDesc"] = "点击“应用到鼠标”将当前修改写入板载存储。",
        ["ApplyToMouse"] = "应用到鼠标",
        ["Revert"] = "撤销更改",
        ["ShowWindow"] = "显示主窗口",
        ["Quit"] = "退出",

        ["DashTelemetry"] = "实时硬件状态",
        ["DashActiveDpi"] = "当前 DPI 档位",
        ["DashPolling"] = "当前回报率",
        ["DashLod"] = "静默高度 (LOD)",
        ["DashProfiles"] = "本地配置方案 (无需登录)",
        ["ProfileNew"] = "新建方案",
        ["ProfileSaveFromMouse"] = "从当前状态更新",
        ["ProfileApply"] = "写入鼠标",
        ["ProfileDelete"] = "删除",
        ["ProfileExport"] = "导出 JSON",
        ["ProfileImport"] = "导入 JSON",
        ["FactoryReset"] = "恢复出厂设置",
        ["FactoryResetConfirmTitle"] = "确认恢复出厂设置？",
        ["FactoryResetConfirmBody"] = "将把鼠标的 DPI、按键映射、回报率与传感器参数全部重置为默认配置。",
        ["Cancel"] = "取消",
        ["Confirm"] = "确认",

        ["DpiTitle"] = "DPI 多档位调节",
        ["DpiSubtitle"] = "支持 7 档位独立开关与 50–26000 DPI (步进 50)",
        ["DpiActive"] = "当前激活",
        ["DpiEnable"] = "启用",
        ["DpiIndependentXY"] = "X / Y 轴独立 DPI",
        ["DpiPresets"] = "快速预设:",
        ["DpiStage"] = "档位",

        ["BtnTitle"] = "按键自定义",
        ["BtnSubtitle"] = "点击鼠标示意图上的按键或右侧列表进行重映射",
        ["BtnTopView"] = "正面视图",
        ["BtnBottomView"] = "底部视图 (DIY键)",
        ["BtnSelected"] = "当前选中按键",
        ["BtnCategory"] = "功能类别",
        ["BtnFunction"] = "目标功能",
        ["BtnCaptureKey"] = "点击此处按下键盘快捷键",
        ["BtnKeyCode"] = "HID 键码",
        ["BtnMacroSlot"] = "写入硬件槽位",
        ["BtnMacroChoose"] = "选择本地宏",
        ["BtnLeftClickWarning"] = "至少需要保留一个鼠标左键！",

        ["PerfTitle"] = "性能与传感器调校",
        ["PerfPolling"] = "USB 回报率",
        ["PerfPollingDesc"] = "调节鼠标向主机报告位置的频率 (125–8000 Hz)",
        ["PerfOta8k"] = "启用 HSDM 8K 模式",
        ["PerfLod"] = "静默高度 (LOD)",
        ["PerfLodDesc"] = "抬起鼠标时传感器停止响应的高度 (1.0 mm – 2.0 mm，共 11 档)",
        ["PerfMotionSync"] = "Motion Sync 移动同步",
        ["PerfMotionSyncDesc"] = "使传感器采样与 USB 轮询帧对齐，提升轨迹稳定性",
        ["PerfAngleSnapping"] = "直线修正 (Angle Snapping)",
        ["PerfAngleSnappingDesc"] = "平滑微小横向抖动，使水平/垂直画线更笔直",
        ["PerfRipple"] = "波纹修正 (Ripple Control)",
        ["PerfRippleDesc"] = "抑制高 DPI 下的传感器高频抖动与波纹",
        ["PerfSensorAngle"] = "传感器角度校准",
        ["PerfSensorAngleDesc"] = "补偿握持倾斜角度 (-30° 至 +30°)",
        ["PerfGlass"] = "玻璃表面模式",
        ["PerfGlassDesc"] = "增强在玻璃等高反光桌面上的追踪能力",
        ["PerfDebounceDown"] = "按键按下消抖延迟",
        ["PerfDebounceUp"] = "按键抬起消抖延迟",
        ["PerfSleep"] = "无线休眠时间 (分钟)",

        ["MacroTitle"] = "宏编辑器与板载写入",
        ["MacroLibrary"] = "本地宏列表",
        ["MacroNew"] = "新建宏",
        ["MacroDuplicate"] = "复制",
        ["MacroDelete"] = "删除",
        ["MacroSave"] = "保存本地",
        ["MacroUpload"] = "写入鼠标槽位",
        ["MacroStartRec"] = "开始录制",
        ["MacroStopRec"] = "停止录制",
        ["MacroRecArea"] = "录制时请将焦点停留在下方区域并按键/点击鼠标",
        ["MacroDelayMode"] = "延迟记录方式",
        ["MacroRepeatMode"] = "循环模式",
        ["MacroRepeatCount"] = "重复次数",
        ["MacroAddDelay"] = "插入延迟",
        ["MacroAddKey"] = "插入按键",
        ["MacroAddMouse"] = "插入鼠标",
        ["MacroAddMove"] = "插入移动",
        ["MacroMoveUp"] = "上移",
        ["MacroMoveDown"] = "下移",
        ["MacroRemoveStep"] = "删除步骤",
        ["MacroBytesUsed"] = "已编译大小",

        ["ToolsTitle"] = "无线对码、诊断与系统设置",
        ["ToolsPairing"] = "2.4G / 4K / HSDM 无线对码向导",
        ["ToolsPairingDesc"] = "插入接收器并点击“开始对码”，然后重启鼠标电源或长按 左+中+右 键 3 秒。",
        ["ToolsPairStart"] = "开始对码",
        ["ToolsPairCancel"] = "取消对码",
        ["ToolsInspector"] = "HID 设备与只读闪存快照",
        ["ToolsRefreshFlash"] = "读取原始闪存快照",
        ["ToolsUdev"] = "Linux udev 权限规则",
        ["ToolsCopyUdev"] = "复制规则",
        ["ToolsSettings"] = "应用设置",
        ["ToolsLang"] = "界面语言",
        ["ToolsTheme"] = "应用主题",
        ["ToolsPollSec"] = "电量轮询间隔 (秒)",
    };

    private static readonly Dictionary<string, string> EnUs = new()
    {
        ["AppTitle"] = "Rapoo VT9PRO Configurator",
        ["Subtitle"] = "Open-source Cross-Platform Driver · Linux / Windows",
        ["NavDashboard"] = "Dashboard & Profiles",
        ["NavDpi"] = "DPI Settings",
        ["NavButtons"] = "Button Mapping",
        ["NavPerformance"] = "Performance & Sensor",
        ["NavMacros"] = "Macro Editor",
        ["NavTools"] = "Pairing & Diagnostics",

        ["Connected"] = "Connected",
        ["Disconnected"] = "No Rapoo Mouse Found",
        ["Wired"] = "Wired",
        ["Wireless"] = "Wireless",
        ["Battery"] = "Battery",
        ["MouseFw"] = "Mouse FW",
        ["DongleFw"] = "Dongle FW",
        ["Refresh"] = "Refresh",
        ["UnsavedTitle"] = "Unapplied changes in editor",
        ["UnsavedDesc"] = "Click Apply to Mouse to commit changes to onboard flash.",
        ["ApplyToMouse"] = "Apply to Mouse",
        ["Revert"] = "Revert",
        ["ShowWindow"] = "Show Window",
        ["Quit"] = "Quit",

        ["DashTelemetry"] = "Live Hardware Status",
        ["DashActiveDpi"] = "Active DPI",
        ["DashPolling"] = "Polling Rate",
        ["DashLod"] = "Lift-Off Distance",
        ["DashProfiles"] = "Local Profiles (Offline)",
        ["ProfileNew"] = "New Profile",
        ["ProfileSaveFromMouse"] = "Update from Current",
        ["ProfileApply"] = "Apply to Mouse",
        ["ProfileDelete"] = "Delete",
        ["ProfileExport"] = "Export JSON",
        ["ProfileImport"] = "Import JSON",
        ["FactoryReset"] = "Restore Factory Defaults",
        ["FactoryResetConfirmTitle"] = "Restore factory defaults?",
        ["FactoryResetConfirmBody"] = "This will reset all DPI stages, button bindings, polling rate, and sensor tuning to defaults.",
        ["Cancel"] = "Cancel",
        ["Confirm"] = "Confirm",

        ["DpiTitle"] = "DPI Stages",
        ["DpiSubtitle"] = "7 customizable stages · 50–26000 DPI (step 50)",
        ["DpiActive"] = "Active",
        ["DpiEnable"] = "Enable",
        ["DpiIndependentXY"] = "Independent X / Y DPI",
        ["DpiPresets"] = "Quick presets:",
        ["DpiStage"] = "Stage",

        ["BtnTitle"] = "Button Customization",
        ["BtnSubtitle"] = "Click a button on the mouse diagram or list to customize",
        ["BtnTopView"] = "Top View",
        ["BtnBottomView"] = "Bottom View (DIY)",
        ["BtnSelected"] = "Selected Button",
        ["BtnCategory"] = "Category",
        ["BtnFunction"] = "Function",
        ["BtnCaptureKey"] = "Click here & press key combination",
        ["BtnKeyCode"] = "HID Key",
        ["BtnMacroSlot"] = "Flash Macro Slot",
        ["BtnMacroChoose"] = "Select Local Macro",
        ["BtnLeftClickWarning"] = "At least one button must remain assigned to Left Click!",

        ["PerfTitle"] = "Performance & Sensor Tuning",
        ["PerfPolling"] = "Polling Rate",
        ["PerfPollingDesc"] = "Report frequency to host PC (125–8000 Hz)",
        ["PerfOta8k"] = "Enable HSDM 8K Mode",
        ["PerfLod"] = "Lift-Off Distance (LOD)",
        ["PerfLodDesc"] = "Tracking cut-off height (1.0 mm – 2.0 mm, 11 fine steps)",
        ["PerfMotionSync"] = "Motion Sync",
        ["PerfMotionSyncDesc"] = "Synchronizes sensor frames with USB polling intervals",
        ["PerfAngleSnapping"] = "Angle Snapping",
        ["PerfAngleSnappingDesc"] = "Smooths minor jitter for straighter horizontal/vertical lines",
        ["PerfRipple"] = "Ripple Control",
        ["PerfRippleDesc"] = "Reduces high-frequency jitter at high DPI",
        ["PerfSensorAngle"] = "Sensor Angle Calibration",
        ["PerfSensorAngleDesc"] = "Compensates grip tilt (-30° to +30°)",
        ["PerfGlass"] = "Glass Surface Mode",
        ["PerfGlassDesc"] = "Improves tracking on glass or reflective surfaces",
        ["PerfDebounceDown"] = "Key Press Debounce",
        ["PerfDebounceUp"] = "Key Release Debounce",
        ["PerfSleep"] = "Wireless Sleep Timeout (min)",

        ["MacroTitle"] = "Macro Editor & Onboard Flash",
        ["MacroLibrary"] = "Local Macros",
        ["MacroNew"] = "New Macro",
        ["MacroDuplicate"] = "Duplicate",
        ["MacroDelete"] = "Delete",
        ["MacroSave"] = "Save Local",
        ["MacroUpload"] = "Write to Mouse Slot",
        ["MacroStartRec"] = "Start Recording",
        ["MacroStopRec"] = "Stop Recording",
        ["MacroRecArea"] = "Focus this area while recording to capture keyboard & mouse events",
        ["MacroDelayMode"] = "Delay Mode",
        ["MacroRepeatMode"] = "Repeat Mode",
        ["MacroRepeatCount"] = "Repeat Count",
        ["MacroAddDelay"] = "Add Delay",
        ["MacroAddKey"] = "Add Key",
        ["MacroAddMouse"] = "Add Mouse",
        ["MacroAddMove"] = "Add Move",
        ["MacroMoveUp"] = "Move Up",
        ["MacroMoveDown"] = "Move Down",
        ["MacroRemoveStep"] = "Remove",
        ["MacroBytesUsed"] = "Compiled Size",

        ["ToolsTitle"] = "Wireless Pairing, Diagnostics & Settings",
        ["ToolsPairing"] = "2.4G / 4K / HSDM Receiver Pairing",
        ["ToolsPairingDesc"] = "Keep the dongle plugged in, click Start Pairing, then power-cycle mouse or hold L+M+R for 3s.",
        ["ToolsPairStart"] = "Start Pairing",
        ["ToolsPairCancel"] = "Cancel",
        ["ToolsInspector"] = "HID Inspector & Read-Only Flash Snapshot",
        ["ToolsRefreshFlash"] = "Read Flash Snapshot",
        ["ToolsUdev"] = "Linux udev Rules",
        ["ToolsCopyUdev"] = "Copy Rules",
        ["ToolsSettings"] = "Application Settings",
        ["ToolsLang"] = "Language",
        ["ToolsTheme"] = "Theme",
        ["ToolsPollSec"] = "Battery Poll Interval (sec)",
    };
}
