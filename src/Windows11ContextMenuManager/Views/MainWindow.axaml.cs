using Avalonia.Controls;
using Avalonia.Interactivity;
using Windows11ContextMenuManager.ViewModels;

namespace Windows11ContextMenuManager.Views;

public partial class MainWindow : Window
{
    public MainWindow()
    {
        InitializeComponent();

        Activated += OnWindowActivated;
        Closed += OnWindowClosed;
    }

    private async void OnAddExtensionClick(object? sender, RoutedEventArgs e)
    {
        if (DataContext is not MainViewModel vm)
            return;

        await vm.SyncExternalChangesAsync();
        var dialog = new AddExtensionWindow(vm.ExtensionsTab);
        await dialog.ShowDialog(this);
    }

    private void OnWindowActivated(object? sender, EventArgs e)
    {
        if (DataContext is MainViewModel vm)
            _ = vm.SyncExternalChangesAsync();
    }

    private void OnWindowClosed(object? sender, EventArgs e)
    {
        Activated -= OnWindowActivated;
        Closed -= OnWindowClosed;
    }
}
