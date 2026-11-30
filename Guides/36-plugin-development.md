# Wonder 插件开发指南

从一个可点击的计数器开始，本页依次说明如何注册组件、保存配置、显示读数，再按需加入启动文字、操作教程或故事工作台。示例使用 .NET 10 和 Wonder API 2。只想安装或使用现成的插件，见[插件管理](35-plugins.md)。

插件作者直接引用 `Wonder.Extensibility.Contracts`。读宿主源码时，从 `Wonder.Extensibility` 查加载、生命周期、配置、行为报告与组件布局计算，从 `Wonder.Desktop/Plugins` 查 Avalonia 渲染和输入。实际布局由工作区保存。

## 1. 创建一个独立插件

准备 .NET 10 SDK，创建名为 `Wonder.Plugin.Counter` 的类库，目标框架为 `net10.0`。在 Wonder 仓库内可通过 `ProjectReference` 引用契约项目；独立开发时，在下面的 `HintPath` 中填入目标宿主构建出的 `Wonder.Extensibility.Contracts.dll` 路径。组件声明使用契约类型，渲染由宿主完成。

```xml
<Project Sdk="Microsoft.NET.Sdk">
  <PropertyGroup>
    <TargetFramework>net10.0</TargetFramework>
    <ImplicitUsings>enable</ImplicitUsings>
    <Nullable>enable</Nullable>
  </PropertyGroup>
  <ItemGroup>
    <Reference Include="Wonder.Extensibility.Contracts">
      <HintPath>../sdk/Wonder.Extensibility.Contracts.dll</HintPath>
      <Private>false</Private>
    </Reference>
    <None Update="plugin.json" CopyToOutputDirectory="PreserveNewest" />
  </ItemGroup>
</Project>
```

在插件目录根部创建 `plugin.json`。清单给出插件 ID、API 版本和入口类型。打 ZIP 时将清单、`Wonder.Plugin.Counter.dll`、实际依赖和许可证放在包根。契约程序集由宿主共享，插件私有依赖由独立加载上下文解析。宿主接受 API 1 和 2；使用组件及下文贡献接口时声明 API 2。

```json
{
  "id": "wonder.counter",
  "name": "计数示例",
  "description": "展示配置、共享状态和组件动作。",
  "author": "Wonder contributors",
  "version": "1.0.0",
  "apiVersion": 2,
  "entryAssembly": "Wonder.Plugin.Counter.dll",
  "entryType": "Wonder.Plugin.Counter.CounterPlugin",
  "configurationSchema": {
    "version": 1,
    "fields": [
      { "key": "heading", "label": "标题", "type": "string", "default": "计数器", "maxLength": 40 }
    ]
  }
}
```

加入以下入口和运行时。每点一次「增加」，宿主保存新的计数，并刷新同一应用的所有快捷方式。把某个快捷方式收回组件库后，可以再拖出来查看原计数。

```csharp
using System.Globalization;
using System.Text.Json;
using Wonder.Extensibility.Contracts;

namespace Wonder.Plugin.Counter;

public sealed class CounterPlugin : IWonderPlugin
{
    public void Activate(IPluginContext context)
    {
        using var config = JsonDocument.Parse(context.ConfigurationJson);
        var heading = config.RootElement.TryGetProperty("heading", out var value)
            ? value.GetString() ?? "计数器" : "计数器";
        context.RegisterComponent(new(
            new("wonder.counter.main", "计数器", "点击增加计数", 220, 140)
            {
                Desktop = new() { PlaceOnFirstActivation = false } // true：启用时自动放到工作区
            },
            new ComponentCard
            {
                Title = heading,
                Rows = [new("增加", "count") { ActionId = "increment" }]
            },
            state => new CounterRuntime(state)));
    }

    public void Dispose() { }
}

internal sealed class CounterRuntime(IComponentState state) : IComponentRuntime
{
    public event EventHandler? Changed;
    public IReadOnlyDictionary<string, string> Values => new Dictionary<string, string>
    {
        ["text"] = "所有快捷方式共享这份计数。",
        ["count"] = state.Get("count", "0"),
        ["footer"] = "关闭入口保留数据"
    };

    public void Resume() { }
    public void Suspend() { }
    public void Invoke(string actionId, string? value)
    {
        if (actionId != "increment") return;
        int.TryParse(state.Get("count", "0"), out var count);
        state.Set("count", (count + 1).ToString(CultureInfo.InvariantCulture));
        Changed?.Invoke(this, EventArgs.Empty);
    }
    public void Dispose() { }
}
```

