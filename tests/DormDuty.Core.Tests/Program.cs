using DormDuty.Core;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

var tests = new (string Name, Action Run)[]
{
    ("首次使用为空白且提醒和自启动关闭", BlankDefaults),
    ("无成员或无项目时不排班且轮次为零", IncompletePlansAreSafe),
    ("从空白添加后可排班且删除到空可保存", ConfigureAndClear),
    ("空集合有效但null重复及异常名称无效", InvalidValuesAreRejected),
    ("不同人数与岗位比例均匀轮换", ProportionalFairness),
    ("生效日期和休息日起点不会偏移轮次", AnchorBoundaries),
    ("2026节假日补班及普通周末一致", NationalCalendar),
    ("手动打扫休息优先级和删除恢复", ManualDates),
    ("无特定学校寒暑假且兼容标记不改变日历", NoSchoolCalendar),
    ("空白部分配置完整计划均可跨电脑同步", SyncAllStates),
    ("同步保留本机提醒确认和启动设置", SyncKeepsLocalSettings),
    ("坏码与非法集合导入失败不污染设置", FailedSyncIsAtomic),
    ("旧版本同步和配置拒绝且不自动迁移", OldVersionsAreRejected),
    ("设置保存重启克隆不共享集合", ConfigPersistence),
    ("损坏JSON备份后恢复空白配置", BrokenConfigRecoversBlank),
    ("完整但非法设置不被覆盖", InvalidConfigIsPreserved),
    ("历史记录只记打扫日且同日不重写", HistoryIsIdempotent),
    ("历史并发多实例无重复或丢失", ConcurrentHistory),
    ("损坏历史保留原文件并报告错误", BrokenHistoryIsPreserved),
    ("示例岗位为可选且详情不假定人数", OptionalCatalog)
};
var failures = new List<string>();
foreach (var test in tests)
{
    try { test.Run(); Console.WriteLine($"PASS  {test.Name}"); }
    catch (Exception ex) { failures.Add($"FAIL  {test.Name}: {ex.Message}"); Console.WriteLine(failures[^1]); }
}
Console.WriteLine($"结果：{tests.Length - failures.Count}/{tests.Length} 通过");
return failures.Count == 0 ? 0 : 1;

static DateOnly D(int month, int day) => new(2026, month, day);
static ScheduleConfig Config(int people = 6, int areas = 6) => new()
{
    RotationAnchorDate = D(9, 20),
    People = Enumerable.Range(0, people).Select(i => ((char)('A' + i)).ToString()).ToList(),
    Areas = Enumerable.Range(1, areas).Select(i => "任务" + i).ToList()
};

static void BlankDefaults()
{
    var before = DateOnly.FromDateTime(DateTimeOffset.UtcNow.ToOffset(TimeSpan.FromHours(8)).DateTime);
    var config = new ScheduleConfig();
    var after = DateOnly.FromDateTime(DateTimeOffset.UtcNow.ToOffset(TimeSpan.FromHours(8)).DateTime);
    config.Validate();
    Equal(0, config.People.Count); Equal(0, config.Areas.Count); True(!config.IsConfigured, "首次使用不应带名单或任务");
    True(!config.ReminderEnabled && !config.StartWithWindows, "首次使用关闭自动行为");
    True(config.RotationAnchorDate == before || config.RotationAnchorDate == after, "起点应为北京时间当天");
    Equal(3, config.PlanVersion); True(config.RestDays.SetEquals([DayOfWeek.Saturday, DayOfWeek.Sunday]), "默认周末休息");
}

static void IncompletePlansAreSafe()
{
    foreach (var config in new[] { Config(0, 0), Config(0, 3), Config(3, 0) })
    {
        config.Validate();
        foreach (var date in new[] { D(9, 19), D(9, 20), D(9, 21), D(10, 1), D(11, 30) })
        {
            var schedule = RotationEngine.GetSchedule(date, config);
            True(!schedule.IsDutyDay && schedule.Assignments.Count == 0, "未配置不得分配工作");
            True(schedule.Status.Contains("待设置"), "须明确提示待设置");
            Equal(0, schedule.RotationIndex); Equal(0, RotationEngine.GetRotationIndex(date, config));
            True(!RotationEngine.IsDutyDay(date, config), "所有公开判定均为空态");
        }
    }
}

