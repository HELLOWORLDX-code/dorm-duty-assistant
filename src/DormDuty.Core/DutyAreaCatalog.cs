namespace DormDuty.Core;

// Optional examples only. A new installation does not add these to its schedule.
public static class DutyAreaCatalog
{
    public const string Washroom = "厕所与洗漱区";
    public const string Sweep = "扫地（全宿舍）";
    public const string Mop = "拖地①（全宿舍）";
    public const string MopSecond = "拖地②（全宿舍）";
    public const string TrashAndTidy = "倒垃圾与整理生活区";
    public const string Inspect = "检查、拍视频并发送";
    public static IReadOnlyList<string> DefaultAreas { get; } = [Washroom, Sweep, Mop, MopSecond, TrashAndTidy, Inspect];

    public static string GetDetails(string area) => area switch
    {
        Washroom => "1. 确认厕所无人使用，使用专用刷具清理便池和周边污物，并冲洗干净。\n2. 清理水池、台面与排水口可见杂物，擦去积水；堵塞或漏水及时报修。\n3. 将面盆和洗漱用品按约定位置摆齐，不混用或丢弃他人物品。\n4. 厕所与生活区工具分开，清洁剂不混用；工具清洗后归位。\n完成标准：便池、水池无明显污物，台面整齐、无积水，排水通畅。",
        Sweep or "扫地" => "1. 在拖地前清扫住宿区、床边、可触及的床下、过道、门后、墙角、洗漱区和厕所。\n2. 捡走大件垃圾，再扫净头发、灰尘和碎屑，不将垃圾扫入排水口。\n3. 临时移动的鞋子和凳子放回原位，不翻动私人物品或搬动通电设备。\n4. 垃圾放入垃圾袋，工具清理后归位。\n完成标准：地面、墙边和角落无可见垃圾，随后通知当天负责拖地的人员。",
        Mop or MopSecond or "拖地" => "1. 扫地完成后再拖地；多人共同负责时，先分好区域，协作覆盖整个宿舍。①②仅区分岗位，不代表先后遍数。\n2. 拖净住宿区、过道、门口、洗漱区和厕所；厕所使用专用拖具。\n3. 拖把拧至不滴水，污水及时更换，清除脚印和污渍，不让水接触插座和电器。\n4. 确认没有漏拖和积水，提醒他人避开湿地；清洗拖具、拧干挂好。\n完成标准：负责区域干净，无遗漏和明显积水，工具归位。",
        TrashAndTidy => "1. 收集生活区和厕所垃圾桶的垃圾，扎好袋口，送至指定投放点。\n2. 擦净垃圾桶脏处，每个垃圾桶套好新垃圾袋并固定袋口。\n3. 整理公共桌面、窗台及生活区物品，鞋子、凳子和衣架按约定位置摆齐。\n4. 不擅自丢弃或翻动私人物品，不在门口、通道和消防设施前堆放物品。\n完成标准：垃圾清走、垃圾袋更换，物品整齐、通道畅通。",
        Inspect => "1. 等当天各项工作完成后，按实际分工检查地面、厕所、水池、垃圾桶和物品摆放。\n2. 发现遗漏，告知对应人员补做并复查，确认工具归位、地面无积水。\n3. 如团队约定需要视频，先确认场所无人正在使用，并征得相关人员同意；避免拍到他人身体、脸及私人信息。\n4. 在约定渠道手动发送给团队指定接收人，注明日期和检查人员。\n完成标准：应检查的工作已完成。软件不会自动拍摄、上传或发送。",
        _ => "1. 按团队约定完成本项目，注意公共区域卫生和用电安全。\n2. 不擅自丢弃或挪用他人物品，结束后工具归位。\n3. 自查负责区域是否干净、整齐；如安排了检查人员，完成后通知对方。"
    };
}
