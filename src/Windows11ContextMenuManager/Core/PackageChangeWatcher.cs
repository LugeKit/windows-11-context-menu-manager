using Microsoft.Win32;
using Microsoft.Win32.SafeHandles;
using System.Runtime.InteropServices;
using System.Security;
using System.Security.AccessControl;

namespace Windows11ContextMenuManager.Core;

public sealed partial class PackageChangeWatcher : IDisposable
{
    private const string PackagesRegistryPath =
        @"Software\Classes\Local Settings\Software\Microsoft\Windows\CurrentVersion\AppModel\Repository\Packages";

    private const uint RegNotifyChangeName = 0x00000001;
    private const int DebounceMilliseconds = 350;

    private readonly ManualResetEvent _stopEvent = new(false);
    private readonly Thread _watcherThread;
    private bool _disposed;

    public event Action? PackagesChanged;

    [LibraryImport("advapi32.dll")]
    private static partial int RegNotifyChangeKeyValue(
        SafeRegistryHandle hKey,
        [MarshalAs(UnmanagedType.Bool)] bool bWatchSubtree,
        uint dwNotifyFilter,
        SafeWaitHandle hEvent,
        [MarshalAs(UnmanagedType.Bool)] bool fAsynchronous);

    public PackageChangeWatcher()
    {
        _watcherThread = new Thread(WatchLoop)
        {
            Name = "PackageChangeWatcher",
            IsBackground = true
        };
        _watcherThread.Start();
    }

    private void WatchLoop()
    {
        RegistryKey? key;
        try
        {
            key = Registry.CurrentUser.OpenSubKey(PackagesRegistryPath, RegistryKeyPermissionCheck.Default, RegistryRights.Notify);
        }
        catch (Exception ex) when (ex is SecurityException or UnauthorizedAccessException or IOException)
        {
            // Window activation still checks installed extensions when watching is unavailable.
            return;
        }

        if (key is null)
            return;

        using var packages = key;
        using var changed = new AutoResetEvent(false);
        WaitHandle[] handles = [_stopEvent, changed];
        while (RegNotifyChangeKeyValue(packages.Handle, false, RegNotifyChangeName, changed.SafeWaitHandle, true) == 0)
        {
            if (WaitHandle.WaitAny(handles) == 0 || _stopEvent.WaitOne(DebounceMilliseconds))
                break;

            PackagesChanged?.Invoke();
        }
    }

    public void Dispose()
    {
        if (_disposed)
            return;

        _disposed = true;
        _stopEvent.Set();
        _watcherThread.Join();
        _stopEvent.Dispose();
    }
}
