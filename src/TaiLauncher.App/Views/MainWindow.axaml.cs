using System;
using System.ComponentModel;
using Avalonia.Controls;
using Avalonia.Threading;
using TaiLauncher.App.ViewModels;
using Avalonia.Interactivity;
using Avalonia.Platform.Storage;

namespace TaiLauncher.App.Views;

public partial class MainWindow : Window
{
    private MainViewModel? _vm;

    public MainWindow()
    {
        InitializeComponent();

        DataContextChanged += (_, _) =>
        {
            if (_vm is not null)
                _vm.PropertyChanged -= OnViewModelPropertyChanged;

            _vm = DataContext as MainViewModel;

            if (_vm is not null)
                _vm.PropertyChanged += OnViewModelPropertyChanged;
        };
    }

    private void OnViewModelPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName != nameof(MainViewModel.LogText))
            return;

        // keep the newest log line visible
        Dispatcher.UIThread.Post(() => LogBox.CaretIndex = LogBox.Text?.Length ?? 0);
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