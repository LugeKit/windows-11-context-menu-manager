using Avalonia.Controls;
using Avalonia.Controls.Notifications;
using Avalonia.Controls.Primitives;
using Avalonia.Interactivity;
using Avalonia.Threading;
using CommunityToolkit.Mvvm.Messaging;
using Windows11ContextMenuManager.ViewModels;

namespace Windows11ContextMenuManager.Views;

public partial class MainWindow : Window, IRecipient<Notification>
{
    private WindowNotificationManager? _notificationManager;

    public MainWindow()
    {
        InitializeComponent();

        WeakReferenceMessenger.Default.Register(this);
        Activated += OnWindowActivated;
        Closed += OnWindowClosed;
    }

    protected override void OnApplyTemplate(TemplateAppliedEventArgs e)
    {
        _notificationManager = new(this)
        {
            Classes = { "bottom-center" }
        };
    }

    public void Receive(Notification message)
    {
        Dispatcher.UIThread.Invoke(() => _notificationManager?.Show(message));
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
        WeakReferenceMessenger.Default.UnregisterAll(this);

        if (DataContext is IDisposable disposable)
            disposable.Dispose();
    }
}