static void ConfigureAndClear() => InDirectory(directory =>
{
    var path = Path.Combine(directory, "settings.json");
    var store = new JsonConfigStore(path); var config = store.Load();
    config.RotationAnchorDate = D(9, 21); config.People.Add("A"); store.Save(config);
    True(!store.Load().IsConfigured, "仅人员保持未配置");
    config.Areas.Add("任务1"); store.Save(config);
    var ready = store.Load(); True(ready.IsConfigured, "添加项目后可排班");
    Equal(new DutyAssignment("A", "任务1"), RotationEngine.GetSchedule(D(9, 21), ready).Assignments.Single());
    ready.People.Clear(); store.Save(ready);
    True(!store.Load().IsConfigured, "删除最后成员可保存");
    ready.Areas.Clear(); store.Save(ready);
    var empty = store.Load(); Equal(0, empty.People.Count); Equal(0, empty.Areas.Count);
    True(!RotationEngine.GetSchedule(D(9, 22), empty).IsDutyDay, "删空后仍可正常计算");
});

static void InvalidValuesAreRejected()
{
    Action<ScheduleConfig>[] changes =
    [
        c => c.People = null!, c => c.Areas = null!, c => c.People.Add("A"), c => c.People.Add("a"),
        c => c.Areas.Add(c.Areas[0]), c => c.People[0] = " ", c => c.People[0] = " A",
        c => c.Areas[0] = "任务\n内容", c => c.Areas[0] = new string('x', 121),
        c => c.RestDays = null!, c => c.Holidays = null!, c => c.MakeupDays = null!,
        c => c.RestDays = [(DayOfWeek)10], c => c.RestDays = [.. Enum.GetValues<DayOfWeek>()],
        c => c.RotationAnchorDate = DateOnly.MinValue, c => c.MakeupDays.Add(new(2101, 1, 1)),
        c => { c.Holidays.Add(D(10, 10)); c.MakeupDays.Add(D(10, 10)); },
        c => c.PlanVersion = 99, c => c.AlgorithmVersion = "unknown"
    ];
    foreach (var mutate in changes) { var config = Config(); mutate(config); Throws<InvalidOperationException>(config.Validate); }
    Config(0, 0).Validate(); Config(0, 3).Validate(); Config(3, 0).Validate();
}

static void ProportionalFairness()
{
    foreach (var people in new[] { 1, 2, 3, 5, 6, 7 })
    foreach (var areas in new[] { 1, 2, 4, 6, 8 })
    {
        var config = Config(people, areas); config.RotationAnchorDate = D(11, 2); config.RestDays.Clear();
        var assignments = new List<DutyAssignment>();
        for (var offset = 0; offset < people; offset++)
        {
            var day = RotationEngine.GetSchedule(D(11, 2).AddDays(offset), config);
            Equal(areas, day.Assignments.Count);
            Equal(areas, day.Assignments.Select(x => x.Area).Distinct().Count());
            var loads = config.People.Select(p => day.Assignments.Count(x => x.Person == p)).ToList();
            True(loads.Max() - loads.Min() <= 1, "每日工作量数量差不超过一项");
            assignments.AddRange(day.Assignments);
        }
        foreach (var person in config.People)
        {
            Equal(areas, assignments.Count(x => x.Person == person));
            foreach (var area in config.Areas) Equal(1, assignments.Count(x => x.Person == person && x.Area == area));
        }
    }
}

static void AnchorBoundaries()
{
    var config = Config(); config.RotationAnchorDate = D(9, 19);
    True(!RotationEngine.GetSchedule(D(9, 18), config).IsDutyDay, "起点之前不分配");
    Equal(0, RotationEngine.GetSchedule(D(9, 20), config).RotationIndex);
    Equal(1, RotationEngine.GetSchedule(D(9, 21), config).RotationIndex);
    config.RotationAnchorDate = D(9, 25);
    Equal(0, RotationEngine.GetSchedule(D(9, 28), config).RotationIndex);
    Equal(1, RotationEngine.GetSchedule(D(9, 29), config).RotationIndex);
}

