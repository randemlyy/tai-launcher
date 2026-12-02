using System;
using System.ComponentModel;
using Avalonia.Controls;
using Avalonia.Threading;
using TaiLauncher.App.ViewModels;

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
}