namespace TaiLauncher.Core;

public sealed record ModFile(string FilePath, string Name, bool IsEnabled)
{
    public string State => IsEnabled ? "On" : "Off";
}