执行 `dotnet build -c Release`，将输出 DLL、清单和依赖按上述结构打成 ZIP。在 Wonder 的「插件 → 导入 ZIP」选择本地包，点「启用」，阅读行为分析并确认。打开计数器，点一次「增加」验证调用与刷新。

## 2. 激活与组件生命周期

**注册时机。** 在 `Activate` 的调用线程同步完成 `RegisterComponent`，然后及时返回。组件 ID 使用「插件 ID + `.` + 组件名」，每个定义唯一。宿主在整次激活成功后一起公布定义，激活失败或停用时撤回相应注册。

**三个生命周期。** 快捷方式有自己的位置，收回一个只影响这一个入口。组件应用持有运行时和共享 `IComponentState`。停用、卸载或撤回该定义会释放运行时，同时移除条目、共享状态和所有快捷方式。`DataDirectory` 独立保存配置与存档，停用后仍保留。普通刷新或配置热更新中继续注册的定义会保留应用、状态与位置。

每个组件应用有一个 `IComponentRuntime`。宿主在 UI 线程调 `Resume`、`Suspend`、`Invoke` 与 `Dispose`。按可见性启停显示刷新，保持回调简短，把耗时工作移到后台。向宿主提供稳定的 `Values` 快照，通过 `Changed` 通知更新，宿主切回 UI 线程呈现。静态预览只展示外观。停用时取消后台工作、停止定时器并解绑事件。

少量共享值可用 `IComponentState.Set`，跨停用保留的大型数据写入 `context.DataDirectory` 下自己的文件，例如 `state.json`。宿主管理用户配置 `config.json`。更新自有文件时合并已有的未知字段。

## 3. 自动配置与可视化编辑

在清单中添加 `configurationSchema`，令 `version` 为 1，`fields` 中每个字段对应 JSON 对象的一个顶层属性。点号按键名的一部分处理。

| type | 可选约束 | 示例默认值 |
| --- | --- | --- |
| `string` | `maxLength` | `"你好"` |
| `boolean` | 无 | `true` |
| `integer` | `minimum`、`maximum` | `3` |
| `number` | `minimum`、`maximum` | `0.5` |
| `choice` | 必填字符串数组 `options` | `"quiet"` |

每项填写唯一 `key`、`label`、`type` 和合法的 `default`，可选 `description`。宿主发现或安装插件时生成缺失的默认文件，升级时补齐新字段并保留已有值和未知字段。无声明的插件在首次读取或启用时得到 `{}`。若现有值与声明不符，编辑器保留原文，玩家可先在 JSON 页修正，再使用表单。

**热更新。** 实现 `IPluginConfigurationHandler`，让 `PrepareConfiguration(json)` 只验证新值，返回 `PluginConfigurationUpdate(Components, Apply)`。`Components` 给出完整的替换定义，`Apply` 同步应用新值。宿主先验证定义并保存配置，`Apply` 成功后再替换注册表与 `ConfigurationJson`，保留插件实例、教程和启动序列。若 `Apply` 失败，宿主恢复原配置文件，插件应保持原运行设置。其他插件在保存后停止并重新激活，失败时同样恢复原配置。

发布在线目录时，索引与 ZIP 应携带一致的字段声明。

## 4. 卡片、滚动与动作

将 `ComponentCard.TextKey`、`FooterKey` 和 `Rows` 绑定到运行时 `Values` 的字符串键，分别填充正文、右对齐尾行与读数或动作行。用 `ComponentCardStyle` 设置颜色、背景透明度、字号、内边距与圆角，颜色写成 `#RRGGBB`，尺寸单位为 DIP。

长日志用 `Scrollable=true`。标题保持固定，正文、行和尾行放进原生垂直滚动区。玩家从标题拖动卡片，在正文浏览；刷新会复用控件并保留滚动位置。

需要固定页脚时设 `KeepFooterVisible=true`。`ScrollInertiaEnabled=false` 关闭惯性，`ScrollBarWidth` 可指定 1–32 DIP，使用与描边同色的滚动条；省略时采用宿主样式。`Style.TextLineHeight` 控制多行正文行高。

