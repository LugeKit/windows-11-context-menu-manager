using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using Windows11ContextMenuManager.Core;

namespace Windows11ContextMenuManager.ViewModels;

public partial class ExtensionsTabViewModel : ObservableObject
{
    private Dictionary<string, string> _lastSnapshot = new(StringComparer.OrdinalIgnoreCase);

    public IReadOnlyList<ExtensionToolViewModel> AllTools { get; }

    public ObservableCollection<ExtensionToolViewModel> InstalledTools { get; } = [];

    public bool IsEmpty => InstalledTools.Count == 0;

    public ExtensionsTabViewModel()
    {
        AllTools = BuiltInExtensions.Catalog
            .Select(spec => new ExtensionToolViewModel(spec))
            .ToArray();
    }

    public bool ApplyInstalledPackages(IReadOnlyDictionary<string, InstalledExtensionPackage> installedMap)
    {
        var changed = HasStateChanged(installedMap);
        _lastSnapshot = installedMap.ToDictionary(
            x => x.Key,
            x => x.Value.FullName,
            StringComparer.OrdinalIgnoreCase);

        InstalledTools.Clear();
        foreach (var tool in AllTools)
        {
            installedMap.TryGetValue(tool.PackageName, out var pkg);
            tool.UpdateInstalledState(pkg);
            tool.InstallCommand.NotifyCanExecuteChanged();
            tool.UninstallCommand.NotifyCanExecuteChanged();

            if (pkg is not null)
                InstalledTools.Add(tool);
        }

        OnPropertyChanged(nameof(IsEmpty));
        return changed;
    }

    public bool HasStateChanged(IReadOnlyDictionary<string, InstalledExtensionPackage> installedMap)
    {
        if (installedMap.Count != _lastSnapshot.Count)
            return true;

        foreach (var (name, pkg) in installedMap)
        {
            if (!_lastSnapshot.TryGetValue(name, out var prevFullName) ||
                !string.Equals(prevFullName, pkg.FullName, StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }

        return false;
    }
}
