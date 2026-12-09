using CommunityToolkit.Mvvm.ComponentModel;
using TaiLauncher.Core;

namespace TaiLauncher.App.ViewModels;

public sealed partial class ContentRow : ObservableObject
{
    public ContentRow(ContentFile file) => File = file;

    public ContentFile File { get; }
    public string Name => File.Name;
    public string State => File.State;
    public string Initial => Name.Length == 0 ? "?" : Name[..1].ToUpperInvariant();

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasUpdate))]
    [NotifyPropertyChangedFor(nameof(VersionText))]
    public partial ModrinthVersion? Update { get; set; }

    public bool HasUpdate => Update is not null;
    public string VersionText => Update is null ? "" : $"update {Update.VersionNumber}";
}