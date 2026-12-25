using System.Threading;
using System.Windows;

namespace StarlitNekoPet;

public partial class App : Application
{
    private const string MutexName = "StarlitNekoPet_SingleInstance_Mutex_v1";
    private const string SummonEventName = "StarlitNekoPet_Summon_Event_v1";

    private Mutex? _singleInstanceMutex;
    private EventWaitHandle? _summonEvent;
    private CancellationTokenSource? _summonCts;
    private MainWindow? _mainWindow;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        _singleInstanceMutex = new Mutex(true, MutexName, out bool isNewInstance);
        if (!isNewInstance)
        {
            try
            {
                if (EventWaitHandle.TryOpenExisting(SummonEventName, out var existing))
                {
                    using (existing)
                    {
                        existing.Set();
                    }
                    Shutdown();
                    return;
                }
            }
            catch
            {
                // Fallback to friendly notice below
            }

            MessageBox.Show(
                "星夜猫猫已经在你的桌面上啦～\n看看屏幕右下角或系统托盘哦！",
                "星夜猫耳桌宠",
                MessageBoxButton.OK,
                MessageBoxImage.Information);
            Shutdown();
            return;
        }

        _summonEvent = new EventWaitHandle(false, EventResetMode.AutoReset, SummonEventName);
        _summonCts = new CancellationTokenSource();
        StartSummonListener(_summonEvent, _summonCts.Token);

        _mainWindow = new MainWindow();
        if (!Dispatcher.HasShutdownStarted)
            _mainWindow.Show();
    }

    private void StartSummonListener(EventWaitHandle summonEvent, CancellationToken ct)
    {
        var thread = new Thread(() =>
        {
            WaitHandle[] handles = [summonEvent, ct.WaitHandle];
            while (!ct.IsCancellationRequested)
            {
                int signaled = WaitHandle.WaitAny(handles);
                if (signaled == 0)
                {
                    Dispatcher.BeginInvoke(() => _mainWindow?.SummonToDesktop());
                }
                else
                {
                    break;
                }
            }
        })
        {
            IsBackground = true,
            Name = "StarlitNekoSummonListener"
        };
        thread.Start();
    }

    protected override void OnExit(ExitEventArgs e)
    {
        if (_summonCts != null)
        {
            _summonCts.Cancel();
            _summonCts.Dispose();
            _summonCts = null;
        }
        if (_summonEvent != null)
        {
            _summonEvent.Dispose();
            _summonEvent = null;
        }
        if (_singleInstanceMutex != null)
        {
            try
            {
                _singleInstanceMutex.ReleaseMutex();
            }
            catch
            {
                // Ignore if not owned
            }
            _singleInstanceMutex.Dispose();
            _singleInstanceMutex = null;
        }
        base.OnExit(e);
    }
}
