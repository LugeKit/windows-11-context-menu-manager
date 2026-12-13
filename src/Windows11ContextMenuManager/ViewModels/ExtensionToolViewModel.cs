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
    [NotifyPropertyChangedFor(nameof(CanInstall))]
    [NotifyPropertyChangedFor(nameof(InstallButtonText))]
    private bool _isInstalled;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanInstall))]
    [NotifyPropertyChangedFor(nameof(CanUninstall))]
    private bool _isBusy;

    private InstalledExtensionPackage? _installedPackage;

    public BuiltInExtensionSpec Spec { get; }

    public string Id => Spec.Id;

    public string DisplayName => Spec.DisplayName;

    public string PackageName => Spec.PackageName;

    public IReadOnlyList<string> ContextMenuTypes => Spec.ContextMenuTypes;

    public Bitmap? Logo => IsDarkTheme()
        ? (_darkLogo.Value ?? _lightLogo.Value)
        : (_lightLogo.Value ?? _darkLogo.Value);

    public bool CanInstall => !IsInstalled && !IsBusy;

    public bool CanUninstall => IsInstalled && !IsBusy;

    public string InstallButtonText => IsInstalled ? "Installed" : "Install";

    public ExtensionToolViewModel(BuiltInExtensionSpec spec)
    {
        Spec = spec;
        _lightLogo = new Lazy<Bitmap?>(() => LoadLogo(spec.IconAssetUri));
        _darkLogo = new Lazy<Bitmap?>(() => LoadLogo(spec.DarkIconAssetUri));

        if (Application.Current is { } app)
            app.ActualThemeVariantChanged += OnThemeVariantChanged;
    }

    public void UpdateInstalledState(InstalledExtensionPackage? installed)
    {
        _installedPackage = installed;
        IsInstalled = installed is not null;
        OnPropertyChanged(nameof(CanUninstall));
    }

    [RelayCommand(CanExecute = nameof(CanInstall))]
    private async Task Install()
    {
        if (IsBusy || IsInstalled)
            return;

        IsBusy = true;
        InstallCommand.NotifyCanExecuteChanged();
        UninstallCommand.NotifyCanExecuteChanged();

        try
        {
            await Try.Run(async () =>
            {
                await ExtensionPackages.InstallAsync(Spec);
                Messenger.Send(new Notification(
                    "Success",
                    $"[ {DisplayName} ] Installed",
                    NotificationType.Success));
                Messenger.Send(new ReloadMessage());
            });
        }
        finally
        {
            IsBusy = false;
            InstallCommand.NotifyCanExecuteChanged();
            UninstallCommand.NotifyCanExecuteChanged();
        }
    }

    [RelayCommand(CanExecute = nameof(CanUninstall))]
    private async Task Uninstall()
    {
        if (IsBusy || _installedPackage is not { FullName: var fullName })
            return;

        IsBusy = true;
        InstallCommand.NotifyCanExecuteChanged();
        UninstallCommand.NotifyCanExecuteChanged();

        try
        {
            await Try.Run(async () =>
            {
                await ExtensionPackages.UninstallAsync(fullName);
                Messenger.Send(new Notification(
                    "Success",
                    $"[ {DisplayName} ] Uninstalled",
                    NotificationType.Success));
                Messenger.Send(new ReloadMessage());
            });
        }
        finally
        {
            IsBusy = false;
            InstallCommand.NotifyCanExecuteChanged();
            UninstallCommand.NotifyCanExecuteChanged();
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
