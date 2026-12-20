using System.Text.Json.Serialization;

namespace TaiLauncher.Core;

public sealed record ServerInfo
{
    public string Id { get; init; } = Guid.NewGuid().ToString("n")[..8];
    public string Name { get; init; } = "";
    public string Host { get; init; } = "";
    public int Port { get; init; } = 25565;

    [JsonIgnore]
    public string Address => Port == 25565
        ? Host
        : Host.Contains(':') ? $"[{Host}]:{Port}" : $"{Host}:{Port}";

    [JsonIgnore]
    public string Initial => string.IsNullOrWhiteSpace(Name) ? "?" : Name[..1].ToUpperInvariant();
}