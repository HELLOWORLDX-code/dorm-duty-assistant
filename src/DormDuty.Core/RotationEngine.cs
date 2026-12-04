namespace DormDuty.Core;

public static class RotationEngine
{
    public static DailySchedule GetSchedule(DateOnly date, ScheduleConfig config)
    {
        ArgumentNullException.ThrowIfNull(config);
        config.Validate();
        var decision = EvaluateDay(date, config);
        var rotationIndex = GetRotationIndex(date, config);
        if (!decision.IsDutyDay) return new(date, false, decision.Status, rotationIndex, []);
        var assignments = new List<DutyAssignment>(config.Areas.Count);
        for (var areaIndex = 0; areaIndex < config.Areas.Count; areaIndex++)
        {
            var personIndex = Mod(areaIndex - rotationIndex, config.People.Count);
            assignments.Add(new(config.People[personIndex], config.Areas[areaIndex]));
        }
        return new(date, true, decision.Status, rotationIndex, assignments);
    }

    public static bool IsDutyDay(DateOnly date, ScheduleConfig config)
    {
        ArgumentNullException.ThrowIfNull(config);
        config.Validate();
        return EvaluateDay(date, config).IsDutyDay;
    }

    // Schedule display, date filtering and rotation counting all use this one precedence rule.
    private static (bool IsDutyDay, string Status) EvaluateDay(DateOnly date, ScheduleConfig config)
    {
        if (!config.IsConfigured) return (false, "待设置：请添加成员和卫生项目");
        if (date < config.RotationAnchorDate) return (false, $"新计划于 {config.RotationAnchorDate:yyyy年M月d日} 生效");
        if (config.MakeupDays.Contains(date)) return (true, "手动打扫日，需要打扫");
        if (config.Holidays.Contains(date)) return (false, "手动休息日，不推进轮次");
        if (ChinaHolidayCalendar.IsHoliday(date)) return (false, $"{ChinaHolidayCalendar.GetHolidayName(date)}，不推进轮次");
        if (ChinaHolidayCalendar.IsMakeupWorkday(date)) return (true, "调休补班，需要打扫");
        if (config.RestDays.Contains(date.DayOfWeek)) return (false, "固定休息日，不推进轮次");
        return (true, "今日需要打扫");
    }

    public static int GetRotationIndex(DateOnly date, ScheduleConfig config)
    {
        ArgumentNullException.ThrowIfNull(config);
        config.Validate();
        if (!config.IsConfigured) return 0;
        return Mod(CountDutyDayTransitions(config.RotationAnchorDate, date, config), config.People.Count);
    }

    private static int CountDutyDayTransitions(DateOnly anchor, DateOnly target, ScheduleConfig config)
    {
        if (target <= anchor) return 0;
        var count = 0;
        // Count completed duty dates before the target. A rest-day anchor must not consume a turn.
        for (var day = anchor; day < target; day = day.AddDays(1)) if (EvaluateDay(day, config).IsDutyDay) count++;
        return count;
    }

    private static int Mod(int value, int divisor) => ((value % divisor) + divisor) % divisor;

}