static void NationalCalendar()
{
    var config = Config();
    foreach (var date in new[] { D(9, 25), D(9, 26), D(9, 27), D(10, 1), D(10, 7), D(10, 11) })
        True(!RotationEngine.IsDutyDay(date, config), "节假日和普通周末休息");
    Equal("调休补班，需要打扫", RotationEngine.GetSchedule(D(9, 20), config).Status);
    Equal(4, RotationEngine.GetSchedule(D(10, 10), config).RotationIndex);
    Equal(5, RotationEngine.GetSchedule(D(10, 12), config).RotationIndex);
    var expected = new[] { D(1, 4), D(2, 14), D(2, 28), D(5, 9), D(9, 20), D(10, 10) };
    var actual = Enumerable.Range(0, 365).Select(i => D(1, 1).AddDays(i)).Where(ChinaHolidayCalendar.IsMakeupWorkday);
    True(expected.SequenceEqual(actual), "全国调休日列表一致");
}

static void ManualDates()
{
    var config = Config(); config.MakeupDays = [D(9, 26), D(10, 1)]; config.Holidays = [D(10, 10)];
    foreach (var date in config.MakeupDays) Equal("手动打扫日，需要打扫", RotationEngine.GetSchedule(date, config).Status);
    True(!RotationEngine.IsDutyDay(D(10, 10), config), "自定休息覆盖补班");
    Equal(0, RotationEngine.GetSchedule(D(9, 28), config).RotationIndex);
    config.MakeupDays.Remove(D(9, 26));
    True(!RotationEngine.IsDutyDay(D(9, 26), config), "删除手动安排后恢复节假日");
    Equal(5, RotationEngine.GetSchedule(D(9, 28), config).RotationIndex);
    for (var date = D(9, 20); date <= D(10, 12); date = date.AddDays(1))
        Equal(RotationEngine.IsDutyDay(date, config), RotationEngine.GetSchedule(date, config).IsDutyDay);
}

static void NoSchoolCalendar()
{
    var config = Config(); config.RotationAnchorDate = D(1, 1);
    foreach (var date in new[] { D(2, 10), D(2, 14), D(7, 1), D(8, 31) })
        True(RotationEngine.IsDutyDay(date, config), "不使用任何特定学校的寒暑假");
    var first = RotationEngine.GetSchedule(D(8, 31), config);
    config.TestMode = true;
    True(first.Assignments.SequenceEqual(RotationEngine.GetSchedule(D(8, 31), config).Assignments), "兼容日志标记不能改变通用排班");
}

static void SyncAllStates() => InDirectory(directory =>
{
    foreach (var source in new[] { Config(0, 0), Config(0, 2), Config(3, 0), Config(2, 4), Config(6, 6) })
    {
        source.Holidays.Add(D(10, 9)); source.MakeupDays.Add(D(10, 11));
        var code = RotationSyncCode.Create(source); True(code.StartsWith("DD3-"), "使用独立版本前缀");
        var target = Config(1, 1); RotationSyncCode.Apply(code, target);
        Equal(source.IsConfigured, target.IsConfigured);
        var path = Path.Combine(directory, "settings.json");
        new JsonConfigStore(path).Save(target); var restarted = new JsonConfigStore(path).Load();
        Equal(code, RotationSyncCode.Create(restarted));
        foreach (var date in Enumerable.Range(0, 40).Select(i => D(9, 20).AddDays(i)).Reverse())
        {
            var first = RotationEngine.GetSchedule(date, source); var second = RotationEngine.GetSchedule(date, restarted);
            Equal(first.RotationIndex, second.RotationIndex);
            True(first.Assignments.SequenceEqual(second.Assignments), "同码重启并逆序查询仍一致");
        }
    }
});

static void SyncKeepsLocalSettings()
{
    var source = Config(); source.TestMode = true;
    var target = Config(1, 1); target.LastAcknowledgedReminderDate = D(9, 23);
    target.ReminderEnabled = true; target.StartWithWindows = true; target.ReminderTime = new(8, 12);
    RotationSyncCode.Apply(RotationSyncCode.Create(source), target);
    True(target.ReminderEnabled && target.StartWithWindows && !target.TestMode, "本机开关保持");
    Equal(new TimeOnly(8, 12), target.ReminderTime); Equal(D(9, 23), target.LastAcknowledgedReminderDate!.Value);
}

