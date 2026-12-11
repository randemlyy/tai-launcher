using TaiLauncher.Core;

var paths = new LauncherPaths();
var launcher = new GameLauncher(paths);
launcher.LogReceived += Console.WriteLine;
launcher.ProgressChanged += p => Console.WriteLine($"Progress: {p.FilesDone}/{p.FilesTotal} files, {p.BytesDone}/{p.BytesTotal} bytes");

switch (args.FirstOrDefault())
{
    case "versions":
        foreach (var version in await launcher.GetVersionsAsync())
            Console.WriteLine($"{version.Type, -10} ({version.Name})");
        break;

    case "launch":
    {
        var version = args.ElementAtOrDefault(1) ?? "1.21.4";
        var username = args.ElementAtOrDefault(2) ?? "Steve";
        Console.WriteLine($"Data: {paths.Root}");
        var gameDir = paths.InstanceGame("cli");
        using var session = await launcher.LaunchAsync(version, username, gameDir);
        session.Log += Console.WriteLine;
        var code = await session.WaitForExitAsync();
        Console.WriteLine($"Exit code: {code}");
        break;
    }

    case "modrinth":
        await Modrinth(args, paths);
        break;

    default:
        Console.WriteLine("Usage: TaiLauncher.Cli <command> [args]");
        Console.WriteLine("Commands:");
        Console.WriteLine("  versions");
        Console.WriteLine("  launch <version> <username>");
        Console.WriteLine("  modrinth search <query> [loader] [mc]");
        Console.WriteLine("  modrinth versions <project> [loader] [mc]");
        Console.WriteLine("  modrinth install <project> <instance> [loader] [mc]");
        Console.WriteLine("  modrinth updates <instance>");
        break;
}

static async Task Modrinth(string[] args, LauncherPaths paths)
{
    using var client = new ModrinthClient();

    switch (args.ElementAtOrDefault(1))
    {
        case "search":
        {
            var text = args.ElementAtOrDefault(2) ?? "";
            var loader = args.ElementAtOrDefault(3);
            var mc = args.ElementAtOrDefault(4);

            var page = await client.SearchAsync(new ModrinthSearchQuery
            {
                Text = text,
                Loader = loader,
                GameVersion = mc,
            });

            foreach (var hit in page.Hits)
                Console.WriteLine($"{hit.Title}  {hit.Downloads:N0}  {hit.Slug}");

            break;
        }

        case "versions":
        {
            var project = args.ElementAtOrDefault(2) ?? "";
            var loader = args.ElementAtOrDefault(3);
            var mc = args.ElementAtOrDefault(4);

            var versions = await client.GetVersionsAsync(project, loader, mc);

            foreach (var version in versions.OrderByDescending(item => item.DatePublished))
                Console.WriteLine($"{version.VersionNumber}  {string.Join(",", version.Loaders)}  {string.Join(",", version.GameVersions)}  {version.Id}");

            break;
        }

        case "install":
        {
            var project = args.ElementAtOrDefault(2) ?? "";
            var instance = args.ElementAtOrDefault(3) ?? "cli";
            var loader = args.ElementAtOrDefault(4);
            var mc = args.ElementAtOrDefault(5);

            var versions = await client.GetVersionsAsync(project, loader, mc);

            if (versions.Count == 0)
            {
                Console.WriteLine("no versions found");
                break;
            }

            var latest = versions
                .OrderByDescending(item => item.VersionType == "release")
                .ThenByDescending(item => item.DatePublished)
                .First();

            var plan = await client.ResolveAsync(latest, loader, mc);
            var dir = paths.InstanceMods(instance);

            foreach (var version in plan)
            {
                Console.WriteLine($"installing {version.Name}...");
                var path = await client.DownloadAsync(version, dir);
                Console.WriteLine($"  {Path.GetFileName(path)}");
            }

            break;
        }

        case "updates":
        {
            var instance = args.ElementAtOrDefault(2) ?? "cli";
            var dir = paths.InstanceMods(instance);
            var files = Directory.Exists(dir)
                ? Directory.GetFiles(dir).Where(IsJar).ToList()
                : new List<string>();
            var byHash = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

            foreach (var file in files)
                byHash[await ModrinthClient.Sha1Async(file)] = file;

            var updates = await client.CheckUpdatesAsync(byHash.Keys, null, null);

            foreach (var (hash, version) in updates)
                Console.WriteLine($"{Path.GetFileName(byHash[hash])} -> {version.VersionNumber}");

            break;
        }

        default:
            Console.WriteLine("Usage: TaiLauncher.Cli modrinth <search|versions|install|updates> ...");
            break;
    }
}

static bool IsJar(string file) =>
    file.EndsWith(".jar", StringComparison.OrdinalIgnoreCase)
    || file.EndsWith(".jar.disabled", StringComparison.OrdinalIgnoreCase);