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

    
    public void Save(Instance instance) => SaveIn(_paths.InstanceDir(instance.Id), instance);

    public InstanceRestorePoint? GetRestorePoint(string instanceId) =>
        JsonFile.TryRead<InstanceRestorePoint>(_paths.InstanceRestorePoint(instanceId));

    public void SaveRestorePoint(string instanceId, string version, string loader, string? loaderVersion) =>
        JsonFile.Write(_paths.InstanceRestorePoint(instanceId), new InstanceRestorePoint(
            version,
            loader,
            loaderVersion,
            DateTime.UtcNow));

    internal void SaveIn(string directory, Instance instance)
    {
        Directory.CreateDirectory(directory);
        JsonFile.Write(Path.Combine(directory, "instance.json"), instance);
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

        var staging = Atomic.CreateStaging(_paths);
        var finalDir = _paths.InstanceDir(copy.Id);

        try
        {
            if (!string.IsNullOrWhiteSpace(source.IconPath) && File.Exists(source.IconPath))
            {
                var iconName = "icon" + Path.GetExtension(source.IconPath).ToLowerInvariant();
                File.Copy(source.IconPath, Path.Combine(staging, iconName), overwrite: true);
                copy.IconPath = Path.Combine(finalDir, iconName);
            }

            SaveIn(staging, copy);

            var from = _paths.InstanceGame(source.Id);
            if (includeFiles && Directory.Exists(from))
            {
                var files = Directory.GetFiles(from, "*", System.IO.SearchOption.AllDirectories);
                var total = files.Sum(file => new FileInfo(file).Length);
                var done = 0L;
                var game = Path.Combine(staging, "game");

                foreach (var file in files)
                {
                    cancellationToken.ThrowIfCancellationRequested();

                    var target = Path.Combine(game, Path.GetRelativePath(from, file));
                    Directory.CreateDirectory(Path.GetDirectoryName(target)!);
                    File.Copy(file, target, overwrite: true);

                    done += new FileInfo(file).Length;
                    progress?.Report(new FileProgress(done, total));
                }
            }

            Atomic.CommitDirectory(staging, finalDir);
            return copy;
        }
        catch
        {
            Atomic.DeleteDirectory(staging);
            throw;
        }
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
