namespace TaiLauncher.Core;

internal static class Atomic
{
    public static string CreateStaging(LauncherPaths paths)
    {
        var dir = Path.Combine(paths.Root, ".staging", Guid.NewGuid().ToString("n")[..8]);
        Directory.CreateDirectory(dir);
        return dir;
    }

    public static void CommitDirectory(string staging, string dest)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(dest)!);
        Directory.Move(staging, dest);

    }

    public static void ReplaceDirectory(string staging, string dest, string backup)
    {
        if (Directory.Exists(dest))
            Directory.Move(dest, backup);

        try
        {
            CommitDirectory(staging, dest);
        }

        catch
        {
            if (Directory.Exists(backup) && !Directory.Exists(dest))
                Directory.Move(backup, dest);
            throw;
        }
    }

    public static void DeleteDirectory(string path)
    {
        try
        {
            if (Directory.Exists(path))
                Directory.Delete(path, recursive: true);

        }
        catch (IOException)
        {}
        catch (UnauthorizedAccessException)
        {}
    }

    public static void DeleteFile(string path)
    {
        try
        {
            File.Delete(path);
        }
        catch (IOException)
        {
        }
        catch (UnauthorizedAccessException)
        {
        }
    }
}