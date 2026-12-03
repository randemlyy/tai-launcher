using System.Diagnostics;

namespace TaiLauncher.Core;

public sealed class LaunchSession : IDisposable
{
    private readonly Process _process;

    internal LaunchSession(Process process, string version)
    {
        _process = process;
        Version = version;
    }

    public string Version { get; }

    public event Action<string>? Log;

    public async Task<int> WaitForExitAsync()
    {
        await _process.WaitForExitAsync(CancellationToken.None);
        return _process.ExitCode;
    }

    public void Cancel()
    {
        try
        {
            if (!_process.HasExited)
                _process.Kill(entireProcessTree: true);
        }
        catch
        {
            // the game may have exited between the check and the kill
        }
    }

    public void Dispose() => _process.Dispose();

    internal void Write(string line) => Log?.Invoke(line);
}
