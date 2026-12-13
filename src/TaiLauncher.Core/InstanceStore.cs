using System.Text.Json;
using Microsoft.VisualBasic.FileIO;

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

        var result = Directory.GetDirectories(_paths.Instances)
            .Select(dir => JsonFile.TryRead<Instance>(Path.Combine(dir, "instance.json")))
            .OfType<Instance>()
            .ToList();
        
        if (result.Count == 0)
        {
            var fresh = new Instance { Name = "Vanilla", Version = "1.21.4" };
            Save(fresh);
            result.Add(fresh);
        }

        foreach (var instance in result)
        {
            var ram = Math.Clamp(instance.RamMb, 512, 32768);

            if (ram != instance.RamMb)
            {
                instance.RamMb = ram;
                Save(instance);
            }
        }

        return result;
    }

    
    public void Save(Instance instance)
    {
        Directory.CreateDirectory(_paths.InstanceDir(instance.Id));
        JsonFile.Write(Path.Combine(_paths.InstanceDir(instance.Id), "instance.json"), instance);
    }

    public void Delete(Instance instance)
    {
        var dir = _paths.InstanceDir(instance.Id);
        if (!Directory.Exists(dir))
            return;

        try
        {
            FileSystem.DeleteDirectory(dir, UIOption.OnlyErrorDialogs, RecycleOption.SendToRecycleBin);
        }
        catch
        {
            Directory.Delete(dir, recursive: true);
        }
    }
}