| `ComponentCardRow` 字段 | 用途 |
|---|---|
| `Monospace`、`SecondaryValueKey` | 用等宽字体显示值，在行右侧给出次要值。 |
| `HighlightKey`、`ActionId` | 值为 `true` 时亮起。带动作 ID 的行会调用 `Invoke`。 |
| `AccentColor`、`AccentOpacityKey` | 设置左侧强调线及其透明度。省略透明度键时按普通方式显示。 |
| `EmphasisKey` | 将动作行的轻量强调背景绑定到 0–1，归零后保留悬停反馈。 |

`AccentOpacityKey` 与 `EmphasisKey` 从 `Values` 读取用 `CultureInfo.InvariantCulture` 格式化的数字。合法值夹取到 0–1，缺失、非法或非有限数按 0 处理。插件计算动画曲线并发出 `Changed`，宿主复用行控件。

`RowLineHeight` 控制行高。单行字幕可以用 `ComponentNarrationPresentation`，它提供状态点和透明度绑定。透明度同样使用与地区无关的 0–1 数字字符串，播放时机由插件决定。

`HighlightProgressKey` 绑定标签与数值向 `HighlightColor`（默认 `#E0A458`）渐变的比例，范围 0–1。`ValueOffsetYKey` 单独移动数值，范围 -4–4 DIP，缺失或非法值按 0 处理。`SeparatorBefore` 在行前加 1 DIP 分隔线。

## 5. 布局、网格与首次演出

内置组件按 20 DIP 网格定尺寸。开启吸附后，位置以功能区原点和组件缩放对齐，网格线保持隐藏。外部组件可自由定尺寸，设 `Desktop.SnapToGrid=false` 可独立使用自由摆放。

| `ComponentDesktopOptions` | 作用 |
| --- | --- |
| `PlaceOnFirstActivation` | 作者逐组件设置，默认 `false` 只加入组件库；`true` 在新加入组件库时自动放置，停用后再启用也会应用 |
| `FirstActivationOrder` | 同一批首次放置排序，宿主从右到左错开已有卡片，换行避让 |
| `StretchToAreaWidth` | 宽度随所属功能区变化，扣除两侧 `HorizontalMargin`；不是独占整个窗口的浮层 |
| `HorizontalMargin` | 响应宽组件的两侧 DIP 留白，默认 24 |
| `TopInset` | 首次摆放距功能区标题下方的自然尺寸间距，默认 16，随组件比例缩放 |
| `RevealDelayMilliseconds` | 首次淡入前等待时间 |
| `RevealDurationMilliseconds` | 首次淡入时长；0 表示立即显示 |
| `RevealOffsetY` | 首次出现的竖向浮入距离；动画不改变保存坐标 |
| `DragDelayMilliseconds` | 指针跟随延迟；0 沿用普通长按拖动 |
| `MaximumDragTiltDegrees` | 拖动最大倾斜角 |

每个组件通过自己的 `ComponentDesktopOptions` 决定是否自动摆放，同一插件可混合两种选择，也可从配置取布尔值。修改配置保留当前快捷方式及其位置，下次重新启用按新值放置。功能区满时仍可从组件库找到入口。仅入库的组件在空工作区中不会创建功能区。

重建布局、刷新与配置更新保留玩家已放置或主动收回的结果。停用后再启用，按作者设置重新放置。有延迟的卡片按玩家看到的位置落下，Esc 可取消，拖回打开的组件库可收回这一处快捷方式。

侧栏使用宿主内置注册元数据，将内置组件显示为 120×40 DIP 的页面入口。移回普通功能区后恢复完整卡片。外部组件按自己的定义呈现。

## 6. 读取真实操作

用 `context.GetObservation()` 取得线程安全快照。旧宿主或停用后的上下文可能返回 `null`，界面可显示「未观测」。用单调时钟 `Elapsed` 计算停留、节流和演出，用 `TimestampUtc` 对齐跨会话时间。

`Pointer` 提供所在 `Surface`、窗口内 X/Y、窗口宽高及 `StationaryDuration`。离开可观察窗口时取 `null`。`RecentClicks` 最多五条，按从新到旧排列，含 `Sequence`、`Target`、`AtElapsed` 和 `Button`（left / right / middle / x1 / x2）。`SelectedInstance` 表示当前在启动器中选中的实例。

`RecentActions` 最多 64 条，从新到旧排列，每条为 `PluginInteractionObservation(Sequence, Kind, Target, Detail, AtElapsed)`。按 `Sequence` 去重，需要按时间处理时倒序遍历新增部分。连续指针移动与原生 DragOver 只更新 `Pointer`。语义拖动的 `move` 约每 50 毫秒最多记录一次，开始、结束与取消独立记录。

