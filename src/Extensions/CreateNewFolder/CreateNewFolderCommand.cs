using System.Runtime.InteropServices;
using System.Runtime.InteropServices.Marshalling;

namespace Windows11ContextMenuManager.Extensions;

[GeneratedComInterface]
[Guid("FC4801A3-2BA9-11CF-A229-00AA003D7352")]
internal partial interface IObjectWithSite
{
    [PreserveSig]
    int SetSite([MarshalUsing(typeof(ComInterfaceMarshaller<object>))] object? site);

    [PreserveSig]
    int GetSite(in Guid riid, out nint result);
}

internal sealed partial class ExplorerCommand : IObjectWithSite
{
    public static readonly Guid CommandClsid = new("9F443A27-E1D2-4B5A-8320-D39FAD63AD24");
    private const string MenuTitle = "Create New Folder";
    private const string ChineseMenuTitle = "新文件夹";
    private const string IconName = "folder";
    private const string FallbackIcon = "shell32.dll,3";

    private object? _site;

    public int SetSite(object? site)
    {
        _site = site;
        return NativeCom.SOk;
    }

    public unsafe int GetSite(in Guid riid, out nint result)
    {
        result = 0;
        if (_site is null)
            return NativeCom.EFail;

        var site = ComInterfaceMarshaller<object>.ConvertToUnmanaged(_site);
        try
        {
            return Marshal.QueryInterface((nint)site, in riid, out result);
        }
        finally
        {
            ComInterfaceMarshaller<object>.Free(site);
        }
    }

    private unsafe int InvokeCore(nint psiItemArray)
    {
        var site = ComInterfaceMarshaller<object>.ConvertToUnmanaged(_site);
        try
        {
            // Background commands can have no selection. Use the invoking view in that case.
            var paths = NativeCom.ExtractFileSystemPaths(psiItemArray);
            var folder = paths.Count switch
            {
                0 when site != null => NativeCom.GetViewFolder((nint)site),
                1 => paths[0],
                _ => null
            };
            if (!Directory.Exists(folder))
                return NativeCom.EFail;

            return NativeCom.CreateNewFolder(folder, (nint)site);
        }
        finally
        {
            ComInterfaceMarshaller<object>.Free(site);
        }
    }
}
