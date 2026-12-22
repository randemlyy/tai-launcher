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

    public Instance Clone(Instance source, bool includeFiles, IProgress<FileProgress>? progress = null, CancellationToken cancellationToken = default)
    {
        var copy = new Instance
        {
            Name = source.Name + " copy",
            Version = source.Version,
            Loader = source.Loader,
            LoaderVersion = source.LoaderVersion,
            RamMb = source.RamMb,
            JavaPath = source.JavaPath,
            JvmArgs = source.JvmArgs,
            GameArgs = source.GameArgs,
            EnvVars = source.EnvVars,
        };

        if (!string.IsNullOrWhiteSpace(source.IconPath) && File.Exists(source.IconPath))
        {
            var destDir = _paths.InstanceDir(copy.Id);
            Directory.CreateDirectory(destDir);
            var iconDest = Path.Combine(destDir, "icon" + Path.GetExtension(source.IconPath).ToLowerInvariant());
            File.Copy(source.IconPath, iconDest, overwrite: true);
            copy.IconPath = iconDest;
        }

        Save(copy);

        var from = _paths.InstanceGame(source.Id);
        if (!includeFiles || !Directory.Exists(from))
            return copy;

        try
        {
            var files = Directory.GetFiles(from, "*", System.IO.SearchOption.AllDirectories);
            var total = files.Sum(file => new FileInfo(file).Length);
            var done = 0L;

            foreach (var file in files)
            {
                cancellationToken.ThrowIfCancellationRequested();

                var target = Path.Combine(_paths.InstanceGame(copy.Id), Path.GetRelativePath(from, file));
                Directory.CreateDirectory(Path.GetDirectoryName(target)!);
                File.Copy(file, target, overwrite: true);

                done += new FileInfo(file).Length;
                progress?.Report(new FileProgress(done, total));
            }
        }
        catch
        {
            Directory.Delete(_paths.InstanceDir(copy.Id), recursive: true);
            throw;
        }

        return copy;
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