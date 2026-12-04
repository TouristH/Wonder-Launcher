# 奇想启动器 · Wonder Launcher

Wonder 是一款面向 Minecraft Java 版的独立桌面启动器。你可以把常用实例、启动按钮、日志和便笺摆在同一个工作区，也可以单独打开组件库，临时使用其中的工具。

右键桌面组件，选择「快捷方式形态」即可调整这一处入口。启动按钮可显示为图标或横条，便笺和实例管理可铺满功能区。在实例面板里就能浏览目录、重新扫描、选择启动版本和管理实例资源。组件库会标明每个应用在桌面上的快捷方式数量。搜索时，仍在结果中的便笺会保留编辑选区。同区多个面板会平铺，空间不足时通过区标题上的页码切换。[组件形态与共享状态](Guides/16-component-system.md)

当前版本为 **0.9.0 开发预览**。可以在启动时修复缺失的游戏文件，为正在玩的实例备份或更新整合包，也可以在下载中心选好数据包并直接装进指定世界。[下载及完整发行说明](https://github.com/WonderLauncher/Wonder-Launcher/releases/tag/v0.9.0) · [第一次启动游戏](Wonder.md) · [按主题查找帮助](Guides/README.md)

## 下载哪个文件

| 使用环境 | 便携版（自带 .NET） | 轻量版（按需下载 .NET） |
| --- | --- | --- |
| Windows x64 | 双击 `Wonder-0.9.0-win-x64.exe` | 双击 `Wonder-0.9.0-win-x64-lightweight.exe` |
| Linux x64 | 为 `Wonder-0.9.0-linux-x64` 添加执行权限后运行 | 为 `Wonder-0.9.0-linux-x64-lightweight` 添加执行权限后运行 |
| macOS Intel / Apple Silicon | 从源码构建对应架构的 `.app`，在 Mac 上完成本地签名后试用 | — |

便携版自带 .NET 运行时，适合首次离线使用。轻量版提供相同功能。首次打开时，它会查找兼容的 .NET 10 x64；缺少时自动从微软下载，校验 SHA-512 后安装到当前用户目录，再打开 Wonder。整个过程使用普通用户权限。更新时退出 Wonder，将新版应用放回原来的 `WonderData/` 旁。Linux 需要图形桌面，保存账户还需要已解锁的系统密钥环。[原生发行说明](Guides/32-native-cross-platform.md) · [Linux 帮助](Guides/31-linux-trial.md) · [轻量版帮助](Guides/37-lightweight-distribution.md)

首次打开 Wonder，点击左上角 **WONDER → 组件库**。从「下载」安装游戏，或从「实例管理」添加已有游戏目录。接着在「账户管理」选择身份，点击「启动游戏」。[完整启动步骤与常见问题](Wonder.md)

右键工作区可选择内置布局「启动与实例」，左侧管理实例，右侧放置启动条和设置图标。自定义的桌面也可导出为 `.wonderlayout` 文件。可按需附带主题、强调色和界面风格。导入时可逐项选用外观，绑定本机已有应用，保留便笺等组件内容。[工作区预设](Guides/13-wonder-ui-foundation.md#导入和导出布局预设)

## 在工作区里做什么

- **布置自己的桌面。** 拆分功能区，把工具拖到手边，把暂时不用的区域收成侧栏。「界面风格」提供默认的**磨砂玻璃**和**扁平纯色**，两种都可搭配明暗主题和强调色。个性化设置支持减少动态、关闭动画和调节动画速度。[工作区操作](Guides/13-wonder-ui-foundation.md) · [外观设置](Guides/14-settings-component.md)
- **管理实例和资源。** 登记已有目录、安装游戏和加载器，为实例单独指定 Java、内存和游戏目录。在实例详情中管理模组、资源包、光影、存档和截图。Wonder 默认在每次启动前校验本地游戏文件。遇到缺失或损坏时，点「修复并继续启动」，Wonder 会修复当前实例，重新校验通过后继续启动。[实例与启动](Guides/18-instance-management-and-launch.md) · [下载中心](Guides/33-download-center.md)
- **按分类找资源。** 下载中心可按内容分类、关键词和 Minecraft 版本筛选模组、整合包、资源包、光影包和数据包。下载数据包时可以直接安装到选中的世界，也可以只保存发布文件。[资源筛选与数据包安装](Guides/33-download-center.md#按内容分类查找资源)
- **选择游戏身份。** 账户中心支持微软、离线和第三方 Yggdrasil 账户。把认证网站的「拖动导入」入口拖进 Wonder，核对地址后即可保存服务器。登录后，Wonder 自动加载该服务提供的第三方皮肤和披风。微软登录检查玩家的游戏权限。维护者已在 0.5 用真实账户验证正版登录及 Minecraft Services AppID 访问。离线身份用于本地启动，不能证明微软游戏所有权。[账户与认证](Guides/26-account-management.md) · [0.7.2 README 勘误](Guides/26-account-management.md#版本记录) · [隐私说明](PRIVACY.md)
- **安装和使用插件。** 在「插件」中浏览仓库或导入 ZIP，查看代码分析结果后决定是否启用。插件可以向组件库加入工具或交互教程。若提示停用失败，退出并重启 Wonder 后再更新或卸载该插件。[插件使用](Guides/35-plugins.md)

在「实例管理」可克隆实例、创建或还原备份，以及导入本地整合包。导出 `.mrpack` 时，可以分组或逐项勾选游戏设置、模组、资源包、光影及个人内容。要保留游戏文件并整理列表，可在实例卡片点「取消登记」，或在目录卡片点「停止跟踪」。下载中心支持预览已安装模组和整合包的版本变更及还原。新安装的游戏会按界面语言初始化，当前随系统界面语言。[实例管理](Guides/18-instance-management-and-launch.md) · [下载与整合包](Guides/33-download-center.md)

更新 Wonder 前先退出并保留应用旁的 `WonderData/`。这里保存布局、设置、账户和实例登记。游戏及存档另存于实例目录，可在「克隆与备份」中选择包含存档并创建备份。[便携数据与迁移](Guides/15-portable-data-and-motion.md)

## 从源码构建

在源码根目录使用 .NET 10 SDK 构建并运行桌面应用。

```powershell
dotnet build Wonder.slnx -c Release
dotnet run --project src/Wonder.Desktop/Wonder.Desktop.csproj
```

### 三端原生发行

发布需要 PowerShell 7.4 或更高版本。以下命令生成 Windows x64 便携版。

```powershell
pwsh -File packaging/Wonder.Publish.ps1 -Runtime win-x64
```

其他目标使用 `linux-x64`、`osx-x64` 或 `osx-arm64`。省略 `-Runtime` 可一次构建四个目标。脚本会在 `artifacts/` 生成应用产物、该版本的源码包和 SHA-256 校验清单。Windows 本地发行目录为 `artifacts/Wonder-win-x64/`，macOS 两种架构的目录中各有一份 `Wonder Launcher.app`。[各平台的构建、签名与试用](Guides/32-native-cross-platform.md)

### 便携版与轻量版一并发布

准备 .NET 10 SDK、PowerShell 7.4+ 和 Go 1.23 或更高版本。在源码根目录运行以下命令，让 Windows 和 Linux 的两种发行文件使用同一份源码快照。

```powershell
& ./packaging/Wonder.Publish.ps1 -Runtime @('win-x64','linux-x64') -IncludeLightweight
```

对应的源码包为 `Wonder-0.9.0-source.tar.gz`，校验清单为 `Wonder-0.9.0-SHA256SUMS`。已有源码包时，也可以用 `packaging/Wonder.PublishLightweight.ps1` 单独重建轻量版。[轻量版构建与校验](Guides/37-lightweight-distribution.md)

## 许可与联系

Wonder 的原创代码和文档采用 GPL-3.0-only，附有 GPLv3 第 7(b)、7(c)、7(e) 条允许的署名、修改标识和商标条款。允许合规商业使用。分发程序时，须按许可提供该版本的对应源码，并保留适用的项目及第三方声明。Wonder 由社区独立开发，与 Mojang、Microsoft 无官方隶属或背书关系。[许可全文](LICENSE) · [中文分发说明](LICENSE.zh-CN.md) · [附加条款](ADDITIONAL_TERMS.md) · [品牌政策](BRANDING.md) · [第三方声明](THIRD-PARTY-NOTICES.md)

维护者为 TouristH。一般问题和改进建议可提交到 Issues，涉及账户或安全的问题请通过邮箱联系。[GitHub 组织主页](https://github.com/WonderLauncher) · [项目 Issues](https://github.com/WonderLauncher/Wonder-Launcher/issues) · [联系维护者](mailto:radiafidw@gmail.com)
