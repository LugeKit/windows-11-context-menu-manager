using System.Runtime.InteropServices;
using System.Runtime.InteropServices.Marshalling;

namespace SendToDesktopShortcut;

[GeneratedComClass]
internal sealed partial class DesktopShortcutCommand : IExplorerCommand
{
    public static readonly Guid CommandClsid = new("D4B2F6A1-8E3C-4A91-B5D2-7C9E1F3A4B01");

    private const string MenuTitle = "Send to Desktop";
    private const uint EcsEnabled = 0x0;
    private const uint EcfDefault = 0x0;

    private readonly ServerLifetime _lifetime;

    public DesktopShortcutCommand(ServerLifetime lifetime)
    {
        _lifetime = lifetime;
    }

    public int GetTitle(nint psiItemArray, out nint ppszName)
    {
        _lifetime.Touch();
        ppszName = Marshal.StringToCoTaskMemUni(MenuTitle);
        return NativeCom.SOk;
    }

    public int GetIcon(nint psiItemArray, out nint ppszIcon)
    {
        _lifetime.Touch();
        var iconPath = ResolveIconPath();
        ppszIcon = iconPath is not null
            ? Marshal.StringToCoTaskMemUni($"{iconPath},0")
            : Marshal.StringToCoTaskMemUni("imageres.dll,-183");
        return NativeCom.SOk;
    }

    private static string? ResolveIconPath()
    {
        var assetsDir = Path.Join(AppContext.BaseDirectory, "Assets");
        var preferred = Path.Join(assetsDir, NativeCom.IsSystemDarkMode() ? "shortcut-dark.ico" : "shortcut.ico");
        if (File.Exists(preferred))
            return preferred;

        var fallback = Path.Join(assetsDir, "shortcut.ico");
        return File.Exists(fallback) ? fallback : null;
    }

    public int GetToolTip(nint psiItemArray, out nint ppszInfotip)
    {
        _lifetime.Touch();
        ppszInfotip = nint.Zero;
        return NativeCom.ENotImpl;
    }

    public int GetCanonicalName(out Guid pguidCommandName)
    {
        _lifetime.Touch();
        pguidCommandName = CommandClsid;
        return NativeCom.SOk;
    }

    public int GetState(nint psiItemArray, int fOkToBeSlow, out uint pCmdState)
    {
        _lifetime.Touch();
        pCmdState = EcsEnabled;
        return NativeCom.SOk;
    }

    public int Invoke(nint psiItemArray, nint pbc)
    {
        using var _ = _lifetime.EnterOperation();

        try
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
        catch (Exception)
        {
            return NativeCom.EFail;
        }
    }

    public int GetFlags(out uint pFlags)
    {
        _lifetime.Touch();
        pFlags = EcfDefault;
        return NativeCom.SOk;
    }

    public int EnumSubCommands(out nint ppEnum)
    {
        _lifetime.Touch();
        ppEnum = nint.Zero;
        return NativeCom.ENotImpl;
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

[GeneratedComClass]
internal sealed partial class DesktopShortcutClassFactory : IClassFactory
{
    private readonly StrategyBasedComWrappers _wrappers;
    private readonly ServerLifetime _lifetime;

    public DesktopShortcutClassFactory(StrategyBasedComWrappers wrappers, ServerLifetime lifetime)
    {
        _wrappers = wrappers;
        _lifetime = lifetime;
    }

    public int CreateInstance(nint pUnkOuter, in Guid riid, out nint ppvObject)
    {
        _lifetime.Touch();
        ppvObject = nint.Zero;

        if (pUnkOuter != nint.Zero)
            return NativeCom.ClassENoAggregation;

        if (riid != NativeCom.IidIExplorerCommand && riid != NativeCom.IidIUnknown)
            return NativeCom.ENoInterface;

        var command = new DesktopShortcutCommand(_lifetime);
        var unknownPtr = _wrappers.GetOrCreateComInterfaceForObject(command, CreateComInterfaceFlags.None);
        try
        {
            return Marshal.QueryInterface(unknownPtr, in riid, out ppvObject);
        }
        finally
        {
            Marshal.Release(unknownPtr);
        }
    }

    public int LockServer(int fLock)
    {
        if (fLock != 0)
            _lifetime.AddLock();
        else
            _lifetime.ReleaseLock();
        return NativeCom.SOk;
    }
}
