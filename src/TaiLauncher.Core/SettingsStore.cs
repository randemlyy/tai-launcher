namespace TaiLauncher.Core;

public sealed class SettingsStore
{
    private readonly LauncherPaths _paths;

    public SettingsStore(LauncherPaths paths) => _paths = paths;

    public LauncherSettings Load() =>
        JsonFile.TryRead<LauncherSettings>(_paths.SettingsFile) ?? new LauncherSettings();

    public void Save(LauncherSettings settings)
    {
        Directory.CreateDirectory(_paths.Root);
        JsonFile.Write(_paths.SettingsFile, settings);
    }
}