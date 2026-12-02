using System.Diagnostics;
using CmlLib.Core;
using CmlLib.Core.Auth;
using CmlLib.Core.ProcessBuilder;

namespace TaiLauncher.Core;

public sealed class GameLauncher
{
    private readonly MinecraftLauncher _launcher;
    private Process? _process;

    private int _filesDone;
    private int _filesTotal;
    private long _bytesDone;
    private long _bytesTotal;

    public GameLauncher(LauncherPaths paths, string? javaPath = null)
    {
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

    public string? JavaPath { get; }

    public event Action<string>? LogReceived;
    public event Action<DownloadProgress>? ProgressChanged;

    public async Task<IEnumerable<(string Name, string Type)>> GetVersionsAsync()
    {
        var versions = await _launcher.GetAllVersionsAsync();
        return versions.Select(v => (v.Name, v.Type ?? "unknown"));
    }

    public async Task<int> LaunchAsync(
        string version,
        string username,
        int ramMb = 4096,
        CancellationToken cancellationToken = default)
    {
        var option = new MLaunchOption
        {
            Session = MSession.CreateOfflineSession(username),
            MaximumRamMb = ramMb,
            ScreenWidth = 1280,
            ScreenHeight = 720,
            GameLauncherName = "TaiLauncher",
            GameLauncherVersion = "0.1.0",
        };

        if (JavaPath is not null)
            option.JavaPath = JavaPath;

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