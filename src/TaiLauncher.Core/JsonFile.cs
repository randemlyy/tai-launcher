using System.Text.Json;

namespace TaiLauncher.Core;

internal static class JsonFile
{
    private static readonly JsonSerializerOptions Options = new() { WriteIndented = true };

    public static T? TryRead<T>(string path) where T : class
    {
        try
        {
            return File.Exists(path)
                ? JsonSerializer.Deserialize<T>(File.ReadAllText(path))
                : null;
        }

        catch (JsonException)
        {
            return null;
        }
    }

    public static void Write<T>(string path, T value)
    {
        var temp = path + "." + Guid.NewGuid().ToString("n")[..8] + ".tmp";

        try
        {
            File.WriteAllText(temp, JsonSerializer.Serialize(value, Options));
            File.Move(temp, path, overwrite: true);
        }
        catch
        {
            Atomic.DeleteFile(temp);
            throw;
        }
    }
}