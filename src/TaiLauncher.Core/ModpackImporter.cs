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

    public async Task<Instance> ImportAsync(string file, CancellationToken ct = default)
    {
        var temp = Path.Combine(Path.GetTempPath(), "tai-pack-" + Guid.NewGuid().ToString("n")[..8]);
        Directory.CreateDirectory(temp);

        Instance? instance = null;

        try
        {
            ZipFile.ExtractToDirectory(file, temp, true);

            var indexPath = Path.Combine(temp, "modrinth.index.json");
            if (!File.Exists(indexPath))
                throw new InvalidOperationException("not a modrinth pack bru");
            
            var index = JsonSerializer.Deserialize<ModpackIndex>(File.ReadAllText(indexPath), Json)
                ?? throw new InvalidOperationException("couldn't read the modpack index, bru");
            
            instance = new Instance
            {
                Name = string.IsNullOrWhiteSpace(index.Name) ? Path.GetFileNameWithoutExtension(file) : index.Name,
                Version = index.Dependencies.GetValueOrDefault("minecraft") ?? "1.21.4",
                Loader = LoaderOf(index.Dependencies),
            };

            _store.Save(instance);

            var game = _paths.InstanceGame(instance.Id);
            await Download(index.Files ?? [], game, ct);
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

    private async Task Download(List<ModpackFile> files, string game, CancellationToken ct)
    {
        var done = 0;

        foreach (var file in files)
        {
            ct.ThrowIfCancellationRequested();

            if (file.Downloads.Count == 0 || file.Path.Contains("..") || file.Env?.GetValueOrDefault("client") == "unsupported")
                continue;

            var dest = Path.Combine(game, file.Path);

            if (!File.Exists(dest) || Sha1(dest) != file.Hashes.GetValueOrDefault("sha1"))
            {
                Directory.CreateDirectory(Path.GetDirectoryName(dest)!);

                var bytes = await Http.GetByteArrayAsync(file.Downloads[0], ct);

                if (file.Hashes.TryGetValue("sha1", out var sha) && Sha1(bytes) != sha)
                    throw new InvalidOperationException($"hash mismatch on {file.Path}, re-download it");
                
                await File.WriteAllBytesAsync(dest, bytes, ct);
            }

            done++;
            Progress?.Invoke(done, files.Count);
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
                var dest = Path.Combine(game, Path.GetRelativePath(root, src));
                Directory.CreateDirectory(Path.GetDirectoryName(dest)!);
                File.Copy(src, dest, true);
            }
        }
    }

    private static string LoaderOf(Dictionary<string, string> deps)
    {
        if (deps.ContainsKey("fabric-loader")) return "Fabric";
        if (deps.ContainsKey("quilt-loader")) return "Quilt";
        if (deps.ContainsKey("neoforge")) return "NeoForge";
        if (deps.ContainsKey("forge")) return "Forge";
        return "Vanilla";
    }
    private static string Sha1(string path) => Sha1(File.ReadAllBytes(path));
    private static string Sha1(byte[] bytes) => Convert.ToHexString(SHA1.HashData(bytes)).ToLowerInvariant();
}

internal sealed class ModpackIndex
{
    public string? Name { get; set; }
    public Dictionary<string, string> Dependencies { get; set; } = [];
    public List<ModpackFile>? Files { get; set; }
}

internal sealed class ModpackFile
{
    public string Path { get; set; } = "";
    public Dictionary<string, string> Hashes { get; set; } = [];
    public Dictionary<string, string>? Env { get; set; }
    public List<string> Downloads { get; set; } = [];
}