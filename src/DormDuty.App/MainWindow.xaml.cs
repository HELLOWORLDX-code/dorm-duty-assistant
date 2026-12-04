using System.ComponentModel;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using DormDuty.Core;

namespace DormDuty.App;

public partial class MainWindow : Window
{
    private readonly JsonConfigStore _store;
    private readonly ScheduleHistoryStore _historyStore;
    private readonly DispatcherTimer _dateRefreshTimer;
    private DateOnly _displayedDate;
    private bool _allowClose;
    private string? _historyWarning;
    private string? _historyWriteWarning;
    private bool _updatingPreview;
    private int _previewDays = 7;
    internal IReadOnlyList<DailySchedule> PreviewSchedules { get; private set; } = [];
    public ScheduleConfig CurrentConfig { get; private set; }
    public TrayReminderService? TrayService { get; set; }
    public bool NeedsUpdatedPlanReview => _store.LastLoadNotice != null && CurrentConfig.ReminderEnabled &&
        RotationEngine.IsDutyDay(DutyClock.Today, CurrentConfig);

    public MainWindow()
    {
        InitializeComponent();
        MaxHeight = SystemParameters.WorkArea.Height;
        MaxWidth = SystemParameters.WorkArea.Width;
        Height = Math.Min(Height, MaxHeight);
        Width = Math.Min(Width, MaxWidth);
        _store = new JsonConfigStore(Path.Combine(AppPaths.DataDirectory, "settings.json"));
        _historyStore = new ScheduleHistoryStore(Path.Combine(AppPaths.DataDirectory, "history.json"));
        CurrentConfig = _store.Load();
        if (!File.Exists(_store.FilePath)) _store.Save(CurrentConfig);
        TodayView.DutySelected += ShowDutyDetails;
        TomorrowView.DutySelected += ShowDutyDetails;
        _dateRefreshTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(20) };
        _dateRefreshTimer.Tick += (_, _) => SafeRefresh();
        Activated += (_, _) => SafeRefresh(force: true);
        RefreshAll();
        BackfillHistory();
        RefreshHistory();
        SetPreviewRange(DutyClock.Today, 7);
        HolidayFrom.SelectedDate = DutyClock.Today.ToDateTime(TimeOnly.MinValue);
        HolidayTo.SelectedDate = HolidayFrom.SelectedDate;
        _dateRefreshTimer.Start();
        FooterStatusText.Text = _historyWarning ?? _store.LastLoadNotice ?? "已载入正式计划 · 设置自动保存";
        try
        {
            if (!AppPaths.IsPreview) StartupService.SetEnabled(CurrentConfig.StartWithWindows);
        }
        catch (Exception ex) { FooterStatusText.Text = $"开机启动未能设置：{ex.Message}"; }
        if (AppPaths.IsPreview) FooterStatusText.Text = "预览模式：数据隔离，不设置开机启动";
    }

    public void PersistConfig(ScheduleConfig config) => _store.Save(config);
    public void AllowClose() { _dateRefreshTimer.Stop(); _allowClose = true; Close(); }
    public void ShowDutyDetails(string area)
    {
        MainTabs.SelectedItem = DetailsTab;
        DetailAreaBox.SelectedItem = area;
        DetailText.Text = DutyAreaCatalog.GetDetails(area);
        Show(); WindowState = WindowState.Normal; Activate();
    }

    private void SafeRefresh(bool force = false)
    {
        try { RefreshForCurrentDate(force); }
        catch (Exception ex) { FooterStatusText.Text = $"刷新失败，请检查数据目录：{ex.Message}"; }
    }

    public void RefreshForCurrentDate(bool force = false)
    {
        if (!force && DutyClock.Today == _displayedDate) return;
        BackfillHistory();
        RefreshSchedule();
        RefreshHistory();
        TrayService?.CheckNow(false);
        FooterStatusText.Text = _historyWarning ?? $"已自动更新到 {DutyClock.Today:yyyy年M月d日}（北京时间）";
    }

    private void RefreshAll()
    {
        PeopleList.ItemsSource = CurrentConfig.People.ToList();
        AreasList.ItemsSource = CurrentConfig.Areas.ToList();
        var selected = DetailAreaBox.SelectedItem as string;
        DetailAreaBox.ItemsSource = CurrentConfig.Areas.ToList();
        DetailAreaBox.SelectedItem = selected != null && CurrentConfig.Areas.Contains(selected) ? selected : CurrentConfig.Areas.FirstOrDefault();
        HolidayList.ItemsSource = CurrentConfig.Holidays.Order().ToList();
        MakeupList.ItemsSource = CurrentConfig.MakeupDays.Order().ToList();
        ReminderEnabledBox.IsChecked = CurrentConfig.ReminderEnabled;
        StartupBox.IsChecked = CurrentConfig.StartWithWindows;
        ReminderTimeBox.Text = CurrentConfig.ReminderTime.ToString("HH:mm");
        AnchorDate.SelectedDate = CurrentConfig.RotationAnchorDate.ToDateTime(TimeOnly.MinValue);
        PlanInfoText.Text = $"当前计划起算：{CurrentConfig.RotationAnchorDate:yyyy年M月d日}；补课日正常轮换，休息日不推进。\n数据位置：{AppPaths.DataDirectory}\n超过 2026 年请补充假期和补课日后再统一分发同步码。";
        RefreshSchedule(); RefreshHistory(); RefreshPreview();
    }

    private void RefreshSchedule()
    {
        var today = DutyClock.Today;
        _displayedDate = today;
        TodayView.SetSchedule("今天", RotationEngine.GetSchedule(today, CurrentConfig));
        TomorrowView.SetSchedule("明天", RotationEngine.GetSchedule(today.AddDays(1), CurrentConfig));
        CurrentDateText.Text = $"{today:yyyy年M月d日} {DutyClock.DayName(today.DayOfWeek)}";
        ReminderHintText.Text = CurrentConfig.ReminderEnabled ? $"每天 {CurrentConfig.ReminderTime:HH:mm} 提醒 · 北京时间" : "自动提醒已关闭";
        var people = CurrentConfig.People.Count;
        var areas = CurrentConfig.Areas.Count;
        BalanceHintText.Text = !CurrentConfig.IsConfigured ? "请先到「人员」和「项目」添加你的名单与任务，再到「提醒与假期」设定起算日。" : people == 6 && CurrentConfig.Areas.SequenceEqual(DutyAreaCatalog.DefaultAreas)
            ? "6 人 / 6 岗 · 每 6 个打扫日轮完各岗 · 补课也轮换，休息日暂停"
            : $"{people} 人 / {areas} 岗 · 每 {people} 个打扫日，每人轮到每个岗位一次；多的人轮休，多的项目轮流加做";
        if (today.Year > 2026) BalanceHintText.Text += "（本年国家及学校假期尚未内置，请补充。）";
    }

    private void BackfillHistory()
    {
        if (!CurrentConfig.IsConfigured) return;
        // Snapshots are immutable: recording an existing date is a no-op.
        try
        {
            for (var date = CurrentConfig.RotationAnchorDate; date <= DutyClock.Today; date = date.AddDays(1))
                _historyStore.Record(RotationEngine.GetSchedule(date, CurrentConfig));
            _historyWriteWarning = null;
        }
        catch (Exception ex) { _historyWriteWarning = $"安排正常，历史暂不可写：{ex.Message}"; _historyWarning = _historyWriteWarning; }
    }

    private void RefreshHistory()
    {
        CurrentSyncCodeText.Text = RotationSyncCode.Create(CurrentConfig);
        try
        {
        var entries = _historyStore.Load().OrderByDescending(x => x.Date).ThenBy(x => x.Person).ToList();
        HistoryGrid.ItemsSource = entries.Select(x => new HistoryRow(x.Date.ToString("yyyy-MM-dd"), x.Person, x.Area)).ToList();
        StatsGrid.ItemsSource = CurrentConfig.People.Select(person =>
        {
            var plan = entries.Where(x => x.Person == person && x.Date >= CurrentConfig.RotationAnchorDate).ToList();
            return new PersonStatsRow(person, entries.Count(x => x.Person == person),
                plan.Count(x => x.Area == DutyAreaCatalog.Mop || x.Area == DutyAreaCatalog.MopSecond),
                plan.Count(x => x.Area == DutyAreaCatalog.Sweep), plan.Count(x => x.Area == DutyAreaCatalog.Washroom),
                plan.Count(x => x.Area == DutyAreaCatalog.TrashAndTidy), plan.Count(x => x.Area == DutyAreaCatalog.Inspect));
        }).ToList();
        HistoryStatusText.Text = $"共 {entries.Select(x => x.Date).Distinct().Count()} 个打扫日、{entries.Count} 项安排。记录表示被安排次数，不是已完成次数；旧历史保留不重写。";
            _historyWarning = _historyWriteWarning;
            if (_historyWarning != null) HistoryStatusText.Text = _historyWarning;
        }
        catch (Exception ex)
        {
            _historyWarning = $"安排正常，历史暂不可读：{ex.Message}";
            HistoryStatusText.Text = _historyWarning;
        }
    }

    private void Commit(ScheduleConfig next, string status, bool scheduleChanged = true)
    {
        next.Validate();
        _store.Save(next);
        CurrentConfig = next;
        RefreshAll();
        if (scheduleChanged) { TrayService?.ResetToday(); TrayService?.RefreshOpenReminder(); }
        FooterStatusText.Text = status + (scheduleChanged ? "；请复制新同步码发给所有成员。" : "");
    }

    private void Edit(Action<ScheduleConfig> change, string message)
    {
        try { var next = CurrentConfig.Clone(); change(next); Commit(next, message); }
        catch (Exception ex) { ShowError(ex.Message); }
    }

    private void AddPerson_Click(object sender, RoutedEventArgs e)
    {
        var name = NewPersonText.Text.Trim();
        if (name.Length == 0) return;
        Edit(c => c.People.Add(name), "人员已添加，安排自动更新");
        NewPersonText.Clear();
    }
    private void DeletePerson_Click(object sender, RoutedEventArgs e)
    {
        if (PeopleList.SelectedItem is string value)
            Edit(c => c.People.Remove(value), "人员已删除，安排自动更新");
    }
    private void AddArea_Click(object sender, RoutedEventArgs e)
    {
        var name = NewAreaText.Text.Trim();
        if (name.Length == 0) return;
        Edit(c => c.Areas.Add(name), "项目已添加，安排自动更新");
        NewAreaText.Clear();
    }
    private void DeleteArea_Click(object sender, RoutedEventArgs e)
    {
        if (AreasList.SelectedItem is string value)
            Edit(c => c.Areas.Remove(value), "项目已删除，安排自动更新");
    }
    private void CopySyncCode_Click(object sender, RoutedEventArgs e)
    {
        try { System.Windows.Clipboard.SetText(CurrentSyncCodeText.Text); FooterStatusText.Text = "同步码已复制，请发给所有成员导入。"; }
        catch (Exception ex) { ShowError($"暂时无法复制：{ex.Message}"); }
    }
    private void ApplySyncCode_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            var next = CurrentConfig.Clone();
            RotationSyncCode.Apply(IncomingSyncCodeText.Text, next);
            Commit(next, "已应用相同计划，原有历史和本机确认记录保留");
            IncomingSyncCodeText.Clear();
        }
        catch (Exception ex) { ShowError(ex.Message); }
    }
    private void SaveReminder_Click(object sender, RoutedEventArgs e)
    {
        if (!TimeOnly.TryParseExact(ReminderTimeBox.Text.Trim(), "HH:mm", out var time))
        { ShowError("请输入 24 小时时间，例如 06:20 或 18:30。"); return; }
        try
        {
            var next = CurrentConfig.Clone();
            if (AnchorDate.SelectedDate is not DateTime anchor) { ShowError("请选择计划起算日。"); return; }
            next.RotationAnchorDate = DateOnly.FromDateTime(anchor);
            next.ReminderTime = time;
            next.ReminderEnabled = ReminderEnabledBox.IsChecked == true;
            next.StartWithWindows = StartupBox.IsChecked == true;
            if (!AppPaths.IsPreview) StartupService.SetEnabled(next.StartWithWindows);
            Commit(next, "本机提醒设置已保存", true);
            TrayService?.CheckNow(false);
        }
        catch (Exception ex) { ShowError(ex.Message); }
    }
    private void AddHoliday_Click(object sender, RoutedEventArgs e)
    {
        ApplySchoolDaySelection(isMakeup: false);
    }
    private void AddMakeup_Click(object sender, RoutedEventArgs e) => ApplySchoolDaySelection(isMakeup: true);
    private void ApplySchoolDaySelection(bool isMakeup)
    {
        if (HolidayFrom.SelectedDate is not DateTime start || HolidayTo.SelectedDate is not DateTime end)
        { ShowError("请选择完整的起止日期。"); return; }
        try { SetSchoolDayRange(DateOnly.FromDateTime(start), DateOnly.FromDateTime(end), isMakeup); }
        catch (Exception ex) { ShowError(ex.Message); }
    }
    internal void SetSchoolDayRange(DateOnly start, DateOnly end, bool isMakeup)
    {
        if (start.Year < 2000 || end.Year > 2100 || end < start || end.DayNumber - start.DayNumber >= 366)
            throw new InvalidOperationException("请选择 2000—2100 年之间的有效起止日期，单次最多 366 天。");
        var next = CurrentConfig.Clone();
        for (var day = start; day <= end; day = day.AddDays(1))
        {
            if (isMakeup) { next.Holidays.Remove(day); next.MakeupDays.Add(day); }
            else { next.MakeupDays.Remove(day); next.Holidays.Add(day); }
        }
        Commit(next, isMakeup ? "补课日期已加入，照常打扫并推进轮换" : "放假日期已加入，不打扫也不推进轮次");
    }
    private void RemoveHoliday_Click(object sender, RoutedEventArgs e)
    {
        if (HolidayList.SelectedItem is DateOnly day) Edit(c => c.Holidays.Remove(day), "手工放假日期已移除，恢复日历规则");
    }
    private void RemoveMakeup_Click(object sender, RoutedEventArgs e)
    {
        if (MakeupList.SelectedItem is DateOnly day) Edit(c => c.MakeupDays.Remove(day), "手工补课日期已移除，恢复日历规则");
    }
    private void DetailArea_Changed(object sender, SelectionChangedEventArgs e)
    {
        if (DetailAreaBox.SelectedItem is string area) DetailText.Text = DutyAreaCatalog.GetDetails(area);
    }
    private void PreviewDate_Changed(object? sender, SelectionChangedEventArgs e)
    {
        if (_updatingPreview) return;
        if (PreviewDate.SelectedDate is DateTime start) SetPreviewRange(DateOnly.FromDateTime(start), _previewDays);
        else RefreshPreview();
    }
    private void PreviewEndDate_Changed(object? sender, SelectionChangedEventArgs e)
    {
        if (_updatingPreview) return;
        if (PreviewDate.SelectedDate is DateTime start && PreviewEndDate.SelectedDate is DateTime end && end >= start)
            _previewDays = Math.Min(366, (end - start).Days + 1);
        RefreshPreview();
    }
    private void PreviewRange_Click(object sender, RoutedEventArgs e)
    {
        if (sender is System.Windows.Controls.Button { Tag: string count } && int.TryParse(count, out var days)) SetPreviewRange(DutyClock.Today, days);
    }
    internal void SetPreviewRange(DateOnly start, int days)
    {
        if (start.Year < 2000 || start.Year > 2100 || days < 1 || days > 366 ||
            start.DayNumber > new DateOnly(2100, 12, 31).DayNumber - (days - 1))
        { ClearPreview("日期需在 2000—2100 年之间，一次最多查看 366 天。"); return; }
        var end = start.AddDays(days - 1);
        try
        {
            _updatingPreview = true;
            _previewDays = days;
            PreviewDate.SelectedDate = start.ToDateTime(TimeOnly.MinValue);
            PreviewEndDate.SelectedDate = end.ToDateTime(TimeOnly.MinValue);
        }
        finally { _updatingPreview = false; }
        RefreshPreview();
    }
    private void ClearPreview(string message)
    {
        PreviewSchedules = [];
        PreviewGrid.ItemsSource = null;
        PreviewRangeHint.Text = message;
    }
    private void RefreshPreview()
    {
        if (_updatingPreview || CurrentConfig == null) return;
        if (PreviewDate.SelectedDate is not DateTime start || PreviewEndDate.SelectedDate is not DateTime end)
        { ClearPreview("请选择完整的开始日期和结束日期。"); return; }
        var days = (end - start).Days + 1;
        if (days < 1 || days > 366)
        {
            ClearPreview("请选择先后顺序正确的日期，一次最多查看 366 天。");
            return;
        }
        var schedules = Enumerable.Range(0, days).Select(i => RotationEngine.GetSchedule(DateOnly.FromDateTime(start.AddDays(i)), CurrentConfig)).ToList();
        PreviewSchedules = schedules;
        PreviewGrid.Columns.Clear();
        PreviewGrid.Columns.Add(new DataGridTextColumn { Header = "日期", Binding = new System.Windows.Data.Binding("DateText"), Width = 140 });
        PreviewGrid.Columns.Add(new DataGridTextColumn { Header = "状态 / 假期", Binding = new System.Windows.Data.Binding("Status"), Width = 145 });
        for (var i = 0; i < CurrentConfig.Areas.Count; i++)
        {
            var area = CurrentConfig.Areas[i];
            var caption = area switch
            {
                DutyAreaCatalog.Washroom => "厕所 / 水池", DutyAreaCatalog.Sweep => "扫地", DutyAreaCatalog.Mop => "拖地①",
                DutyAreaCatalog.MopSecond => "拖地②", DutyAreaCatalog.TrashAndTidy => "垃圾 / 整理", DutyAreaCatalog.Inspect => "检查 / 拍摄", _ => area
            };
            PreviewGrid.Columns.Add(new DataGridTextColumn
            {
                Header = new TextBlock { Text = caption, ToolTip = area, TextWrapping = TextWrapping.Wrap },
                Binding = new System.Windows.Data.Binding($"Tasks[{i}]"), Width = new DataGridLength(1, DataGridLengthUnitType.Star), MinWidth = 76
            });
        }
        PreviewGrid.ItemsSource = schedules.Select(schedule => new PreviewRow(schedule,
            $"{schedule.Date:MM-dd} {DutyClock.DayName(schedule.Date.DayOfWeek)}",
            schedule.IsDutyDay ? schedule.Status.Replace("今日需要打扫", "打扫").Replace("，需要打扫", "") : schedule.Date < CurrentConfig.RotationAnchorDate ? "新计划未生效" : schedule.Status.Replace("，不推进轮次", ""),
            CurrentConfig.Areas.Select(area => string.Join("、", schedule.Assignments.Where(x => x.Area == area).Select(x => x.Person)) is { Length: > 0 } names ? names : "—").ToList())).ToList();
        PreviewRangeHint.Text = $"{start:yyyy年M月d日} — {end:yyyy年M月d日} · 共 {days} 天，{schedules.Count(x => x.IsDutyDay)} 个打扫日 · 当前计划：{CurrentConfig.RotationAnchorDate:yyyy-MM-dd} 起算";
        if (end.Year > 2026) PreviewRangeHint.Text += "（注意：2027 年及以后假期未内置，请按学校通知补充。）";
    }
    private void PreviewGrid_DoubleClick(object sender, System.Windows.Input.MouseButtonEventArgs e)
    {
        if (PreviewGrid.SelectedItem is not PreviewRow row) return;
        var view = new ScheduleDayView { Margin = new Thickness(12) };
        view.SetSchedule("排班", row.Schedule);
        var dayWindow = new Window
        {
            Owner = this, Title = $"{row.Schedule.Date:yyyy年M月d日} · 完整分工", FontFamily = FontFamily,
            Width = Math.Min(540, SystemParameters.WorkArea.Width), Height = Math.Min(560, SystemParameters.WorkArea.Height),
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
            Content = new ScrollViewer { Content = view, VerticalScrollBarVisibility = ScrollBarVisibility.Auto }
        };
        view.DutySelected += area => { dayWindow.Close(); ShowDutyDetails(area); };
        dayWindow.ShowDialog();
    }
    private void RemindNow_Click(object sender, RoutedEventArgs e)
    {
        if (!CurrentConfig.IsConfigured) { FooterStatusText.Text = "请先添加人员和项目。"; return; }
        TrayService?.CheckNow(true);
        FooterStatusText.Text = "已显示今天与明天的提醒；点击岗位可查看具体要求。";
    }
    private void HideToTray_Click(object sender, RoutedEventArgs e) => Hide();
    private void Window_Closing(object? sender, CancelEventArgs e)
    {
        if (_allowClose) return;
        e.Cancel = true; Hide();
    }
    private static void ShowError(string message) => System.Windows.MessageBox.Show(message, "宿舍轮值助手", MessageBoxButton.OK, MessageBoxImage.Warning);
    private sealed record HistoryRow(string DateText, string Person, string Area);
    private sealed record PreviewRow(DailySchedule Schedule, string DateText, string Status, List<string> Tasks);
    private sealed record PersonStatsRow(string Person, int Count, int MopCount, int SweepCount, int ToiletCount, int TrashCount, int InspectCount);
}
