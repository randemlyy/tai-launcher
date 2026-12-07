namespace TaiLauncher.Core;

public sealed record ContentFile(string FilePath, string Name, bool IsEnabled)
{
    public string State => IsEnabled ? "On" : "Off";
}