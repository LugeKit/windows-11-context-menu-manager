using Avalonia;
using Avalonia.Controls.Notifications;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using Avalonia.Styling;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using CommunityToolkit.Mvvm.Messaging;
using Windows11ContextMenuManager.Core;
using Windows11ContextMenuManager.Helpers;

namespace Windows11ContextMenuManager.ViewModels;

public partial class ExtensionToolViewModel : ObservableRecipient
{
    private readonly Lazy<Bitmap?> _lightLogo;
    private readonly Lazy<Bitmap?> _darkLogo;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(InstallButtonText))]
    [NotifyCanExecuteChangedFor(nameof(InstallCommand), nameof(UninstallCommand))]
    private InstalledExtensionPackage? _installedPackage;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(InstallCommand), nameof(UninstallCommand))]
    private bool _isBusy;

    private BuiltInExtensionSpec Spec { get; }

    public string DisplayName => Spec.DisplayName;

    public string PackageName => Spec.PackageName;

    public IReadOnlyList<string> ContextMenuTypes => Spec.ContextMenuTypes;

    public Bitmap? Logo => IsDarkTheme()
        ? (_darkLogo.Value ?? _lightLogo.Value)
        : (_lightLogo.Value ?? _darkLogo.Value);

    private bool CanInstall => InstalledPackage is null && !IsBusy;

    private bool CanUninstall => InstalledPackage is not null && !IsBusy;

    public string InstallButtonText => InstalledPackage is null ? "Install" : "Installed";

    public ExtensionToolViewModel(BuiltInExtensionSpec spec)
    {
        Spec = spec;
        _lightLogo = new Lazy<Bitmap?>(() => LoadLogo(spec.IconAssetUri));
        _darkLogo = new Lazy<Bitmap?>(() => LoadLogo(spec.DarkIconAssetUri));

        if (Application.Current is { } app)
            app.ActualThemeVariantChanged += OnThemeVariantChanged;
    }

    internal Task ReinstallPackageAsync() =>
        ExtensionPackages.InstallAsync(Spec);

    [RelayCommand(CanExecute = nameof(CanInstall))]
    private Task Install() => RunOperation(async () =>
    {
        await ExtensionPackages.InstallAsync(Spec);
        return true;
    }, "Installed");

    [RelayCommand(CanExecute = nameof(CanUninstall))]
    private Task Uninstall()
    {
        if (InstalledPackage is not { FullName: var packageFullName })
            return Task.CompletedTask;

        return RunOperation(() => ExtensionPackages.UninstallAsync(packageFullName), "Uninstalled");
    }

    private async Task RunOperation(Func<Task<bool>> operation, string result)
    {
        IsBusy = true;
        try
        {
            await Try.Run(async () =>
            {
                if (await operation())
                    Messenger.Send(new Notification("Success", $"[ {DisplayName} ] {result}", NotificationType.Success));

                await Messenger.Send(new ReloadMessage()).Response;
            });
        }
        finally
        {
            IsBusy = false;
        }
    }

    private void OnThemeVariantChanged(object? sender, EventArgs e)
    {
        OnPropertyChanged(nameof(Logo));
    }

    private static bool IsDarkTheme() =>
        Application.Current?.ActualThemeVariant == ThemeVariant.Dark;

    private static Bitmap? LoadLogo(Uri? iconUri)
    {
        if (iconUri is null || !AssetLoader.Exists(iconUri))
            return null;

        try
        {
            using var stream = AssetLoader.Open(iconUri);
            return new Bitmap(stream);
        }
        catch (Exception)
        {
            return null;
        }
    }
}
