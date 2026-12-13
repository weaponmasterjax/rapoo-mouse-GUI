using Xunit;
using RapooConfig.Protocol.Models;
using RapooConfig.Protocol.Storage;

namespace RapooConfig.Protocol.Tests;

public sealed class StorageTests : IDisposable
{
    private readonly string _tempDir = Path.Combine(Path.GetTempPath(), $"rapoo_test_{Guid.NewGuid():N}");

    [Fact]
    public void ProfileAndMacroRepository_RoundTripsJsonFiles()
    {
        var repo = new ProfileRepository(_tempDir);

        var profile = new LocalProfile
        {
            Name = "FPS Competitive",
            DeviceModel = "VT9PRO HSDM",
            Configuration = new MouseConfiguration
            {
                PollingRateHz = 4000,
                ActiveDpiIndex = 1,
                LodLevel = 2,
                MotionSync = true,
                AngleSnapping = true
            }
        };
        repo.SaveProfile(profile);

        var loadedProfiles = repo.LoadProfiles();
        Assert.Single(loadedProfiles);
        Assert.Equal("FPS Competitive", loadedProfiles[0].Name);
        Assert.Equal(4000, loadedProfiles[0].Configuration.PollingRateHz);
        Assert.True(loadedProfiles[0].Configuration.AngleSnapping);

        var macro = new MacroDefinition
        {
            Name = "Quick Tap",
            RepeatMode = MacroRepeatMode.WhileHeld,
            Events = [new MacroEvent { Kind = MacroEventKind.KeyDown, Code = 0x2C }]
        };
        repo.SaveMacro(macro);

        var loadedMacros = repo.LoadMacros();
        Assert.Single(loadedMacros);
        Assert.Equal("Quick Tap", loadedMacros[0].Name);
        Assert.Equal(MacroRepeatMode.WhileHeld, loadedMacros[0].RepeatMode);

        repo.SavePreferences(new AppPreferences
        {
            Language = "en-US",
            Theme = "Dark",
            BatteryPollSeconds = 15,
            MinimizeToTrayOnMinimize = true,
            MinimizeToTrayOnClose = false,
            ShowTrayBatteryBadge = true,
            LowBatteryNotification = false,
            ExposeBatteryToUPower = false
        });
        var prefs = repo.LoadPreferences();
        Assert.Equal("en-US", prefs.Language);
        Assert.Equal(15, prefs.BatteryPollSeconds);
        Assert.True(prefs.MinimizeToTrayOnMinimize);
        Assert.False(prefs.MinimizeToTrayOnClose);
        Assert.True(prefs.ShowTrayBatteryBadge);
        Assert.False(prefs.LowBatteryNotification);
        Assert.False(prefs.ExposeBatteryToUPower);
    }

    public void Dispose()
    {
        if (Directory.Exists(_tempDir))
            Directory.Delete(_tempDir, recursive: true);
    }
}
