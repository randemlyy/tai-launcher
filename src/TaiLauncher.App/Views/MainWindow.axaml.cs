using System.Linq;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Input.Platform;
using Avalonia.Interactivity;
using Avalonia.Platform.Storage;
using TaiLauncher.App.ViewModels;
using TaiLauncher.Core;

namespace TaiLauncher.App.Views;

public partial class MainWindow : Window
{
    public MainWindow()
    {
        InitializeComponent();

        LogBox.TextChanged += (_, _) => LogBox.CaretIndex = LogBox.Text?.Length ?? 0;

        DragDrop.SetAllowDrop(ContentPanel, true);
        DragDrop.AddDragOverHandler(ContentPanel, Mods_DragOver);
        DragDrop.AddDropHandler(ContentPanel, Mods_Drop);
    }

    private async void AddMods_Click(object? sender, RoutedEventArgs e)
    {
        var topLevel = TopLevel.GetTopLevel(this);
        if (topLevel is null)
            return;

        var files = await topLevel.StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = "Add mods",
            AllowMultiple = true,
            FileTypeFilter =
            [
                new FilePickerFileType("Mods")
                {
                    Patterns = ["*.jar"],
                },
            ],
        });

        if (DataContext is MainViewModel viewModel)
            viewModel.ImportMods(files.Select(file => file.TryGetLocalPath()));
    }

    private async void ImportPack_Click(object? sender, RoutedEventArgs e)
    {
        var top = TopLevel.GetTopLevel(this);
        if (top is null)
            return;
        
        var files = await top.StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = "Import modpack",
            AllowMultiple = false,
            FileTypeFilter =
            [
                new FilePickerFileType("Modrinth packs")
                {
                    Patterns = ["*.mrpack"],
                },
            ],
        });

        if (files.Count == 0)
            return;
        
        if (DataContext is MainViewModel vm)
            await vm.ImportPack(files[0].TryGetLocalPath());
    }

    private void Mods_DragOver(object? sender, DragEventArgs e) =>
        e.DragEffects = e.DataTransfer.Contains(DataFormat.File) ? DragDropEffects.Copy : DragDropEffects.None;

    private void Mods_Drop(object? sender, DragEventArgs e)
    {
        if (DataContext is not MainViewModel viewModel)
            return;

        if (e.DataTransfer.TryGetFiles() is not { } files)
            return;

        viewModel.ImportMods(files.Select(file => file.TryGetLocalPath()));
    }

    private async void CopyLog_Click(object? sender, RoutedEventArgs e)
    {
        if (DataContext is not MainViewModel viewModel)
            return;
        
        var clipboard = TopLevel.GetTopLevel(this)?.Clipboard;

        if (clipboard is not null)
            await clipboard.SetTextAsync(viewModel.LogText);
    }

    private async void ChangeIcon_Click(object? sender, RoutedEventArgs e)
    {
        var topLevel = TopLevel.GetTopLevel(this);
        if (topLevel is null)
        {
            return;
        }

        var files = await topLevel.StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = "Choose an icon",
            AllowMultiple = false,
            FileTypeFilter =
            [
                new FilePickerFileType("Images")
                {
                    Patterns = ["*.png", "*.jpg", "*.jpeg"],
                },
            ],
        });

        if (files.Count == 0)
            return;
        
        if (DataContext is MainViewModel viewModel)
            viewModel.SetIcon(files[0].TryGetLocalPath());
    }
}
