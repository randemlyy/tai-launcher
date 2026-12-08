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
    private static readonly HttpClient Http = new();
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

        if (change.Property == UrlProperty)
            _ = LoadAsync(change.GetNewValue<string?>());
    }

    private async Task LoadAsync(string? url)
    {
        Source = null;

        if (string.IsNullOrWhiteSpace(url) || !Uri.TryCreate(url, UriKind.Absolute, out _))
            return;

        if (Cache.TryGetValue(url, out var cached))
        {
            Source = cached;
            return;
        }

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