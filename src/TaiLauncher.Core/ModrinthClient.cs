using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text.Json;


namespace TaiLauncher.Core;

public sealed class ModrinthClient : IDisposable
{
    private const string BaseUrl = "https://api.modrinth.com/v2";
    private const int MaxDependencyDepth = 8;

    private readonly HttpClient _http;
    private readonly bool _ownsHttp;

    private IReadOnlyList<ModrinthCategory>? _categories;

    public ModrinthClient(HttpClient? http = null)
    {
        _ownsHttp = http is null;
        _http = http ?? new HttpClient();
        _http.DefaultRequestHeaders.UserAgent.ParseAdd("TaiLauncher/0.1.0 (github.com/randem/tai-launcher)");
    }

    public async Task<ModrinthSearchResponse> SearchAsync(ModrinthSearchQuery query, CancellationToken ct = default)
    {
        var facets = new List<string>();

        if (!string.IsNullOrWhiteSpace(query.Category))
            facets.Add($"[\"categories:{query.Category}\"]");

        if (!string.IsNullOrWhiteSpace(query.ProjectType))
            facets.Add($"[\"project_type:{query.ProjectType}\"]");

        if (!string.IsNullOrWhiteSpace(query.Loader))
            facets.Add($"[\"categories:{query.Loader}\"]");

        if (!string.IsNullOrWhiteSpace(query.GameVersion))
            facets.Add($"[\"versions:{query.GameVersion}\"]");

        var url = $"{BaseUrl}/search?query={Uri.EscapeDataString(query.Text ?? "")}&limit={query.Limit}&offset={query.Offset}&index={query.Index}";

        if (facets.Count > 0)
            url += $"&facets={Uri.EscapeDataString($"[{string.Join(",", facets)}]")}";

        return await _http.GetFromJsonAsync<ModrinthSearchResponse>(url, ct) ?? new();
    }

    public async Task<IReadOnlyList<ModrinthCategory>> GetCategoriesAsync(CancellationToken ct = default)
    {
        if (_categories is not null)
            return _categories;

        _categories = await _http.GetFromJsonAsync<List<ModrinthCategory>>($"{BaseUrl}/tag/category", ct) ?? [];
        return _categories;
    }

    public async Task<IReadOnlyList<ModrinthVersion>> GetVersionsAsync(string project, string? loader, string? gameVersion, CancellationToken ct = default)
    {
        var query = new List<string>();

        if (!string.IsNullOrWhiteSpace(loader))
            query.Add($"loaders={Uri.EscapeDataString($"[\"{loader}\"]")}");

        if (!string.IsNullOrWhiteSpace(gameVersion))
            query.Add($"game_versions={Uri.EscapeDataString($"[\"{gameVersion}\"]")}");

        var url = $"{BaseUrl}/project/{Uri.EscapeDataString(project)}/version";

        if (query.Count > 0)
            url += "?" + string.Join("&", query);

        return await _http.GetFromJsonAsync<List<ModrinthVersion>>(url, ct) ?? [];
    }

    public async Task<ModrinthVersion?> GetVersionAsync(string id, CancellationToken ct = default) =>
        await _http.GetFromJsonAsync<ModrinthVersion>($"{BaseUrl}/version/{Uri.EscapeDataString(id)}", ct);

    public async Task<IReadOnlyList<ModrinthVersion>> ResolveAsync(ModrinthVersion version, string? loader, string? gameVersion, CancellationToken ct = default)
    {
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { version.ProjectId };
        var result = new List<ModrinthVersion> { version };

        await ResolveDependenciesAsync(version, loader, gameVersion, seen, result, 0, ct);
        return result;
    }

    public async Task<string> DownloadAsync(ModrinthVersion version, string directory, IProgress<FileProgress>? progress = null, CancellationToken ct = default)
    {
        var file = version.PrimaryFile ?? throw new InvalidOperationException($"no file for {version.Name}");

        Directory.CreateDirectory(directory);
        var path = Path.Combine(directory, file.Filename);
        var temp = path + ".part";

        try
        {
            using (var response = await _http.GetAsync(file.Url, HttpCompletionOption.ResponseHeadersRead, ct))
            {
                response.EnsureSuccessStatusCode();

                var total = response.Content.Headers.ContentLength ?? file.Size;
                var buffer = new byte[81920];
                var done = 0L;

                await using var source = await response.Content.ReadAsStreamAsync(ct);
                await using var target = File.Create(temp);

                int read;

                while ((read = await source.ReadAsync(buffer, ct)) > 0)
                {
                    await target.WriteAsync(buffer.AsMemory(0, read), ct);
                    done += read;
                    progress?.Report(new FileProgress(done, total));
                }
            }

            if (!string.IsNullOrEmpty(file.Hashes.Sha1))
            {
                var hash = await Sha1Async(temp, ct);

                if (!string.Equals(hash, file.Hashes.Sha1, StringComparison.OrdinalIgnoreCase))
                    throw new InvalidOperationException($"hash mismatch on {file.Filename}, redownload it");
            }

            File.Move(temp, path, overwrite: true);
            return path;
        }
        catch
        {
            TryDelete(temp);
            throw;
        }
    }

