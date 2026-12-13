using System.Text.Json;
using System.Text.Json.Serialization;
using RapooConfig.Protocol.Models;

namespace RapooConfig.Protocol.Storage;

public sealed class ProfileRepository
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        Converters = { new JsonStringEnumConverter() }
    };

    public string RootDirectory { get; }
    public string ProfilesDirectory => Path.Combine(RootDirectory, "profiles");
    public string MacrosDirectory => Path.Combine(RootDirectory, "macros");
    public string SettingsPath => Path.Combine(RootDirectory, "settings.json");

    public ProfileRepository(string? customRootDirectory = null)
    {
        RootDirectory = customRootDirectory ?? ResolveDefaultDirectory();
        Directory.CreateDirectory(ProfilesDirectory);
        Directory.CreateDirectory(MacrosDirectory);
    }

    private static string ResolveDefaultDirectory()
    {
        if (OperatingSystem.IsLinux() || OperatingSystem.IsMacOS())
        {
            var xdg = Environment.GetEnvironmentVariable("XDG_CONFIG_HOME");
            if (!string.IsNullOrWhiteSpace(xdg))
                return Path.Combine(xdg, "rapoo-config");
            var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
            return Path.Combine(home, ".config", "rapoo-config");
        }
        return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "RapooConfig");
    }

    public AppPreferences LoadPreferences()
    {
        if (!File.Exists(SettingsPath))
            return new AppPreferences();
        try
        {
            var json = File.ReadAllText(SettingsPath);
            return JsonSerializer.Deserialize<AppPreferences>(json, JsonOptions) ?? new AppPreferences();
        }
        catch
        {
            return new AppPreferences();
        }
    }

    public void SavePreferences(AppPreferences prefs)
    {
        Directory.CreateDirectory(RootDirectory);
        File.WriteAllText(SettingsPath, JsonSerializer.Serialize(prefs, JsonOptions));
    }

    public IReadOnlyList<LocalProfile> LoadProfiles()
    {
        var list = new List<LocalProfile>();
        foreach (var file in Directory.GetFiles(ProfilesDirectory, "*.json").OrderBy(f => f, StringComparer.Ordinal))
        {
            try
            {
                var p = JsonSerializer.Deserialize<LocalProfile>(File.ReadAllText(file), JsonOptions);
                if (p is not null)
                    list.Add(p);
            }
            catch
            {
                // Ignore corrupted profile files
            }
        }
        return list;
    }

    public void SaveProfile(LocalProfile profile)
    {
        profile.UpdatedAt = DateTimeOffset.UtcNow;
        var path = Path.Combine(ProfilesDirectory, $"{SanitizeId(profile.Id)}.json");
        File.WriteAllText(path, JsonSerializer.Serialize(profile, JsonOptions));
    }

    public void DeleteProfile(string id)
    {
        var path = Path.Combine(ProfilesDirectory, $"{SanitizeId(id)}.json");
        if (File.Exists(path))
            File.Delete(path);
    }

    public IReadOnlyList<MacroDefinition> LoadMacros()
    {
        var list = new List<MacroDefinition>();
        foreach (var file in Directory.GetFiles(MacrosDirectory, "*.json").OrderBy(f => f, StringComparer.Ordinal))
        {
            try
            {
                var m = JsonSerializer.Deserialize<MacroDefinition>(File.ReadAllText(file), JsonOptions);
                if (m is not null)
                    list.Add(m);
            }
            catch
            {
                // Ignore corrupted macro files
            }
        }
        return list;
    }

    public void SaveMacro(MacroDefinition macro)
    {
        var path = Path.Combine(MacrosDirectory, $"{SanitizeId(macro.Id)}.json");
        File.WriteAllText(path, JsonSerializer.Serialize(macro, JsonOptions));
    }

    public void DeleteMacro(string id)
    {
        var path = Path.Combine(MacrosDirectory, $"{SanitizeId(id)}.json");
        if (File.Exists(path))
            File.Delete(path);
    }

    public string ExportProfileJson(LocalProfile profile) => JsonSerializer.Serialize(profile, JsonOptions);

    public LocalProfile? ImportProfileJson(string json)
    {
        var p = JsonSerializer.Deserialize<LocalProfile>(json, JsonOptions);
        if (p is not null)
        {
            p.Id = Guid.NewGuid().ToString("N");
            p.UpdatedAt = DateTimeOffset.UtcNow;
        }
        return p;
    }

    private static string SanitizeId(string id)
    {
        var invalid = Path.GetInvalidFileNameChars();
        return new string(id.Where(c => !invalid.Contains(c)).ToArray());
    }
}
