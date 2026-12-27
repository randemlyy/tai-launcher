using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;

namespace TaiLauncher.Core;

internal static class HttpRetry
{
    private const int Attempts = 3;

    public static async Task<HttpResponseMessage> SendAsync(HttpClient http, Func<HttpRequestMessage> makeRequest, CancellationToken ct = default)
    {
        for (var attempt = 1; ; attempt++)
        {
            ct.ThrowIfCancellationRequested();

            try
            {
                var response = await http.SendAsync(makeRequest(), HttpCompletionOption.ResponseHeadersRead, ct);

                if (response.IsSuccessStatusCode || attempt >= Attempts || !IsTransient(response.StatusCode))
                    return response;

                response.Dispose();
            }
            catch (Exception ex) when (!ct.IsCancellationRequested && attempt < Attempts && IsTransient(ex))
            {
            }

            await Task.Delay(Delay(attempt), ct);
        }
    }

    public static async Task<T?> GetJsonAsync<T>(HttpClient http, string url, CancellationToken ct = default)
    {
        using var response = await SendAsync(http, () => new HttpRequestMessage(HttpMethod.Get, url), ct);

        response.EnsureSuccessStatusCode();
        return await response.Content.ReadFromJsonAsync<T>(ct);
    }

    public static async Task DownloadAsync(HttpClient http, string url, string dest, string label, string? sha1, long size = 0, IProgress<FileProgress>? progress = null, CancellationToken ct = default)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(dest)!);
        var part = dest + ".part";

        for (var attempt = 1; ; attempt++)
        {
            ct.ThrowIfCancellationRequested();

            try
            {
                await DownloadPartAsync(http, url, part, size, progress, ct);

                if (!string.IsNullOrEmpty(sha1) && !string.Equals(await ModrinthClient.Sha1Async(part, ct), sha1, StringComparison.OrdinalIgnoreCase))
                {
                    TryDelete(part);
                    throw new InvalidOperationException($"hash mismatch on {label}; please re-download it");
                }

                File.Move(part, dest, overwrite: true);
                return;
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception ex) when (!ct.IsCancellationRequested && attempt < Attempts && IsTransient(ex))
            {
            }

            await Task.Delay(Delay(attempt), ct);
        }
    }

    private static async Task DownloadPartAsync(HttpClient http, string url, string part, long size, IProgress<FileProgress>? progress, CancellationToken ct)
    {
        var existing = File.Exists(part) ? new FileInfo(part).Length : 0;
        using var request = new HttpRequestMessage(HttpMethod.Get, url);
        if (existing > 0)
            request.Headers.Range = new RangeHeaderValue(existing, null);

        using var response = await http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, ct);

        if (existing > 0 && response.StatusCode == HttpStatusCode.RequestedRangeNotSatisfiable)
        {
            TryDelete(part);
            throw new IOException("partial download could not be resumed");
        }

        response.EnsureSuccessStatusCode();

        var append = existing > 0 && response.StatusCode == HttpStatusCode.PartialContent;
        var total = append
            ? existing + (response.Content.Headers.ContentLength ?? Math.Max(size - existing, 0))
            : response.Content.Headers.ContentLength ?? size;
        var done = append ? existing : 0;

        await using var source = await response.Content.ReadAsStreamAsync(ct);
        await using var target = new FileStream(part, append ? FileMode.Append : FileMode.Create, FileAccess.Write, FileShare.None, 81920, FileOptions.Asynchronous);
        var buffer = new byte[81920];

        int read;
        while ((read = await source.ReadAsync(buffer, ct)) > 0)
        {
            await target.WriteAsync(buffer.AsMemory(0, read), ct);
            done += read;
            progress?.Report(new FileProgress(done, total));
        }
    }

    private static bool IsTransient(HttpStatusCode status) =>
        status == HttpStatusCode.RequestTimeout ||
        status == HttpStatusCode.TooManyRequests ||
        (int)status >= 500;

    private static bool IsTransient(Exception ex)
    {
        if (ex is HttpRequestException http)
            return http.StatusCode is not { } status || IsTransient(status);

        return ex is IOException or TaskCanceledException;
    }

    private static TimeSpan Delay(int attempt) => TimeSpan.FromSeconds(1 << (attempt - 1));

    private static void TryDelete(string path)
    {
        try
        {
            File.Delete(path);
        }
        catch (IOException)
        {
        }
        catch (UnauthorizedAccessException)
        {
        }
    }
}
