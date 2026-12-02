namespace TaiLauncher.Core;

public sealed record DownloadProgress(int FilesDone, int FilesTotal, long BytesDone, long BytesTotal)
{
    public double Percent
    {
        get
        {
            if (BytesTotal > 0)
            {
                return Math.Clamp(BytesDone * 100.0 / BytesTotal, 0.0, 100);
            }

            if (FilesTotal > 0)
            {
                return Math.Clamp(FilesDone * 100.0 / FilesTotal, 0.0, 100);
            }

            return 0;
        }
    }
}