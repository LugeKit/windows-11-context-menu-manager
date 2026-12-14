using System.Diagnostics;
using Avalonia.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using CommunityToolkit.Mvvm.Messaging;
using CommunityToolkit.Mvvm.Messaging.Messages;
using Windows11ContextMenuManager.Core;
using Windows11ContextMenuManager.Helpers;

namespace Windows11ContextMenuManager.ViewModels;

public partial class MainViewModel : ObservableRecipient, IRecipient<ReloadMessage>, IRecipient<ItemEnabledChangedMessage>
{
    private readonly MenuSectionViewModel _appsSection = new("Applications");
    private readonly MenuSectionViewModel _builtInSection = new("System Built-in");
    private Task _refreshTask = Task.CompletedTask;
    private bool _reloadPending;

    [ObservableProperty]
    private bool _isLoading;

    [ObservableProperty]
    private string? _search;

    [ObservableProperty]
    private long _loadElapsed;

    [ObservableProperty]
    private int _selectedTabIndex;

    [ObservableProperty]
    private bool _isAnimationsEnabled;

    public MenuSectionViewModel[] Sections { get; }

    public ExtensionsTabViewModel ExtensionsTab { get; } = new();

    public bool IsEmpty => Sections.All(x => !x.HasItems);

    public MainViewModel()
    {
        Sections = [_appsSection, _builtInSection];
        Dispatcher.UIThread.Post(() => _ = Load());
        Messenger.Register<ReloadMessage>(this);
        Messenger.Register<ItemEnabledChangedMessage>(this);
    }

    [RelayCommand]
    private Task Load() => RefreshAsync(reload: true);

    public Task SyncExternalChangesAsync() => RefreshAsync(reload: false);

    // UI-thread callers share the current scan. Changes during a scan need one more pass.
    private Task RefreshAsync(bool reload)
    {
        _reloadPending |= reload;
        if (_refreshTask.IsCompleted)
            _refreshTask = RefreshPendingAsync();

        return _refreshTask;
    }

    private async Task RefreshPendingAsync()
    {
        await Task.Yield();
        do
        {
            var reload = _reloadPending;
            _reloadPending = false;
            await Try.Run(() => RefreshOnceAsync(reload));
            IsLoading = false;
            EnableAnimationsAfterInitialLoad();
        } while (_reloadPending);
    }

    private async Task RefreshOnceAsync(bool reload)
    {
        var stopwatch = Stopwatch.StartNew();
        var installed = Task.Run(ExtensionPackages.GetInstalledPackages);
        if (!reload && !ExtensionsTab.HasStateChanged(await installed))
            return;

        IsLoading = true;
        Blocks.LoadAll();
        var builtIn = Task.Run(BuiltInMenus.GetItems);
        var extensions = await Packages.GetExtensions();
        var builtInItems = await builtIn;
        var packages = await installed;

        _appsSection.SetItems(extensions.Select(x => new ItemViewModel(x)).ToList(), Search);
        _builtInSection.SetItems(builtInItems.Select(x => new ItemViewModel(x)).ToList(), Search);
        ExtensionsTab.ApplyInstalledPackages(packages);
        OnPropertyChanged(nameof(IsEmpty));
        LoadElapsed = stopwatch.ElapsedMilliseconds;
    }

    [RelayCommand]
    private void ExpandAll()
    {
        foreach (var section in Sections)
            section.SetAllItemsExpanded(true);
    }

    [RelayCommand]
    private void CollapseAll()
    {
        foreach (var section in Sections)
            section.SetAllItemsExpanded(false);
    }

    partial void OnSearchChanged(string? value)
    {
        ApplyFilters();
    }

    partial void OnSelectedTabIndexChanged(int value)
    {
        if (value == 1)
            _ = SyncExternalChangesAsync();
    }

    public void Receive(ReloadMessage message)
    {
        message.Reply(Load());
    }

    public void Receive(ItemEnabledChangedMessage message)
    {
        Dispatcher.UIThread.Post(ApplyFilters);
    }

    private void EnableAnimationsAfterInitialLoad()
    {
        if (IsAnimationsEnabled)
            return;

        Dispatcher.UIThread.Post(() =>
        {
            IsAnimationsEnabled = true;
            foreach (var section in Sections)
                section.IsAnimationsEnabled = true;
        }, DispatcherPriority.Loaded);
    }

    private void ApplyFilters()
    {
        foreach (var section in Sections)
            section.ApplyFilter(Search);
        OnPropertyChanged(nameof(IsEmpty));
    }
}

public sealed class ReloadMessage : RequestMessage<Task> { }

public record ItemEnabledChangedMessage();
