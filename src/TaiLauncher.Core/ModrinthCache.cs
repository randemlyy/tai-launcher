namespace TaiLauncher.Core;

public sealed record ContentIdentity(string ProjectId, string Title, string IconUrl, string VersionNumber);

public sealed class ModrinthCacheStore
{
    private const int CurrentVersion = 1;

    private readonly string _path;

    public ModrinthCacheStore(LauncherPaths paths) => _path = paths.ModrinthCache;

    public Dictionary<string, ContentIdentity> Load()
    {
        try
        {
            var cache = JsonFile.TryRead<ModrinthCacheFile>(_path);

            if (cache is null || cache.Version != CurrentVersion || cache.Files is null)
                return new Dictionary<string, ContentIdentity>(StringComparer.OrdinalIgnoreCase);
            
            return cache.Files.Where(item => item.Value is not null).ToDictionary(item => item.Key.ToLowerInvariant(), item => item.Value, StringComparer.OrdinalIgnoreCase);
        }
        catch
        {
            return new Dictionary<string, ContentIdentity>(StringComparer.OrdinalIgnoreCase);
        }
    }

    public void Save(IReadOnlyDictionary<string, ContentIdentity> identities) => JsonFile.Write(_path, new ModrinthCacheFile
    {
        Version = CurrentVersion,
        Files = identities.ToDictionary(item => item.Key.ToLowerInvariant(), item => item.Value, StringComparer.OrdinalIgnoreCase),
    });

}

public sealed class ModrinthCacheFile
{
    public int Version { get; init; } = 1;
    public Dictionary<string, ContentIdentity> Files { get; init; } = new(StringComparer.OrdinalIgnoreCase);
}