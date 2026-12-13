using System.Runtime.InteropServices;

namespace Windows11ContextMenuManager.Extensions;

internal static partial class NativeCom
{
    private static readonly Guid IidFolderView = new("CDE725B0-CCC9-4519-917E-325D72FAB4CE");
    private static readonly Guid IidShellItem = new("43826D1E-E718-42EE-BC55-A1E261C37BFE");
    private static readonly Guid BhidSfViewObject = new("3981E226-F559-11D3-8E3A-00C04F6837D5");
    private static readonly Guid IidContextMenu = new("000214E4-0000-0000-C000-000000000046");

    [LibraryImport("shlwapi.dll")]
    private static partial int IUnknown_QueryService(nint site, in Guid service, in Guid iid, out nint view);

    [LibraryImport("shlwapi.dll")]
    private static partial int IUnknown_SetSite(nint target, nint site);

    [LibraryImport("shlwapi.dll")]
    private static partial int IUnknown_GetWindow(nint site, out nint hwnd);

    [LibraryImport("shell32.dll", StringMarshalling = StringMarshalling.Utf16)]
    private static partial int SHCreateItemFromParsingName(string path, nint context, in Guid iid, out nint item);

    [LibraryImport("user32.dll")]
    private static partial nint CreatePopupMenu();

    [LibraryImport("user32.dll")]
    private static partial int DestroyMenu(nint menu);

    [StructLayout(LayoutKind.Sequential)]
    private struct InvokeCommandInfo
    {
        public uint Size;
        public uint Mask;
        public nint Window;
        public nint Verb;
        public nint Parameters;
        public nint Directory;
        public int Show;
        public uint HotKey;
        public nint Icon;
    }

    public static unsafe string? GetViewFolder(nint site)
    {
        // SID_SFolderView is IID_IFolderView.
        if (IUnknown_QueryService(site, IidFolderView, IidFolderView, out var view) < 0)
            return null;

        try
        {
            var getFolder = (delegate* unmanaged[Stdcall]<nint, in Guid, out nint, int>)(*(nint**)view)[5];
            if (getFolder(view, IidShellItem, out var folder) < 0)
                return null;

            try
            {
                return GetFileSystemPath(folder);
            }
            finally
            {
                Marshal.Release(folder);
            }
        }
        finally
        {
            Marshal.Release(view);
        }
    }

    public static unsafe int CreateNewFolder(string path, nint site)
    {
        // Bind locally because the Explorer view lives in another process.
        var hr = SHCreateItemFromParsingName(path, 0, IidShellItem, out var item);
        if (hr < 0)
            return hr;

        try
        {
            var bindToHandler = (delegate* unmanaged[Stdcall]<nint, nint, in Guid, in Guid, out nint, int>)(*(nint**)item)[3];
            hr = bindToHandler(item, 0, BhidSfViewObject, IidContextMenu, out var menu);
            if (hr < 0)
                return hr;

            try
            {
                return InvokeNewFolder(menu, site);
            }
            finally
            {
                Marshal.Release(menu);
            }
        }
        finally
        {
            Marshal.Release(item);
        }
    }

    private static unsafe int InvokeNewFolder(nint menu, nint site)
    {
        var info = new InvokeCommandInfo { Size = (uint)sizeof(InvokeCommandInfo), Show = 1 };
        if (site != 0)
        {
            IUnknown_SetSite(menu, site);
            IUnknown_GetWindow(site, out info.Window);
        }

        // QueryContextMenu initializes the NewFolder verb even though no menu is shown.
        var popup = CreatePopupMenu();
        if (popup == 0)
            return EFail;

        try
        {
            var query = (delegate* unmanaged[Stdcall]<nint, nint, uint, uint, uint, uint, int>)(*(nint**)menu)[3];
            var hr = query(menu, popup, 0, 1, 32767, 0);
            if (hr < 0)
                return hr;

            return InvokeVerb(menu, info);
        }
        finally
        {
            DestroyMenu(popup);
        }
    }

    private static unsafe int InvokeVerb(nint menu, InvokeCommandInfo info)
    {
        const uint CmicMaskNoAsync = 0x100;
        info.Mask = CmicMaskNoAsync;

        fixed (byte* verb = "NewFolder"u8)
        {
            info.Verb = (nint)verb;
            var invoke = (delegate* unmanaged[Stdcall]<nint, InvokeCommandInfo*, int>)(*(nint**)menu)[4];
            return invoke(menu, &info);
        }
    }
}
