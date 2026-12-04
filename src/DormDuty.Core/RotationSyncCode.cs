using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace DormDuty.Core;

public static class RotationSyncCode
{
    private const string Prefix = "DD3-";
    private static readonly JsonSerializerOptions Options = new() { PropertyNamingPolicy = JsonNamingPolicy.CamelCase };

    public static string Create(ScheduleConfig config)
    {
        ArgumentNullException.ThrowIfNull(config);
        config.Validate();
        var data = new SyncData(ScheduleConfig.CurrentPlanVersion, config.AlgorithmVersion, config.CalendarVersion, config.RotationAnchorDate,
            [.. config.People], [.. config.Areas], [.. config.Holidays.Order()], [.. config.RestDays.Order()], [.. config.MakeupDays.Order()]);
        var payload = JsonSerializer.SerializeToUtf8Bytes(data, Options);
        return $"{Prefix}{Base64UrlEncode(payload)}.{Checksum(payload)}";
    }

    public static void Apply(string code, ScheduleConfig target)
    {
        ArgumentNullException.ThrowIfNull(target);
        if (code?.Trim().StartsWith("DD1-", StringComparison.Ordinal) == true || code?.Trim().StartsWith("DD2-", StringComparison.Ordinal) == true)
            throw new FormatException("旧版轮换码不能导入通用版，请在通用版重新设置并分享 DD3 轮换码。");
        if (string.IsNullOrWhiteSpace(code) || code.Length > 1000000 || !code.Trim().StartsWith(Prefix, StringComparison.Ordinal))
            throw new FormatException("这不是有效的宿舍轮换码。");
        var parts = code.Trim()[Prefix.Length..].Split('.');
        if (parts.Length != 2) throw new FormatException("轮换码格式不完整。");

        byte[] payload;
        try { payload = Base64UrlDecode(parts[0]); }
        catch (FormatException) { throw new FormatException("轮换码内容无法读取。"); }
        if (!CryptographicOperations.FixedTimeEquals(Encoding.ASCII.GetBytes(Checksum(payload)), Encoding.ASCII.GetBytes(parts[1].ToUpperInvariant())))
            throw new FormatException("轮换码校验失败，请重新完整复制。");

        SyncData data;
        try { data = JsonSerializer.Deserialize<SyncData>(payload, Options) ?? throw new FormatException("轮换码内容不能为空。"); }
        catch (JsonException) { throw new FormatException("轮换码内容损坏或缺少必需字段。"); }
        if (data.Version != ScheduleConfig.CurrentPlanVersion || data.AlgorithmVersion != ScheduleConfig.CurrentAlgorithmVersion || data.CalendarVersion != ScheduleConfig.CurrentCalendarVersion)
            throw new FormatException("轮换码版本或日历不兼容，请全部使用同一通用版本。");
        if (data.People is null || data.Areas is null || data.Holidays is null || data.RestDays is null || data.MakeupDays is null ||
            data.Holidays.Distinct().Count() != data.Holidays.Count || data.RestDays.Distinct().Count() != data.RestDays.Count ||
            data.MakeupDays.Distinct().Count() != data.MakeupDays.Count)
            throw new FormatException("轮换码中的人员、项目或日期列表无效。");

        var proposed = target.Clone();
        proposed.PlanVersion = data.Version;
        proposed.AlgorithmVersion = data.AlgorithmVersion;
        proposed.CalendarVersion = data.CalendarVersion;
        proposed.RotationAnchorDate = data.RotationAnchorDate;
        proposed.People = [.. data.People];
        proposed.Areas = [.. data.Areas];
        proposed.Holidays = [.. data.Holidays];
        proposed.RestDays = [.. data.RestDays];
        proposed.MakeupDays = [.. data.MakeupDays];
        try { proposed.Validate(); }
        catch (InvalidOperationException ex) { throw new FormatException(ex.Message, ex); }

        // Do not mutate the target until every imported field has been checked.
        target.PlanVersion = proposed.PlanVersion;
        target.AlgorithmVersion = proposed.AlgorithmVersion;
        target.CalendarVersion = proposed.CalendarVersion;
        target.RotationAnchorDate = proposed.RotationAnchorDate;
        target.People = proposed.People;
        target.Areas = proposed.Areas;
        target.Holidays = proposed.Holidays;
        target.RestDays = proposed.RestDays;
        target.MakeupDays = proposed.MakeupDays;
    }

    private static string Checksum(byte[] payload) => Convert.ToHexString(SHA256.HashData(payload))[..12];
    private static string Base64UrlEncode(byte[] data) => Convert.ToBase64String(data).TrimEnd('=').Replace('+', '-').Replace('/', '_');
    private static byte[] Base64UrlDecode(string value)
    {
        var padded = value.Replace('-', '+').Replace('_', '/');
        padded += new string('=', (4 - padded.Length % 4) % 4);
        return Convert.FromBase64String(padded);
    }

    private sealed record SyncData(
        [property: JsonRequired] int Version,
        [property: JsonRequired] string AlgorithmVersion,
        [property: JsonRequired] string CalendarVersion,
        [property: JsonRequired] DateOnly RotationAnchorDate,
        [property: JsonRequired] List<string> People,
        [property: JsonRequired] List<string> Areas,
        [property: JsonRequired] List<DateOnly> Holidays,
        [property: JsonRequired] List<DayOfWeek> RestDays,
        [property: JsonRequired] List<DateOnly> MakeupDays);
}
