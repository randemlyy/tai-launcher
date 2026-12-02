using System.Text.Json;

namespace TaiLauncher.Core;

public sealed class InstanceStore
{
    private readonly LauncherPaths _paths;

    public InstanceStore(LauncherPaths paths)
    {
        _paths = paths;
    }

    public List<Instance> LoadAll()
    {
        Directory.CreateDirectory(_paths.Instances);
        var result = new List<Instance>();

        foreach (var dir in Directory.GetDirectories(_paths.Instances))
        {
            var file = Path.Combine(dir, "instance.json");
            if (!File.Exists(file)) continue;

            try
            {
                var instance = JsonSerializer.Deserialize<Instance>(File.ReadAllText(file));
                if (instance != null)
                {
                    result.Add(instance);
                }
            }

            catch (JsonException)
            {
                
            }
        }

        if (result.Count == 0)
        {
            var fresh = new Instance() { Name = "Vanilla", Version = "1.21.4" };
            Save(fresh);
            result.Add(fresh);
        }

        return result;
    }
    
    public void Save(Instance instance)
    {
        var dir = Path.Combine(_paths.Instances, instance.Id);
        Directory.CreateDirectory(dir);

        var json = JsonSerializer.Serialize(instance, new JsonSerializerOptions
        {
            WriteIndented = true,
        });

        File.WriteAllText(Path.Combine(dir, "instance.json"), json);
    }

    public void Delete(Instance instance)
    {
        var dir = Path.Combine(_paths.Instances, instance.Id);
        if (Directory.Exists(dir))
            Directory.Delete(dir, recursive: true);
    }
}