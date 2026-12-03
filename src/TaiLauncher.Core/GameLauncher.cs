using System.Diagnostics;
using CmlLib.Core;
using CmlLib.Core.Auth;
using CmlLib.Core.ProcessBuilder;
using CmlLib.Core.ModLoaders.FabricMC;
using CmlLib.Core.ModLoaders.QuiltMC;


namespace TaiLauncher.Core;

public sealed class GameLauncher
{
    private readonly LauncherPaths _paths;
    private static readonly HttpClient Http = new();
    private readonly MinecraftLauncher _launcher;
    private Process? _process;

    private int _filesDone;
    private int _filesTotal;
    private long _bytesDone;
    private long _bytesTotal;

    public GameLauncher(LauncherPaths paths, string? javaPath = null)
    {
        _paths = paths;
        _launcher = new MinecraftLauncher(new MinecraftPath(paths.Shared));

        _launcher.FileProgressChanged += (_, e) =>
        {
            _filesDone = e.ProgressedTasks;
            _filesTotal = e.TotalTasks;
            ProgressChanged?.Invoke(new DownloadProgress(_filesDone, _filesTotal, _bytesDone, _bytesTotal));
        };

        _launcher.ByteProgressChanged += (_, e) =>
        {
            _bytesDone = e.ProgressedBytes;
            _bytesTotal = e.TotalBytes;
            ProgressChanged?.Invoke(new DownloadProgress(_filesDone, _filesTotal, _bytesDone, _bytesTotal));
        };

        JavaPath = javaPath;
    }

    private MinecraftPath CreateGamePath(string gameDir)
    {
        Directory.CreateDirectory(gameDir);

        var path = new MinecraftPath(gameDir);

        path.Versions = Path.Combine(_paths.Shared, "versions");
        path.Library = Path.Combine(_paths.Shared, "libraries");
        path.Assets = Path.Combine(_paths.Shared, "assets");
        path.Runtime = Path.Combine(_paths.Shared, "runtime");
        path.Resource = Path.Combine(_paths.Shared, "resources");

        return path;
    }

    public string? JavaPath { get; }

    public event Action<string>? LogReceived;
    public event Action<DownloadProgress>? ProgressChanged;

    public async Task<IEnumerable<(string Name, string Type)>> GetVersionsAsync()
    {
        var versions = await _launcher.GetAllVersionsAsync();
        return versions.Select(v => (v.Name, v.Type ?? "unknown"));
    }

    public async Task<IReadOnlyList<string>> GetReleaseVersionsAsync(CancellationToken cancellationToken = default)
    {
        var versions = await _launcher.GetAllVersionsAsync(cancellationToken);

        return versions.Where(v => v.Type == "release").OrderByDescending(v => v.ReleaseTime).Select(v => v.Name).ToList();
    }

    public async Task<string> PrepareAsync(Instance instance, CancellationToken cancellationToken = default)
    {
        switch (instance.Loader)
        {
            case "Fabric":
                {
                    LogReceived?.Invoke($"Installing Fabric for {instance.Version}...");
                    var versionName = await new FabricInstaller(Http).Install(instance.Version, _launcher.MinecraftPath);
                    LogReceived?.Invoke($"Fabric ready: {versionName}");
                    return versionName;
                }
            
            case "Quilt":
                {
                    LogReceived?.Invoke($"Install Quilt for {instance.Version}...");
                    var versionName = await new QuiltInstaller(Http).Install(instance.Version, _launcher.MinecraftPath);
                    LogReceived?.Invoke($"Quilt ready: {versionName}");
                    return versionName;
                }
            
            default:
                return instance.Version;
            
        }
    }

    public async Task<int> LaunchAsync(
        string version,
        string username,
        string gameDir,
        int ramMb = 4096,
        string? javaPath = null,
        CancellationToken cancellationToken = default)
    {
        var option = new MLaunchOption
        {
            Path = CreateGamePath(gameDir),
            Session = MSession.CreateOfflineSession(username),
            MaximumRamMb = ramMb,
            ScreenWidth = 1280,
            ScreenHeight = 720,
            GameLauncherName = "TaiLauncher",
            GameLauncherVersion = "0.1.0",
        };

        var java = string.IsNullOrWhiteSpace(javaPath) ? JavaPath : javaPath;

        if (java is not null)
        {
            option.JavaPath = java;
            LogReceived?.Invoke($"Java: {java}");
        }

        var process = await _launcher.InstallAndBuildProcessAsync(version, option, cancellationToken);

        process.StartInfo.UseShellExecute = false;
        process.StartInfo.RedirectStandardOutput = true;
        process.StartInfo.RedirectStandardError = true;
        process.EnableRaisingEvents = true;

        process.OutputDataReceived += (_, e) =>
        {
            if (e.Data is not null) LogReceived?.Invoke(e.Data);
        };
        process.ErrorDataReceived += (_, e) =>
        {
            if (e.Data is not null) LogReceived?.Invoke(e.Data);
        };

        _process = process;
        process.Start();
        process.BeginOutputReadLine();
        process.BeginErrorReadLine();
        LogReceived?.Invoke($"Started Minecraft {version} as {username}");

        using var registration = cancellationToken.Register(KillRunningGame);

        await process.WaitForExitAsync(CancellationToken.None);

        _process = null;
        return process.ExitCode;
    }

    public void KillRunningGame()
    {
        try
        {
            if (_process is { HasExited: false })
                _process.Kill(entireProcessTree: true);
        }
        catch
        {
            // the game may have exited between the check and the kill
        }
    }
}