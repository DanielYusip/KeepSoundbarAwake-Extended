using System.Text.Json;

internal sealed record SavedAppSettings(
    int PeriodMinutes = AppInfo.DefaultIntervalMinutes,
    string? BetweenHours = null,
    string? DeviceSelector = null);

internal static class AppSettingsStore
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true
    };

    public static SavedAppSettings? Load()
    {
        try
        {
            string path = GetSettingsPath();

            if (!File.Exists(path))
            {
                return null;
            }

            return JsonSerializer.Deserialize<SavedAppSettings>(File.ReadAllText(path), JsonOptions);
        }
        catch
        {
            return null;
        }
    }

    public static void Save(SavedAppSettings settings)
    {
        string path = GetSettingsPath();
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, JsonSerializer.Serialize(settings, JsonOptions));
    }

    public static void SaveIfMissing(SavedAppSettings settings)
    {
        string path = GetSettingsPath();

        if (File.Exists(path))
        {
            return;
        }

        Save(settings);
    }

    public static string GetSettingsPath()
    {
        return Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "KeepSoundbarAwake",
            "settings.json");
    }
}
