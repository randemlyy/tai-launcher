using System.Diagnostics;
using System.Text;

namespace TaiLauncher.Core;

public sealed class InstanceLock : IDisposable
{
    private readonly string _path;
    private readonly FileStream _stream;
    private int _pid;
    private long _start;
    private bool _game;

    private InstanceLock(string path, FileStream stream, int pid, long start)
    {
        _path = path;
        _stream = stream;
        _pid = pid;
        _start = start;
    }

    public static InstanceLock? TryAcquire(string path)
    {
        FileStream? stream = null;

        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            stream = new FileStream(path, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);

            if (TryRead(stream, out var pid, out var start) && IsRunning(pid, start))
            {
                stream.Dispose();
                return null;
            }

            var instanceLock = new InstanceLock(path, stream, Environment.ProcessId, StartTicks(Environment.ProcessId));
            instanceLock.Write();
            return instanceLock;
        }
        catch (IOException)
        {
            stream?.Dispose();
            return null;
        }
        catch (UnauthorizedAccessException)
        {
            stream?.Dispose();
            return null;
        }
    }

    public void Track(int pid)
    {
        _game = true;
        _pid = pid;
        _start = StartTicks(pid);
        Write();
    }

    private void Write()
    {
        try
        {
            var bytes = Encoding.UTF8.GetBytes($"{_pid}|{_start}");
            _stream.Position = 0;
            _stream.SetLength(bytes.Length);
            _stream.Write(bytes);
            _stream.Flush();
        }
        catch (IOException)
        {}
        catch (UnauthorizedAccessException)
        {}
    }

    private static bool TryRead(FileStream stream, out int pid, out long start)
    {
        pid = 0;
        start = 0;

        try
        {
            stream.Position = 0;
            var buffer = new byte[64];
            var read = stream.Read(buffer);
            var parts = Encoding.UTF8.GetString(buffer, 0, read).Split("|");
            return parts.Length == 2 && int.TryParse(parts[0], out pid) && long.TryParse(parts[1], out start);
        }
        catch (IOException)
        {
            return false;
        }

    }

    private static long StartTicks(int pid)
    {
        try
        {
            using var process = Process.GetProcessById(pid);
            return process.StartTime.ToUniversalTime().Ticks;
        }
        catch
        {
            return 0;
        }

    }

    private static bool IsRunning(int pid, long start)
    {
        if (pid <= 0 || start == 0)
            return false;

        try
        {
            using var process = Process.GetProcessById(pid);
            return !process.HasExited && process.StartTime.ToUniversalTime().Ticks == start;
        }
        catch
        {
            return false;
        }
    }

    public void Dispose()
    {
        _stream.Dispose();

        if (_game && IsRunning(_pid, _start))
            return;

        try
        {
            File.Delete(_path);
        }
        catch (IOException)
        {}
        catch (UnauthorizedAccessException)
        {}
    }

}