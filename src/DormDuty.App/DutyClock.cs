namespace DormDuty.App;

internal static class DutyClock
{
    // All computers use the school date, regardless of their Windows time zone.
    internal static Func<DateTime>? TestNow { get; set; }
    public static DateTime Now => TestNow?.Invoke() ?? DateTime.SpecifyKind(DateTime.UtcNow.AddHours(8), DateTimeKind.Unspecified);
    public static DateOnly Today => DateOnly.FromDateTime(Now);
    public static string DayName(DayOfWeek day) => "星期" + "日一二三四五六"[(int)day];
    public static string DateLabel(DateOnly date) => $"{date:M月d日} {DayName(date.DayOfWeek)}";
}
