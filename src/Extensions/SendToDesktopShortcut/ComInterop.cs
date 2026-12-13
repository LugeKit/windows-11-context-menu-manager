using System.Runtime.InteropServices;
using System.Runtime.InteropServices.Marshalling;

namespace SendToDesktopShortcut;

[GeneratedComInterface]
[Guid("00000001-0000-0000-C000-000000000046")]
[InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
internal partial interface IClassFactory
{
    [PreserveSig]
    int CreateInstance(nint pUnkOuter, in Guid riid, out nint ppvObject);

    [PreserveSig]
    int LockServer(int fLock);
}

[GeneratedComInterface]
[Guid("a08ce4d0-fa25-44ab-b57c-c7b1c323e0b9")]
[InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
internal partial interface IExplorerCommand
{
    [PreserveSig]
    int GetTitle(nint psiItemArray, out nint ppszName);

    [PreserveSig]
    int GetIcon(nint psiItemArray, out nint ppszIcon);

    [PreserveSig]
    int GetToolTip(nint psiItemArray, out nint ppszInfotip);

    [PreserveSig]
    int GetCanonicalName(out Guid pguidCommandName);

    [PreserveSig]
    int GetState(nint psiItemArray, int fOkToBeSlow, out uint pCmdState);

    [PreserveSig]
    int Invoke(nint psiItemArray, nint pbc);

    [PreserveSig]
    int GetFlags(out uint pFlags);

    [PreserveSig]
    int EnumSubCommands(out nint ppEnum);
}

internal static partial class NativeCom
{
    public const int SOk = 0;
    public const int SFalse = 1;
    public const int ENotImpl = unchecked((int)0x80004001);
    public const int ENoInterface = unchecked((int)0x80004002);
    public const int EFail = unchecked((int)0x80004005);
    public const int ClassENoAggregation = unchecked((int)0x80040110);

    public const uint CoInitApartmentThreaded = 0x2;
    public const uint ClsCtxInprocServer = 0x1;
    public const uint ClsCtxLocalServer = 0x4;
    public const uint RegClsMultipleUse = 0x1;
    public const uint WmQuit = 0x0012;
    public const uint SigdnFileSysPath = 0x80058000;

    private const uint RrfRtRegDword = 0x00000010;
    private const string PersonalizeSubKey = @"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize";
    private static readonly nint HkeyCurrentUser = new(unchecked((int)0x80000001));

    public static readonly Guid IidIUnknown = new("00000000-0000-0000-C000-000000000046");
    public static readonly Guid IidIExplorerCommand = new("a08ce4d0-fa25-44ab-b57c-c7b1c323e0b9");
    public static readonly Guid ClsidShellLink = new("00021401-0000-0000-C000-000000000046");
    public static readonly Guid IidIShellLinkW = new("000214F9-0000-0000-C000-000000000046");
    public static readonly Guid IidIPersistFile = new("0000010b-0000-0000-C000-000000000046");

    [StructLayout(LayoutKind.Sequential)]
    public struct Msg
    {
        public nint Hwnd;
        public uint Message;
        public nuint WParam;
        public nint LParam;
        public uint Time;
        public int PtX;
        public int PtY;
    }

    [LibraryImport("ole32.dll")]
    public static partial int CoInitializeEx(nint pvReserved, uint dwCoInit);

    [LibraryImport("ole32.dll")]
    public static partial void CoUninitialize();

    [LibraryImport("ole32.dll")]
    public static partial int CoRegisterClassObject(
        in Guid rclsid,
        nint pUnk,
        uint dwClsContext,
        uint flags,
        out uint lpdwRegister);

    [LibraryImport("ole32.dll")]
    public static partial int CoRevokeClassObject(uint dwRegister);

    [LibraryImport("ole32.dll")]
    public static partial int CoCreateInstance(
        in Guid rclsid,
        nint pUnkOuter,
        uint dwClsContext,
        in Guid riid,
        out nint ppv);

    [LibraryImport("user32.dll")]
    public static partial int GetMessageW(out Msg lpMsg, nint hWnd, uint wMsgFilterMin, uint wMsgFilterMax);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool TranslateMessage(in Msg lpMsg);

    [LibraryImport("user32.dll")]
    public static partial nint DispatchMessageW(in Msg lpMsg);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool PostThreadMessageW(uint idThread, uint msg, nuint wParam, nint lParam);

    [LibraryImport("kernel32.dll")]
    public static partial uint GetCurrentThreadId();

    [LibraryImport("advapi32.dll", StringMarshalling = StringMarshalling.Utf16)]
    private static partial int RegGetValueW(
        nint hkey,
        string lpSubKey,
        string lpValue,
        uint dwFlags,
        out uint pdwType,
        out uint pvData,
        ref uint pcbData);

    public static bool IsSystemDarkMode()
    {
        uint dataSize = sizeof(uint);
        var status = RegGetValueW(
            HkeyCurrentUser,
            PersonalizeSubKey,
            "AppsUseLightTheme",
            RrfRtRegDword,
            out _,
            out var value,
            ref dataSize);

        return status == 0 && value == 0;
    }

    public static unsafe List<string> ExtractFileSystemPaths(nint shellItemArrayPtr)
    {
        var paths = new List<string>();
        if (shellItemArrayPtr == nint.Zero)
            return paths;

        var arrayVtable = *(nint**)shellItemArrayPtr;
        var getCount = (delegate* unmanaged[Stdcall]<nint, uint*, int>)arrayVtable[7];
        var getItemAt = (delegate* unmanaged[Stdcall]<nint, uint, nint*, int>)arrayVtable[8];

        uint count = 0;
        if (getCount(shellItemArrayPtr, &count) != SOk)
            return paths;

        for (uint i = 0; i < count; i++)
        {
            nint itemPtr = nint.Zero;
            if (getItemAt(shellItemArrayPtr, i, &itemPtr) != SOk || itemPtr == nint.Zero)
                continue;

            try
            {
                var itemVtable = *(nint**)itemPtr;
                var getDisplayName = (delegate* unmanaged[Stdcall]<nint, uint, nint*, int>)itemVtable[5];
                nint namePtr = nint.Zero;
                if (getDisplayName(itemPtr, SigdnFileSysPath, &namePtr) != SOk || namePtr == nint.Zero)
                    continue;

                try
                {
                    var path = Marshal.PtrToStringUni(namePtr);
                    if (!string.IsNullOrWhiteSpace(path))
                        paths.Add(path);
                }
                finally
                {
                    Marshal.FreeCoTaskMem(namePtr);
                }
            }
            finally
            {
                Marshal.Release(itemPtr);
            }
        }

        return paths;
    }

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
