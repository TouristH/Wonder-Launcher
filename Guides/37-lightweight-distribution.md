# 选择标准版或轻量版

Wonder Launcher 0.8.0 的两种发行方式提供相同的功能。首次使用时需要离线打开 Wonder，可以选自带 .NET 的标准版。已有 .NET 10 x64 或希望减小安装包时，可以选轻量版。轻量包自带 Avalonia、SkiaSharp、HarfBuzz 等应用依赖，由入口脚本查找或安装 .NET 运行库。

| 系统 | 标准版单文件 | 轻量包与启动入口 |
| --- | --- | --- |
| Windows x64 | `Wonder-0.8.0-win-x64.exe` | 完整解压 `Wonder-0.8.0-win-x64-lightweight.zip`，运行 `Wonder.cmd` |
| Linux x64 | `Wonder-0.8.0-linux-x64` | 完整解压 `Wonder-0.8.0-linux-x64-lightweight.tar.gz`，运行 `./Wonder.sh` |

## Windows 首次启动

1. 将 ZIP 完整解压到当前用户可写的位置，双击其中的 `Wonder.cmd`。脚本使用系统自带的 64 位 Windows PowerShell 5.1。
2. 如系统中已有 .NET 10 x64 正式版运行库，入口直接启动 Wonder。SDK 或 Desktop Runtime 附带的基础运行库也可复用。
3. 缺少运行库时，窗口会列出版本、微软下载来源和用户安装目录。输入 `y` 确认安装，按 Enter 或输入其他内容退出。
4. 安装完成后 Wonder 自动打开。以后的启动仍使用同一个 `Wonder.cmd`。

入口下载微软 .NET Runtime **10.0.15 x64**，按预置的官方 SHA-512 校验后解压到 `%LOCALAPPDATA%\Wonder\dotnet\x64\10.0.15\`，检查运行库后供当前子进程使用。安装在普通用户权限下完成，永久 PATH 保持原值。PowerShell 的 `ExecutionPolicy Bypass` 仅对引导进程生效。如果组织策略禁止运行本地脚本，可使用标准版或按组织规定安装运行环境。

## Linux 首次启动

```sh
tar -xzf Wonder-0.8.0-linux-x64-lightweight.tar.gz
cd Wonder-linux-x64-lightweight
./Wonder.sh
```

入口在系统注册位置、发行版目录和 PATH 中查找 .NET 10 x64 正式版。缺少运行库时，在终端确认安装。从图形文件管理器打开且系统有 `xmessage` 时，会弹出确认框。若无法显示确认框，请在终端执行 `./Wonder.sh`。

同意后，脚本用 `curl` 下载微软 .NET Runtime 10.0.15 Linux x64，用 `sha512sum` 校验官方 SHA-512，再用 `tar` 解压到 `${XDG_DATA_HOME:-$HOME/.local/share}/Wonder/dotnet/x64/10.0.15/`。请预先安装这三个工具。安装使用当前用户权限，保留 shell 配置与永久 PATH。

轻量版面向 x86-64、glibc Linux 桌面，需有 ICU、OpenSSL、X11/XWayland 等系统依赖。账户保存还需要密钥服务，运行游戏需要对应版本的 Java。Alpine/musl 和 ARM64 暂无此发行包。[Linux 安装与验收范围](31-linux-trial.md)

## 离线、安装失败与运行库维护

| 情况 | 操作 |
| --- | --- |
| 无网络 | 已有兼容系统或用户运行库时照常运行入口。首次启动且无运行库时，可改用标准版，或先按微软说明安装 .NET 10 x64 Runtime。 |
| 下载、校验或解包失败 | 查看入口显示的错误，解决后再次运行。脚本会清理本次未完成的临时安装，校验通过后才使用下载内容。 |
| 提示已安装的用户运行库损坏 | 按提示重命名该运行库目录，再运行入口。脚本会保留原目录。 |
| 更新运行库 | 安装系统较新版本的 .NET 10 x64 正式版，或更新 Wonder 轻量包。入口优先复用兼容的系统运行库。 |
| 移除用户运行库 | 退出共用该运行库的 Wonder 副本，移除上文安装位置的 `Wonder/dotnet/`。应用旁的 `WonderData/` 单独保存用户资料。 |

应用始终从解压目录运行。Windows 的 `WonderData/` 位于 `Wonder.Desktop.exe` 旁，Linux 的位于 `Wonder.Desktop` 旁。更新前关闭应用并备份数据，保留原有 `WonderData/`。

只有在缺少运行库且用户同意时，引导才连接 `builds.dotnet.microsoft.com` 的固定 HTTPS 地址。微软或 CDN 可收到来源 IP 和文件请求，请求中没有 Minecraft 账户令牌或 `WonderData/` 内容。[隐私说明](../PRIVACY.md)

## 从同一源码快照发布

在源码根目录使用 .NET 10 SDK 和 PowerShell 7.4+ 运行：

```powershell
& ./packaging/Wonder.Publish.ps1 -Runtime @('win-x64','linux-x64') -IncludeLightweight
```

`artifacts/Wonder-0.8.0-SHA256SUMS` 列出 Windows/Linux 的两个标准版、两个轻量包及一个对应源码包。标准版打包 .NET 10.0.15，轻量版复用兼容的 .NET 10 x64 正式版，缺少时才安装 10.0.15。

只重建轻量包时，使用已有的同版本源码归档。下列命令二选一。

```powershell
pwsh -File packaging/Wonder.PublishLightweight.ps1
pwsh -File packaging/Wonder.PublishLightweight.ps1 -SourceArchive artifacts/Wonder-0.8.0-source.tar.gz
```

校验结果写入 `Wonder-0.8.0-lightweight-SHA256SUMS`。分发五个完整产物时，运行前面的统一发布命令生成对应清单。开发用 Windows 最小版有单独的脚本 `Wonder.PublishMinimal.ps1` 和外部 DLL 清单。[Windows x64 可选最小版](32-native-cross-platform.md#windows-x64-可选最小版)

## 微软资料

- 运行库查找及应用依赖的打包方式。[依赖框架的发布](https://learn.microsoft.com/en-us/dotnet/core/deploying/) · [单文件发布](https://learn.microsoft.com/en-us/dotnet/core/deploying/single-file/overview)
- 运行库下载、安装与完整性校验。[Windows 安装说明](https://learn.microsoft.com/en-us/dotnet/core/install/windows) · [Linux 手动安装](https://learn.microsoft.com/en-us/dotnet/core/install/linux-scripted-manual) · [.NET 10 发行元数据](https://builds.dotnet.microsoft.com/dotnet/release-metadata/10.0/releases.json)
