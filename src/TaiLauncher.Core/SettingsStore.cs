using System.Text.Json;

namespace TaiLauncher.Core;

public sealed class SettingsStore
{
    private readonly LauncherPaths _paths;

    public SettingsStore(LauncherPaths paths) => _paths = paths;

    public LauncherSettings Load()
    {
        var settings = JsonFile.TryRead<LauncherSettings>(_paths.SettingsFile) ?? new LauncherSettings();

        if (string.IsNullOrWhiteSpace(settings.Username))
            settings.Username = "Steve";


        return settings;
    }

    public void Save(LauncherSettings settings)
    {
        Directory.CreateDirectory(_paths.Root);
        JsonFile.Write(_paths.SettingsFile, settings);
    }
}