using System.Text.Json.Serialization;

namespace TaiLauncher.Core;

public sealed record ModrinthSearchQuery
{
    public string? Text { get; init; }
    public string ProjectType { get; init; } = "mod";
    public string? Loader { get; init; }
    public string? GameVersion { get; init; }
    public int Limit { get; init; } = 20;
    public int Offset { get; init; }
    public string Index { get; init; } = "relevance";
    public string? Category { get; init; }
}

public sealed class ModrinthSearchResponse
{
    [JsonPropertyName("hits")]
    public List<ModrinthSearchHit> Hits { get; init; } = [];

    [JsonPropertyName("total_hits")]
    public int TotalHits { get; init; }
}

public sealed class ModrinthSearchHit
{
    [JsonPropertyName("project_id")]
    public string ProjectId { get; init; } = "";

    [JsonPropertyName("slug")]
    public string Slug { get; init; } = "";

    [JsonPropertyName("title")]
    public string Title { get; init; } = "";

    [JsonPropertyName("description")]
    public string Description { get; init; } = "";

    [JsonPropertyName("author")]
    public string Author { get; init; } = "";

    [JsonPropertyName("downloads")]
    public long Downloads { get; init; }

    [JsonPropertyName("date_modified")]
    public DateTimeOffset DateModified { get; init; }

    [JsonPropertyName("icon_url")]
    public string? IconUrl { get; init; }

    [JsonIgnore]
    public string Initial => string.IsNullOrWhiteSpace(Title) ? "?" : Title[..1].ToUpperInvariant();

    [JsonIgnore]
    public string DownloadsText => Downloads switch
    {
        >= 1_000_000 => $"{Downloads / 1_000_000.0:0.#}M",
        >= 1_000 => $"{Downloads / 1_000.0:0.#}K",
        _ => Downloads.ToString(),
    };

    [JsonIgnore]
    public string UpdatedText => DateModified.LocalDateTime.ToString("MMM d, yyyy");
}

public sealed class ModrinthVersion
{
    [JsonPropertyName("id")]
    public string Id { get; init; } = "";

    [JsonPropertyName("project_id")]
    public string ProjectId { get; init; } = "";

    [JsonPropertyName("name")]
    public string Name { get; init; } = "";

    [JsonPropertyName("version_number")]
    public string VersionNumber { get; init; } = "";

    [JsonPropertyName("version_type")]
    public string VersionType { get; init; } = "";

    [JsonPropertyName("date_published")]
    public DateTimeOffset DatePublished { get; init; }

    [JsonPropertyName("game_versions")]
    public List<string> GameVersions { get; init; } = [];

    [JsonPropertyName("loaders")]
    public List<string> Loaders { get; init; } = [];

    [JsonPropertyName("files")]
    public List<ModrinthFile> Files { get; init; } = [];

    [JsonPropertyName("dependencies")]
    public List<ModrinthDependency> Dependencies { get; init; } = [];

    public ModrinthFile? PrimaryFile =>
        Files.FirstOrDefault(file => file.Primary) ?? Files.FirstOrDefault();
}

public sealed class ModrinthFile
{
    [JsonPropertyName("url")]
    public string Url { get; init; } = "";

    [JsonPropertyName("filename")]
    public string Filename { get; init; } = "";

    [JsonPropertyName("primary")]
    public bool Primary { get; init; }

    [JsonPropertyName("size")]
    public long Size { get; init; }

    [JsonPropertyName("hashes")]
    public ModrinthHashes Hashes { get; init; } = new();
}

public sealed class ModrinthHashes
{
    [JsonPropertyName("sha1")]
    public string Sha1 { get; init; } = "";

    [JsonPropertyName("sha512")]
    public string Sha512 { get; init; } = "";
}

public sealed class ModrinthDependency
{
    [JsonPropertyName("version_id")]
    public string? VersionId { get; init; }

    [JsonPropertyName("project_id")]
    public string? ProjectId { get; init; }

    [JsonPropertyName("dependency_type")]
    public string DependencyType { get; init; } = "";
}

public sealed class ModrinthCategory
{
    [JsonPropertyName("name")]
    public string Name { get; init; } = "";

    [JsonPropertyName("project_type")]
    public string ProjectType { get; init; } = "";

    [JsonPropertyName("header")]
    public string Header { get; init; } = "";
}

public sealed class ModrinthProject
{
    [JsonPropertyName("id")]
    public string Id { get; init; } = "";

    [JsonPropertyName("slug")]
    public string Slug { get; init; } = "";

    [JsonPropertyName("title")]
    public string Title { get; init; } = "";

    [JsonPropertyName("icon_url")]
    public string IconUrl { get; init; } = "";

    [JsonPropertyName("project_type")]
    public string ProjectType { get; init; } = "";
}