using TaiLauncher.Core;

var paths = new LauncherPaths();
var javaPath = JavaProbe.Find();
var launcher = new GameLauncher(paths, javaPath);
launcher.LogReceived += Console.WriteLine;
launcher.ProgressChanged += p => Console.WriteLine($"Progress: {p.FilesDone}/{p.FilesTotal} files, {p.BytesDone}/{p.BytesTotal} bytes");

switch (args.FirstOrDefault())
{
    case "versions":
        foreach (var v in await launcher.GetVersionsAsync())
        {
            Console.WriteLine($"{v.Type, -10} ({v.Name})");
        }
        break;

    case "launch":
    {
        var version = args.ElementAtOrDefault(1) ?? "1.21.4";
        var username = args.ElementAtOrDefault(2) ?? "Steve";
        Console.WriteLine($"Data: {paths.Root}");
        Console.WriteLine($"Java: {javaPath ?? "auto-detect"}");
        var gameDir = paths.InstanceGame("cli");
        using var session = await launcher.LaunchAsync(version, username, gameDir);
        session.Log += Console.WriteLine;
        var code = await session.WaitForExitAsync();
        Console.WriteLine($"Exit code: {code}");
        break;
    }
    
    default:
        Console.WriteLine("Usage: TaiLauncher.Cli <command> [args]");
        Console.WriteLine("Commands:");
        Console.WriteLine("  versions");
        Console.WriteLine("  launch <version> <username>");
        break;
}
