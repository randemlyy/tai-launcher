using System.Net.Http.Json;

namespace TaiLauncher.Core;

public sealed class LogUploader : IDisposable
{
    private const string Endpoint = "https://api.mclo.gs/1/log";

    private readonly HttpClient _http;
    private readonly bool _ownsHttp;

    public LogUploader(HttpClient? http = null)
    {
        _ownsHttp = http is null;
        _http = http ?? new HttpClient();
        _http.DefaultRequestHeaders.UserAgent.ParseAdd("TaiLauncher/1.0.0 (github.com/randemlyy/tai-launcher)");
    }

    public async Task<string> UploadAsync(string content, CancellationToken ct = default)
    {
        using var response = await HttpRetry.SendAsync(_http, () => new HttpRequestMessage(HttpMethod.Post, Endpoint)
        {
            Content = JsonContent.Create(new { content, source = "TaiLauncher" }),
        }, ct);
        var result = await response.Content.ReadFromJsonAsync<UploadResponse>(ct);

        if (result is null)
            throw new InvalidOperationException("mclo.gs did not answer, try again");
        
        if (!result.Success || string.IsNullOrWhiteSpace(result.Url))
            throw new InvalidOperationException(string.IsNullOrWhiteSpace(result.Error)
                ? "mclo.gs rejected the log, try again."
                : result.Error);
            
        return result.Url;
    }

    public void Dispose()
    {
        if (_ownsHttp)
            _http.Dispose();
    }

    private sealed record UploadResponse(bool Success, string? Url, string? Error);
}