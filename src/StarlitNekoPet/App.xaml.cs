using System.Threading;
using System.Windows;

namespace StarlitNekoPet;

public partial class App : Application
{
    private Mutex? _singleInstanceMutex;
    private MainWindow? _mainWindow;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        _singleInstanceMutex = new Mutex(true, "StarlitNekoPet_SingleInstance_Mutex_v1", out bool isNewInstance);
        if (!isNewInstance)
        {
            MessageBox.Show(
                "星夜猫猫已经在你的桌面上啦～\n看看屏幕右下角或系统托盘哦！",
                "星夜猫耳桌宠",
                MessageBoxButton.OK,
                MessageBoxImage.Information);
            Shutdown();
            return;
        }

        _mainWindow = new MainWindow();
        _mainWindow.Show();
    }

    protected override void OnExit(ExitEventArgs e)
    {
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
