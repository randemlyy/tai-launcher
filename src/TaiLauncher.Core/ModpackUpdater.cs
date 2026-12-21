namespace TaiLauncher.Core;

public sealed record ModpackUpdateResult(bool Updated, string Message);

public sealed class ModpackUpdater
{
    private readonly LauncherPaths _paths;
    private readonly InstanceStore _store;

    public ModpackUpdater(LauncherPaths paths, InstanceStore store)
    {
        _paths = paths;
        _store = store;
    }

    public event Action<string>? Log;
    public event Action<int, int>? Progress;

    public bool HasManifest(Instance instance) => File.Exists(_paths.InstanceModpack(instance.Id));

    public ModpackManifest? LoadManifest(Instance instance) =>
        JsonFile.TryRead<ModpackManifest>(_paths.InstanceModpack(instance.Id));

    public async Task<ModpackUpdateResult> UpdateAsync(
        Instance instance,
        ModpackManifest manifest,
        ModrinthClient modrinth,
        IProgress<FileProgress>? downloadProgress = null,
        CancellationToken ct = default)
    {
        ModrinthVersion? current = null;

        if (!string.IsNullOrWhiteSpace(manifest.VersionId))
        {
            try
            {
                current = await modrinth.GetVersionAsync(manifest.VersionId, ct);
            }
            catch (Exception) when (!ct.IsCancellationRequested)
            {
            }
        }

        var projectId = manifest.ProjectId;
        if (string.IsNullOrWhiteSpace(projectId))
            projectId = current?.ProjectId;

        if (string.IsNullOrWhiteSpace(projectId))
            return new(false, "This modpack isn't linked to Modrinth, so it can't check for updates");

        var loader = LoaderSlug(instance.Loader);
        var versions = await modrinth.GetVersionsAsync(projectId, loader, instance.Version, ct);

        var candidates = versions.Where(version => version.PrimaryFile is not null);

        if (current is not null)
            candidates = candidates.Where(version => version.DatePublished > current.DatePublished);

        var newest = candidates
            .OrderByDescending(version => version.VersionType == "release")
            .ThenByDescending(version => version.DatePublished)
            .FirstOrDefault();

        if (newest is null)
            return new(false, "Modpack is already up to date");

        if (string.Equals(newest.Id, manifest.VersionId, StringComparison.OrdinalIgnoreCase))
            return new(false, "Modpack is already up to date");

        var temp = Path.Combine(Path.GetTempPath(), "tai-update-" + Guid.NewGuid().ToString("n")[..8]);
        Directory.CreateDirectory(temp);

        try
        {
            var packFile = await modrinth.DownloadAsync(newest, temp, downloadProgress, ct);
            var index = ModpackImporter.ReadIndex(packFile, Path.Combine(temp, "pack"));
            var deps = index.Dependencies ?? [];
            var files = index.Files ?? [];
            var game = _paths.InstanceGame(instance.Id);

            await ModpackImporter.DownloadAsync(files, game, (done, total) => Progress?.Invoke(done, total), ct);

            var newPaths = files
                .Select(file => Normalize(file.Path))
                .Where(path => path.Length > 0)
                .ToHashSet(StringComparer.OrdinalIgnoreCase);

            foreach (var old in manifest.Files ?? [])
            {
                ct.ThrowIfCancellationRequested();

                var path = Normalize(old.Path);
                if (path.Length == 0 || newPaths.Contains(path))
                    continue;

                var target = ModpackImporter.ResolveSafePath(game, old.Path);
                if (target is null || !File.Exists(target))
                    continue;

                File.Delete(target);
                PruneEmptyFolders(game, Path.GetDirectoryName(target));
            }

            JsonFile.Write(_paths.InstanceModpack(instance.Id), new ModpackManifest
            {
                ProjectId = projectId,
                VersionId = newest.Id,
                Name = string.IsNullOrWhiteSpace(index.Name) ? manifest.Name : index.Name,
                Dependencies = deps,
                Files = files,
            });

            if (deps.TryGetValue("minecraft", out var mc) && !string.IsNullOrWhiteSpace(mc))
                instance.Version = mc.Trim();

            instance.Loader = ModpackImporter.LoaderOf(deps);
            instance.LoaderVersion = ModpackImporter.LoaderVersionOf(deps);
            _store.Save(instance);

            Log?.Invoke($"updated {instance.Name} to {newest.VersionNumber}");
            return new(true, $"Updated {instance.Name} to {newest.VersionNumber}");
        }
        finally
        {
            try
            {
                Directory.Delete(temp, true);
            }
            catch
            {
            }
        }
    }

    private static string Normalize(string path) => path.Replace('\\', '/');

    private static string? LoaderSlug(string loader) => loader switch
    {
        "Fabric" => "fabric",
        "Quilt" => "quilt",
        "Forge" => "forge",
        "NeoForge" => "neoforge",
        _ => null,
    };

    private static void PruneEmptyFolders(string root, string? directory)
    {
        var fullRoot = Path.GetFullPath(root);
        var current = directory is null ? null : Path.GetFullPath(directory);

        while (!string.IsNullOrEmpty(current) &&
               current.Length > fullRoot.Length &&
               current.StartsWith(fullRoot, StringComparison.OrdinalIgnoreCase) &&
               Directory.Exists(current) &&
               !Directory.EnumerateFileSystemEntries(current).Any())
        {
            Directory.Delete(current);
            current = Path.GetDirectoryName(current);
        }
    }
}
