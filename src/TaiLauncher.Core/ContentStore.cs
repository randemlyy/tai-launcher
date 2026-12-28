namespace TaiLauncher.Core;

public sealed class ContentStore
{
    private const string Disabled = ".disabled";
    private readonly LauncherPaths _paths;

    public ContentStore(LauncherPaths paths) => _paths = paths;

    public IReadOnlyList<ContentFile> List(string instanceId, ContentType type)
    {
        var dir = _paths.InstanceContent(instanceId, type);

        if (!Directory.Exists(dir))
            return [];

        return Directory.EnumerateFiles(dir)
            .Where(file => type.IsContent(file))
            .OrderBy(file => file, StringComparer.OrdinalIgnoreCase)
            .Select(file =>
            {
                var enabled = !file.EndsWith(Disabled, StringComparison.OrdinalIgnoreCase);
                var name = Path.GetFileName(enabled ? file : file[..^Disabled.Length]);
                return new ContentFile(file, name, enabled);
            })
            .ToList();
    }

    public ContentFile SetEnabled(ContentFile file, bool enabled)
    {
        if (file.IsEnabled == enabled)
            return file;

        var path = enabled ? file.FilePath[..^Disabled.Length] : file.FilePath + Disabled;
        File.Move(file.FilePath, path, overwrite: true);
        return file with { FilePath = path, IsEnabled = enabled };
    }

    public void Delete(ContentFile file) => File.Delete(file.FilePath);

    public void Import(string instanceId, ContentType type, string sourcePath)
    {
        if (!type.Accepts(sourcePath))
            return;

        var dir = _paths.InstanceContent(instanceId, type);
        var dest = Path.Combine(dir, Path.GetFileName(sourcePath));

        if (string.Equals(Path.GetFullPath(sourcePath), Path.GetFullPath(dest), StringComparison.OrdinalIgnoreCase))
            return;

        Directory.CreateDirectory(dir);
        var temp = dest + "." + Guid.NewGuid().ToString("n")[..8] + ".tmp";

        try
        {
            File.Copy(sourcePath, temp, overwrite: true);
            File.Move(temp, dest, overwrite: true);
        }
        catch
        {
            Atomic.DeleteFile(temp);
            throw;
        }
    }
}