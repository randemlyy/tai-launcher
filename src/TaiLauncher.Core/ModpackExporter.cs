using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace TaiLauncher.Core;

public sealed class ModpackExporter
{
    private static readonly JsonSerializerOptions Json = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        WriteIndented = true,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    };

    private static readonly HashSet<string> Skipped = new(StringComparer.OrdinalIgnoreCase)
    {
        "saves",
        "logs",
        "crash-reports",
        "screenshots",
    };

    private readonly LauncherPaths _paths;

    public ModpackExporter(LauncherPaths paths) => _paths = paths;

    public async Task<int> ExportAsync(Instance instance, string destination, ModrinthClient modrinth, CancellationToken ct = default)
    {
        var game = _paths.InstanceGame(instance.Id);
        var root = Path.GetFullPath(game);

        var files = Directory.Exists(root)
            ? Directory.EnumerateFiles(root, "*", SearchOption.AllDirectories)
                .Where(path => !IsSkipped(root, path))
                .OrderBy(path => path, StringComparer.OrdinalIgnoreCase)
                .ToList()
            : [];

        var hashes = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        foreach (var path in files)
        {
            ct.ThrowIfCancellationRequested();
            hashes[path] = await ModrinthClient.Sha1Async(path, ct);
        }

        var known = await modrinth.GetVersionsByHashesAsync(hashes.Values, ct);

        var index = new ModpackIndex
        {
            VersionId = instance.Id + "-" + DateTime.UtcNow.ToString("yyyyMMddHHmmss"),
            Name = instance.Name,
            Summary = "Exported from Tai Launcher",
            Dependencies = DependenciesOf(instance),
        };

        var overrides = new List<string>();

        foreach (var path in files)
        {
            ct.ThrowIfCancellationRequested();

            var sha1 = hashes[path];
            var rel = Path.GetRelativePath(root, path).Replace('\\', '/');

            if (known.TryGetValue(sha1, out var version))
            {
                var match = version.Files.FirstOrDefault(file =>
                    string.Equals(file.Hashes.Sha1, sha1, StringComparison.OrdinalIgnoreCase));

                if (match is not null && !string.IsNullOrWhiteSpace(match.Url))
                {
                    index.Files.Add(new ModpackFile
                    {
                        Path = rel,
                        Hashes = new Dictionary<string, string>
                        {
                            ["sha1"] = sha1,
                            ["sha512"] = await Sha512Async(path, ct),
                        },
                        Downloads = [match.Url],
                        FileSize = new FileInfo(path).Length,
                    });

                    continue;
                }
            }

            overrides.Add(path);
        }

        var zipDir = Path.GetDirectoryName(Path.GetFullPath(destination));
        if (!string.IsNullOrEmpty(zipDir))
            Directory.CreateDirectory(zipDir);

        var temp = destination + "." + Guid.NewGuid().ToString("n")[..8] + ".tmp";

        try
        {
            await using (var zip = ZipFile.Open(temp, ZipArchiveMode.Create))
            {
                var indexEntry = zip.CreateEntry("modrinth.index.json", CompressionLevel.Optimal);

                await using (var stream = indexEntry.Open())
                {
                    var bytes = Encoding.UTF8.GetBytes(JsonSerializer.Serialize(index, Json));
                    await stream.WriteAsync(bytes, ct);
                }

                foreach (var path in overrides)
                {
                    ct.ThrowIfCancellationRequested();

                    var rel = Path.GetRelativePath(root, path).Replace('\\', '/');
                    var entry = zip.CreateEntry("overrides/" + rel, CompressionLevel.Optimal);

                    await using var input = File.OpenRead(path);
                    await using var output = entry.Open();
                    await input.CopyToAsync(output, ct);
                }
            }

            File.Move(temp, destination, overwrite: true);
        }
        catch
        {
            Atomic.DeleteFile(temp);
            throw;
        }

        return files.Count;
    }

    private static Dictionary<string, string> DependenciesOf(Instance instance)
    {
        var deps = new Dictionary<string, string>
        {
            ["minecraft"] = instance.Version,
        };

        var pin = instance.LoaderVersion?.Trim();

        if (!string.IsNullOrEmpty(pin))
        {
            var key = instance.Loader switch
            {
                "Fabric" => "fabric-loader",
                "Quilt" => "quilt-loader",
                "Forge" => "forge",
                "NeoForge" => "neoforge",
                _ => null,
            };

            if (key is not null)
                deps[key] = pin;
        }

        return deps;
    }

    private static bool IsSkipped(string root, string path)
    {
        var rel = Path.GetRelativePath(root, path);
        var first = rel.Split([Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar], 2)[0];
        return Skipped.Contains(first);
    }

    private static async Task<string> Sha512Async(string path, CancellationToken ct)
    {
        await using var stream = File.OpenRead(path);
        var hash = await SHA512.HashDataAsync(stream, ct);
        return Convert.ToHexString(hash).ToLowerInvariant();
    }
}
