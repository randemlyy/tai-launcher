using CommunityToolkit.Mvvm.ComponentModel;
using TaiLauncher.Core;

namespace TaiLauncher.App.ViewModels;

public sealed partial class ContentRow : ObservableObject
{
    public ContentRow(ContentFile file) => File = file;

    public ContentFile File { get; }
    public string Name => File.Name;
    public string FileName => File.Name;
    public string State => File.State;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(DisplayName))]
    [NotifyPropertyChangedFor(nameof(DetailText))]
    [NotifyPropertyChangedFor(nameof(IconUrl))]
    [NotifyPropertyChangedFor(nameof(Initial))]
    public partial ContentIdentity? Identity { get; set; }

    public string DisplayName => Identity switch
    {
        { Title: var title } when !string.IsNullOrWhiteSpace(title) => title,
        _ => Name,
    };

    public string DetailText => Identity is { } identity && !string.IsNullOrWhiteSpace(identity.VersionNumber) ? $"{identity.VersionNumber} · {State}" : State;

    public string IconUrl => Identity?.IconUrl ?? string.Empty;

    public string Initial => DisplayName.Length == 0 ? "?" : Name[..1].ToUpperInvariant();

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasUpdate))]
    [NotifyPropertyChangedFor(nameof(VersionText))]
    public partial ModrinthVersion? Update { get; set; }

    public bool HasUpdate => Update is not null;
    public string VersionText => Update is null ? "" : $"update {Update.VersionNumber}";
}