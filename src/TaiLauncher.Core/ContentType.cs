namespace TaiLauncher.Core;

public enum ContentType
{
    Mod,
    ResourcePack,
    Shader,
}

public static class ContentTypeExtensions
{
    public static string Folder(this ContentType type) => type switch
    {
        ContentType.ResourcePack => "resourcepacks",
        ContentType.Shader => "shaderpacks",
        _ => "mods",
    };

    public static string Label(this ContentType type) => type switch
    {
        ContentType.ResourcePack => "Resource packs",
        ContentType.Shader => "Shaders",
        _ => "Mods",
    };

    public static string EmptyText(this ContentType type) => type switch
    {
        ContentType.ResourcePack => "No resource packs yet. Drop .zip files here, or add them from disk.",
        ContentType.Shader => "No shaders yet. Drop .zip files here, or add them from disk.",
        _ => "No mods yet. Drop .jar files here, or add them from disk.",
    };

    public static bool Accepts(this ContentType type, string path) => type == ContentType.Mod
        ? path.EndsWith(".jar", StringComparison.OrdinalIgnoreCase)
        : path.EndsWith(".zip", StringComparison.OrdinalIgnoreCase);
    
    public static bool IsContent(this ContentType type, string path)
    {
        var name = Path.GetFileName(path);
        var baseName = name.EndsWith(".disabled", StringComparison.OrdinalIgnoreCase)
            ? name[..^".disabled".Length]
            : name;
        
        return type.Accepts(baseName);
    }

    public static string ProjectType(this ContentType type) => type switch
    {
        ContentType.ResourcePack => "resourcepack",
        ContentType.Shader => "shader",
        _ => "mod",
    };
}