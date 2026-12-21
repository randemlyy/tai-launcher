using System.IO.Compression;
using System.Security.Cryptography;
using System.Text.Json;

namespace TaiLauncher.Core;

public sealed class ModpackImporter
{
    private static readonly HttpClient Http = new();
    private static readonly JsonSerializerOptions Json = new() { PropertyNameCaseInsensitive = true };

    private readonly LauncherPaths _paths;
    private readonly InstanceStore _store;

    public ModpackImporter(LauncherPaths paths, InstanceStore store)
    {
        _paths = paths;
        _store = store;
    }

    public event Action<string>? Log;
    public event Action<int, int>? Progress;

    public async Task<Instance> ImportAsync(string file, CancellationToken ct = default, string? projectId = null, string? versionId = null)
    {
        var fileName = Path.GetFileName(file);

        if (string.Equals(fileName, "instance.cfg", StringComparison.OrdinalIgnoreCase) ||
            string.Equals(fileName, "mmc-pack.json", StringComparison.OrdinalIgnoreCase))
        {
            return await ImportPrismAsync(file, ct);
        }

        var temp = Path.Combine(Path.GetTempPath(), "tai-pack-" + Guid.NewGuid().ToString("n")[..8]);
        Directory.CreateDirectory(temp);

        Instance? instance = null;

        try
        {
            var index = ReadIndex(file, temp);

            var deps = index.Dependencies ?? [];

            instance = new Instance
            {
                Name = string.IsNullOrWhiteSpace(index.Name) ? Path.GetFileNameWithoutExtension(file) : index.Name,
                Version = deps.GetValueOrDefault("minecraft") ?? "1.21.4",
                Loader = LoaderOf(deps),
                LoaderVersion = LoaderVersionOf(deps),
            };

            _store.Save(instance);

            JsonFile.Write(_paths.InstanceModpack(instance.Id), new ModpackManifest
            {
                ProjectId = projectId,
                VersionId = versionId ?? index.VersionId,
                Name = index.Name,
                Dependencies = deps,
                Files = index.Files ?? [],
            });

            var game = _paths.InstanceGame(instance.Id);
            await DownloadAsync(index.Files ?? [], game, (done, total) => Progress?.Invoke(done, total), ct);
            CopyOverrides(temp, game);

            Log?.Invoke($"imported {instance.Name} ({instance.Version}, {instance.Loader})");
            return instance;
        }
        catch
        {
            if (instance is not null)
                Directory.Delete(_paths.InstanceDir(instance.Id), true);

            throw;
        }
        finally
        {
            Directory.Delete(temp, true);
        }
    }

