namespace TaiLauncher.Core;

public sealed class LauncherPaths
{
    public string Root { get; }
    public string Shared => Path.Combine(Root, "shared");
    public string Instances => Path.Combine(Root, "instances");
    public string Runtime => Path.Combine(Root, "runtime");
    public string SettingsFile => Path.Combine(Root, "settings.json");
    public string Logs => Path.Combine(Root, "logs");

    public LauncherPaths(string? root = null)
    {
        Root = root ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "TaiLauncher");

        foreach (var path in new[] { Shared, Instances, Runtime, Logs })
        {
            if (!Directory.Exists(path))
            {
                Directory.CreateDirectory(path);
            }
        }
    }

    public string InstanceDir(string id) => Path.Combine(Instances, id);
    public string InstanceGame(string id) => Path.Combine(InstanceDir(id), "game");

}