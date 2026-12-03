using System.Text.Json;

namespace TaiLauncher.Core;

public sealed class SettingsStore
{
    private readonly LauncherPaths _paths;

    public SettingsStore(LauncherPaths paths)
    {
        _paths = paths;
    }

    public LauncherSettings Load()
    {
        try
        {
            if (File.Exists(_paths.SettingsFile))
            {
                var settings = JsonSerializer.Deserialize<LauncherSettings>(File.ReadAllText(_paths.SettingsFile));

                if (settings != null)
                {
                    if (string.IsNullOrWhiteSpace(settings.Username))
                        settings.Username = "Steve";

                    return settings;
                }
            }
        }
        catch (JsonException)
        {
            // a broken settings file should never stop the launcher from starting
        }

        return new LauncherSettings();
    }

    public void Save(LauncherSettings settings)
    {
        Directory.CreateDirectory(_paths.Root);

        var json = JsonSerializer.Serialize(settings, new JsonSerializerOptions
        {
            WriteIndented = true,
        });

        File.WriteAllText(_paths.SettingsFile, json);
    }
}