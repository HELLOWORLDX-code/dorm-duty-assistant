using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using Button = System.Windows.Controls.Button;
using System.Windows.Threading;
using DormDuty.Core;

namespace DormDuty.App;

internal static class AppSelfTest
{
    public static int Run()
    {
        var checks = new List<string>();
        MainWindow? main = null;
        ReminderWindow? popup = null;
        string? failure = null;
        void Check(bool value, string label) { if (!value) throw new Exception(label); checks.Add(label); }
        void Click(Button button) { button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); Pump(); }
        try
        {
            DutyClock.TestNow = () => new DateTime(2026, 11, 30, 8, 0, 0);
            main = new MainWindow(); main.Show(); Pump();
            Check(AppPaths.IsPreview, "isolated test storage");
            Check(main.PeopleList.Items.Count == 0 && main.AreasList.Items.Count == 0, "fresh launch contains no names or tasks");
            Check(!main.CurrentConfig.ReminderEnabled && !main.CurrentConfig.StartWithWindows, "reminders and startup disabled by default");
            Check(main.TodayView.Schedule?.Assignments.Count == 0 && main.BalanceHintText.Text.Contains("添加"), "empty schedule guides setup");
            Capture(main, "self-test-empty.png");
            main.NewPersonText.Text = "成员A"; Click(main.AddPersonButton);
            Check(main.PeopleList.Items.Count == 1 && !main.CurrentConfig.IsConfigured, "first person saved before tasks exist");
            main.NewAreaText.Text = "任务A"; Click(main.AddAreaButton);
            Check(main.CurrentConfig.IsConfigured, "first task activates scheduling");
            main.AnchorDate.SelectedDate = new DateTime(2026, 11, 30);
            Click(main.SaveReminderButton);
            Check(main.CurrentConfig.RotationAnchorDate == new DateOnly(2026, 11, 30), "UI saves custom anchor");
            main.NewPersonText.Text = "成员B"; Click(main.AddPersonButton);
            main.NewAreaText.Text = "任务B"; Click(main.AddAreaButton);
            Check(main.TodayView.Schedule?.Assignments.Count == 2, "added users and tasks immediately populate schedule");
            Capture(main, "self-test-configured.png");
            var first = main.TodayView.Schedule!.Assignments.ToArray();
            main.SetPreviewRange(new(2026, 11, 30), 28);
            Check(main.PreviewSchedules.Count == 28, "four-week preview");
            DutyClock.TestNow = () => new DateTime(2026, 12, 1, 8, 0, 0);
            main.RefreshForCurrentDate(true);
            Check(!main.TodayView.Schedule!.Assignments.SequenceEqual(first), "midnight rollover changes work");
            var peer = new ScheduleConfig(); RotationSyncCode.Apply(main.CurrentSyncCodeText.Text, peer);
            Check(RotationEngine.GetSchedule(DutyClock.Today, peer).Assignments.SequenceEqual(main.TodayView.Schedule.Assignments), "sync produces identical plan");
            popup = new ReminderWindow(main.TodayView.Schedule, main.TomorrowView.Schedule!, () => { }); popup.Show(); Pump();
            Check(popup.TodayView.Rows.Items.Count == 2, "popup renders custom tasks");
            popup.AllowClose(); popup = null;
            var shown = 0;
            ReminderWindow? activePopup = null;
            var settings = main.CurrentConfig.Clone(); settings.ReminderEnabled = true;
            using (var tray = new TrayReminderService(() => settings, _ => { }, (today, tomorrow, acknowledge) =>
            {
                shown++; activePopup = new ReminderWindow(today, tomorrow, acknowledge); activePopup.Show(); Pump();
            }, () => { }, () => { }, () => activePopup?.AllowClose()))
            {
                tray.CheckNow(false); tray.CheckNow(false);
                Check(shown == 1, "late startup reminder emitted once");
                settings.People.Clear(); tray.ResetToday(); tray.CheckNow(true);
                Check(shown == 1, "unconfigured plan cannot issue popup");
                Check(activePopup != null && !activePopup.IsVisible, "deleting final person closes stale persistent popup");
            }
            main.AllowClose(); main = new MainWindow(); main.Show(); Pump();
            Check(main.CurrentConfig.People.SequenceEqual(new[] { "成员A", "成员B" }), "custom users persist across restarts");
            foreach (var person in main.CurrentConfig.People.ToArray()) { main.PeopleList.SelectedItem = person; Click(main.DeletePersonButton); }
            foreach (var area in main.CurrentConfig.Areas.ToArray()) { main.AreasList.SelectedItem = area; Click(main.DeleteAreaButton); }
            Check(!main.CurrentConfig.IsConfigured && main.DetailAreaBox.Items.Count == 0, "deleting final user and task returns to empty state safely");
            main.AllowClose(); main = new MainWindow();
            Check(main.CurrentConfig.People.Count == 0 && main.CurrentConfig.Areas.Count == 0, "empty state remains empty after restart");
            Check(new ScheduleConfig().People.Count == 0, "self-test does not change production defaults");
        }
        catch (Exception ex) { failure = ex.ToString(); }
        finally
        {
            popup?.AllowClose(); main?.AllowClose(); DutyClock.TestNow = null;
            File.WriteAllText(Path.Combine(AppContext.BaseDirectory, "self-test-result.json"), JsonSerializer.Serialize(new { Passed = failure == null, Checks = checks, Failure = failure }));
        }
        return failure == null ? 0 : 1;
    }
    private static void Pump()
    {
        var frame = new DispatcherFrame();
        Dispatcher.CurrentDispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle, new Action(() => frame.Continue = false));
        Dispatcher.PushFrame(frame);
    }
    private static void Capture(Window window, string file)
    {
        window.UpdateLayout();
        var bitmap = new System.Windows.Media.Imaging.RenderTargetBitmap((int)window.ActualWidth, (int)window.ActualHeight, 96, 96, System.Windows.Media.PixelFormats.Pbgra32);
        bitmap.Render(window);
        var encoder = new System.Windows.Media.Imaging.PngBitmapEncoder();
        encoder.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(bitmap));
        using var stream = File.Create(Path.Combine(AppContext.BaseDirectory, file)); encoder.Save(stream);
    }
}
