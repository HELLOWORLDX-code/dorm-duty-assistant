using System.ComponentModel;
using System.Windows;
using DormDuty.Core;

namespace DormDuty.App;

public partial class ReminderWindow : Window
{
    private Action _acknowledge = () => { };
    private bool _allowClose;
    public DateOnly DisplayedDate { get; private set; }
    public ReminderWindow(DailySchedule today, DailySchedule tomorrow, Action acknowledge)
    {
        InitializeComponent();
        MaxHeight = SystemParameters.WorkArea.Height;
        MaxWidth = SystemParameters.WorkArea.Width;
        Width = Math.Min(Width, MaxWidth);
        BodyScroll.MaxHeight = Math.Max(120, MaxHeight - 210);
        TodayView.DutySelected += OpenDetails;
        TomorrowView.DutySelected += OpenDetails;
        UpdateContent(today, tomorrow, acknowledge);
    }
    private void OpenDetails(string area)
    {
        var text = new System.Windows.Controls.TextBlock
        {
            Text = DutyAreaCatalog.GetDetails(area), TextWrapping = TextWrapping.Wrap,
            FontSize = 17, LineHeight = 32, Margin = new Thickness(18)
        };
        var panel = new System.Windows.Controls.DockPanel();
        var back = new System.Windows.Controls.Button { Content = "看完了，返回分工提醒", Padding = new Thickness(16, 9, 16, 9), Margin = new Thickness(14) };
        System.Windows.Controls.DockPanel.SetDock(back, System.Windows.Controls.Dock.Bottom);
        panel.Children.Add(back);
        panel.Children.Add(new System.Windows.Controls.ScrollViewer { Content = text, VerticalScrollBarVisibility = System.Windows.Controls.ScrollBarVisibility.Auto });
        var details = new Window
        {
            Title = area + " · 工作详情", Owner = this, Topmost = true,
            Width = Math.Min(680, SystemParameters.WorkArea.Width), Height = Math.Min(560, SystemParameters.WorkArea.Height),
            FontFamily = FontFamily, WindowStartupLocation = WindowStartupLocation.CenterOwner, Content = panel
        };
        back.Click += (_, _) => details.Close();
        details.ShowDialog(); // Owned modal keeps the unacknowledged reminder visible and topmost.
        Topmost = true;
    }
    public void UpdateContent(DailySchedule today, DailySchedule tomorrow, Action acknowledge)
    {
        DisplayedDate = today.Date;
        _acknowledge = acknowledge; // Rebind on rollover, never acknowledge yesterday's captured config.
        TodayView.SetSchedule("今天", today);
        TomorrowView.SetSchedule("明天", tomorrow);
        Topmost = true;
    }
    public void AllowClose() { _allowClose = true; Close(); }
    private void Acknowledge_Click(object sender, RoutedEventArgs e)
    {
        try { _acknowledge(); _allowClose = true; Close(); }
        catch (Exception ex)
        {
            System.Windows.MessageBox.Show(this, ex.Message, "未能确认提醒", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }
    private void Window_Closing(object? sender, CancelEventArgs e) { if (!_allowClose) e.Cancel = true; }
}
