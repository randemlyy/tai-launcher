namespace TaiLauncher.Core;

public sealed class LauncherSettings
{
    public string? Username { get; set; }
    public List<string>? Accounts { get; set; }
    public string? DefaultJvmArgs { get; set; }
    public string? DefaultGameArgs { get; set; }
    public string? DefaultEnvVars { get; set; }
    public string? DefaultInstanceVersion { get; set; }
    public string? DefaultInstanceLoader { get; set; }
    public int? DefaultInstanceRamMb { get; set; }
    public string? SelectedInstanceId { get; set; }
    public string? InstanceSort { get; set; }
    public bool IncludePrereleaseVersions { get; set; }
}
