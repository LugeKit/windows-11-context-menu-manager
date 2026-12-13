using System.Runtime.InteropServices;

namespace Windows11ContextMenuManager.Core;

public sealed partial class PackageChangeWatcher : IDisposable
{
    private const string PackagesRegistryPath =
        @"Software\Classes\Local Settings\Software\Microsoft\Windows\CurrentVersion\AppModel\Repository\Packages";

    private static readonly nint HkeyCurrentUser = unchecked((nint)0x80000001);
    private const uint KeyNotify = 0x0010;
    private const uint RegNotifyChangeName = 0x00000001;
    private const int DebounceMilliseconds = 350;

    private readonly ManualResetEventSlim _stopEvent = new(false);
    private readonly AutoResetEvent _registryEvent = new(false);
    private readonly Thread? _watcherThread;
    private bool _disposed;

    public event Action? PackagesChanged;

    [LibraryImport("advapi32.dll", StringMarshalling = StringMarshalling.Utf16)]
    private static partial int RegOpenKeyExW(
        nint hKey,
        string lpSubKey,
        uint ulOptions,
        uint samDesired,
        out nint phkResult);

    [LibraryImport("advapi32.dll")]
    private static partial int RegNotifyChangeKeyValue(
        nint hKey,
        [MarshalAs(UnmanagedType.Bool)] bool bWatchSubtree,
        uint dwNotifyFilter,
        nint hEvent,
        [MarshalAs(UnmanagedType.Bool)] bool fAsynchronous);

    [LibraryImport("advapi32.dll")]
    private static partial int RegCloseKey(nint hKey);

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
        if (RegOpenKeyExW(HkeyCurrentUser, PackagesRegistryPath, 0, KeyNotify, out var hKey) != 0 || hKey == nint.Zero)
            return;

        try
        {
            var waitHandles = new[] { _stopEvent.WaitHandle, _registryEvent };
            var eventHandle = _registryEvent.SafeWaitHandle.DangerousGetHandle();

            while (!_stopEvent.IsSet)
            {
                var status = RegNotifyChangeKeyValue(
                    hKey,
                    false,
                    RegNotifyChangeName,
                    eventHandle,
                    true);

                if (status != 0)
                    break;

                var signaled = WaitHandle.WaitAny(waitHandles);
                if (signaled == 0)
                    break;

                // Debounce bursts of registry updates during install/uninstall.
                if (_stopEvent.Wait(DebounceMilliseconds))
                    break;

                PackagesChanged?.Invoke();
            }
        }
        finally
        {
            RegCloseKey(hKey);
        }
    }

    public void Dispose()
    {
        if (_disposed)
            return;

        _disposed = true;
        _stopEvent.Set();
        _watcherThread?.Join(TimeSpan.FromSeconds(1));
        _registryEvent.Dispose();
        _stopEvent.Dispose();
    }
}
