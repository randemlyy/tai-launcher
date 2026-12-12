namespace TaiLauncher.Core;

public sealed record DownloadProgress(int FilesDone, int FilesTotal, long BytesDone, long BytesTotal)
{
    public double Percent =>
        BytesTotal > 0 ? Math.Clamp(BytesDone * 100.0 / BytesTotal, 0.0, 100.0)
        : FilesTotal > 0 ? Math.Clamp(FilesDone * 100.0 / FilesTotal, 0.0, 100.0)
        : 0;
}

public sealed record FileProgress(long BytesDone, long BytesTotal)
{
    public double Percent =>
        BytesTotal > 0 ? Math.Clamp(BytesDone * 100.0 / BytesTotal, 0.0, 100.0) : 0;
}
