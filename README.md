# 奇想启动器 · Wonder Launcher

Wonder 是一款面向 Minecraft Java 版的独立桌面启动器。你可以把常用实例、启动按钮、日志和便笺摆在同一个工作区，也可以单独打开组件库，临时使用其中的工具。

当前版本为 **0.8.0 开发预览**。[下载发行文件](https://github.com/TouristH/Wonder-Launcher/releases) · [第一次启动游戏](Wonder.md) · [按主题查找帮助](Guides/README.md)

## 下载哪个文件

| 使用环境 | 标准版 | 轻量版 |
| --- | --- | --- |
| Windows x64 | 下载并运行 `Wonder-0.8.0-win-x64.exe` | 解压 `Wonder-0.8.0-win-x64-lightweight.zip`，运行 `Wonder.cmd` |
| Linux x64 | 下载 `Wonder-0.8.0-linux-x64`，赋予执行权限后运行 | 解压 `Wonder-0.8.0-linux-x64-lightweight.tar.gz`，在解压目录运行 `./Wonder.sh` |
| macOS Intel / Apple Silicon | 从源码构建对应架构的 `.app`，在 Mac 上完成本地签名后试用 | — |

标准版自带 .NET 运行时。轻量版保留相同的启动器功能，启动脚本会查找可用运行时，缺少时会先征求同意，再联网下载。Linux 需要图形桌面，保存账户还需要已解锁的系统密钥环。macOS 目前提供本地试用构建。各平台的启动命令和依赖见[原生发行说明](Guides/32-native-cross-platform.md)、[Linux 帮助](Guides/31-linux-trial.md)和[轻量版帮助](Guides/37-lightweight-distribution.md)。

首次打开 Wonder，点击左上角 **WONDER → 组件库**。从「下载」安装游戏，或从「实例管理」添加已有游戏目录。接着在「账户管理」选择身份，点击「启动游戏」。[完整启动步骤与常见问题](Wonder.md)

## 在工作区里做什么

- **布置自己的桌面。** 拆分功能区，把工具拖到手边，把暂时不用的区域收成侧栏。0.8.0 的「界面风格」提供默认的**磨砂玻璃**和**扁平纯色**，两种都可搭配明暗主题和强调色。[工作区操作](Guides/13-wonder-ui-foundation.md) · [外观设置](Guides/14-settings-component.md)
- **管理实例和资源。** 登记已有目录、安装游戏和加载器，为实例单独指定 Java、内存和游戏目录。在实例详情中管理模组、资源包、光影、存档和截图。[实例与启动](Guides/18-instance-management-and-launch.md) · [下载中心](Guides/33-download-center.md)
- **选择游戏身份。** 账户中心支持微软、离线和第三方 Yggdrasil 账户。微软登录检查游戏权限，第三方身份由所选服务验证，离线身份用于本地启动。[账户与认证](Guides/26-account-management.md) · [隐私说明](PRIVACY.md)
- **安装或编写插件。** 在「插件」中浏览仓库或导入 ZIP，查看代码分析结果后决定是否启用。插件可以向组件库加入工具或交互教程。[插件使用](Guides/35-plugins.md) · [Wonder API 2 开发指南](Guides/36-plugin-development.md)

更新前先退出 Wonder，保留应用旁的 `WonderData/`。这里保存布局、设置、账户和实例登记。实际游戏和存档位于各实例的游戏目录，备份时也要包含这些目录。[便携数据与迁移](Guides/15-portable-data-and-motion.md)

## 从源码构建

在源码根目录使用 .NET 10 SDK 构建并运行桌面应用。

```powershell
dotnet build Wonder.slnx -c Release
dotnet run --project src/Wonder.Desktop/Wonder.Desktop.csproj
```

### 三端原生发行

发布需要 PowerShell 7.4 或更高版本。以下命令生成 Windows x64 标准版。

```powershell
pwsh -File packaging/Wonder.Publish.ps1 -Runtime win-x64
```

其他目标使用 `linux-x64`、`osx-x64` 或 `osx-arm64`。省略 `-Runtime` 可一次构建四个目标。脚本会在 `artifacts/` 生成应用产物、该版本的源码包和 SHA-256 校验清单。Windows 本地发行目录为 `artifacts/Wonder-win-x64/`，macOS 两种架构的目录中各有一份 `Wonder Launcher.app`。[各平台的构建、签名与试用](Guides/32-native-cross-platform.md)

### 标准版与轻量版一并发布

在 PowerShell 中运行以下命令，让 Windows 和 Linux 的两种发行包使用同一份源码快照。

```powershell
& ./packaging/Wonder.Publish.ps1 -Runtime @('win-x64','linux-x64') -IncludeLightweight
```

对应的源码包为 `Wonder-0.8.0-source.tar.gz`，校验清单为 `Wonder-0.8.0-SHA256SUMS`。已有源码包时，也可以用 `packaging/Wonder.PublishLightweight.ps1` 单独重建轻量版。[轻量版构建与校验](Guides/37-lightweight-distribution.md)

## 许可与联系

Wonder 的原创代码和文档采用 GPL-3.0-only，附有 GPLv3 第 7(b)、7(c)、7(e) 条允许的署名、修改标识和商标条款。允许合规商业使用。分发程序时，须按许可提供该版本的对应源码，并保留适用的项目及第三方声明。Wonder 由社区独立开发，与 Mojang、Microsoft 无官方隶属或背书关系。[许可全文](LICENSE) · [中文分发说明](LICENSE.zh-CN.md) · [附加条款](ADDITIONAL_TERMS.md) · [品牌政策](BRANDING.md) · [第三方声明](THIRD-PARTY-NOTICES.md)

维护者为 TouristH。一般问题和改进建议可提交到 Issues，涉及账户或安全的问题请通过邮箱联系。[项目 Issues](https://github.com/TouristH/Wonder-Launcher/issues) · [贡献指南](CONTRIBUTING.md) · [联系维护者](mailto:radiafidw@gmail.com)