static void FailedSyncIsAtomic()
{
    var target = Config(); var before = JsonSerializer.Serialize(target); var code = RotationSyncCode.Create(target);
    var broken = new[]
    {
        code[..^1] + (code[^1] == 'A' ? 'B' : 'A'),
        Rewrite(code, n => n["people"] = null),
        Rewrite(code, n => n["areas"] = null),
        Rewrite(code, n => n["people"] = new JsonArray("A", "A")),
        Rewrite(code, n => n["people"] = new JsonArray("")),
        Rewrite(code, n => n["areas"] = new JsonArray("X", "X")),
        Rewrite(code, n => n["restDays"] = new JsonArray(0, 0)),
        Rewrite(code, n => n["restDays"] = new JsonArray(99)),
        Rewrite(code, n => n["makeupDays"] = null),
        Rewrite(code, n => n["holidays"] = new JsonArray("2026-10-10", "2026-10-10")),
        Rewrite(code, n => n["makeupDays"] = new JsonArray("0001-01-01")),
        Rewrite(code, n => { n["holidays"] = new JsonArray("2026-10-10"); n["makeupDays"] = new JsonArray("2026-10-10"); }),
        Rewrite(code, n => n.Remove("calendarVersion")),
        Rewrite(code, n => n["algorithmVersion"] = "unsupported"),
        Rewrite(code, n => n["rotationAnchorDate"] = "0001-01-01")
    };
    foreach (var item in broken)
    {
        Throws<FormatException>(() => RotationSyncCode.Apply(item, target));
        Equal(before, JsonSerializer.Serialize(target));
    }
}

static void OldVersionsAreRejected() => InDirectory(directory =>
{
    foreach (var code in new[] { "DD1-old", "DD2-old" })
        Throws<FormatException>(() => RotationSyncCode.Apply(code, Config()));
    var path = Path.Combine(directory, "settings.json");
    var node = JsonSerializer.SerializeToNode(Config())!.AsObject();
    node["PlanVersion"] = 2; node["AlgorithmVersion"] = "unsupported-old"; node["CalendarVersion"] = "unsupported-old";
    var original = node.ToJsonString(); File.WriteAllText(path, original);
    Throws<InvalidOperationException>(() => new JsonConfigStore(path).Load());
    Equal(original, File.ReadAllText(path)); Equal(1, Directory.GetFiles(directory).Length);
    node.Remove("PlanVersion"); original = node.ToJsonString(); File.WriteAllText(path, original);
    Throws<InvalidOperationException>(() => new JsonConfigStore(path).Load());
    Equal(original, File.ReadAllText(path));
});

static void ConfigPersistence() => InDirectory(directory =>
{
    var path = Path.Combine(directory, "settings.json"); var source = Config();
    source.Holidays.Add(D(10, 9)); source.MakeupDays.Add(D(10, 11)); source.LastAcknowledgedReminderDate = D(10, 8);
    var clone = source.Clone(); clone.People.RemoveAt(0); clone.Areas.Clear(); clone.MakeupDays.Clear();
    Equal(6, source.People.Count); Equal(6, source.Areas.Count); Equal(1, source.MakeupDays.Count);
    var store = new JsonConfigStore(path); store.Save(source);
    Equal(JsonSerializer.Serialize(source), JsonSerializer.Serialize(store.Load()));
    True(store.LastLoadNotice is null, "读取正常配置不需要迁移");
});

static void BrokenConfigRecoversBlank() => InDirectory(directory =>
{
    var path = Path.Combine(directory, "settings.json"); File.WriteAllText(path, "{broken");
    var store = new JsonConfigStore(path); var loaded = store.Load();
    True(!loaded.IsConfigured && loaded.People.Count == 0 && loaded.Areas.Count == 0, "损坏恢复为空");
    True(!loaded.ReminderEnabled && !loaded.StartWithWindows, "恢复不启用自动行为");
    Equal("{broken", File.ReadAllText(Directory.GetFiles(directory, "*.broken-*").Single()));
    True(store.LastLoadNotice is not null, "展示损坏备份说明");
    store.Load(); Equal(1, Directory.GetFiles(directory, "*.broken-*").Length);
});

static void InvalidConfigIsPreserved() => InDirectory(directory =>
{
    var path = Path.Combine(directory, "settings.json"); var node = JsonSerializer.SerializeToNode(Config())!.AsObject();
    node["People"] = null; var original = node.ToJsonString(); File.WriteAllText(path, original);
    Throws<InvalidOperationException>(() => new JsonConfigStore(path).Load()); Equal(original, File.ReadAllText(path));
    node["People"] = new JsonArray("A"); node.Remove("MakeupDays"); original = node.ToJsonString(); File.WriteAllText(path, original);
    Throws<InvalidOperationException>(() => new JsonConfigStore(path).Load()); Equal(original, File.ReadAllText(path));
});

