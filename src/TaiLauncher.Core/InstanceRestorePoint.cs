namespace TaiLauncher.Core;

public sealed record InstanceRestorePoint(
    string Version,
    string Loader,
    string? LoaderVersion,
    DateTime CreatedAtUtc);
