namespace DormDuty.Core;

public static class ChinaHolidayCalendar
{
    private static readonly HashSet<DateOnly> Holidays2026 = Build2026();
    // 国办发明电〔2025〕7号，2026 年部分节假日安排。
    private static readonly HashSet<DateOnly> MakeupWorkdays2026 =
    [new(2026, 1, 4), new(2026, 2, 14), new(2026, 2, 28), new(2026, 5, 9), new(2026, 9, 20), new(2026, 10, 10)];

    public static bool IsHoliday(DateOnly date) => date.Year == 2026 && Holidays2026.Contains(date);

    public static bool IsMakeupWorkday(DateOnly date) => date.Year == 2026 && MakeupWorkdays2026.Contains(date);

    public static string? GetHolidayName(DateOnly date)
    {
        if (!IsHoliday(date)) return null;
        if (date >= new DateOnly(2026, 1, 1) && date <= new DateOnly(2026, 1, 3)) return "元旦假期";
        if (date >= new DateOnly(2026, 2, 15) && date <= new DateOnly(2026, 2, 23)) return "春节假期";
        if (date >= new DateOnly(2026, 4, 4) && date <= new DateOnly(2026, 4, 6)) return "清明节假期";
        if (date >= new DateOnly(2026, 5, 1) && date <= new DateOnly(2026, 5, 5)) return "劳动节假期";
        if (date >= new DateOnly(2026, 6, 19) && date <= new DateOnly(2026, 6, 21)) return "端午节假期";
        if (date >= new DateOnly(2026, 9, 25) && date <= new DateOnly(2026, 9, 27)) return "中秋节假期";
        return "国庆节假期";
    }

    private static HashSet<DateOnly> Build2026()
    {
        var dates = new HashSet<DateOnly>();
        AddRange(dates, new(2026, 1, 1), new(2026, 1, 3));
        AddRange(dates, new(2026, 2, 15), new(2026, 2, 23));
        AddRange(dates, new(2026, 4, 4), new(2026, 4, 6));
        AddRange(dates, new(2026, 5, 1), new(2026, 5, 5));
        AddRange(dates, new(2026, 6, 19), new(2026, 6, 21));
        AddRange(dates, new(2026, 9, 25), new(2026, 9, 27));
        AddRange(dates, new(2026, 10, 1), new(2026, 10, 7));
        return dates;
    }

    private static void AddRange(HashSet<DateOnly> dates, DateOnly start, DateOnly end)
    {
        for (var date = start; date <= end; date = date.AddDays(1)) dates.Add(date);
    }
}
