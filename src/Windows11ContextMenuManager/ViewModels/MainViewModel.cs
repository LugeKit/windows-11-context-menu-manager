using System.Diagnostics;
using Avalonia.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using CommunityToolkit.Mvvm.Messaging;
using Windows11ContextMenuManager.Core;
using Windows11ContextMenuManager.Helpers;

namespace Windows11ContextMenuManager.ViewModels;

public partial class MainViewModel : ObservableRecipient, IRecipient<ReloadMessage>, IRecipient<ItemEnabledChangedMessage>, IDisposable
{
    private readonly MenuSectionViewModel _appsSection = new("Applications");
    private readonly MenuSectionViewModel _builtInSection = new("System Built-in");
    private readonly PackageChangeWatcher _packageWatcher = new();
    private int _isCheckingExternal;

    [ObservableProperty]
    private string? _search;

    [ObservableProperty]
    private BlockScope? _scope = Blocks.WriteScope;

    [ObservableProperty]
    private long _loadElapsed;

    [ObservableProperty]
    private int _selectedTabIndex;

    public MenuSectionViewModel[] Sections { get; }

    public ExtensionsTabViewModel ExtensionsTab { get; } = new();

    public bool IsEmpty => Sections.All(x => !x.HasItems);

    public BlockScopeItem[] Scopes { get; } = Blocks.GetScopes()
        .Select(x => new BlockScopeItem(x.Scope, x.Scope.ToString(), !x.IsReadOnly))
        .ToArray();

    public MainViewModel()
    {
        Sections = [_appsSection, _builtInSection];
        _packageWatcher.PackagesChanged += OnExternalPackagesChanged;
        Dispatcher.UIThread.InvokeAsync(() => LoadCommand.ExecuteAsync(null));
        Messenger.Register<ReloadMessage>(this);
        Messenger.Register<ItemEnabledChangedMessage>(this);
    }

    [RelayCommand]
    private async Task Load()
    {
        var stopwatch = Stopwatch.StartNew();

        await Try.Run(async () =>
        {
            Blocks.LoadAll();
            var extensionsTask = Packages.GetExtensions();
            var builtInTask = Task.Run(BuiltInMenus.GetItems);
            var installedExtTask = Task.Run(ExtensionPackages.GetInstalledPackages);

            var extensions = await extensionsTask;
            var builtInItems = await builtInTask;
            var installedExt = await installedExtTask;

            _appsSection.SetItems(extensions.Select(x => new ItemViewModel(x)).ToList(), Search);
            _builtInSection.SetItems(builtInItems.Select(x => new ItemViewModel(x)).ToList(), Search);
            ExtensionsTab.ApplyInstalledPackages(installedExt);
            OnPropertyChanged(nameof(IsEmpty));
        });

        stopwatch.Stop();
        LoadElapsed = stopwatch.ElapsedMilliseconds;
    }

    public async Task SyncExternalChangesAsync()
    {
        if (LoadCommand.IsRunning)
            return;

        if (Interlocked.Exchange(ref _isCheckingExternal, 1) == 1)
            return;

        try
        {
            var installedExt = await Task.Run(ExtensionPackages.GetInstalledPackages);
            await Dispatcher.UIThread.InvokeAsync(() =>
            {
                if (ExtensionsTab.HasStateChanged(installedExt))
                    LoadCommand.ExecuteAsync(null);
            });
        }
        catch (Exception)
        {
            // Ignore transient package query errors during background sync.
        }
        finally
        {
            Interlocked.Exchange(ref _isCheckingExternal, 0);
        }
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

    partial void OnScopeChanged(BlockScope? value)
    {
        if (value is { } val)
            Blocks.WriteScope = val;
    }

    partial void OnSelectedTabIndexChanged(int value)
    {
        if (value == 1)
            _ = SyncExternalChangesAsync();
    }

    public void Receive(ReloadMessage message)
    {
        Dispatcher.UIThread.InvokeAsync(() => LoadCommand.ExecuteAsync(null));
    }

    public void Receive(ItemEnabledChangedMessage message)
    {
        Dispatcher.UIThread.Post(ApplyFilters);
    }

    private void OnExternalPackagesChanged()
    {
        Dispatcher.UIThread.InvokeAsync(() =>
        {
            if (!LoadCommand.IsRunning)
                LoadCommand.ExecuteAsync(null);
        });
    }

    private void ApplyFilters()
    {
        foreach (var section in Sections)
            section.ApplyFilter(Search);
        OnPropertyChanged(nameof(IsEmpty));
    }

    public void Dispose()
    {
        _packageWatcher.PackagesChanged -= OnExternalPackagesChanged;
        _packageWatcher.Dispose();
    }
}

public record BlockScopeItem(
    BlockScope Value,
    string Name,
    bool IsEnabled);

public record ReloadMessage();

public record ItemEnabledChangedMessage();
