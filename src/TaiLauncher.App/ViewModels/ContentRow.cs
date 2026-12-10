using CommunityToolkit.Mvvm.ComponentModel;
using TaiLauncher.Core;

namespace TaiLauncher.App.ViewModels;

public sealed partial class ContentRow : ObservableObject
{
    public ContentRow(ContentFile file) => File = file;

    public ContentFile File { get; }

    // Name stays the filename: ToggleFile reselects by it.
    public string Name => File.Name;
    public string FileName => File.Name;
    public string State => File.State;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(DisplayName))]
    [NotifyPropertyChangedFor(nameof(DetailText))]
    [NotifyPropertyChangedFor(nameof(IconUrl))]
    [NotifyPropertyChangedFor(nameof(Initial))]
    public partial ContentIdentity? Identity { get; set; }

    public string DisplayName => Identity?.Title is { Length: > 0 } title ? title : Name;

    public string DetailText => Identity is { VersionNumber.Length: > 0 } identity
        ? $"{identity.VersionNumber} · {State}"
        : State;

    public string IconUrl => Identity?.IconUrl ?? "";

    public string Initial => DisplayName.Length == 0 ? "?" : DisplayName[..1].ToUpperInvariant();

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasUpdate))]
    [NotifyPropertyChangedFor(nameof(VersionText))]
    public partial ModrinthVersion? Update { get; set; }

    public bool HasUpdate => Update is not null;
    public string VersionText => Update is null ? "" : $"update {Update.VersionNumber}";
}