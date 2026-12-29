using System;
using System.IO;
using System.Linq;
using Avalonia;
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
        PropertyChanged += (_, e) =>
        {
            if (e.Property == WindowStateProperty)
                UpdateWindowStateVisuals();
        };
        UpdateWindowStateVisuals();

        AddHandler(KeyDownEvent, Window_KeyDown, RoutingStrategies.Tunnel);
    }

    private ShellViewModel? Shell => DataContext as ShellViewModel;

    private void UpdateWindowStateVisuals()
    {
        if (MaximizeIcon is null || RestoreIcon is null)
            return;

        var maximized = WindowState == WindowState.Maximized;
        MaximizeIcon.IsVisible = !maximized;
        RestoreIcon.IsVisible = maximized;
    }

    private void ToggleMaximize()
    {
        WindowState = WindowState == WindowState.Maximized
            ? WindowState.Normal
            : WindowState.Maximized;
    }

    private void TitleBar_PointerPressed(object? sender, PointerPressedEventArgs e)
    {
        if (!e.GetCurrentPoint(this).Properties.IsLeftButtonPressed)
            return;

        if (e.ClickCount == 2)
        {
            ToggleMaximize();
            e.Handled = true;
            return;
        }

        BeginMoveDrag(e);
    }

    private void Minimize_Click(object? sender, RoutedEventArgs e) =>
        WindowState = WindowState.Minimized;

    private void Maximize_Click(object? sender, RoutedEventArgs e) =>
        ToggleMaximize();

    private void Close_Click(object? sender, RoutedEventArgs e) =>
        Close();

    private void Window_Opened(object? sender, EventArgs e)
    {
        if (Shell is { } shell)
            shell.Vm.OnOpened();
    }

    private async void AddFiles_Click(object? sender, RoutedEventArgs e)
    {
        if (Shell is not { } shell)
            return;

        var topLevel = TopLevel.GetTopLevel(this);
        if (topLevel is null)
            return;

        var vm = shell.Vm;
        var type = vm.SelectedType;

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

        vm.ImportFiles(files.Select(file => file.TryGetLocalPath()));
    }

    private void SearchBox_KeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key != Key.Enter)
            return;

        if (Shell is { } shell)
            shell.Vm.SearchCommand.Execute(null);

        e.Handled = true;
    }

    private void PackSearchBox_KeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key != Key.Enter)
            return;

        if (Shell is { } shell)
            shell.Vm.SearchPacksCommand.Execute(null);

        e.Handled = true;
    }

    private void Window_KeyDown(object? sender, KeyEventArgs e)
    {
        if (Shell is not { } shell)
            return;

        var vm = shell.Vm;

        if (e.Key == Key.F && e.KeyModifiers.HasFlag(KeyModifiers.Control))
        {
            if (InstanceSearchBox.IsEffectivelyVisible)
            {
                InstanceSearchBox.Focus();
                InstanceSearchBox.SelectAll();
            }

            e.Handled = true;
            return;
        }

        if (e.Key == Key.Enter && e.KeyModifiers.HasFlag(KeyModifiers.Control))
        {
            vm.PlayCommand.Execute(null);
            e.Handled = true;
            return;
        }

        if (e.Key == Key.Delete && e.Source is not TextBox)
        {
            vm.DeleteSelectedCommand.Execute(null);
            e.Handled = true;
            return;
        }

        if (e.Key == Key.Escape)
        {
            if (InstanceSearchBox.IsFocused && !string.IsNullOrEmpty(vm.InstanceSearch))
                return;

            if (vm.IsSettingUp && vm.HasAccount)
                vm.CancelSetupCommand.Execute(null);
            else if (vm.IsAccountsOpen)
                vm.ToggleAccountsCommand.Execute(null);
            else if (vm.IsSettingsOpen)
                vm.ToggleSettingsCommand.Execute(null);
            else if (vm.IsEditOpen)
                vm.ToggleEditCommand.Execute(null);
            else if (vm.IsAddingServer)
                vm.CancelAddServerCommand.Execute(null);
            else
                return;

            e.Handled = true;
        }
    }

    private void InstanceSearchBox_KeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key != Key.Escape)
            return;

        if (Shell is { } shell && !string.IsNullOrEmpty(shell.Vm.InstanceSearch))
        {
            shell.Vm.InstanceSearch = "";
            e.Handled = true;
        }
    }

    private void RamInput_LostFocus(object? sender, RoutedEventArgs e)
    {
        if (sender is ComboBox { IsDropDownOpen: true })
            return;

        if (Shell is { } shell)
            shell.Vm.RestoreRamInput();
    }

    private async void ExportPack_Click(object? sender, RoutedEventArgs e)
    {
        if (Shell is not { } shell || shell.Vm.SelectedInstance is not { } instance)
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

        await shell.Vm.ExportPack(path);
    }

    private async void ImportInstanceOrPack_Click(object? sender, RoutedEventArgs e)
    {
        var top = TopLevel.GetTopLevel(this);
        if (top is null)
            return;

        var files = await top.StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = "Import instance or modpack",
            AllowMultiple = false,
            FileTypeFilter =
            [
                new FilePickerFileType("Modrinth pack or Prism/MultiMC instance")
                {
                    Patterns = ["*.mrpack", "instance.cfg", "mmc-pack.json"],
                },
            ],
        });

        if (files.Count == 0)
            return;

        if (Shell is { } shell)
            await shell.Vm.ImportInstanceOrPack(files[0].TryGetLocalPath());
    }

    private void Content_DragOver(object? sender, DragEventArgs e) =>
        e.DragEffects = e.DataTransfer.Contains(DataFormat.File) ? DragDropEffects.Copy : DragDropEffects.None;

    private void Content_Drop(object? sender, DragEventArgs e)
    {
        if (Shell is not { } shell)
            return;

        if (e.DataTransfer.TryGetFiles() is not { } files)
            return;

        shell.Vm.ImportFiles(files.Select(file => file.TryGetLocalPath()));
    }

    private async void CopyLog_Click(object? sender, RoutedEventArgs e)
    {
        if (Shell is not { } shell)
            return;

        try
        {
            var clipboard = TopLevel.GetTopLevel(this)?.Clipboard;
            if (clipboard is not null)
                await clipboard.SetTextAsync(shell.Vm.LogText);
        }
        catch
        {
        }
    }

    private async void UploadLog_Click(object? sender, RoutedEventArgs e)
    {
        if (Shell is not { } shell)
            return;

        var vm = shell.Vm;
        var url = await vm.UploadLogAsync();
        if (string.IsNullOrWhiteSpace(url))
            return;

        var clipboard = TopLevel.GetTopLevel(this)?.Clipboard;

        if (clipboard is null)
        {
            vm.Status = $"log uploaded: {url}";
            return;
        }

        try
        {
            await clipboard.SetTextAsync(url);
            vm.Status = "Log uploaded, link copied";
        }
        catch
        {
            vm.Status = $"Log uploaded: {url}";
        }
    }

    private async void ChangeIcon_Click(object? sender, RoutedEventArgs e)
    {
        var topLevel = TopLevel.GetTopLevel(this);
        if (topLevel is null)
            return;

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

        if (Shell is { } shell)
            shell.Vm.SetIcon(files[0].TryGetLocalPath());
    }

    private async void RestoreWorld_Click(object? sender, RoutedEventArgs e)
    {
        if (Shell is not { } shell)
            return;

        var vm = shell.Vm;
        var topLevel = TopLevel.GetTopLevel(this);
        if (topLevel is null)
            return;

        var startFolder = vm.GetBackupsFolder() is { } dir
            ? await topLevel.StorageProvider.TryGetFolderFromPathAsync(new Uri(dir))
            : null;

        var files = await topLevel.StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = "Restore world backup",
            AllowMultiple = false,
            SuggestedStartLocation = startFolder,
            FileTypeFilter = [new FilePickerFileType("World backups") { Patterns = ["*.zip"] }],
        });

        if (files.Count == 0)
            return;

        await vm.RestoreWorld(files[0].TryGetLocalPath());
    }
}
