using System;
using System.Collections.Concurrent;
using System.IO;
using System.Net.Http;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media.Imaging;

namespace TaiLauncher.App.Controls;

public sealed class RemoteImage : Image
{
    private const int MaxCacheEntries = 250;
    private static readonly HttpClient Http = new() { Timeout = TimeSpan.FromSeconds(15) };
    private static readonly ConcurrentDictionary<string, Bitmap> Cache = new();
    private static readonly ConcurrentDictionary<string, Task<Bitmap?>> InFlight = new();

    public static readonly StyledProperty<string?> UrlProperty =
        AvaloniaProperty.Register<RemoteImage, string?>(nameof(Url));

    public string? Url
    {
        get => GetValue(UrlProperty);
        set => SetValue(UrlProperty, value);
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);

        if (change.Property == UrlProperty && VisualRoot is not null)
            _ = LoadAsync(change.GetNewValue<string?>());
    }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        _ = LoadAsync(Url);
    }

    private async Task LoadAsync(string? url)
    {
        if (string.IsNullOrWhiteSpace(url) || !Uri.TryCreate(url, UriKind.Absolute, out _))
        {
            Source = null;
            return;
        }

        if (Cache.TryGetValue(url, out var cached))
        {
            Source = cached;
            return;
        }

        Source = null;
        var bitmap = await LoadOneAsync(url);

        if (Url == url)
            Source = bitmap;
    }

    private static Task<Bitmap?> LoadOneAsync(string url) =>
        InFlight.GetOrAdd(url, static async key =>
        {
            try
            {
                var bytes = await Http.GetByteArrayAsync(key);
                using var stream = new MemoryStream(bytes);
                var bitmap = new Bitmap(stream);
                if (Cache.Count >= MaxCacheEntries)
                    Cache.Clear();

                Cache[key] = bitmap;
                return bitmap;
            }
            catch
            {
                return null;
            }
            finally
            {
                InFlight.TryRemove(key, out _);
            }
        });
}