using CommunityToolkit.Mvvm.ComponentModel;
using Windows11ContextMenuManager.Core;

namespace Windows11ContextMenuManager.ViewModels;

public partial class ExtensionsTabViewModel : ObservableObject
{
    public IReadOnlyList<ExtensionToolViewModel> AllTools { get; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsEmpty))]
    private IReadOnlyList<ExtensionToolViewModel> _installedTools = [];

    public bool IsEmpty => InstalledTools.Count == 0;

    public ExtensionsTabViewModel()
    {
        AllTools = BuiltInExtensions.Catalog
            .Select(spec => new ExtensionToolViewModel(spec))
            .ToArray();
    }

    public bool HasStateChanged(IReadOnlyDictionary<string, InstalledExtensionPackage> packages) =>
        AllTools.Any(tool => tool.InstalledPackage != packages.GetValueOrDefault(tool.PackageName));

    public void ApplyInstalledPackages(IReadOnlyDictionary<string, InstalledExtensionPackage> packages)
    {
        foreach (var tool in AllTools)
            tool.InstalledPackage = packages.GetValueOrDefault(tool.PackageName);

        InstalledTools = AllTools.Where(tool => tool.InstalledPackage is not null).ToArray();
    }
}
