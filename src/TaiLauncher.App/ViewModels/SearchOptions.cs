namespace TaiLauncher.App.ViewModels;

public sealed record CategoryOption(string Label, string? Slug)
{
    public override string ToString() => Label;
}

public sealed record SortOption(string Label, string Index)
{
    public override string ToString() => Label;
}