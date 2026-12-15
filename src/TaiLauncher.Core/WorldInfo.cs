namespace TaiLauncher.Core;

public sealed record WorldInfo(string FolderPath, string FolderName, string Name, DateTimeOffset? LastPlayed, long SizeBytes, string? IconPath)
{
    public string SizeText => SizeBytes switch
    {
        >= 1_000_000_000 => $"{SizeBytes / 1_000_000_000.0:0.##} GB",
        >= 1_000_000 => $"{SizeBytes / 1_000_000:0.#} MB",
        >= 1_000 => $"{SizeBytes / 1_000.0:0.#} KB",
        _ => $"{SizeBytes} B",
    };

    public string LastPlayedText => LastPlayed is { } played ? played.LocalDateTime.ToString("MMM d, yyyy · h:mm tt") : "Never played";

    public string DetailText => $"{SizeText} · {LastPlayedText}";

    public string Initial => string.IsNullOrWhiteSpace(Name) ? "?" : Name[..1].ToUpperInvariant();
}