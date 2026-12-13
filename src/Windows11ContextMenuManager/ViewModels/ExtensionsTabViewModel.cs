using Avalonia.Controls.Notifications;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using CommunityToolkit.Mvvm.Messaging;
using Windows11ContextMenuManager.Core;
using Windows11ContextMenuManager.Helpers;

namespace Windows11ContextMenuManager.ViewModels;

public partial class ExtensionsTabViewModel : ObservableRecipient
{
    public IReadOnlyList<ExtensionToolViewModel> AllTools { get; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsEmpty))]
    [NotifyCanExecuteChangedFor(nameof(ReinstallCommand))]
    private IReadOnlyList<ExtensionToolViewModel> _installedTools = [];

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(ReinstallCommand))]
    private bool _isReinstalling;

    public bool IsEmpty => InstalledTools.Count == 0;

    private bool CanReinstall => !IsReinstalling && InstalledTools.Count > 0;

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
        ReinstallCommand.NotifyCanExecuteChanged();
    }

    [RelayCommand(CanExecute = nameof(CanReinstall))]
    private async Task Reinstall()
    {
        IsReinstalling = true;
        (ExtensionToolViewModel Tool, string PackageFullName)[] targets = [];
        var reinstalled = new List<string>();

        try
        {
            await Try.Run(async () =>
            {
                var packages = await Task.Run(ExtensionPackages.GetInstalledPackages);
                ApplyInstalledPackages(packages);

                targets = InstalledTools
                    .Where(tool => tool.InstalledPackage is not null && !tool.IsBusy)
                    .Select(tool => (tool, tool.InstalledPackage!.FullName))
                    .ToArray();
                if (targets.Length == 0)
                    return;

                foreach (var (tool, _) in targets)
                    tool.IsBusy = true;

                foreach (var (tool, packageFullName) in targets)
                {
                    await tool.ReinstallPackageAsync(packageFullName);
                    reinstalled.Add(tool.DisplayName);
                }

                Messenger.Send(new Notification(
                    "Success",
                    $"[ {string.Join(", ", reinstalled)} ] Reinstalled",
                    NotificationType.Success));
            });

            if (reinstalled.Count > 0)
                await Messenger.Send(new ReloadMessage()).Response;
        }
        finally
        {
            foreach (var (tool, _) in targets)
                tool.IsBusy = false;

            IsReinstalling = false;
        }
    }
}