| Kind | 含义 |
| --- | --- |
| `pointer.press` / `pointer.release` | 鼠标按下与释放；按键类型见 Detail |
| `pointer.wheel` | 滚轮行为 |
| `keyboard.shortcut` / `keyboard.key` / `text.input` | 快捷键、功能键及“发生输入”的摘要；不含输入正文 |
| `drag.enter` / `drag.drop` | 原生拖入与放下 |
| `window.open/close/state/move/resize` | 所属窗口打开、关闭、状态与位置/尺寸变化 |
| `instance.select` | 启动器内选择实例 |
| `component.drag.start/move/end/cancel` | 组件拖动阶段 |
| `area.drag.start/move/end/cancel` | 整个功能区拖动阶段 |
| `center.drag.*` / `center.reset` / `center.mode` | 工作区原点平移、复位与模式 |
| `area.resize.*` / `sidebar.resize.*` / `sidebar.mode` | 分隔线/侧栏调整及模式 |
| `component.add/remove/action` | 添加或移除快捷方式、执行组件动作 |
| `area.add/remove/rename/arrange` / `workspace.replace` / `context.open` | 功能区结构、整理、布局替换与菜单 |

快照覆盖 Wonder 主窗口、组件库、所属窗口及弹出层，包括功能区外的菜单和标题工具区。输入框只提供控件名与「发生输入」的信息，`component.action` 记录动作 ID，省略参数正文。客户端可忽略未知 `Kind`，留出扩展事件的空间。

## 7. 声明启动序列

在 `Activate` 的调用线程执行一次 `IPluginContext.RegisterStartupSequence(PluginStartupSequence)`。这是 API 2 的可选默认接口方法：支持的宿主接收后返回 `true`，旧上下文默认返回 `false`。宿主在激活成功后发布步骤的只读快照；激活失败、停用或卸载时撤回。注册后可以安全释放自己的步骤列表。

下面的声明可直接放进插件的 `Activate`，使用 `Wonder.Extensibility.Contracts` 命名空间。

```csharp
var accepted = context.RegisterStartupSequence(new PluginStartupSequence
{
    Steps =
    [
        new PluginStartupStep("正在准备示例……")
        {
            CharacterMilliseconds = 60,
            CursorBlinkCount = 2,
            CursorBlinkMilliseconds = 250,
            HoldMilliseconds = 1000
        },
        new PluginStartupStep("示例已准备。")
        {
            ReplacePreviousLine = true,
            HoldMilliseconds = 500
        }
    ],
    DesktopFadeExtraMilliseconds = 400
});
if (!accepted) context.Log("此上下文未接收启动序列，继续注册普通组件。");
```

| 参数 | 默认值与限制 |
| --- | --- |
| `Steps` | 1–16 个步骤，按顺序执行 |
| `PluginStartupStep.Text` | 必填、非空白、至多 512 个 UTF-16 字符，不含控制字符；显示按完整文字元素推进，不拆开组合字符或 emoji |
| `CharacterMilliseconds` | 默认 20，范围 0–200ms；0 表示整行出现 |
| `CursorBlinkCount` | 默认 0，范围 0–8；文字结束后执行完整的亮/灭周期 |
| `CursorBlinkMilliseconds` | 默认 250，范围 50–1000ms，表示每次亮或灭的时长 |
| `HoldMilliseconds` | 默认 0，范围 0–10000ms；逐字与闪烁完成后保持不变 |
| `ReplacePreviousLine` | 默认 `false`；`true` 在此步骤开始时替换上一行 |
| `Color` | 默认 `null`，沿用宿主字色；可声明 `#RRGGBB` |
| `DesktopFadeExtraMilliseconds` | 默认 0，范围 0–2000ms，加在宿主 180ms 桌面淡入上 |

每个插件的逐字、闪烁和停留总时长上限为 60 秒，所有时间参数使用有限数值，越界会抛出异常。多个序列按插件 ID 的序数顺序播放，额外桌面淡入取各插件最大值。

启动时按「每日 Logo（当日需要时）→ 宿主状态行 → 已启用插件序列 → 桌面淡入」播放。运行中启用、刷新或修改配置只更新贡献。Esc 跳过开幕，播放中的贡献被撤回或换代时恢复桌面，关闭窗口则停止计时。宿主用单调时钟和 UI 调度器推进，`Activate` 声明完毕即可返回。

