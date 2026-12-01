namespace TaiLauncher.Core;

public static class JavaProbe
{
    public static string? Find()
    {
        var home = Environment.GetEnvironmentVariable("JAVA_HOME");
        if (!string.IsNullOrEmpty(home))
        {
            var exe = Path.Combine(home, "bin", "java.exe");
            if (File.Exists(exe))
            {
                return exe;
            }
        }

        foreach (var root in new[]
        {
            @"C:\Program Files\Eclipse Adoptium",
            @"C:\Program Files\Java",
            @"C:\Program Files\Microsoft",
        })
        {
            if (!Directory.Exists(root)) continue;
            foreach (var dir in Directory.GetDirectories(root))
            {
                var exe = Path.Combine(dir, "bin", "java.exe");
                if (File.Exists(exe))
                {
                    return exe;
                }
            }
        }

        return null;
    }
}