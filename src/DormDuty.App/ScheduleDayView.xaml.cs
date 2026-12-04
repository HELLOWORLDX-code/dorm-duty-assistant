using System.Windows;
using DormDuty.Core;

namespace DormDuty.App;

public partial class ScheduleDayView : System.Windows.Controls.UserControl
{
    public event Action<string>? DutySelected;
    public DailySchedule? Schedule { get; private set; }
    public ScheduleDayView() { InitializeComponent(); }
    public void SetSchedule(string label, DailySchedule schedule)
    {
        Schedule = schedule;
        DateText.Text = $"{label} {DutyClock.DateLabel(schedule.Date)}";
        StatusText.Text = schedule.IsDutyDay ? schedule.Status.Replace("今日需要打扫", "需要打扫") + " · 点击岗位看详细要求" : schedule.Status.Replace("，不推进轮次", "");
        Rows.ItemsSource = schedule.Assignments;
        RestText.Visibility = schedule.IsDutyDay ? Visibility.Collapsed : Visibility.Visible;
        RestText.Text = schedule.Status.StartsWith("待设置") ? "先添加成员和项目，再设置起算日。" : "不需要打扫 · 不推进轮次";
    }
    private void Duty_Click(object sender, RoutedEventArgs e)
    {
        if (sender is System.Windows.Controls.Button { Tag: string area }) DutySelected?.Invoke(area);
    }
}
