using System;
using System.IO;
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
        DragDrop.AddDragOverHandler(ContentPanel, Content_DragOver);
        DragDrop.AddDropHandler(ContentPanel, Content_Drop);

        Closed += (_, _) => (DataContext as IDisposable)?.Dispose();
        AddHandler(KeyDownEvent, Window_KeyDown, RoutingStrategies.Tunnel);
    }

    private void Window_Opened(object? sender, EventArgs e)
    {
        if (DataContext is MainViewModel viewModel)
            viewModel.OnOpened();
    }

    private async void AddFiles_Click(object? sender, RoutedEventArgs e)
    {
        if (DataContext is not MainViewModel viewModel)
            return;

        var topLevel = TopLevel.GetTopLevel(this);
        if (topLevel is null)
            return;

        var type = viewModel.SelectedType;

        var files = await topLevel.StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = $"Add {type.Label().ToLowerInvariant()}",
            AllowMultiple = true,
            FileTypeFilter =
            [
                type == ContentType.Mod
                    ? new FilePickerFileType("Mods") { Patterns = ["*.jar"] }
                    : new FilePickerFileType("Resource packs and shaders") { Patterns = ["*.zip"] },
            ],
        });

        viewModel.ImportFiles(files.Select(file => file.TryGetLocalPath()));
    }

    private void SearchBox_KeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key != Key.Enter)
            return;

        if (DataContext is MainViewModel viewModel)
            viewModel.SearchCommand.Execute(null);

        e.Handled = true;
    }

    private void PackSearchBox_KeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key != Key.Enter)
            return;

        if (DataContext is MainViewModel viewModel)
            viewModel.SearchPacksCommand.Execute(null);

        e.Handled = true;
    }

    private void Window_KeyDown(object? sender, KeyEventArgs e)
    {
        if (DataContext is not MainViewModel viewModel)
            return;

        if (e.Key == Key.F && e.KeyModifiers.HasFlag(KeyModifiers.Control))
        {
            InstanceSearchBox.Focus();
            InstanceSearchBox.SelectAll();
            e.Handled = true;
            return;
        }

        if (e.Key == Key.Enter && e.KeyModifiers.HasFlag(KeyModifiers.Control))
        {
            viewModel.PlayCommand.Execute(null);
            e.Handled = true;
            return;
        }

        if (e.Key == Key.Delete && e.Source is not TextBox)
        {
            viewModel.DeleteSelectedCommand.Execute(null);
            e.Handled = true;
            return;
        }

        if (e.Key == Key.Escape)
        {
            if (InstanceSearchBox.IsFocused && !string.IsNullOrEmpty(viewModel.InstanceSearch))
                return;

            if (viewModel.IsSettingUp && viewModel.HasAccount)
                viewModel.CancelSetupCommand.Execute(null);
            else if (viewModel.IsAccountsOpen)
                viewModel.ToggleAccountsCommand.Execute(null);
            else if (viewModel.IsSettingsOpen)
                viewModel.ToggleSettingsCommand.Execute(null);
            else if (viewModel.IsEditOpen)
                viewModel.ToggleEditCommand.Execute(null);
            else if (viewModel.IsAddingServer)
                viewModel.CancelAddServerCommand.Execute(null);
            else
                return;

            e.Handled = true;
        }
    }

    private void InstanceSearchBox_KeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key != Key.Escape)
            return;
        
        if (DataContext is MainViewModel viewModel && !string.IsNullOrEmpty(viewModel.InstanceSearch))
        {
            viewModel.InstanceSearch = "";
            e.Handled = true;
        }
    }

    private void RamInput_LostFocus(object? sender, RoutedEventArgs e)
    {
        if (sender is ComboBox { IsDropDownOpen: true })
            return;

        if (DataContext is MainViewModel viewModel)
            viewModel.RestoreRamInput();
    }

    private async void ExportPack_Click(object? sender, RoutedEventArgs e)
    {
        if (DataContext is not MainViewModel viewModel || viewModel.SelectedInstance is not { } instance)
            return;

        var top = TopLevel.GetTopLevel(this);
        if (top is null)
            return;

        var name = string.Concat(instance.Name.Split(Path.GetInvalidFileNameChars(), StringSplitOptions.RemoveEmptyEntries)).Trim();
        if (string.IsNullOrWhiteSpace(name))
            name = "modpack";

        var file = await top.StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions
        {
            Title = "Export modpack",
            SuggestedFileName = name + ".mrpack",
            DefaultExtension = "mrpack",
            FileTypeChoices =
            [
                new FilePickerFileType("Modrinth modpack")
                {
                    Patterns = ["*.mrpack"],
                },
            ],
        });

        var path = file?.TryGetLocalPath();
        if (string.IsNullOrWhiteSpace(path))
            return;

        await viewModel.ExportPack(path);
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
                new FilePickerFileType("Modrinth, Prism, and MultiMC packs")
                {
                    Patterns = ["*.mrpack", "instance.cfg", "mmc-pack.json"],
                },
            ],
        });

        if (files.Count == 0)
            return;
        
        if (DataContext is MainViewModel vm)
            await vm.ImportPack(files[0].TryGetLocalPath());
    }

    private void Content_DragOver(object? sender, DragEventArgs e) =>
        e.DragEffects = e.DataTransfer.Contains(DataFormat.File) ? DragDropEffects.Copy : DragDropEffects.None;

    private void Content_Drop(object? sender, DragEventArgs e)
    {
        if (DataContext is not MainViewModel viewModel)
            return;

        if (e.DataTransfer.TryGetFiles() is not { } files)
            return;

        viewModel.ImportFiles(files.Select(file => file.TryGetLocalPath()));
    }

    private async void CopyLog_Click(object? sender, RoutedEventArgs e)
    {
        if (DataContext is not MainViewModel viewModel)
            return;

        try
        {
            var clipboard = TopLevel.GetTopLevel(this)?.Clipboard;
            if (clipboard is not null)
                await clipboard.SetTextAsync(viewModel.LogText);
        }
        catch
        {
        }
    }

    private async void UploadLog_Click(object? sender, RoutedEventArgs e)
    {
        if (DataContext is not MainViewModel viewModel)
            return;

        var url = await viewModel.UploadLogAsync();
        if (string.IsNullOrWhiteSpace(url))
            return;

        var clipboard = TopLevel.GetTopLevel(this)?.Clipboard;

        if (clipboard is null)
        {
            viewModel.Status = $"log uploaded: {url}";
            return;
        }

        try
        {
            await clipboard.SetTextAsync(url);
            viewModel.Status = "Log uploaded, link copied";
        }
        catch
        {
            viewModel.Status = $"Log uploaded: {url}";
        }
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

    private async void RestoreWorld_Click(object? sender, RoutedEventArgs e)
    {
        if (DataContext is not MainViewModel viewModel)
            return;
        
        var topLevel = TopLevel.GetTopLevel(this);
        if (topLevel is null)
            return;
        
        var startFolder = viewModel.GetBackupsFolder() is { } dir
            ? await topLevel.StorageProvider.TryGetFolderFromPathAsync(new Uri(dir))
            : null;
        
        var files = await topLevel.StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = "restore world backup",
            AllowMultiple = false,
            SuggestedStartLocation = startFolder,
            FileTypeFilter = [new FilePickerFileType("World backups") { Patterns = ["*.zip"] }]
        });


        if (files.Count == 0)
            return;

        await viewModel.RestoreWorld(files[0].TryGetLocalPath());
    }
}
