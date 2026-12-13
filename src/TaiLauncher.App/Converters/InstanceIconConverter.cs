using System;
using System.Collections.Concurrent;
using System.Globalization;
using System.IO;
using Avalonia.Data.Converters;
using Avalonia.Media.Imaging;

namespace TaiLauncher.App.Converters;

public sealed class InstanceIconConverter : IValueConverter
{
    private static readonly ConcurrentDictionary<string, Bitmap> Cache = new();

    public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        if (value is not string path || !File.Exists(path))
        {
            return null;
        }

        var key = $"{path}|{File.GetLastWriteTimeUtc(path).Ticks}";

        if (Cache.Count >= 64)
            Cache.Clear();

        return Cache.GetOrAdd(key, _ =>
        {
            using var stream = File.OpenRead(path);
            return new Bitmap(stream);
        });
    }

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        throw new NotSupportedException();
}