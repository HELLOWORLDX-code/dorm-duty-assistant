# 卫生轮值助手 DutyRoster

一个离线 Windows 卫生排班和提醒工具。首次启动是空名单、空任务，由使用者自己添加，不附带任何实际成员资料。

支持今天和明天的分工、未来 1—4 周预览、自定义起算日、成员与任务增删、假期和补课设置、每日弹窗、安排历史，以及跨电脑手动分享计划。

## 下载与完整文档

- [直接下载 Windows x64 单文件 EXE](https://github.com/HELLOWORLDX-code/dorm-duty-assistant/releases/download/v3.0.0/DutyRoster.exe)
- [下载完整最新源码 ZIP](https://github.com/HELLOWORLDX-code/dorm-duty-assistant/archive/refs/heads/main.zip)
- [发行页面与校验文件](https://github.com/HELLOWORLDX-code/dorm-duty-assistant/releases/tag/v3.0.0)
- [详细使用指南与常见问题](docs/使用指南.md)
- [轮换规则与源码结构](docs/轮换规则与源码结构.md)
- [构建测试与维护](docs/构建测试与维护.md)
- [版本记录与交付范围](CHANGELOG.md)

仓库保存通用版完整源码、测试、构建脚本与文档。运行数据由使用者自行生成和保管，不随开源项目提供。EXE 和最新源码均可独立从 GitHub 下载，不依赖开发者电脑上的目录。

## 开始使用

1. 从 Releases 下载 `DutyRoster.exe`，放进固定文件夹，双击运行。需要 Windows 10/11 x64；不支持手机或 macOS。源码 ZIP 不能直接双击运行，需要按下文构建。
2. 打开“人员”，输入姓名或代号，点“添加”。名单顺序会影响轮换，请由一位负责人统一维护。
3. 打开“项目”，逐项添加任务，例如“实验室扫地”“实验室拖地”“接水”“垃圾整理A”“垃圾整理B”。两人共同做一件事时，用两个不同名称的岗位表示，现场协调具体分工。
4. 在“提醒与假期”选择计划起算日，点击“保存提醒设置”。首次运行的起算日为北京时间当天；未添加完人员和任务前不安排工作。
5. 返回“今天与明天”看分工；“查看排班”可查看未来 7、14、28 天或自选起止日期，最多 366 天。
6. 如需自动提醒，勾选“每天提醒”、设置时间并保存。开机启动也由使用者自行勾选，默认关闭。

不想再使用时，在托盘图标右键点“退出”；如果勾选过开机启动，先到“提醒与假期”取消勾选并保存。关闭主窗口只隐藏到托盘。

## 怎么轮换

每个实际打扫日推进一次，休息日不推进。按任务顺序给成员分配，每天向后轮换一个位置：

- 成员多于任务：未分配到任务的成员轮休。
- 任务多于成员：有人当天会承担多个任务。
- 成员和任务不变时，每经过“成员数”个打扫日，每人轮到每个任务一次。
- 两个同类岗位计两次，不会自动把文字相近的项目合为一项。

例如 7 人、5 个岗位时，每天 5 人值日、2 人轮休；每 7 个打扫日，每人各岗位一次、轮休两次。这里均衡的是岗位安排次数，软件不测量实际劳动时间。

目前没有“某人永远检查”这种固定岗位功能，也不会自动拍视频、上传或发送 QQ 消息。自定义项目的详细要求需要团队自行约定；内置常见任务有说明。

## 多台电脑保持一致

在“轮换同步码”复制 `DD3-` 代码，交给其他电脑应用。所有电脑使用同一版本、同一个代码和正确的系统日期，才会显示相同计划。

这不是云同步。修改名单、项目、起算日、放假或补课后，要重新分享代码。代码包含完整名单，请仅发给需要参与的成员，不要贴到公开 Issue。

## 假期与补课

内置中国大陆 **2026 年**法定假期和调休补班日期。普通周末休息，补班计入轮换；学校或团队另有安排时，手工设置放假和补课日期。未预设任何学校寒暑假。

手工补课优先于默认假期，手工放假可以取消默认补班；同一天只能选一种设置。2027 年及以后需要更新日历或手工录入，软件不自动下载新校历。日期按北京时间计算。

## 提醒和历史

自动提醒需启用、程序运行且已添加人员和任务。电脑晚启动或从睡眠恢复后，到点的提醒会补发；关机时无法提醒。弹窗显示今天和明天，点击确认后当天不再自动重复。

历史是“安排过什么”，不代表实际完成。旧快照保留，修改计划只改变未来计算，不会把旧记录重写成新名单。未来预览不写入历史。

## 数据与隐私

- 用户添加的名单仅存本机：优先保存到 EXE 旁的 `data-public`，不可写时使用 `%LOCALAPPDATA%\DutyRoster.OpenSource\data-public`。
- `settings.json` 保存计划，`history.json` 保存安排历史；提醒审计和确认保存为 JSONL。备份和同步码也可能包含姓名。
- 首次运行不会导入旧私人版数据，公开版与旧版自启项、互斥标识和数据目录相互隔离。
- 对外分发只给干净 EXE。不要把自己的 data、历史、同步码、截图或备份一起上传。

## 从源码构建

需要 Windows x64 和 .NET 10 SDK（支持 WPF 的 Windows 桌面开发组件）。

```powershell
dotnet restore DormDutyAssistant.slnx --configfile NuGet.Config
dotnet build DormDutyAssistant.slnx -c Release --no-restore
dotnet run --project tests/DormDuty.Core.Tests -c Release --no-build
dotnet publish src/DormDuty.App -c Release -r win-x64 --self-contained true --configfile NuGet.Config -o release
./release/DutyRoster.exe --self-test
```

也可在项目根目录运行 `powershell -NoProfile -ExecutionPolicy Bypass -File scripts/build.ps1`，一次完成上述构建、核心测试和隔离界面测试。

`release/DutyRoster.exe` 是自包含单文件，接收者无需安装 .NET。`--self-test` 使用隔离数据和虚构成员；`--preview` 也使用独立数据、不设置开机启动。不要将自测产出的数据和报告混入发行包。

项目结构：

- `src/DormDuty.Core`：配置、轮换、同步码和历史。
- `src/DormDuty.App`：WPF 界面、托盘和提醒。
- `tests/DormDuty.Core.Tests`：离线核心回归。

## 开源许可

MIT，可使用、修改和再分发，见 [LICENSE](LICENSE)。提交问题时请用虚构姓名、隐藏路径和同步码中的个人资料。
