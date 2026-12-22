using CommunityToolkit.Mvvm.ComponentModel;

namespace TaiLauncher.Core;

public partial class Instance : ObservableObject
{
    public string Id { get; set; } = Guid.NewGuid().ToString("n")[..8];

    [ObservableProperty]
    public partial string Name { get; set; } = "New instance";

    [ObservableProperty]
    public partial string Version { get; set; } = "1.21.4";

    [ObservableProperty]
    public partial string Loader { get; set; } = "Vanilla";

    [ObservableProperty]
    public partial string? LoaderVersion { get; set; }

    [ObservableProperty]
    public partial int RamMb { get; set; } = 4096;

    [ObservableProperty]
    public partial string? JavaPath { get; set; }

    [ObservableProperty]
    public partial string? JvmArgs { get; set; }

    [ObservableProperty]
    public partial string? IconPath { get; set; }

    [ObservableProperty]
    public partial string? GameArgs { get; set; }

    [ObservableProperty]
    public partial string? EnvVars { get; set; }

    [ObservableProperty]
    public partial DateTime? LastPlayed { get; set; }
}