    private static void TryDelete(string path)
    {
        try
        {
            File.Delete(path);
        }
        catch (IOException)
        {
        }
        catch (UnauthorizedAccessException)
        {
        }
    }

    public async Task<IReadOnlyDictionary<string, ModrinthVersion>> CheckUpdatesAsync(IEnumerable<string> sha1, string? loader, string? gameVersion ,CancellationToken ct = default)
    {
        var hashes = sha1.Where(hash => !string.IsNullOrWhiteSpace(hash)).Distinct().ToList();

        if (hashes.Count == 0)
            return new Dictionary<string, ModrinthVersion>();

        var body = new Dictionary<string, object>
        {
            ["hashes"] = hashes,
            ["algorithm"] = "sha1",
        };

        if (!string.IsNullOrWhiteSpace(loader))
            body["loaders"] = new[] { loader };

        if (!string.IsNullOrWhiteSpace(gameVersion))
            body["game_versions"] = new[] { gameVersion };

        using var response = await _http.PostAsJsonAsync($"{BaseUrl}/version_files/update", body, ct);
        response.EnsureSuccessStatusCode();

        return await response.Content.ReadFromJsonAsync<Dictionary<string, ModrinthVersion>>(ct)
            ?? new Dictionary<string, ModrinthVersion>();
    }

    public async Task<IReadOnlyDictionary<string, ModrinthVersion>> GetVersionsByHashesAsync(IEnumerable<string> hashes, CancellationToken ct = default)
    {
        var unique = hashes.Where(hash => !string.IsNullOrWhiteSpace(hash)).Select(hash => hash.ToLowerInvariant()).Distinct().ToList();

        if (unique.Count == 0)
            return new Dictionary<string, ModrinthVersion>();

        using var response = await _http.PostAsJsonAsync($"{BaseUrl}/version_files", new { hashes = unique, algorithm = "sha1"}, ct);

        response.EnsureSuccessStatusCode();

        var versions = await response.Content.ReadFromJsonAsync<Dictionary<string, ModrinthVersion>>(ct) ?? new Dictionary<string, ModrinthVersion>();

        return versions.ToDictionary(item => item.Key.ToLowerInvariant(), item => item.Value, StringComparer.OrdinalIgnoreCase);
    }

    public async Task<IReadOnlyDictionary<string, ModrinthProject>> GetProjectsAsync(IEnumerable<string> ids, CancellationToken ct = default)
    {
        var wanted = ids
            .Where(id => !string.IsNullOrWhiteSpace(id))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();

        var projects = new Dictionary<string, ModrinthProject>(StringComparer.OrdinalIgnoreCase);

        foreach (var chunk in wanted.Chunk(100))
        {
            var url = $"{BaseUrl}/projects?ids={Uri.EscapeDataString(JsonSerializer.Serialize(chunk))}";
            var found = await _http.GetFromJsonAsync<List<ModrinthProject>>(url, ct) ?? [];

            foreach (var project in found)
                projects[project.Id] = project;
        }

        return projects;
    }


    public static async Task<string> Sha1Async(string path, CancellationToken ct = default)
    {
        await using var stream = File.OpenRead(path);
        var hash = await SHA1.HashDataAsync(stream, ct);
        return Convert.ToHexString(hash).ToLowerInvariant();
    }

    public void Dispose()
    {
        if (_ownsHttp)
            _http.Dispose();
    }

    private async Task ResolveDependenciesAsync(ModrinthVersion version, string? loader, string? gameVersion, HashSet<string> seen, List<ModrinthVersion> result, int depth, CancellationToken ct)
    {
        if (depth >= MaxDependencyDepth)
            return;

        foreach (var dependency in version.Dependencies.Where(item => item.DependencyType == "required"))
        {
            var resolved = await ResolveDependencyAsync(dependency, loader, gameVersion, ct);

            if (resolved is null || !seen.Add(resolved.ProjectId))
                continue;

            result.Add(resolved);
            await ResolveDependenciesAsync(resolved, loader, gameVersion, seen, result, depth + 1, ct);
        }
    }

    private async Task<ModrinthVersion?> ResolveDependencyAsync(ModrinthDependency dependency, string? loader, string? gameVersion, CancellationToken ct)
    {
        if (dependency.VersionId is { } versionId)
            return await GetVersionAsync(versionId, ct);

        if (dependency.ProjectId is not { } projectId)
            return null;

        var versions = await GetVersionsAsync(projectId, loader, gameVersion, ct);

        return versions
            .OrderByDescending(version => version.VersionType == "release")
            .ThenByDescending(version => version.DatePublished)
            .FirstOrDefault();
    }
}
