namespace Windows11ContextMenuManager.Core;

public sealed record BuiltInExtensionSpec(
    string Id,
    string PackageName,
    string DisplayName,
    string[] ContextMenuTypes,
    Uri PackageAssetUri,
    Uri? IconAssetUri,
    Uri? DarkIconAssetUri = null);

public static class BuiltInExtensions
{
    public static IReadOnlyList<BuiltInExtensionSpec> Catalog { get; } =
    [
        new(
            Id: "send-to-desktop-shortcut",
            PackageName: "W11CMM.SendToDesktopShortcut",
            DisplayName: "Send to Desktop",
            ContextMenuTypes: ["File: *", "Directory"],
            PackageAssetUri: new Uri("avares://Windows11ContextMenuManager/Assets/Extensions/SendToDesktopShortcut.msix"),
            IconAssetUri: new Uri("avares://Windows11ContextMenuManager/Assets/Extensions/SendToDesktopShortcut.png"),
            DarkIconAssetUri: new Uri("avares://Windows11ContextMenuManager/Assets/Extensions/SendToDesktopShortcut-dark.png"))
    ];
}
