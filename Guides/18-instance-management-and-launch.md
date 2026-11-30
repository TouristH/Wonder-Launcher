# 实例管理与游戏启动

已有游戏文件时，从“实例管理”导入目录。第一次安装可从[下载中心](33-download-center.md)创建实例。Wonder 能读取自己的原生配置，以及官方启动器、HMCL、PCL、Prism 和 MultiMC 的部分本地配置。要使用已有在线身份，请在 [Wonder 账户中心](26-account-management.md)登录。

## 添加与选择实例

1. 从桌面或组件库打开“实例管理”，添加游戏目录。可选择游戏根目录、`versions`、单个版本目录、Prism/MultiMC 的实例或其 `minecraft` 子目录，也可选择含有 `instances` 的启动器根目录。
2. 在左侧选择游戏根目录，右侧查看其中的实例。右上角可在列表与网格之间切换。Wonder 扫描所选位置的直接相关目录，卡片显示名称、路径和从本地元数据读出的游戏、加载器及明确记录的 OptiFine 版本。信息不足时显示“版本待识别”。
3. 点击卡片选中启动目标。卡片右侧“设置”可编辑该实例，同时保留当前启动目标。
4. 在账户中心选择身份，再点击“启动游戏”组件的任意位置。组件上会显示此次要用的实例、版本和账户。

## 调整启动设置

从卡片进入“设置”。“实例信息”“Java 与内存”“游戏窗口”“高级启动参数”分别用于修改名称和游戏目录、指定 Java 与内存、调整窗口尺寸和全屏、填写额外 JVM 与游戏参数。用“当前有效设置与来源诊断”核对最终采用的值。

每个字段按 **内置默认值 → 来源启动器的有效配置 → Wonder 游戏全局设置 → 单个实例覆盖** 依次合并。后面的明确值优先。留空表示继承，额外参数可勾选“清空”以覆盖为空。最小和最大内存均可拖动滑块或键入精确值，两端互相约束。输入框留空时，滑块以浅色显示继承值。

