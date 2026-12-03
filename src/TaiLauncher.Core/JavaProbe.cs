namespace TaiLauncher.Core;

public static class JavaProbe
{
    private static readonly string[] Roots =
    [
        @"C:\Program Files\Eclipse Adoptium",
        @"C:\Program Files\Java",
        @"C:\Program Files\Microsoft",
    ];

    public static string? Find()
    {
        var home = Environment.GetEnvironmentVariable("JAVA_HOME");

        if (!string.IsNullOrEmpty(home) && File.Exists(Path.Combine(home, "bin", "java.exe")))
            return Path.Combine(home, "bin", "java.exe");

        foreach (var root in Roots)
        {
            if (!Directory.Exists(root)) continue;

            foreach (var dir in Directory.GetDirectories(root))
            {
                var exe = Path.Combine(dir, "bin", "java.exe");
                if (File.Exists(exe)) return exe;
            }
        }

        return null;
    }
}