using RapooConfig.Protocol.Models;

namespace RapooConfig.Protocol.Protocol;

public static class DeviceCatalog
{
    public const ushort RapooVid = 0x24AE;

    private static readonly int[] Rates1K = [125, 250, 500, 1000];
    private static readonly int[] Rates4K = [125, 250, 500, 1000, 2000, 4000];
    private static readonly int[] Rates8K = [125, 250, 500, 1000, 2000, 4000, 8000];

    public static readonly IReadOnlyDictionary<ushort, DeviceProfileDescriptor> KnownDevices =
        new Dictionary<ushort, DeviceProfileDescriptor>
        {
            [0x1205] = new(RapooVid, 0x1205, "VT9PRO HSDM (Wireless)", ConnectionMode.Wireless, 0xA5, 0, Rates8K, true, true, true),
            [0x4405] = new(RapooVid, 0x4405, "VT9PRO HSDM (Wired)", ConnectionMode.Wired, 0xFF, 2, Rates8K, true, true, true),
            [0x1211] = new(RapooVid, 0x1211, "VT9PRO 4K (Wireless)", ConnectionMode.Wireless, 0xA5, 0, Rates8K, true, true, true),
            [0x4411] = new(RapooVid, 0x4411, "VT9PRO 4K (Wired)", ConnectionMode.Wired, 0xFF, 2, Rates8K, true, true, true),
            [0x1227] = new(RapooVid, 0x1227, "VT9PRO 4K BCut (Wireless)", ConnectionMode.Wireless, 0xA5, 0, Rates8K, true, true, true),
            [0x4427] = new(RapooVid, 0x4427, "VT9PRO 4K BCut (Wired)", ConnectionMode.Wired, 0xFF, 2, Rates8K, true, true, true),
            [0x418A] = new(RapooVid, 0x418A, "VT9PRO (Wired)", ConnectionMode.Wired, 0xFF, 2, Rates1K, true, false, false),
            [0x185A] = new(RapooVid, 0x185A, "VT9PRO (Wireless 1K)", ConnectionMode.Wireless, 0xA5, 0, Rates1K, true, false, false),
            [0x1601] = new(RapooVid, 0x1601, "VT9PRO (4K V2M Receiver)", ConnectionMode.Wireless, 0xA5, 1, Rates4K, true, false, false, IsClassic4K: true),
            [0x418C] = new(RapooVid, 0x418C, "VT9PRO Mini (Wired)", ConnectionMode.Wired, 0xFF, 2, Rates1K, true, false, false),
            [0x185C] = new(RapooVid, 0x185C, "VT9PRO Mini (Wireless)", ConnectionMode.Wireless, 0xA5, 0, Rates1K, true, false, false),
            [0x1603] = new(RapooVid, 0x1603, "VT9PRO Mini (4K Receiver)", ConnectionMode.Wireless, 0xA5, 1, Rates4K, true, false, false, IsClassic4K: true),
        };

    public static DeviceProfileDescriptor Resolve(ushort vid, ushort pid, string? productName = null)
    {
        if (KnownDevices.TryGetValue(pid, out var known))
            return known;

        bool wireless = pid < 0x2000;
        return new DeviceProfileDescriptor(
            vid,
            pid,
            string.IsNullOrWhiteSpace(productName) ? $"Rapoo Gaming Mouse (0x{pid:X4})" : $"{productName} (0x{pid:X4})",
            wireless ? ConnectionMode.Wireless : ConnectionMode.Wired,
            wireless ? (byte)0xA5 : (byte)0xFF,
            wireless ? 0 : 2,
            Rates8K,
            HasFineLod: true,
            Supports8K: true,
            IsHsdm: true);
    }
}
