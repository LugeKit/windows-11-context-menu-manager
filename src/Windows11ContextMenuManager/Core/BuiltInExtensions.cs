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
    public static IReadOnlyList<BuiltInExtensionSpec> Catalog { get; } = CreateCatalog();

    private static BuiltInExtensionSpec[] CreateCatalog()
    {
        var isChinese = ShellResources.IsChineseUiLanguage();

        return
        [
            new(
                Id: "create-new-folder",
                PackageName: "W11CMM.CreateNewFolder",
                DisplayName: isChinese ? "新文件夹" : "Create New Folder",
                ContextMenuTypes: [@"Directory\Background"],
                PackageAssetUri: new Uri("avares://Windows11ContextMenuManager/Assets/Extensions/CreateNewFolder.msix"),
                IconAssetUri: new Uri("avares://Windows11ContextMenuManager/Assets/Extensions/CreateNewFolder.png"),
                DarkIconAssetUri: new Uri("avares://Windows11ContextMenuManager/Assets/Extensions/CreateNewFolder-dark.png")),
            new(
                Id: "send-to-desktop-shortcut",
                PackageName: "W11CMM.SendToDesktopShortcut",
                DisplayName: isChinese ? "发送到桌面" : "Send to Desktop",
                ContextMenuTypes: ["File: *", "Directory"],
                PackageAssetUri: new Uri("avares://Windows11ContextMenuManager/Assets/Extensions/SendToDesktopShortcut.msix"),
                IconAssetUri: new Uri("avares://Windows11ContextMenuManager/Assets/Extensions/SendToDesktopShortcut.png"),
                DarkIconAssetUri: new Uri("avares://Windows11ContextMenuManager/Assets/Extensions/SendToDesktopShortcut-dark.png"))
        ];
    }
}
