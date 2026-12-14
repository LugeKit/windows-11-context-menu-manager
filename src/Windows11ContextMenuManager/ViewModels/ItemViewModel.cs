using System.Diagnostics;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using CommunityToolkit.Mvvm.Messaging;
using Windows11ContextMenuManager.Core;
using Windows11ContextMenuManager.Helpers;

namespace Windows11ContextMenuManager.ViewModels;

public partial class ItemViewModel : ObservableRecipient
{
    private readonly Extension? _packageExtension;
    private readonly BuiltInMenuItem? _builtInItem;
    private readonly Lazy<Task<IImage?>> _logo;

    [ObservableProperty]
    private bool _isEnabled;

    [ObservableProperty]
    private bool _isExpanded;

    public string Id { get; }

    public string DisplayName { get; }

    public string? ActionTitle { get; }

    public string? HeaderSuffix { get; }

    public IReadOnlyList<string> ContextMenuTypes { get; }

    public bool HasPackageActions => _packageExtension is not null;

    public Task<IImage?> Logo => _logo.Value;

    public ItemViewModel(Extension info)
    {
        _packageExtension = info;
        Id = info.Id;
        DisplayName = info.Package.DisplayName;
        ActionTitle = info.LocalizedTitle ?? info.ContextMenus.FirstOrDefault()?.Id;
        HeaderSuffix = string.IsNullOrWhiteSpace(ActionTitle) ? null : ActionTitle;
        ContextMenuTypes = info.ContextMenus
            .Select(x => x.Type)
            .Where(x => !string.IsNullOrWhiteSpace(x))
            .Select(x => x!)
            .ToArray();
        IsEnabled = GetIsEnabled();
        _logo = new Lazy<Task<IImage?>>(() => Task.Run<IImage?>(() => LoadLogo(info)));
    }

    public ItemViewModel(BuiltInMenuItem item)
    {
        _builtInItem = item;
        Id = item.Id;
        DisplayName = item.DisplayName;
        ActionTitle = item.VerbId;
        ContextMenuTypes = item.Types;
        IsEnabled = GetIsEnabled();
        _logo = new Lazy<Task<IImage?>>(() => Task.FromResult<IImage?>(
            SystemMenuIconImage.Get(item.IconAssetName, item.IconGlyph)));
    }

    public bool HasSameMetadata(ItemViewModel other)
    {
        if (_packageExtension is not null && other._packageExtension is not null)
            return HasSameExtensionMetadata(_packageExtension, other._packageExtension);

        if (_builtInItem is not null && other._builtInItem is not null)
            return HasSameBuiltInMetadata(_builtInItem, other._builtInItem);

        return false;
    }

    public void SyncIsEnabled()
    {
        IsEnabled = GetIsEnabled();
    }

    public bool MatchesSearch(string search)
    {
        if (Contains(DisplayName) ||
            Contains(ActionTitle) ||
            Contains(Id) ||
            ContextMenuTypes.Any(Contains))
        {
            return true;
        }

        if (_packageExtension is { } ext)
        {
            return Contains(ext.Package.FamilyName) ||
                   Contains(ext.Package.InstallPath) ||
                   Contains(ext.ComServer.DisplayName) ||
                   Contains(ext.ComServer.Path) ||
                   ext.ContextMenus.Any(m => Contains(m.Id));
        }

        return false;

        bool Contains(string? val) => val?.Contains(search, StringComparison.OrdinalIgnoreCase) == true;
    }

    [RelayCommand]
    private void UpdateIsEnabled()
    {
        Try.Run(() =>
        {
            if (_builtInItem is { } builtIn)
            {
                BuiltInMenus.SetEnabled(builtIn, IsEnabled);
            }
            else if (IsEnabled)
            {
                foreach (var blocks in Blocks.GetScopes())
                    blocks.Remove(Id);
            }
            else
            {
                Blocks.User.Add(Id);
            }
        });
        IsEnabled = GetIsEnabled();
        Messenger.Send(new ItemEnabledChangedMessage());
    }

    [RelayCommand]
    private void OpenFileLocation()
    {
        if (_packageExtension is { Package.InstallPath: var path })
            Start(path);
    }

    [RelayCommand]
    private void AppSettings()
    {
        if (HasPackageActions)
            Start("ms-settings:appsfeatures-app");
    }

    [RelayCommand]
    private void MicrosoftStore()
    {
        if (_packageExtension is { Package.FamilyName: var familyName })
            Start($"ms-windows-store://pdp?PFN={familyName}");
    }

    [RelayCommand]
    private async Task Uninstall()
    {
        if (_packageExtension is not { Package.FullName: var fullName })
            return;

        await Try.Run(async () =>
        {
            var info = new ProcessStartInfo
            {
                FileName = "powershell",
                UseShellExecute = true
            };
            info.ArgumentList.Add("-c");
            info.ArgumentList.Add($"Remove-AppxPackage {fullName} -Confirm");
            using var process = Process.Start(info);
            await (process?.WaitForExitAsync() ?? Task.CompletedTask);
            await Messenger.Send(new ReloadMessage()).Response;
        });
    }

    private bool GetIsEnabled()
    {
        if (_builtInItem is { } builtIn)
            return BuiltInMenus.IsEnabled(builtIn);

        return !Blocks.GetScopes().Any(x => x.Contains(Id));
    }

    private static bool HasSameExtensionMetadata(Extension a, Extension b) =>
        string.Equals(a.Id, b.Id, StringComparison.Ordinal) &&
        a.Package == b.Package &&
        a.ComServer == b.ComServer &&
        string.Equals(a.LocalizedTitle, b.LocalizedTitle, StringComparison.Ordinal) &&
        a.CommandIcon == b.CommandIcon &&
        a.ContextMenus.SequenceEqual(b.ContextMenus);

    private static bool HasSameBuiltInMetadata(BuiltInMenuItem a, BuiltInMenuItem b) =>
        string.Equals(a.Id, b.Id, StringComparison.Ordinal) &&
        string.Equals(a.DisplayName, b.DisplayName, StringComparison.Ordinal) &&
        string.Equals(a.VerbId, b.VerbId, StringComparison.Ordinal) &&
        string.Equals(a.IconAssetName, b.IconAssetName, StringComparison.Ordinal) &&
        string.Equals(a.IconGlyph, b.IconGlyph, StringComparison.Ordinal) &&
        a.ShellSubKeyPaths.SequenceEqual(b.ShellSubKeyPaths) &&
        a.Types.SequenceEqual(b.Types);

    private static Bitmap? LoadLogo(Extension info)
    {
        if (info.CommandIcon is { } commandIcon &&
            ShellIconLoader.LoadFromLocation(commandIcon) is { } commandBitmap)
        {
            return commandBitmap;
        }

        return ShellIconLoader.LoadBitmapFile(info.Package.Logo);
    }

    [RelayCommand]
    private async Task CopyDisplayName(Visual sender)
    {
        if (TopLevel.GetTopLevel(sender)?.Clipboard is { } clipboard)
            await clipboard.SetTextAsync(DisplayName);
    }

    private static void Start(string cmd)
    {
        Try.Run(() =>
        {
            using var _ = Process.Start(new ProcessStartInfo { FileName = cmd, UseShellExecute = true });
        });
    }
}
