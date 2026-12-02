using System.Windows;

namespace AspectSnap;

public partial class App : System.Windows.Application
{
    private const string MutexName = @"Local\AspectSnap_SingleInstance_Mutex";
    private const string ShowEventName = @"Local\AspectSnap_ShowWindow_Event";

    private Mutex? _instanceMutex;
    private EventWaitHandle? _showEvent;
    private ManualResetEventSlim? _exitEvent;
    private bool _ownsMutex;

    protected override void OnStartup(StartupEventArgs e)
    {
        bool createdNew;
        try
        {
            _instanceMutex = new Mutex(initiallyOwned: true, MutexName, out createdNew);
        }
        catch (AbandonedMutexException ex)
        {
            _instanceMutex = ex.Mutex;
            createdNew = true;
        }

        if (!createdNew)
        {
            SignalExistingInstance();
            _instanceMutex?.Dispose();
            _instanceMutex = null;
            Shutdown();
            return;
        }

        _ownsMutex = true;
        _showEvent = new EventWaitHandle(initialState: false, EventResetMode.AutoReset, ShowEventName);
        _exitEvent = new ManualResetEventSlim(false);

        base.OnStartup(e);

        var mainWindow = new MainWindow();
        MainWindow = mainWindow;
        mainWindow.Show();

        StartShowSignalListener(mainWindow);
    }

    private void StartShowSignalListener(MainWindow mainWindow)
    {
        var showEvent = _showEvent;
        var exitEvent = _exitEvent;
        if (showEvent is null || exitEvent is null) return;

        var waitHandles = new WaitHandle[] { showEvent, exitEvent.WaitHandle };
        var listener = new Thread(() =>
        {
            while (true)
            {
                int index = WaitHandle.WaitAny(waitHandles);
                if (index == 1)
                {
                    break;
                }

                Dispatcher.InvokeAsync(() =>
                {
                    if (Current?.MainWindow is MainWindow mw)
                    {
                        mw.BringToFrontAndShow();
                    }
                    else
                    {
                        mainWindow.BringToFrontAndShow();
                    }
                });
            }
        })
        {
            IsBackground = true,
            Name = "AspectSnap.SingleInstanceListener"
        };
        listener.Start();
    }

    private static void SignalExistingInstance()
    {
        for (int attempt = 0; attempt < 5; attempt++)
        {
            if (EventWaitHandle.TryOpenExisting(ShowEventName, out var existingEvent))
            {
                using (existingEvent)
                {
                    existingEvent.Set();
                }
                return;
            }
            Thread.Sleep(40);
        }
    }

    protected override void OnExit(ExitEventArgs e)
    {
        _exitEvent?.Set();
        _showEvent?.Dispose();
        _exitEvent?.Dispose();

        if (_ownsMutex && _instanceMutex is not null)
        {
            try
            {
                _instanceMutex.ReleaseMutex();
            }
            catch (ApplicationException)
            {
                // Ignore if already released.
            }
        }

        _instanceMutex?.Dispose();
        base.OnExit(e);
    }
}