桌面开始显现时才同步可见的组件运行时。静态组件库预览只展示外观。

## 8. 声明可选操作教程

在 `Activate` 的同一线程调用一次 `IPluginContext.RegisterGuide(PluginGuideRegistration)`。支持该贡献的宿主返回 `true`，旧上下文默认返回 `false`。激活成功后，`PluginManager.Guides` 按插件 ID 排列已接收教程，步骤保存为只读快照。「使用教程」按钮出现在该插件的管理卡片，玩家点击后才打开。注册或激活失败、停用、卸载或重载时，旧贡献撤回。

```csharp
var accepted = context.RegisterGuide(new PluginGuideRegistration(
    "使用向导",
    [
        new PluginGuideStep("先看看实例列表。"),
        new PluginGuideStep("在这里选择要使用的实例。")
        {
            Target = PluginGuideTarget.Instances,
            ActionLabel = "打开实例列表"
        }
    ],
    result => context.Log("引导结果：" + result))
{
    StartStep = 0,
    StepChanged = step => context.Log("当前步骤：" + step),
    CompletionTarget = PluginGuideTarget.InstanceOverview
});
```

宿主用非模态所属窗口显示教程。`None` 目标按单调时钟完整播放停留时间后自动前进。其他目标先打开真实界面，等玩家明确点「继续」且已达到最短停留时间再前进。

| 玩家操作 | 教程状态 |
|---|---|
| 正常完成 | 调用完成回调，结果为 `Completed`。 |
| 按 Esc、点「结束教程」或关闭教程窗口 | 调用完成回调，结果为 `Skipped`。完成或跳过后可以从头重看。 |
| 关闭 Wonder、停用或重载插件 | 撤回窗口并销毁，不调用完成回调。玩家下次手动打开时插件可恢复已保存步骤。 |
| 步骤或结束状态保存失败 | 窗口保留并显示错误，允许重试。 |

| 目标 | 实际效果 |
| --- | --- |
| `None` | 只显示文字 |
| `Instances` | 打开真实实例列表；没有实例时仍可查看或导入 |
| `InstanceMemory` | 已选实例的 Java/内存设置；没有选中实例则进入全局游戏设置 |
| `InstanceLaunch` | 定位工作区的真实启动入口，不自动启动游戏 |
| `InstanceLaunchLog` | 定位工作区的启动日志；未启动时日志可以为空 |
| `PluginConfiguration` | 打开贡献者自己插件的配置表单 |
| `InstanceOverview` | 补齐/定位实例、启动和日志工作区入口，保留已有布局与状态 |

`Title` 最多 256 字符；`Steps` 包含 1–32 项，`Text` 必填且最多 2048 字符，`ActionLabel` 可选且最多 80 字符。标题必填，上述文字均应排除控制字符。`HoldMilliseconds` 默认为 3300，接受 0–60000 范围内的有限数。`StartStep` 为合法的零基下标，目标使用已定义枚举值。提供 `Complete` 回调，可选 `StepChanged`，让回调及时返回。进度写入插件自己的数据目录，更新时合并已存在的字段。

打开目标仅表示已导航。保存设置、启动游戏依然由玩家决定。配置保存可能重载贡献，因此将进度保存在窗口之外。可在插件自己的数据目录中保存当前步骤与完成状态。

## 9. 由卡片打开工作台

将 `PluginBoardRegistration` 赋给 `PluginComponentRegistration.Board`，令 `OpenActionId` 与入口卡上某行的 `ComponentCardRow.ActionId` 对应。点该行时宿主调用 `Open()`，按返回的 `PluginBoardFrame` 展示场景、说明、反馈、字段和交互组。`OpensWorkspaceArea=true` 创建或复用以 `Title` 命名的原生功能区，在主体呈现舞台，默认值为 `false`。`Embedded=true` 可选择组件内呈现。其他行仍调 `IComponentRuntime.Invoke`，静态预览忽略动作。插件声明数据，宿主管理窗口、焦点与控件。

```csharp
context.RegisterComponent(new(definition, card, createRuntime)
{
    // card.Rows 中须有 ActionId == "open-board" 的入口。
    Board = new("open-board", "工作台", OpenSavedBoard, ApplyBoardAction)
    {
        OpensWorkspaceArea = true,
        Close = PauseBoard,
        GetCaption = ReadCurrentCaption
    }
});
```

