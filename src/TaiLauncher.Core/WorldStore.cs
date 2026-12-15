using System.Buffers.Binary;
using System.IO.Compression;
using System.Text;

namespace TaiLauncher.Core;

public sealed class WorldStore
{
    private readonly LauncherPaths _paths;

    public WorldStore(LauncherPaths paths) => _paths = paths;

    public IReadOnlyList<WorldInfo> List(string instanceId)
    {
        var savesDir = _paths.InstanceSaves(instanceId);
        if (!Directory.Exists(savesDir))
            return [];
        
        var worlds = new List<WorldInfo>();

        foreach (var dir in Directory.EnumerateDirectories(savesDir))
        {
            var levelDat = Path.Combine(dir, "level.dat");
            if (!File.Exists(levelDat))
                continue;
            
            var folderName = Path.GetFileName(dir);
            var (name, lastPlayed) = ReadLevelDat(levelDat);
            var iconPath = Path.Combine(dir, "icon.png");

            worlds.Add(new WorldInfo(
                FolderPath: dir,
                FolderName: folderName,
                Name: string.IsNullOrWhiteSpace(name) ? folderName : name,
                LastPlayed: lastPlayed,
                SizeBytes: GetFolderSize(dir),
                IconPath: File.Exists(iconPath) ? iconPath : null
            ));
        }

        return worlds.OrderByDescending(w => w.LastPlayed.HasValue).ThenByDescending(w => w.LastPlayed).ThenBy(w => w.Name, StringComparer.CurrentCultureIgnoreCase).ToList();    
    }

    private static long GetFolderSize(string dir)
    {
        try
        {
            long total = 0;
            foreach (var file in Directory.EnumerateFiles(dir, "*", SearchOption.AllDirectories))
                total += new FileInfo(file).Length;
            return total;
        }
        catch
        {
            return 0;
        }
    }

    private static (string? Name, DateTimeOffset? LastPlayed) ReadLevelDat(string path)
    {
        try
        {
            using var file = File.OpenRead(path);
            var b0 = file.ReadByte();
            var b1 = file.ReadByte();
            file.Position = 0;

            var isGzip = b0 == 0x1F && b1 == 0x8B;
            using Stream stream = isGzip ? new GZipStream(file, CompressionMode.Decompress) : file;

            if (stream.ReadByte() != 10)
                return (null, null);
            
            _ = ReadString(stream);

            while (true)
            {
                var tag = stream.ReadByte();
                if (tag <= 0)
                    break;
                
                var tagName = ReadString(stream);
                if (tag == 10 && tagName == "Data")
                    return ReadDataSection(stream);
                
                SkipValue(stream, (byte)tag);
            }
        }
        catch
        {
            
        }

        return (null, null);
    }

    private static (string? Name, DateTimeOffset? LastPlayed) ReadDataSection(Stream stream)
    {
        string? name = null;
        DateTimeOffset? lastPlayed = null;

        while (true)
        {
            var tag = stream.ReadByte();
            if (tag <= 0)
                break;
            
            var key = ReadString(stream);
            if (tag == 8 && key == "LevelName")
            {
                name = ReadString(stream);
            }
            else if (tag == 4 && key == "LastPlayed")
            {
                var ms = ReadInt64(stream);
                if (ms > 0)
                    lastPlayed = DateTimeOffset.FromUnixTimeMilliseconds(ms);
            }
            else
            {
                SkipValue(stream, (byte)tag);
            }
        }

        return (name, lastPlayed);
    }

    private static string ReadString(Stream stream)
    {
        Span<byte> lenBuf = stackalloc byte[2];
        stream.ReadExactly(lenBuf);
        var length = BinaryPrimitives.ReadUInt16BigEndian(lenBuf);
        if (length == 0)
            return "";
        
        var bytes = new byte[length];
        stream.ReadExactly(bytes);
        return Encoding.UTF8.GetString(bytes);
    }

    private static int ReadInt32(Stream stream)
    {
        Span<byte> buf = stackalloc byte[4];
        stream.ReadExactly(buf);
        return BinaryPrimitives.ReadInt32BigEndian(buf);
    }

    private static long ReadInt64(Stream stream)
    {
        Span<byte> buf = stackalloc byte[8];
        stream.ReadExactly(buf);
        return BinaryPrimitives.ReadInt64BigEndian(buf);
    }

    private static void SkipValue(Stream stream, byte tagType)
    {
        switch (tagType)
        {
            case 1: SkipBytes(stream, 1); break;
            case 2: SkipBytes(stream, 2); break;
            case 3:
            case 5: SkipBytes(stream, 4); break;
            case 4:
            case 6: SkipBytes(stream, 8); break;
            case 7: SkipBytes(stream, Math.Max(0, ReadInt32(stream))); break;
            case 8: SkipBytes(stream, BinaryPrimitives.ReadUInt16BigEndian(ReadLength2(stream))); break;
            case 9:
                var itemType = (byte)stream.ReadByte();
                var count = ReadInt32(stream);
                for (var i = 0; i < count; i++)
                    SkipValue(stream, itemType);
                break;
            case 10:
                while (true)
                {
                    var next = stream.ReadByte();
                    if (next <= 0)
                        break;
                    _ = ReadString(stream);
                    SkipValue(stream, (byte)next);
                }
                break;
            case 11: SkipBytes(stream, Math.Max(0L, ReadInt32(stream)) * 4L); break;
            case 12: SkipBytes(stream, Math.Max(0L, ReadInt32(stream)) * 8L); break;
        }
    }

    private static byte[] ReadLength2(Stream stream)
    {
        var buf = new byte[2];
        stream.ReadExactly(buf);
        return buf;
    }

    private static void SkipBytes(Stream stream, long count)
    {
        if (count <= 0)
            return;
        
        Span<byte> scratch = stackalloc byte[256];

        while(count > 0)
        {
            var chunk = (int)Math.Min(count, scratch.Length);
            stream.ReadExactly(scratch[..chunk]);
            count -= chunk;
        }
    }
}