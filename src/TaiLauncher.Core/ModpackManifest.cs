using System.Text.Json.Serialization;

namespace TaiLauncher.Core;

public sealed class ModpackIndex
{
    [JsonPropertyName("formatVersion")]
    public int FormatVersion { get; set; } = 1;

    [JsonPropertyName("game")]
    public string Game { get; set; } = "minecraft";

    [JsonPropertyName("versionId")]
    public string? VersionId { get; set; }

    [JsonPropertyName("name")]
    public string? Name { get; set; }

    [JsonPropertyName("summary")]
    public string? Summary { get; set; }

    [JsonPropertyName("files")]
    public List<ModpackFile> Files { get; set; } = [];

    [JsonPropertyName("dependencies")]
    public Dictionary<string, string> Dependencies { get; set; } = [];
}

public sealed class ModpackFile
{
    [JsonPropertyName("path")]
    public string Path { get; set; } = "";

    [JsonPropertyName("hashes")]
    public Dictionary<string, string> Hashes { get; set; } = [];

    [JsonPropertyName("env")]
    public Dictionary<string, string>? Env { get; set; }

    [JsonPropertyName("downloads")]
    public List<string> Downloads { get; set; } = [];

    [JsonPropertyName("fileSize")]
    public long FileSize { get; set; }

    [JsonIgnore]
    public bool IsClientUnsupported => Env?.GetValueOrDefault("client") == "unsupported";
}

public sealed class ModpackManifest
{
    public string? ProjectId { get; set; }
    public string? VersionId { get; set; }
    public string? Name { get; set; }
    public Dictionary<string, string> Dependencies { get; set; } = [];
    public List<ModpackFile> Files { get; set; } = [];
}