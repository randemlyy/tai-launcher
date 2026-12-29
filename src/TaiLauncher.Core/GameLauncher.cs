using CmlLib.Core;
using CmlLib.Core.Auth;
using CmlLib.Core.ModLoaders.FabricMC;
using CmlLib.Core.ModLoaders.QuiltMC;
using CmlLib.Core.ProcessBuilder;
using CmlLib.Core.Installer.Forge;
using CmlLib.Core.Installer.Forge.Versions;
using CmlLib.Core.Installer.NeoForge;
using CmlLib.Core.Installers;
using System.Diagnostics;
using System.Text.RegularExpressions;

namespace TaiLauncher.Core;

public sealed class GameLauncher
{
    private static readonly HttpClient Http = new();
    private readonly LauncherPaths _paths;
    private readonly MinecraftLauncher _launcher;

    private int _filesDone;
    private int _filesTotal;
    private long _bytesDone;
    private long _bytesTotal;

    public GameLauncher(LauncherPaths paths)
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
            _bytesDone = e.TotalBytes > 0 ? Math.Min(e.ProgressedBytes, e.TotalBytes) : e.ProgressedBytes;
            _bytesTotal = e.TotalBytes;
            ProgressChanged?.Invoke(new DownloadProgress(_filesDone, _filesTotal, _bytesDone, _bytesTotal));
        };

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

	public static string? ResolveJava(string? path)
	{
		if (string.IsNullOrWhiteSpace(path))
			return null;
		
		path = path.Trim();

		if (Directory.Exists(path))
			path = Path.Combine(path, "bin", OperatingSystem.IsWindows() ? "java.exe" : "java");
		
		return File.Exists(path) ? path : null;
	}

    public static int? RequiredJavaMajor(string minecraftVersion)
    {
        var yearRelease = Regex.Match(minecraftVersion, @"^(?<year>2\d)\.(?<drop>\d+)");
        if (yearRelease.Success
            && int.TryParse(yearRelease.Groups["year"].Value, out var year)
            && year >= 26)
        {
            return 25;
        }

        var match = Regex.Match(minecraftVersion, @"^1\.(?<minor>\d+)(?:\.(?<patch>\d+))?");
        if (!match.Success || !int.TryParse(match.Groups["minor"].Value, out var minor))
            return null;

        var patch = int.TryParse(match.Groups["patch"].Value, out var parsedPatch) ? parsedPatch : 0;
        return minor switch
        {
            >= 21 => 21,
            20 when patch >= 5 => 21,
            >= 18 => 17,
            17 => 16,
            _ => 8,
        };
    }

    public static string? GetPreflightIssue(Instance instance)
    {
        if (string.IsNullOrWhiteSpace(instance.Version))
            return "Choose a Minecraft version in instance settings.";

        if (instance.Loader is not ("Vanilla" or "Fabric" or "Quilt" or "Forge" or "NeoForge"))
            return "Choose a supported loader in instance settings.";

        if (instance.Loader == "NeoForge" && !AtLeast(instance.Version, 1, 20, 2))
            return "NeoForge requires Minecraft 1.20.2 or newer. Choose Forge or a newer Minecraft version.";

        return null;
    }

    public static async Task<int?> ReadJavaMajorAsync(string javaPath, CancellationToken ct = default)
    {
        var resolvedPath = ResolveJava(javaPath);
        if (resolvedPath is null)
            return null;

        using var process = new Process
        {
            StartInfo = new ProcessStartInfo
            {
                FileName = resolvedPath,
                UseShellExecute = false,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                CreateNoWindow = true,
            },
        };
        process.StartInfo.ArgumentList.Add("-version");

        if (!process.Start())
            return null;

        var stdout = process.StandardOutput.ReadToEndAsync(ct);
        var stderr = process.StandardError.ReadToEndAsync(ct);
        await process.WaitForExitAsync(ct);
        var output = (await stdout) + (await stderr);

        var match = Regex.Match(output, "version\\s+\"(?<version>[^\"]+)\"", RegexOptions.IgnoreCase);
        if (!match.Success)
            return null;

        var version = match.Groups["version"].Value;
        var parts = version.Split('.');
        var majorPart = parts.Length > 1 && parts[0] == "1" ? parts[1] : parts[0];
        return int.TryParse(majorPart, out var major) ? major : null;
    }

	private ForgeInstallOptions ForgeOptions(CancellationToken ct) => new()
	{
		CancellationToken = ct,
		FileProgress = new Progress<InstallerProgressChangedEventArgs>(e =>
		{
			ProgressChanged?.Invoke(new DownloadProgress(e.ProgressedTasks, e.TotalTasks, _bytesDone, _bytesTotal));
		}),
		ByteProgress = new Progress<ByteProgress>(e =>
		{
			var done = e.TotalBytes > 0 ? Math.Min(e.ProgressedBytes, e.TotalBytes) : e.ProgressedBytes;
			ProgressChanged?.Invoke(new DownloadProgress(_filesDone, _filesTotal, done, e.TotalBytes));
		}),
		InstallerOutput = new Progress<string>(line => LogReceived?.Invoke(line)),
	};

	private static bool AtLeast(string version, int major, int minor, int patch)
	{
		var p = version.Split('.');

		if (p.Length < 2 || !int.TryParse(p[0], out var a) || !int.TryParse(p[1], out var b))
			return false;

		var c = p.Length > 2 && int.TryParse(p[2], out var n) ? n : 0;

		return a > major || (a == major && (b > minor || (b == minor && c >= patch)));
	}
	
    public event Action<string>? LogReceived;
    public event Action<DownloadProgress>? ProgressChanged;

    public async Task<IReadOnlyList<(string Name, string Type)>> GetVersionsAsync(CancellationToken ct = default)
    {
        var versions = (await _launcher.GetAllVersionsAsync(ct))
            .OrderByDescending(version => version.ReleaseTime)
            .Select(v => (Name: v.Name, Type: v.Type ?? "unknown"))
            .ToList();

        var releases = versions
            .Where(version => version.Type == "release")
            .Select(version => version.Name)
            .ToList();

        if (releases.Count > 0)
        {
            try
            {
                JsonFile.Write(_paths.VersionCache, releases);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {}
        }

        return versions;
    }

    public IReadOnlyList<string> GetCachedReleaseVersions()
    {
        try
        {
            return JsonFile.TryRead<List<string>>(_paths.VersionCache)?.Where(v => !string.IsNullOrWhiteSpace(v)).ToList() ?? [];

        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return [];
        }
    }

    public async Task<IReadOnlyList<string>> GetReleaseVersionsAsync(CancellationToken ct = default)
    {
        var versions = await GetVersionsAsync(ct);
        return versions.Where(version => version.Type == "release").Select(version => version.Name).ToList();
    }

    public async Task<string> PrepareAsync(Instance instance, CancellationToken cancellationToken = default)
    {
        _filesDone = 0;
        _filesTotal = 0;
        _bytesDone = 0;
        _bytesTotal = 0;

        switch (instance.Loader)
        {
            case "Fabric":
            {
                var pin = instance.LoaderVersion?.Trim();
                var installer = new FabricInstaller(Http);
                LogReceived?.Invoke(string.IsNullOrEmpty(pin)
                    ? $"Installing Fabric for {instance.Version}..."
                    : $"Installing Fabric {pin} for {instance.Version}...");
                var versionName = string.IsNullOrEmpty(pin)
                    ? await installer.Install(instance.Version, _launcher.MinecraftPath)
                    : await installer.Install(instance.Version, pin, _launcher.MinecraftPath);
                LogReceived?.Invoke($"Fabric ready: {versionName}");
                return versionName;
            }

            case "Quilt":
            {
                var pin = instance.LoaderVersion?.Trim();
                var installer = new QuiltInstaller(Http);
                LogReceived?.Invoke(string.IsNullOrEmpty(pin)
                    ? $"Installing Quilt for {instance.Version}..."
                    : $"Installing Quilt {pin} for {instance.Version}...");
                var versionName = string.IsNullOrEmpty(pin)
                    ? await installer.Install(instance.Version, _launcher.MinecraftPath)
                    : await installer.Install(instance.Version, pin, _launcher.MinecraftPath);
                LogReceived?.Invoke($"Quilt ready: {versionName}");
                return versionName;
            }

			case "Forge":
				return await InstallForge(instance, cancellationToken);
			
			case "NeoForge" when AtLeast(instance.Version, 1, 20, 2):
				return await InstallNeoForge(instance, cancellationToken);
			
			case "NeoForge":
				throw new InvalidOperationException("NeoForge requires Minecraft 1.20.2 or newer. Use Forge or choose a newer version.");

            default:
                return instance.Version;
        }
    }

	private async Task<string> InstallForge(Instance instance, CancellationToken ct)
	{
		LogReceived?.Invoke(string.IsNullOrWhiteSpace(instance.LoaderVersion) ? $"Installing Forge for {instance.Version}..." : $"Installing Forge {instance.LoaderVersion} for {instance.Version}");
        
        var builds = (await new ForgeVersionLoader(Http).GetForgeVersions(instance.Version)).ToList();
		ForgeVersion? build;

        if (string.IsNullOrWhiteSpace(instance.LoaderVersion))
        {
            build = builds.FirstOrDefault(b => b.IsRecommendedVersion)
                ?? builds.FirstOrDefault(b => b.IsLatestVersion)
                ?? builds.FirstOrDefault();
        }
        else
        {
            build = builds.FirstOrDefault(b =>
                string.Equals(b.ForgeVersionName, instance.LoaderVersion, StringComparison.OrdinalIgnoreCase)
                || string.Equals(b.ForgeVersionName, $"{instance.Version}-{instance.LoaderVersion}", StringComparison.OrdinalIgnoreCase));
        }

        if (build is null)
        {
            throw new InvalidOperationException(string.IsNullOrWhiteSpace(instance.LoaderVersion)
                ? $"No Forge build found for Minecraft {instance.Version}"
                : $"Forge {instance.LoaderVersion} is not available for Minecraft {instance.Version}. Edit the instance and pick another version");

        }


        var installer = new ForgeInstallerVersionMapper().CreateInstaller(build);

		await _launcher.InstallAsync(instance.Version, cancellationToken: ct);

		var options = ForgeOptions(ct);
		options.JavaPath = ResolveJava(instance.JavaPath);

		if (options.JavaPath is null)
		{
			var version = await _launcher.GetVersionAsync(instance.Version, ct);
			options.JavaPath = _launcher.GetJavaPath(version) ?? _launcher.GetDefaultJavaPath() ?? throw new InvalidOperationException("Forge requires a Java runtime. Set a Java path in instance settings.");
		}

		await installer.Install(_launcher.MinecraftPath, _launcher.GameInstaller, options);
		await _launcher.GetAllVersionsAsync(ct);

		LogReceived?.Invoke($"Forge ready: {installer.VersionName}");
		return installer.VersionName;
	}

	private async Task<string> InstallNeoForge(Instance instance, CancellationToken ct)
	{
		LogReceived?.Invoke(string.IsNullOrWhiteSpace(instance.LoaderVersion)
			? $"Installing NeoForge for {instance.Version}..."
			: $"Installing NeoForge {instance.LoaderVersion} for {instance.Version}...");

		var options = ForgeOptions(ct);
		options.JavaPath = ResolveJava(instance.JavaPath);

		var installer = new NeoForgeInstaller(_launcher);
		var version = string.IsNullOrWhiteSpace(instance.LoaderVersion)
			? await installer.Install(instance.Version, options)
			: await installer.Install(instance.Version, instance.LoaderVersion, options);

		LogReceived?.Invoke($"NeoForge ready: {version}");
		return version;
	}

    public async Task<LaunchSession> LaunchAsync(
        string version,
        string username,
        string gameDir,
        int ramMb = 4096,
        string? javaPath = null,
        string? jvmArgs = null,
        string? gameArgs = null,
        string? envVars = null,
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
            GameLauncherVersion = "1.0.0",
        };

        if (!string.IsNullOrWhiteSpace(jvmArgs))
        {
            option.ExtraJvmArguments = option.ExtraJvmArguments.Concat([MArgument.FromCommandLine(jvmArgs)]).ToArray();

            LogReceived?.Invoke($"JVM args: {jvmArgs}");
        }

        if (!string.IsNullOrWhiteSpace(gameArgs))
        {
            option.ExtraGameArguments = (option.ExtraGameArguments ?? Array.Empty<MArgument>())
                .Concat([MArgument.FromCommandLine(gameArgs)])
                .ToArray();

            LogReceived?.Invoke($"Game args: {gameArgs}");
        }

		var java = ResolveJava(javaPath);

		if (java is not null)
			option.JavaPath = java;
		

		var process = await _launcher.InstallAndBuildProcessAsync(version, option, cancellationToken);
		LogReceived?.Invoke($"Java: {option.JavaPath ?? "bundled/default"}");

        try
        {
            process.StartInfo.UseShellExecute = false;
            process.StartInfo.RedirectStandardOutput = true;
            process.StartInfo.RedirectStandardError = true;
            process.EnableRaisingEvents = true;

            var env = ParseEnv(envVars);

            foreach (var pair in env)
                process.StartInfo.Environment[pair.Key] = pair.Value;

            if (env.Count > 0)
                LogReceived?.Invoke($"Env vars: {string.Join(", ", env.Keys)}");

            var session = new LaunchSession(process, version);

            process.OutputDataReceived += (_, e) =>
            {
                if (e.Data is not null) session.Write(e.Data);
            };

            process.ErrorDataReceived += (_, e) =>
            {
                if (e.Data is not null) session.Write(e.Data);
            };

            process.Start();
            process.BeginOutputReadLine();
            process.BeginErrorReadLine();

            LogReceived?.Invoke($"Started Minecraft {version} as {username}");
            return session;
        }
        catch
        {
            process.Dispose();
            throw;
        }
    }

    private static Dictionary<string, string> ParseEnv(string? raw)
    {
        var env = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        if (string.IsNullOrWhiteSpace(raw))
            return env;

        foreach (var line in raw.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            var index = line.IndexOf('=');

            if (index > 0)
                env[line[..index].Trim()] = line[(index+1)..].Trim();
        }

        return env;
    }
}
