using System.Runtime.InteropServices;
using System.Runtime.InteropServices.Marshalling;

namespace Windows11ContextMenuManager.Extensions;

[GeneratedComClass]
internal sealed partial class ExplorerCommand : IExplorerCommand
{
    private const uint EcsEnabled = 0x0;
    private const uint EcfDefault = 0x0;

    private readonly ServerLifetime _lifetime;

    public ExplorerCommand(ServerLifetime lifetime)
    {
        _lifetime = lifetime;
    }

    public int GetTitle(nint psiItemArray, out nint ppszName)
    {
        _lifetime.Touch();
        var title = NativeCom.IsChineseUiLanguage() ? ChineseMenuTitle : MenuTitle;
        ppszName = Marshal.StringToCoTaskMemUni(title);
        return NativeCom.SOk;
    }

    public int GetIcon(nint psiItemArray, out nint ppszIcon)
    {
        _lifetime.Touch();
        var assets = Path.Join(AppContext.BaseDirectory, "Assets");
        var path = Path.Join(assets, $"{IconName}-dark.ico");
        if (!NativeCom.IsSystemDarkMode() || !File.Exists(path))
            path = Path.Join(assets, $"{IconName}.ico");

        ppszIcon = Marshal.StringToCoTaskMemUni(File.Exists(path) ? $"{path},0" : FallbackIcon);
        return NativeCom.SOk;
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
            return InvokeCore(psiItemArray);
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
}

[GeneratedComClass]
internal sealed partial class ExplorerCommandClassFactory : IClassFactory
{
    private readonly StrategyBasedComWrappers _wrappers;
    private readonly ServerLifetime _lifetime;

    public ExplorerCommandClassFactory(StrategyBasedComWrappers wrappers, ServerLifetime lifetime)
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

        var command = new ExplorerCommand(_lifetime);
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
