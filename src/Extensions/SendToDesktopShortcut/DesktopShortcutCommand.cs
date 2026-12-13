namespace Windows11ContextMenuManager.Extensions;

internal sealed partial class ExplorerCommand
{
    public static readonly Guid CommandClsid = new("D4B2F6A1-8E3C-4A91-B5D2-7C9E1F3A4B01");

    private const string MenuTitle = "Send to Desktop";
    private const string ChineseMenuTitle = "发送到桌面";
    private const string IconName = "shortcut";
    private const string FallbackIcon = "imageres.dll,-183";

    private static int InvokeCore(nint psiItemArray)
    {
        var targets = NativeCom.ExtractFileSystemPaths(psiItemArray);
        if (targets.Count == 0)
            return NativeCom.SOk;

        var desktopDir = Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);
        if (string.IsNullOrWhiteSpace(desktopDir))
            return NativeCom.EFail;

        foreach (var target in targets)
            CreateDesktopShortcut(desktopDir, target);

        return NativeCom.SOk;
    }

    private static void CreateDesktopShortcut(string desktopDir, string targetPath)
    {
        var trimmedPath = targetPath.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        var isDirectory = Directory.Exists(targetPath);

        var baseName = isDirectory
            ? Path.GetFileName(trimmedPath)
            : Path.GetFileNameWithoutExtension(trimmedPath);

        if (string.IsNullOrWhiteSpace(baseName))
            baseName = trimmedPath.Replace(":", "");

        var shortcutPath = GetUniqueShortcutPath(desktopDir, baseName);
        var workingDirectory = isDirectory
            ? targetPath
            : Path.GetDirectoryName(targetPath);

        NativeCom.CreateShortcutFile(shortcutPath, targetPath, workingDirectory);
    }

    private static string GetUniqueShortcutPath(string desktopDir, string baseName)
    {
        var candidate = Path.Join(desktopDir, $"{baseName}.lnk");
        if (!File.Exists(candidate))
            return candidate;

        for (var i = 2; ; i++)
        {
            candidate = Path.Join(desktopDir, $"{baseName} ({i}).lnk");
            if (!File.Exists(candidate))
                return candidate;
        }
    }
}
