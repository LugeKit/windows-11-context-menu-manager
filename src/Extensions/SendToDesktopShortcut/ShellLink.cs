using System.Runtime.InteropServices;

namespace Windows11ContextMenuManager.Extensions;

internal static partial class NativeCom
{
    private const uint ClsCtxInprocServer = 0x1;
    private static readonly Guid ClsidShellLink = new("00021401-0000-0000-C000-000000000046");
    private static readonly Guid IidIShellLinkW = new("000214F9-0000-0000-C000-000000000046");
    private static readonly Guid IidIPersistFile = new("0000010b-0000-0000-C000-000000000046");

    [LibraryImport("ole32.dll")]
    private static partial int CoCreateInstance(
        in Guid rclsid,
        nint pUnkOuter,
        uint dwClsContext,
        in Guid riid,
        out nint ppv);

    public static unsafe void CreateShortcutFile(string shortcutPath, string targetPath, string? workingDirectory)
    {
        var hr = CoCreateInstance(
            in ClsidShellLink,
            nint.Zero,
            ClsCtxInprocServer,
            in IidIShellLinkW,
            out var shellLinkPtr);
        if (hr != SOk || shellLinkPtr == nint.Zero)
            Marshal.ThrowExceptionForHR(hr);

        try
        {
            var linkVtable = *(nint**)shellLinkPtr;
            var setWorkingDirectory = (delegate* unmanaged[Stdcall]<nint, char*, int>)linkVtable[9];
            var setPath = (delegate* unmanaged[Stdcall]<nint, char*, int>)linkVtable[20];

            fixed (char* targetPtr = targetPath)
            {
                var setPathHr = setPath(shellLinkPtr, targetPtr);
                if (setPathHr != SOk)
                    Marshal.ThrowExceptionForHR(setPathHr);
            }

            if (!string.IsNullOrWhiteSpace(workingDirectory))
            {
                fixed (char* workDirPtr = workingDirectory)
                {
                    setWorkingDirectory(shellLinkPtr, workDirPtr);
                }
            }

            var persistHr = Marshal.QueryInterface(shellLinkPtr, in IidIPersistFile, out var persistFilePtr);
            if (persistHr != SOk || persistFilePtr == nint.Zero)
                Marshal.ThrowExceptionForHR(persistHr);

            try
            {
                var persistVtable = *(nint**)persistFilePtr;
                var save = (delegate* unmanaged[Stdcall]<nint, char*, int, int>)persistVtable[6];
                fixed (char* shortcutPtr = shortcutPath)
                {
                    var saveHr = save(persistFilePtr, shortcutPtr, 1);
                    if (saveHr != SOk)
                        Marshal.ThrowExceptionForHR(saveHr);
                }
            }
            finally
            {
                Marshal.Release(persistFilePtr);
            }
        }
        finally
        {
            Marshal.Release(shellLinkPtr);
        }
    }
}
