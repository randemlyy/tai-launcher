using System.Threading.Tasks;
using Velopack;
using Velopack.Sources;

namespace TaiLauncher.App;

public static class Updates
{
    private const string Repo = "https://github.com/randem/tai-launcher";

    public static async Task<string?> CheckAsync()
    {
        var mgr = new UpdateManager(new GithubSource(Repo, null, false));

        if (!mgr.IsInstalled)
            return null;

        var update = await mgr.CheckForUpdatesAsync();
        if (update is null)
            return null;

        await mgr.DownloadUpdatesAsync(update);
        return update.TargetFullRelease.Version.ToString();
    }
}