    private async Task<Instance> ImportPrismAsync(string file, CancellationToken ct)
    {
        var root = Path.GetDirectoryName(Path.GetFullPath(file));
        if (string.IsNullOrEmpty(root) || !Directory.Exists(root))
            throw new InvalidOperationException("Could not find that Prism or MultiMC instance folder.");

        var cfgPath = Path.Combine(root, "instance.cfg");
        var mmcPath = Path.Combine(root, "mmc-pack.json");

        if (!File.Exists(mmcPath))
            throw new InvalidOperationException("That folder has no mmc-pack.json, so the version and loader can't be read.");

        var name = Path.GetFileName(root);

        if (File.Exists(cfgPath))
        {
            var cfg = ReadIni(File.ReadAllText(cfgPath));
            if (cfg.TryGetValue("name", out var configured) && !string.IsNullOrWhiteSpace(configured))
                name = configured.Trim();
        }

        var mmc = JsonSerializer.Deserialize<MmcPack>(File.ReadAllText(mmcPath), Json)
            ?? throw new InvalidOperationException("Could not read mmc-pack.json.");

        var version = "";
        var loader = "Vanilla";
        string? loaderVersion = null;

        foreach (var component in mmc.Components ?? [])
        {
            var uid = component.Uid?.Trim().ToLowerInvariant() ?? "";
            var value = component.Version?.Trim() ?? "";

            switch (uid)
            {
                case "net.minecraft":
                    if (value.Length > 0)
                        version = value;
                    break;
                case "net.fabricmc.fabric-loader":
                    loader = "Fabric";
                    loaderVersion = value.Length > 0 ? value : null;
                    break;
                case "org.quiltmc.quilt-loader":
                    loader = "Quilt";
                    loaderVersion = value.Length > 0 ? value : null;
                    break;
                case "net.minecraftforge":
                    loader = "Forge";
                    loaderVersion = value.Length > 0 ? value : null;
                    break;
                case "net.neoforged":
                case "net.neoforged.neoforge":
                    loader = "NeoForge";
                    loaderVersion = value.Length > 0 ? value : null;
                    break;
            }
        }

        if (version.Length == 0)
            throw new InvalidOperationException("mmc-pack.json has no Minecraft version.");

        var instance = new Instance
        {
            Name = name,
            Version = version,
            Loader = loader,
            LoaderVersion = loaderVersion,
        };

        _store.Save(instance);

        try
        {
            var source = Path.Combine(root, ".minecraft");
            if (!Directory.Exists(source))
                source = Path.Combine(root, "minecraft");

            if (Directory.Exists(source))
                await CopyFolderAsync(source, _paths.InstanceGame(instance.Id), ct);

            foreach (var iconName in new[] { "icon.png", "icon.jpg", "icon.jpeg" })
            {
                var icon = Path.Combine(root, iconName);
                if (!File.Exists(icon))
                    continue;

                var dest = Path.Combine(_paths.InstanceDir(instance.Id), "icon" + Path.GetExtension(icon).ToLowerInvariant());
                File.Copy(icon, dest, true);
                instance.IconPath = dest;
                _store.Save(instance);
                break;
            }

            Log?.Invoke($"imported {instance.Name} ({instance.Version}, {instance.Loader})");
            return instance;
        }
        catch
        {
            Directory.Delete(_paths.InstanceDir(instance.Id), true);
            throw;
        }
    }

    private async Task CopyFolderAsync(string source, string target, CancellationToken ct)
    {
        var files = Directory.EnumerateFiles(source, "*", SearchOption.AllDirectories).ToList();
        var done = 0;
        Directory.CreateDirectory(target);

        foreach (var file in files)
        {
            ct.ThrowIfCancellationRequested();

            var dest = Path.Combine(target, Path.GetRelativePath(source, file));
            Directory.CreateDirectory(Path.GetDirectoryName(dest)!);

            await using (var input = File.OpenRead(file))
            await using (var output = File.Create(dest))
                await input.CopyToAsync(output, ct);

            done++;
            Progress?.Invoke(done, files.Count);
        }
    }

    private static Dictionary<string, string> ReadIni(string text)
    {
        var values = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        var general = true;

        foreach (var raw in text.Split('\n'))
        {
            var line = raw.Trim();

            if (line.Length == 0 || line.StartsWith('#') || line.StartsWith(';'))
                continue;

            if (line.StartsWith('[') && line.EndsWith(']'))
            {
                general = string.Equals(line[1..^1].Trim(), "General", StringComparison.OrdinalIgnoreCase);
                continue;
            }

            if (!general)
                continue;

            var split = line.IndexOf('=');
            if (split <= 0)
                continue;

            values[line[..split].Trim()] = line[(split + 1)..].Trim();
        }

        return values;
    }

    private sealed class MmcPack
    {
        public List<MmcComponent>? Components { get; set; }
    }

    private sealed class MmcComponent
    {
        public string? Uid { get; set; }
        public string? Version { get; set; }
    }

