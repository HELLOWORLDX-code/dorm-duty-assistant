using System.Text.Json;

namespace DormDuty.Core;

public sealed record ScheduleHistoryEntry(DateOnly Date, string Person, string Area, DateTime RecordedAt);

public sealed class ScheduleHistoryStore(string filePath)
{
    private static readonly JsonSerializerOptions Options = new() { WriteIndented = true, PropertyNameCaseInsensitive = true };
    public string FilePath { get; } = filePath;

    public List<ScheduleHistoryEntry> Load() => AtomicJsonFile.Locked(FilePath, ReadEntries);

    private List<ScheduleHistoryEntry> ReadEntries()
    {
        if (!File.Exists(FilePath)) return [];
        try { return JsonSerializer.Deserialize<List<ScheduleHistoryEntry>>(File.ReadAllText(FilePath), Options) ?? []; }
        catch (JsonException)
        {
            var backup = AtomicJsonFile.Backup(FilePath, "broken");
            throw new IOException($"历史记录损坏，原文件及备份 {backup} 已保留，未覆盖历史。");
        }
    }

    public void Record(DailySchedule schedule)
    {
        if (!schedule.IsDutyDay) return;
        AtomicJsonFile.Locked(FilePath, () =>
        {
            var entries = ReadEntries();
            if (entries.Any(x => x.Date == schedule.Date)) return false;
            var now = DateTime.Now;
            entries.AddRange(schedule.Assignments.Select(x => new ScheduleHistoryEntry(schedule.Date, x.Person, x.Area, now)));
            Save(entries);
            return true;
        });
    }

    private void Save(List<ScheduleHistoryEntry> entries)
    {
        AtomicJsonFile.Write(FilePath, JsonSerializer.Serialize(entries.OrderBy(x => x.Date).ThenBy(x => x.Person), Options));
    }
}
