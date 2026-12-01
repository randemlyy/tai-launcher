using CmlLib.Core;
using CmlLib.Core.Auth;
using CmlLib.Core.ProcessBuilder;

namespace TaiLauncher.Core;

public sealed class GameLauncher
{
    private readonly MinecraftLauncher _launcher;

    public GameLauncher(LauncherPaths paths, string? javaPath = null)
    {
        _launcher = new MinecraftLauncher(new MinecraftPath(paths.Shared));
        
        _launcher.FileProgressChanged += (_, e) =>
            Console.WriteLine($"[{e.EventType}] {e.ProgressedTasks}/{e.TotalTasks} {e.Name}");
        
        _launcher.ByteProgressChanged += (_, e) =>
            Console.WriteLine($"{e.ProgressedBytes:N0} / {e.TotalBytes:N0} bytes");

        JavaPath = javaPath;
    }

    public string? JavaPath { get; }

    public async Task<IEnumerable<(string Name, string Type)>> GetVersionsAsync()
    {
        var versions = await _launcher.GetAllVersionsAsync();
        return versions.Select(v => (v.Name, v.Type ?? "unknown"));
    }

    public async Task<int> LaunchAsync(string version, string username, int ramMb = 4096)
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

        if (JavaPath != null)
        {
            option.JavaPath = JavaPath;
        }

        var process = await _launcher.InstallAndBuildProcessAsync(version, option);

        process.StartInfo.UseShellExecute = false;
        process.StartInfo.RedirectStandardOutput = true;
        process.StartInfo.RedirectStandardError = true;
        process.EnableRaisingEvents = true;
        process.OutputDataReceived += (_, e) =>
        {
            if (e.Data != null)
            {
                Console.WriteLine(e.Data);
            }
        };
        process.ErrorDataReceived += (_, e) =>
        {
            if (e.Data != null)
            {
                Console.Error.WriteLine(e.Data);
            }
        };

        process.Start();
        process.BeginOutputReadLine();
        process.BeginErrorReadLine();
        await process.WaitForExitAsync();
        return process.ExitCode;
    }
}