using Avalonia.Controls;
using TaiLauncher.App.ViewModels;
using Avalonia.Interactivity;
using Avalonia.Platform.Storage;

namespace TaiLauncher.App.Views;

public partial class MainWindow : Window
{
    public MainWindow()
    {
        InitializeComponent();

        LogBox.TextChanged += (_, _) => LogBox.CaretIndex = LogBox.Text?.Length ?? 0;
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