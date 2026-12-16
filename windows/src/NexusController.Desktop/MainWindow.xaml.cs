using System.ComponentModel;
using System.Windows;
using NexusController.Desktop.ViewModels;

namespace NexusController.Desktop;

public partial class MainWindow : Window
{
    private readonly MainViewModel _viewModel;

    public MainWindow()
    {
        InitializeComponent();
        _viewModel = new MainViewModel(Dispatcher);
        DataContext = _viewModel;
    }

    protected override async void OnClosing(CancelEventArgs e)
    {
        base.OnClosing(e);
        await _viewModel.DisposeAsync();
    }
}
