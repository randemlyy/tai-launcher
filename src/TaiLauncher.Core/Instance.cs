namespace TaiLauncher.Core;

public sealed class Instance
{
    public string Id { get; set; } = Guid.NewGuid().ToString("n")[..8];
    public string Name { get; set; } = "New Instance";

    public string Version { get; set; } = "1.21.4";

    public int RamMb { get; set; } = 4096;

    public string? JavaPath { get; set; } 
}