| 工作台接口 | 交互约定 |
|---|---|
| `Invoke(actionId, value)` | 返回操作后的完整画面。文本组用 `InputActionId` 与 `InputLabel` 声明动作和提示，回车和按钮调用同一动作。 |
| `DragGroup`、`DropGroup` | 来源与目标组相同才接收。先执行来源动作，再执行目标动作；两步也应可用点击或键盘完成。 |
| `Enabled`、`Selected` | 告诉宿主哪些选项可用、已选。插件按当前盘面再次核验提交。 |
| `ClosesBoard`、`Close`、`Open` | 离开舞台时按需暂停或释放视图。原生功能区工作台返回此前的普通工作区，重开时从检查点恢复。 |
| `EscapeActionId`、`GetCaption` | 为当前画面绑定跳过动作、同步当前字幕。预览与正式提交的台词和打断时机由插件决定。 |

用 `Companions` 关联背包、文档等独立组件。同一 `TransferScope` 的组件可以共享道具交互。文档组件设 `IsDocumentFolder=true` 以显示文档夹入口。成功保存新文件和选中项后，再用 `TakeOpenRequest` 发出一次打开请求。活动舞台会轮询并在动作后检查该请求，返回 `true` 表示已消费。普通浏览、重复获得或读档保持安静。宿主优先打开已摆放的组件，否则使用伴随视图。目录、正文、返回动作和可写表单由插件提供。

## 10. 验证与发布

在空的独立数据目录中用完整 ZIP 测试。可为纯逻辑注入测试用 `IPluginContext` 与可控单调时间，输入路由和滚动在桌面 Headless 测试中检查，并确认实际渲染效果。

| 贡献 | 发布前实际走一遍 |
|---|---|
| 卡片与布局 | 测两种首次放置策略、多个入口共享状态、隐藏暂停、缩放、拖放与 Esc。手动移除入口后刷新应保持原样。改配置保留位置，停用或卸载会移除全部入口，再启用按作者设置摆放。检查绑定的 0、1 与非法值、控件复用、悬停和静态预览。 |
| 启动序列 | 从恢复已启用插件进入，检查每日 Logo 衔接、闪烁与停留时长，以及 Esc、关闭、停用。桌面出现时组件开始运行，运行中启用只更新贡献。 |
| 教程 | 手动打开，分别完成、跳过和中途退出宿主，再打开核对进度。验证热更新和普通重载、无实例导航、定位启动入口，以及保存失败后的重试。 |
| 工作台与文档 | 通过卡片创建或复用功能区，暂停并重进。试用独立伴随组件、鼠标和键盘、文本提交、预览后改盘及重复提交。确认停用撤回视图，保存失败可继续，读档回到实际盘面。核对文档选择、保存与重启后的结果。 |

在本指南开头的计数器工程目录运行构建命令。将输出中的入口程序集、清单、私有依赖及适用许可放在 ZIP 根部，再从插件管理窗口导入。

```powershell
dotnet build -c Release
```

**发布安装包。** 本地安装包保留插件与依赖的原始许可、版权和项目通知，玩家的 WonderData、实例、账号与缓存留在本机。向在线仓库投稿时，ZIP 根部还需包含 `LICENSE`、`RISK.md` 和工具生成的 `permissions.json`。可在 `plugin.json` 的 `permissions` 中以 `name`、`description` 说明用途。插件以当前系统用户权限运行，实际启用前客户端会独立分析 DLL。仓库核对分析器版本、包内文件哈希和行为报告，再收录通过检查的发布包。

**目录条目。** 在线索引使用 `schemaVersion: 1`、`product: "wonder"` 和 `plugins` 数组。每条记录包含 `id`、`name`、`description`、`author`、`version`、`apiVersion`、`downloadUrl`、`sha256`、`size`、`sourceUrl`，可附许可用途说明与 `review`。`downloadUrl` 指向固定版本的 HTTPS ZIP，`size` 和 SHA-256 对应完整文件。相同 ID 可列多个版本，ID 与版本组合必须唯一。`configurationSchema`、权限说明与包内声明应一致。

在作者仓库发布固定版本，将版本登记在 `_manifest.json`，然后填写官方收录表。人工验证按版本和 ZIP 哈希单独记录：机器人公布目标后，维护者可在对应 Issue 回复 `/ap`，也可撤销已有验证。[Wonder Plugins 投稿规范](https://github.com/TouristH/Wonder-Plugins/blob/main/CONTRIBUTING.md)
