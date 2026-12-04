using System.Text.Json;

namespace DormDuty.Core;

public sealed class JsonConfigStore(string filePath)
{
    private static readonly JsonSerializerOptions Options = new() { WriteIndented = true, PropertyNameCaseInsensitive = true };
    private static readonly string[] RequiredProperties =
    [
        nameof(ScheduleConfig.PlanVersion), nameof(ScheduleConfig.AlgorithmVersion), nameof(ScheduleConfig.CalendarVersion),
        nameof(ScheduleConfig.RotationAnchorDate), nameof(ScheduleConfig.People), nameof(ScheduleConfig.Areas),
        nameof(ScheduleConfig.Holidays), nameof(ScheduleConfig.MakeupDays), nameof(ScheduleConfig.RestDays)
    ];
    public string FilePath { get; } = filePath;
    public string? LastLoadNotice { get; private set; }

    public ScheduleConfig Load() => AtomicJsonFile.Locked(FilePath, () =>
    {
        LastLoadNotice = null;
        if (!File.Exists(FilePath)) return new ScheduleConfig();
        ScheduleConfig config;
        try
        {
            var json = File.ReadAllText(FilePath);
            using var document = JsonDocument.Parse(json);
            if (document.RootElement.ValueKind != JsonValueKind.Object) throw new JsonException("设置必须为对象。");
            var properties = document.RootElement.EnumerateObject().Select(x => x.Name).ToList();
            if (properties.Distinct(StringComparer.OrdinalIgnoreCase).Count() != properties.Count)
                throw new InvalidOperationException("设置中有重复字段，原文件已保留，请检查后重试。");
            if (RequiredProperties.Any(name => !properties.Contains(name, StringComparer.OrdinalIgnoreCase)))
                throw new InvalidOperationException("设置不是完整的通用版配置；不会自动迁移旧版名单，请在通用版重新设置。");
            config = JsonSerializer.Deserialize<ScheduleConfig>(json, Options) ?? throw new JsonException("设置不能为空。");
        }
        catch (JsonException)
        {
            var backup = AtomicJsonFile.Backup(FilePath, "broken");
            config = new ScheduleConfig();
            AtomicJsonFile.Write(FilePath, JsonSerializer.Serialize(config, Options));
            LastLoadNotice = $"设置文件损坏，原文件已备份至 {backup}；现已恢复空白配置，提醒和开机启动均关闭，请重新添加成员和项目。";
            return config;
        }

        // A different edition/version is never silently converted into a new plan.
        config.Validate();
        return config;
    });

    public void Save(ScheduleConfig config)
    {
        ArgumentNullException.ThrowIfNull(config);
        config.Validate();
        AtomicJsonFile.Locked(FilePath, () =>
        {
            AtomicJsonFile.Write(FilePath, JsonSerializer.Serialize(config, Options));
            return true;
        });
    }
}
