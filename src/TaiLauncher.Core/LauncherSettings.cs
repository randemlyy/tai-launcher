namespace TaiLauncher.Core;

public sealed class LauncherSettings
{
    public string? Username { get; set; }
    public List<string>? Accounts { get; set; }
    public string? DefaultJvmArgs { get; set; }
    public string? DefaultGameArgs { get; set; }
    public string? DefaultEnvVars { get; set; }
}