游戏目录单独为每个实例设置。要恢复继承，在当前实例使用“清除实例覆盖”，或在全局页面使用“恢复继承设置”清除 Wonder 全局值。切换实例和返回列表会保留本窗口的草稿，关闭窗口前请分别点“保存设置”。设置保存在 Wonder 的实例索引及适用的原生配置中，来源启动器的配置和游戏自身的存档、模组与 `options.txt` 各自保留。[设置分类与保存](21-settings-pages-and-instance-cards.md#设置分类与保存)

## 管理实例资源

从实例卡片进入 **设置 → 资源管理**，选择分类，用关键词筛选名称、文件名或元数据。点选资源查看详情，缺图时显示分类图标。列表来自当前实例实际使用的游戏目录，共用目录的实例也会共享这批资源。

| 分类 | 能查看什么 | 可执行的操作 |
| --- | --- | --- |
| 模组 | 图标、名称、版本、加载器、依赖 | 禁用时给文件名添加 `.disabled`，启用时恢复原名。 |
| 资源包、光影包 | 预览、介绍、格式版本或光影预设 | 启用后在游戏内选择。ZIP 通过 `.disabled` 控制可见性，解压的包在游戏资源目录与 `.wonder-disabled` 间移动。 |
| 地图（存档） | 存档图标、名称、游戏版本、模式和上次游玩时间 | 隐藏时移出 `saves`，恢复显示时移回。同名存档会提示冲突。删除地图会回收整个存档目录。 |
| 截图 | `screenshots` 下的图片、大小、时间和缩略图 | 按文件名查找，点击“查看大图”预览。 |

点击“删除”并核对路径，输入小写 `sure` 后，该项会移入系统回收站。在模组、资源包和光影包分类中，点“搜索在线资源”会带着当前实例打开下载中心。安装完成后点击“刷新”更新本地列表。[下载对应资源](33-download-center.md#模组整合包资源包和光影)

游戏运行时可以浏览资源，修改请先退出游戏。目标目录有排队、运行、暂停或失败的下载任务时，可继续查看。要启停、删除资源或移动目录，请先完成任务，或取消并等待后台工作停止。

## 刷新与目录管理

启动 Wonder 时会重读已登记目录。添加或移动目录、保存实例的游戏目录、关闭详情以及下载完成时，也会刷新对应目录。要手动更新，使用“重新读取来源”。新发现的实例会加入列表，已有实例保留 Wonder 名称、ID、覆盖设置和当前选择。

Wonder 自建实例优先读取 `.minecraft/wonder.instance.json`。配置缺失、损坏或身份不符时，详情会显示诊断，原登记保留。恢复匹配原实例 ID 的配置后，在目录设置中重新读取。其他实例仍可访问。

导入时按来源路径和官方 profile 标识识别已有登记。遇到历史重复登记时，请先查看来源诊断、核对路径与覆盖值。列表上的“删除”会回收磁盘文件；若要保留这些文件，请取消删除。目录移动、改名和回收的操作范围见[实例选择与目录操作](22-instance-selection-and-directory-actions.md)。

### 官方 profile 导入

固定版本 profile 使用指定的本地版本。`latest-release` 与 `latest-snapshot` 分别按版本描述的发布时间选择**已安装的**最新正式版或快照。缺少对应版本时，先用原启动器安装，再重新读取。各 profile 分别保留自己的 `gameDir`、Java 与启动参数。即使共用一个游戏版本，也会各自登记。当某个 profile 改用另一版本时，刷新会更新原条目。[Mojang 版本清单](https://piston-meta.mojang.com/mc/game/version_manifest_v2.json)

## 启动状态与失败处理

“启动游戏”和“启动日志”是两个组件，可以从组件库分别拖到桌面。点击启动后，本次任务使用点击时的实例、参数和账户，卡片显示准备或运行状态。要看详细进度，打开“启动日志”或点击“查看启动状态”。准备期间可选“取消启动准备”。

启动日志共享最近 200 行脱敏记录，每行最多 2048 字符。隐藏日志组件会暂停它的显示更新，再次展开即可接上当前状态。移除快捷方式或关闭状态窗口后任务照常运行。退出 Wonder 后，已启动的游戏可以继续运行，启动器结束对它的监控。

| 准备时遇到的问题 | 如何处理 |
| --- | --- |
| 缺少必需文件 | 按提示核对主类、客户端 JAR、当前平台适用的库、资产索引和资源对象。已有实例需从来源补齐文件再启动，目前没有一键依赖修复。 |
| 仅缺可选日志 XML | 已知格式会采用 Wonder 缓存中的控制台配置，其余使用游戏默认日志。原生库统一提取到 `WonderData/cache/natives`。 |
| 身份或参数被拒绝 | 核对当前账户并重新验证。身份、游戏目录和窗口选项使用各自的设置字段，额外参数不能覆盖它们。离线身份用于离线启动，不能认证正版服务器或核验微软游戏所有权。 |
| 实例设置保存失败 | `WonderData/instances.json` 保留上次成功写入的索引。根据提示恢复写入条件，再重新保存。[数据保存与恢复](15-portable-data-and-motion.md) |

### 启动与 Java

实例既未指定 Java 路径，也未从上级配置继承路径时，Wonder 根据游戏版本与继承链的 Java 主版本要求自动选择。Prism/MultiMC 元数据声明多个兼容版本时，优先使用其中较低的可用版本。已知正式版或预发行版缺少声明时，按游戏版本推断。[Mojang 版本清单](https://piston-meta.mojang.com/mc/game/version_manifest_v2.json) · [Prism 组件元数据示例](https://raw.githubusercontent.com/PrismLauncher/meta-launcher/master/net.minecraft/1.17.1.json)

自动查找涵盖实例自带运行时、`JAVA_HOME`、`PATH` 与常见系统安装目录。若提示找不到所需主版本，请安装对应 Java，或到“Java 与内存”指定可执行文件。实际采用的版本与路径会出现在启动日志中。

### 资源索引兼容

优先读取 `assets/indexes/` 中以 `assetIndex.id` 命名的 JSON。缺少标准文件时，会尝试旧 `assets` 字段声明的名称或 `1.x` 对应的数字文件名。候选文件的 SHA-1 必须与元数据匹配。验证通过后，Wonder 会把实际索引名传给游戏。验证失败时，按提示核对期望的索引与找到的候选文件。

### 保存崩溃诊断包

启动失败、游戏返回非零退出码，或产生新的 Minecraft/JVM 崩溃报告时，Wonder 会询问是否保存诊断。即使未打开日志组件也会看到提示。点击“保存错误日志”，再点“打开保存目录”即可找到本地 ZIP，默认在 `WonderData/CrashReports/`。

包内汇总本次启动器记录、游戏标准输出与错误输出、可读取的 Minecraft 日志、崩溃报告与 JVM 致命错误日志，以及实例、版本、加载器、Java、模组和退出信息。启动记录最多 32 MiB，另附界面最近日志；诊断文件有数量和体积上限，截断或跳过原因见 `summary.json`。

分享前先解压检查。Wonder 会过滤当前游戏访问令牌，日志仍可能含有用户名、本地路径、服务器地址或模组写入的个人信息。

## 来源兼容范围

| 来源 | 可读取的内容 | 导入后注意事项 |
| --- | --- | --- |
| 官方目录 | 本地版本描述，固定版本与 `latest-*` profile 的名称、游戏目录、Java、内存、JVM 参数和分辨率 | 账户在 Wonder 单独登录，自动版本从本机已安装版本选择。 |
| HMCL | `hmclversion.cfg`、相关全局配置、新版实例设置、覆盖清单和父预设 | 缺少预设会显示诊断。自动 Java、自动内存策略请核对实际有效值。 |
| PCL | `PCL/Setup.ini`、`PCL/config.json` 及相关显式 Java、内存、参数和隔离设置 | 对注册表全局项、自动内存或隔离、Java 范围和窗口策略，请核对诊断并按需填写覆盖值。 |
| Prism / MultiMC | `instance.cfg`、全局配置、覆盖开关、`mmc-pack.json`、本地 patches 和共享元数据缓存 | 支持相关本地库与 tweakers。最大化和全屏分别处理。元数据残缺时可先登记，启动前需补齐。 |

启动支持标准版本继承、库覆盖、平台与功能规则、现代参数、旧式 `minecraftArguments`、`virtual/map_to_resources` 资产映射、Prism 主 JAR 和本地库。Forge/NeoForge 客户端安装处理器由下载中心执行。依赖启动前后脚本、jarMods、额外 agents、未知 Prism traits，或来源启动器专用渲染器与优化的实例，请核对这些需求后选择启动方式。

## 格式参考与代码来源

Wonder 使用 .NET 标准库，根据公开格式独立编写适配器。字段含义与格式可查阅以下来源。

- HMCL 的设置、覆盖清单和预设结构见 [GameSettings.java](https://github.com/HMCL-dev/HMCL/blob/main/HMCL/src/main/java/org/jackhuang/hmcl/setting/GameSettings.java)、[GameSettingsPresets.java](https://github.com/HMCL-dev/HMCL/blob/main/HMCL/src/main/java/org/jackhuang/hmcl/setting/GameSettingsPresets.java) 和 [LegacyGameSettingsMigrator.java](https://github.com/HMCL-dev/HMCL/blob/main/HMCL/src/main/java/org/jackhuang/hmcl/setting/LegacyGameSettingsMigrator.java)。
- PCL 的配置键见 [Settings.vb](https://github.com/Meloong-Git/PCL/blob/main/Plain%20Craft%20Launcher%202/Pages/PageSetup/Settings.vb)。
- Prism 的继承开关、窗口字段与组件结构见 [MinecraftInstance.cpp](https://github.com/PrismLauncher/PrismLauncher/blob/develop/launcher/minecraft/MinecraftInstance.cpp) 和 [Prism 元数据](https://meta.prismlauncher.org/v1/net.minecraft/1.20.1.json)。
- Java 标准流编码见 [OpenJDK JEP 400](https://openjdk.org/jeps/400)。各上游项目的归属与许可见[第三方声明](../THIRD-PARTY-NOTICES.md)。