    internal static ModpackIndex ReadIndex(string zipPath, string extractDir)
    {
        ZipFile.ExtractToDirectory(zipPath, extractDir, true);

        var indexPath = Path.Combine(extractDir, "modrinth.index.json");
        if (!File.Exists(indexPath))
            throw new InvalidOperationException("That file isn't a Modrinth modpack (.mrpack). Pick an .mrpack file.");

        return JsonSerializer.Deserialize<ModpackIndex>(File.ReadAllText(indexPath), Json)
            ?? throw new InvalidOperationException("Could not read the modpack index.");
    }

    internal static async Task DownloadAsync(IReadOnlyList<ModpackFile> files, string game, Action<int, int>? progress, CancellationToken ct)
    {
        var done = 0;

        foreach (var file in files)
        {
            ct.ThrowIfCancellationRequested();

            if (file.Downloads.Count == 0 || file.IsClientUnsupported)
                continue;

            var dest = ResolveSafePath(game, file.Path);
            if (dest is null)
                continue;

            var expectedSha1 = file.Hashes.GetValueOrDefault("sha1");
            var upToDate = File.Exists(dest) && !string.IsNullOrEmpty(expectedSha1) && string.Equals(await ModrinthClient.Sha1Async(dest, ct), expectedSha1, StringComparison.OrdinalIgnoreCase);

            if (!upToDate)
            {
                Directory.CreateDirectory(Path.GetDirectoryName(dest)!);

                var bytes = await Http.GetByteArrayAsync(file.Downloads[0], ct);

                if (file.Hashes.TryGetValue("sha1", out var sha)
                    && !string.Equals(Sha1(bytes), sha, StringComparison.OrdinalIgnoreCase))
                {
                    throw new InvalidOperationException($"Hash mismatch on {file.Path}; please re-download the pack.");
                }

                await File.WriteAllBytesAsync(dest, bytes, ct);
            }

            done++;
            progress?.Invoke(done, files.Count);
        }
    }

    private static void CopyOverrides(string temp, string game)
    {
        foreach (var folder in new[] { "overrides", "client-overrides" })
        {
            var root = Path.Combine(temp, folder);
            if (!Directory.Exists(root))
                continue;

            foreach (var src in Directory.EnumerateFiles(root, "*", SearchOption.AllDirectories))
            {
                var rel = Path.GetRelativePath(root, src);
                var dest = ResolveSafePath(game, rel);
                if (dest is null)
                    continue;
                Directory.CreateDirectory(Path.GetDirectoryName(dest)!);
                File.Copy(src, dest, true);
            }
        }
    }

    internal static string? ResolveSafePath(string root, string relativePath)
    {
        if (string.IsNullOrWhiteSpace(relativePath) || Path.IsPathRooted(relativePath))
            return null;

        var fullRoot = Path.GetFullPath(root);
        if (!fullRoot.EndsWith(Path.DirectorySeparatorChar))
            fullRoot += Path.DirectorySeparatorChar;

        var comparison = OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;

        var fullTarget = Path.GetFullPath(Path.Combine(fullRoot, relativePath));
        return fullTarget.StartsWith(fullRoot, comparison) ? fullTarget : null;
    }

    internal static string LoaderOf(Dictionary<string, string> deps)
    {
        if (deps.ContainsKey("fabric-loader")) return "Fabric";
        if (deps.ContainsKey("quilt-loader")) return "Quilt";
        if (deps.ContainsKey("neoforge")) return "NeoForge";
        if (deps.ContainsKey("forge")) return "Forge";
        return "Vanilla";
    }

    internal static string? LoaderVersionOf(Dictionary<string, string> deps)
    {
        var value = deps.GetValueOrDefault("fabric-loader")
            ?? deps.GetValueOrDefault("quilt-loader")
            ?? deps.GetValueOrDefault("neoforge")
            ?? deps.GetValueOrDefault("forge");

        return string.IsNullOrWhiteSpace(value) ? null : value.Trim();
    }

    private static string Sha1(byte[] bytes) => Convert.ToHexString(SHA1.HashData(bytes)).ToLowerInvariant();
}