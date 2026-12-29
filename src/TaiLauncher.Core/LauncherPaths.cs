namespace TaiLauncher.Core;

public sealed class LauncherPaths
{
    public string Root { get; }
    public string Shared => Path.Combine(Root, "shared");
    public string Instances => Path.Combine(Root, "instances");
    public string Runtime => Path.Combine(Root, "runtime");
    public string SettingsFile => Path.Combine(Root, "settings.json");
    public string Logs => Path.Combine(Root, "logs");

    public string ModrinthCache => Path.Combine(Root, "modrinth-cache.json");
    public string VersionCache => Path.Combine(Root, "versions.json");
    public LauncherPaths(string? root = null)
    {
        Root = root ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "TaiLauncher");

        foreach (var path in new[] { Shared, Instances, Runtime, Logs })
            Directory.CreateDirectory(path);
    }

    public string InstanceDir(string id) => Path.Combine(Instances, id);
    public string InstanceGame(string id) => Path.Combine(InstanceDir(id), "game");

    public string InstanceContent(string id, ContentType type) =>
        Path.Combine(InstanceGame(id), type.Folder());

    public string InstanceMods(string id) => InstanceContent(id, ContentType.Mod);

    public string InstanceSaves(string id) => Path.Combine(InstanceGame(id), "saves");

    public string InstanceBackups(string id) => Path.Combine(Root, "backups", id);

    public string InstanceServers(string id) => Path.Combine(InstanceDir(id), "servers.json");

    public string InstanceScreenshots(string id) => Path.Combine(InstanceGame(id), "screenshots");

    public string InstanceModpack(string id) => Path.Combine(InstanceDir(id), "modpack.json");

    public string InstanceRestorePoint(string id) => Path.Combine(InstanceDir(id), "restore-point.json");

    public string InstanceLockFile(string id) => Path.Combine(InstanceDir(id), "launch.lock");
}