static void HistoryIsIdempotent() => InDirectory(directory =>
{
    var path = Path.Combine(directory, "history.json"); var store = new ScheduleHistoryStore(path);
    store.Record(RotationEngine.GetSchedule(D(9, 20), Config(0, 0)));
    store.Record(RotationEngine.GetSchedule(D(9, 25), Config()));
    True(!File.Exists(path), "空态和休息日不产生历史");
    var config = Config(); store.Record(RotationEngine.GetSchedule(D(9, 20), config));
    Equal(6, store.Load().Count); var original = File.ReadAllBytes(path);
    config.People.Reverse(); store.Record(RotationEngine.GetSchedule(D(9, 20), config));
    True(original.SequenceEqual(File.ReadAllBytes(path)), "同日记录不可随配置改变被改写");
});

static void ConcurrentHistory() => InDirectory(directory =>
{
    var path = Path.Combine(directory, "history.json"); var config = Config();
    var dates = Enumerable.Range(0, 30).Select(i => D(9, 20).AddDays(i)).Where(d => RotationEngine.IsDutyDay(d, config)).ToList();
    Parallel.ForEach(Enumerable.Range(0, dates.Count * 3), i =>
        new ScheduleHistoryStore(path).Record(RotationEngine.GetSchedule(dates[i % dates.Count], config)));
    var entries = new ScheduleHistoryStore(path).Load();
    Equal(dates.Count * 6, entries.Count);
    foreach (var day in entries.GroupBy(e => e.Date)) Equal(6, day.Select(e => e.Area).Distinct().Count());
});

static void BrokenHistoryIsPreserved() => InDirectory(directory =>
{
    var path = Path.Combine(directory, "history.json"); File.WriteAllText(path, "{broken");
    var store = new ScheduleHistoryStore(path);
    Throws<IOException>(() => store.Record(RotationEngine.GetSchedule(D(9, 20), Config())));
    Equal("{broken", File.ReadAllText(path)); Equal(1, Directory.GetFiles(directory, "*.broken-*").Length);
});

static void OptionalCatalog()
{
    Equal(0, new ScheduleConfig().Areas.Count);
    foreach (var example in DutyAreaCatalog.DefaultAreas)
        True(DutyAreaCatalog.GetDetails(example).Length > 50, "示例说明完整");
    Equal(DutyAreaCatalog.GetDetails(DutyAreaCatalog.Mop), DutyAreaCatalog.GetDetails(DutyAreaCatalog.MopSecond));
    True(DutyAreaCatalog.GetDetails("自定义任务").Length > 20, "自定义岗位有通用说明");
}

static string Rewrite(string code, Action<JsonObject> mutate)
{
    var encoded = code[4..].Split('.')[0].Replace('-', '+').Replace('_', '/');
    encoded += new string('=', (4 - encoded.Length % 4) % 4);
    var node = JsonNode.Parse(Convert.FromBase64String(encoded))!.AsObject(); mutate(node);
    var payload = Encoding.UTF8.GetBytes(node.ToJsonString());
    var body = Convert.ToBase64String(payload).TrimEnd('=').Replace('+', '-').Replace('/', '_');
    return "DD3-" + body + "." + Convert.ToHexString(SHA256.HashData(payload))[..12];
}

static void InDirectory(Action<string> action)
{
    var directory = Path.Combine(AppContext.BaseDirectory, "test-data", Guid.NewGuid().ToString("N"));
    Directory.CreateDirectory(directory);
    try { action(directory); }
    finally { Directory.Delete(directory, true); }
}
static void Throws<T>(Action action) where T : Exception
{
    try { action(); } catch (T) { return; }
    throw new InvalidOperationException($"应抛出 {typeof(T).Name}");
}
static void Equal<T>(T expected, T actual)
{
    if (!EqualityComparer<T>.Default.Equals(expected, actual)) throw new InvalidOperationException($"期望 {expected}，实际 {actual}");
}
static void True(bool condition, string message)
{
    if (!condition) throw new InvalidOperationException(message);
}
