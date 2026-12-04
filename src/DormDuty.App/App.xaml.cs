using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Windows;
using DormDuty.Core;

namespace DormDuty.App;

public partial class App : System.Windows.Application
{
    private TrayReminderService? _trayService;
    private MainWindow? _window;
    private ReminderWindow? _reminderWindow;
    private Mutex? _instanceMutex;
    private bool _ownsMutex;
    private EventWaitHandle? _openEvent;
    private RegisteredWaitHandle? _openWait;

    protected override void OnStartup(StartupEventArgs e)
    {
        System.Windows.Media.RenderOptions.ProcessRenderMode = System.Windows.Interop.RenderMode.SoftwareOnly;
        base.OnStartup(e);
        if (e.Args.Contains("--self-test")) { Shutdown(AppSelfTest.Run()); return; }
        try
        {
            var previewDate = e.Args.FirstOrDefault(arg => arg.StartsWith("--preview-date=", StringComparison.OrdinalIgnoreCase));
            if (AppPaths.IsPreview && previewDate != null && DateOnly.TryParseExact(previewDate.Split('=', 2)[1], "yyyy-MM-dd", out var simulatedDate))
                DutyClock.TestNow = () => simulatedDate.ToDateTime(new TimeOnly(7, 0));
            var suffix = AppPaths.IsPreview
                ? ".Preview." + Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(AppPaths.DataDirectory)))[..12] : "";
            _instanceMutex = new Mutex(true, @"Local\DutyRoster.OpenSource.V2" + suffix, out _ownsMutex);
            _openEvent = new EventWaitHandle(false, EventResetMode.AutoReset, @"Local\DutyRoster.OpenSource.Open.V2" + suffix);
            if (!_ownsMutex)
            {
                if (!e.Args.Contains("--background", StringComparer.OrdinalIgnoreCase)) _openEvent.Set();
                Shutdown(); return;
            }
            _window = new MainWindow();
            _trayService = new TrayReminderService(() => _window.CurrentConfig, _window.PersistConfig,
                ShowPersistentReminder, ShowMainWindow, ExitApplication, ClosePersistentReminder);
            _window.TrayService = _trayService;
            _openWait = ThreadPool.RegisterWaitForSingleObject(_openEvent,
                (_, _) => Dispatcher.BeginInvoke(ShowMainWindow), null, Timeout.Infinite, false);
            if (!e.Args.Contains("--background", StringComparer.OrdinalIgnoreCase)) _window.Show();
            // A one-time plan migration can replace a previously acknowledged rest day with duties.
            // Show the new plan for review without erasing the resident's acknowledgement history.
            _trayService.CheckNow(_window.NeedsUpdatedPlanReview);
        }
        catch (Exception ex)
        {
            System.Windows.MessageBox.Show($"启动失败：{ex.Message}\n数据文件不会被清空。请保留 data 文件夹后联系维护者。", "宿舍轮值助手", MessageBoxButton.OK, MessageBoxImage.Error);
            Shutdown(1);
        }
    }
    private void ShowMainWindow()
    {
        if (_window is null) return;
        _window.RefreshForCurrentDate(true);
        _window.Show(); _window.WindowState = WindowState.Normal; _window.Activate();
    }
    private void ShowPersistentReminder(DailySchedule today, DailySchedule tomorrow, Action acknowledge)
    {
        if (_reminderWindow is null || !_reminderWindow.IsLoaded)
        {
            _reminderWindow = new ReminderWindow(today, tomorrow, acknowledge);
            _reminderWindow.Closed += (_, _) => _reminderWindow = null;
            _reminderWindow.Show();
        }
        else { _reminderWindow.UpdateContent(today, tomorrow, acknowledge); _reminderWindow.Show(); }
        _reminderWindow.WindowState = WindowState.Normal; _reminderWindow.Activate();
    }
    private void ClosePersistentReminder() => _reminderWindow?.AllowClose();
    private void ExitApplication()
    {
        _window?.AllowClose(); _reminderWindow?.AllowClose(); Shutdown();
    }
    protected override void OnExit(ExitEventArgs e)
    {
        _trayService?.Dispose(); _openWait?.Unregister(null); _openEvent?.Dispose();
        if (_ownsMutex) _instanceMutex?.ReleaseMutex();
        _instanceMutex?.Dispose(); base.OnExit(e);
    }
}
