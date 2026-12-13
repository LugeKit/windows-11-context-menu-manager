using System.Runtime.InteropServices;
using System.Runtime.InteropServices.Marshalling;

namespace Windows11ContextMenuManager.Extensions;

internal static class Program
{
    [STAThread]
    private static int Main(string[] args)
    {
        var isComActivation = args.Any(a =>
            a.Equals("-Embedding", StringComparison.OrdinalIgnoreCase) ||
            a.Equals("/Embedding", StringComparison.OrdinalIgnoreCase));

        if (!isComActivation)
            return 0;

        var initHr = NativeCom.CoInitializeEx(nint.Zero, NativeCom.CoInitApartmentThreaded);
        if (initHr < 0)
            return initHr;

        uint registrationCookie = 0;
        nint factoryPtr = nint.Zero;
        using var lifetime = new ServerLifetime(NativeCom.GetCurrentThreadId());

        try
        {
            var wrappers = new StrategyBasedComWrappers();
            var factory = new ExplorerCommandClassFactory(wrappers, lifetime);
            factoryPtr = wrappers.GetOrCreateComInterfaceForObject(factory, CreateComInterfaceFlags.None);

            var clsid = ExplorerCommand.CommandClsid;
            var regHr = NativeCom.CoRegisterClassObject(
                in clsid,
                factoryPtr,
                NativeCom.ClsCtxLocalServer,
                NativeCom.RegClsMultipleUse,
                out registrationCookie);

            if (regHr < 0)
                return regHr;

            lifetime.StartMonitor();

            while (NativeCom.GetMessageW(out var msg, nint.Zero, 0, 0) > 0)
            {
                NativeCom.TranslateMessage(in msg);
                NativeCom.DispatchMessageW(in msg);
            }

            return 0;
        }
        finally
        {
            if (registrationCookie != 0)
                NativeCom.CoRevokeClassObject(registrationCookie);

            if (factoryPtr != nint.Zero)
                Marshal.Release(factoryPtr);

            NativeCom.CoUninitialize();
        }
    }
}

internal sealed class ServerLifetime : IDisposable
{
    private static readonly TimeSpan IdleTimeout = TimeSpan.FromSeconds(25);
    private static readonly TimeSpan PostInvokeTimeout = TimeSpan.FromSeconds(4);

    private readonly uint _mainThreadId;
    private readonly Timer _timer;
    private long _lastActivityUtcTicks = DateTime.UtcNow.Ticks;
    private int _activeOperations;
    private int _serverLocks;
    private bool _hasCompletedInvoke;

    public ServerLifetime(uint mainThreadId)
    {
        _mainThreadId = mainThreadId;
        _timer = new Timer(OnTimerTick, null, Timeout.Infinite, Timeout.Infinite);
    }

    public void StartMonitor()
    {
        _timer.Change(TimeSpan.FromSeconds(2), TimeSpan.FromSeconds(2));
    }

    public void Touch()
    {
        Volatile.Write(ref _lastActivityUtcTicks, DateTime.UtcNow.Ticks);
    }

    public void AddLock()
    {
        Interlocked.Increment(ref _serverLocks);
        Touch();
    }

    public void ReleaseLock()
    {
        Interlocked.Decrement(ref _serverLocks);
        Touch();
    }

    public IDisposable EnterOperation()
    {
        Interlocked.Increment(ref _activeOperations);
        Touch();
        return new OperationScope(this);
    }

    private void ExitOperation()
    {
        _hasCompletedInvoke = true;
        Touch();
        Interlocked.Decrement(ref _activeOperations);
    }

    private void OnTimerTick(object? state)
    {
        if (Volatile.Read(ref _activeOperations) > 0 || Volatile.Read(ref _serverLocks) > 0)
            return;

        var elapsed = DateTime.UtcNow - new DateTime(Volatile.Read(ref _lastActivityUtcTicks), DateTimeKind.Utc);
        var timeout = _hasCompletedInvoke ? PostInvokeTimeout : IdleTimeout;
        if (elapsed >= timeout)
        {
            _timer.Change(Timeout.Infinite, Timeout.Infinite);
            NativeCom.PostThreadMessageW(_mainThreadId, NativeCom.WmQuit, 0, nint.Zero);
        }
    }

    public void Dispose()
    {
        _timer.Dispose();
    }

    private sealed class OperationScope(ServerLifetime owner) : IDisposable
    {
        public void Dispose() => owner.ExitOperation();
    }
}
