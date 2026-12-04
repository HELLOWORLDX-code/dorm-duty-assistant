namespace DormDuty.Core;

public sealed class ScheduleConfig
{
    public const int CurrentPlanVersion = 3;
    public const string CurrentAlgorithmVersion = "generic-rotation-v1";
    public const string CurrentCalendarVersion = "cn2026-makeup-v1";
    public int PlanVersion { get; set; } = CurrentPlanVersion;
    public string AlgorithmVersion { get; set; } = CurrentAlgorithmVersion;
    public string CalendarVersion { get; set; } = CurrentCalendarVersion;
    public DateOnly RotationAnchorDate { get; set; } = DateOnly.FromDateTime(DateTimeOffset.UtcNow.ToOffset(TimeSpan.FromHours(8)).DateTime);
    public List<string> People { get; set; } = [];
    public List<string> Areas { get; set; } = [];
    [System.Text.Json.Serialization.JsonIgnore]
    public bool IsConfigured => People is { Count: > 0 } && Areas is { Count: > 0 };
    public HashSet<DateOnly> Holidays { get; set; } = [];
    public HashSet<DateOnly> MakeupDays { get; set; } = [];
    public HashSet<DayOfWeek> RestDays { get; set; } = [DayOfWeek.Saturday, DayOfWeek.Sunday];
    public TimeOnly ReminderTime { get; set; } = new(6, 20);
    public bool ReminderEnabled { get; set; }
    public bool StartWithWindows { get; set; }
    // Retained for UI/log compatibility. It does not change the generic calendar.
    public bool TestMode { get; set; }
    public DateOnly? LastAcknowledgedReminderDate { get; set; }

    public void Validate()
    {
        if (PlanVersion != CurrentPlanVersion || AlgorithmVersion != CurrentAlgorithmVersion || CalendarVersion != CurrentCalendarVersion)
            throw new InvalidOperationException("计划、轮换算法或日历版本不兼容，请所有电脑使用同一通用版软件。");
        if (RotationAnchorDate.Year < 2000 || RotationAnchorDate.Year > 2100)
            throw new InvalidOperationException("计划生效日期应在 2000 年至 2100 年之间。");
        ValidateNames(People, "成员姓名", 80);
        ValidateNames(Areas, "卫生项目", 120);
        if (RestDays is null || RestDays.Count >= 7 || RestDays.Any(day => !Enum.IsDefined(day)))
            throw new InvalidOperationException("休息日设置无效，至少需要保留一个可打扫日。");
        if (Holidays is null || Holidays.Count > 3660 || Holidays.Any(day => day.Year < 2000 || day.Year > 2100))
            throw new InvalidOperationException("手动休息日期列表无效。");
        if (MakeupDays is null || MakeupDays.Count > 3660 || MakeupDays.Any(day => day.Year < 2000 || day.Year > 2100))
            throw new InvalidOperationException("手动打扫日期列表无效。");
        if (Holidays.Overlaps(MakeupDays))
            throw new InvalidOperationException("同一天不能同时设为休息和打扫，请先删除冲突日期。");
    }

    public ScheduleConfig Clone() => System.Text.Json.JsonSerializer.Deserialize<ScheduleConfig>(
        System.Text.Json.JsonSerializer.Serialize(this))!;

    private static void ValidateNames(List<string>? names, string label, int maxLength)
    {
        if (names is null || names.Count > 200 || names.Any(name =>
                string.IsNullOrWhiteSpace(name) || name.Length > maxLength || name != name.Trim() || name.Any(char.IsControl)) ||
            names.Distinct(StringComparer.OrdinalIgnoreCase).Count() != names.Count)
            throw new InvalidOperationException($"{label}列表不能为 null，其中名称不能为空、重复或包含换行；最多支持 200 项，名称最长 {maxLength} 字。");
    }
}
