namespace TaiLauncher.Core;

public sealed class ModStore
{
    private const string Disabled = ".disabled";
    private readonly LauncherPaths _paths;

    public ModStore(LauncherPaths paths) => _paths = paths;

    public IReadOnlyList<ModFile> List(string instanceId)
    {
        var dir = _paths.InstanceMods(instanceId);

        if (!Directory.Exists(dir))
            return [];

        return Directory.EnumerateFiles(dir)
            .Where(IsMod)
            .OrderBy(file => file, StringComparer.OrdinalIgnoreCase)
            .Select(file =>
            {
                var enabled = !file.EndsWith(Disabled, StringComparison.OrdinalIgnoreCase);
                var name = Path.GetFileName(enabled ? file : file[..^Disabled.Length]);
                return new ModFile(file, name, enabled);
            })
            .ToList();
    }

    public void SetEnabled(ModFile mod, bool enabled)
    {
        if (mod.IsEnabled == enabled)
            return;

        var path = enabled ? mod.FilePath[..^Disabled.Length] : mod.FilePath + Disabled;
        File.Move(mod.FilePath, path, overwrite: true);
    }

    public void Delete(ModFile mod) => File.Delete(mod.FilePath);

    public void Import(string instanceId, string sourcePath)
    {
        var dir = _paths.InstanceMods(instanceId);
        var dest = Path.Combine(dir, Path.GetFileName(sourcePath));

        if (string.Equals(Path.GetFullPath(sourcePath), Path.GetFullPath(dest), StringComparison.OrdinalIgnoreCase))
            return;

        Directory.CreateDirectory(dir);
        File.Copy(sourcePath, dest, overwrite: true);
    }

    private static bool IsMod(string path) =>
        Path.GetFileName(path) is { } name
        && (name.EndsWith(".jar", StringComparison.OrdinalIgnoreCase) || name.EndsWith(".jar.disabled", StringComparison.OrdinalIgnoreCase));
}
