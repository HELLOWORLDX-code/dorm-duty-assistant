using System.Drawing;
using System.IO;
using System.Text;
using System.Text.Json;
using System.Windows.Forms;
using System.Windows.Threading;
using DormDuty.Core;

namespace DormDuty.App;

public sealed class TrayReminderService : IDisposable
{
    private readonly Func<ScheduleConfig> _configProvider;
    private readonly Action<ScheduleConfig> _saveConfig;
    private readonly Action<DailySchedule, DailySchedule, Action> _showPersistentReminder;
    private readonly NotifyIcon _notifyIcon;
    private readonly DispatcherTimer _timer;
    private DateOnly? _lastReminderDate;
    private bool _isOpen;
    private readonly Action? _closePersistentReminder;
    public TrayReminderService(Func<ScheduleConfig> configProvider, Action<ScheduleConfig> saveConfig,
        Action<DailySchedule, DailySchedule, Action> showPersistentReminder, Action showWindow, Action exitApplication, Action? closePersistentReminder = null)
    {
        _configProvider = configProvider; _saveConfig = saveConfig; _showPersistentReminder = showPersistentReminder;
        _closePersistentReminder = closePersistentReminder;
        var menu = new ContextMenuStrip();
        menu.Items.Add("打开宿舍轮值助手", null, (_, _) => showWindow());
        menu.Items.Add("立即查看今天和明天", null, (_, _) => CheckNow(true));
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add("退出", null, (_, _) => exitApplication());
        _notifyIcon = new NotifyIcon { Text = "宿舍轮值助手", Icon = SystemIcons.Information, Visible = true, ContextMenuStrip = menu };
        _notifyIcon.DoubleClick += (_, _) => showWindow();
        _notifyIcon.BalloonTipClicked += (_, _) => CheckNow(true);
        // UI and file updates are serialized on the dispatcher: no background-thread history/config races.
        _timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(20) };
        _timer.Tick += (_, _) => CheckNow(false);
        _timer.Start();
    }
    public void CheckNow(bool showEvenBeforeReminderTime)
    {
        try
        {
            var now = DutyClock.Now;
            var today = DateOnly.FromDateTime(now);
            var config = _configProvider();
            if (!config.IsConfigured)
            {
                if (_isOpen) _closePersistentReminder?.Invoke();
                _isOpen = false; _lastReminderDate = null;
                return;
            }
            var rollover = _isOpen && _lastReminderDate != today;
            if (!showEvenBeforeReminderTime && !rollover)
            {
                if (!config.ReminderEnabled || config.LastAcknowledgedReminderDate == today || _lastReminderDate == today) return;
                if (TimeOnly.FromDateTime(now) < config.ReminderTime) return;
            }
            var todaySchedule = RotationEngine.GetSchedule(today, config);
            var tomorrowSchedule = RotationEngine.GetSchedule(today.AddDays(1), config);
            var body = BuildBody(todaySchedule, tomorrowSchedule);
            _showPersistentReminder(todaySchedule, tomorrowSchedule, () => Acknowledge(today));
            _isOpen = true; _lastReminderDate = today;
            WriteLog("reminder-audit.jsonl", new { Time = now, TodayDate = today, TomorrowDate = today.AddDays(1),
                Title = "宿舍卫生提醒", Body = body, TodayIsDutyDay = todaySchedule.IsDutyDay,
                TomorrowIsDutyDay = tomorrowSchedule.IsDutyDay, TestMode = config.TestMode });
            if (!rollover) _notifyIcon.ShowBalloonTip(5000, "宿舍卫生提醒", "今天与明天的分工已打开，点击岗位查看具体要求。", ToolTipIcon.Info);
            try { new ScheduleHistoryStore(Path.Combine(AppPaths.DataDirectory, "history.json")).Record(todaySchedule); }
            catch (Exception ex) { WriteLog("errors.jsonl", new { Time = now, Error = ex.Message }); }
        }
        catch (Exception ex) { WriteLog("errors.jsonl", new { Time = DutyClock.Now, Error = ex.Message }); }
    }
    public void RefreshOpenReminder() { if (_isOpen) CheckNow(true); }
    public void ResetToday() => _lastReminderDate = null;
    private void Acknowledge(DateOnly date)
    {
        if (date != DutyClock.Today)
        {
            CheckNow(true);
            throw new InvalidOperationException("日期已变化，提醒已更新，请核对新安排后再次确认。");
        }
        var live = _configProvider();
        var next = live.Clone();
        next.LastAcknowledgedReminderDate = date;
        _saveConfig(next);
        live.LastAcknowledgedReminderDate = date;
        WriteLog("reminder-ack.jsonl", new { Time = DutyClock.Now, Date = date, Acknowledged = true });
        _isOpen = false;
    }
    internal static string BuildBody(DailySchedule today, DailySchedule tomorrow)
    {
        var message = new StringBuilder();
        AppendSchedule(message, "今天", today); message.AppendLine(); AppendSchedule(message, "明天", tomorrow);
        return message.ToString().TrimEnd();
    }
    private static void AppendSchedule(StringBuilder message, string label, DailySchedule schedule)
    {
        message.AppendLine($"{label} {DutyClock.DateLabel(schedule.Date)}");
        if (schedule.IsDutyDay)
        {
            if (schedule.Status != "今日需要打扫") message.AppendLine(schedule.Status);
            foreach (var item in schedule.Assignments) message.AppendLine($"{item.Person}：{item.Area}");
        }
        else message.AppendLine($"{schedule.Status.Replace("，不推进轮次", "")}，不需要打扫。");
    }
    private static void WriteLog(string file, object record)
    {
        try { File.AppendAllText(Path.Combine(AppPaths.DataDirectory, file), JsonSerializer.Serialize(record) + Environment.NewLine, Encoding.UTF8); }
        catch { /* Optional audit must not suppress the visible reminder. */ }
    }
    public void Dispose() { _timer.Stop(); _notifyIcon.Visible = false; _notifyIcon.Dispose(); }
}
