# 选择便携版或轻量版

Windows 和 Linux x64 均可下载一个文件直接启动 Wonder。便携版内置 .NET，适合首次离线打开。轻量版文件较小，第一次打开时会检查本机是否已有兼容的 .NET 10 x64；若缺少，自动从微软下载运行库。两个版本提供相同的启动器功能。

| 系统 | 便携版（自带 .NET） | 轻量版（按需下载 .NET） |
| --- | --- | --- |
| Windows x64 | `Wonder-0.9.0-win-x64.exe` | `Wonder-0.9.0-win-x64-lightweight.exe` |
| Linux x64 | `Wonder-0.9.0-linux-x64` | `Wonder-0.9.0-linux-x64-lightweight` |

## 首次启动

**Windows** 将轻量版 EXE 放在当前用户可写的文件夹中，直接双击。若需下载，启动窗口会显示准备进度。校验和安装完成后，Wonder 自动打开。

**Linux** 在图形桌面中打开下载目录，执行以下命令。Wonder 需要 glibc、ICU、OpenSSL，以及可用的 X11 或 XWayland 会话。[Linux 系统准备](31-linux-trial.md)

```sh
chmod +x Wonder-0.9.0-linux-x64-lightweight
./Wonder-0.9.0-linux-x64-lightweight
```

入口优先复用可用的 .NET 10 x64 正式版运行库，包括 SDK 或 Desktop Runtime 提供的基础运行库。缺少兼容运行库时，会从微软固定 HTTPS 地址下载 **.NET Runtime 10.0.15 x64**，先校验原始下载包的官方 SHA-512，再安装到当前用户目录。安装使用普通用户权限。微软或其 CDN 可收到来源 IP 和文件请求。[隐私说明](../PRIVACY.md)

## 数据、缓存与更新

更新前请退出 Wonder，把新下载的单文件放回原有 `WonderData/` 旁。布局、设置和实例登记都从这里读取。账户按各平台的凭据保护方式保存，游戏与存档保存在实例目录。

| 用途 | Windows | Linux |
| --- | --- | --- |
| 当前用户的私有运行库 | `%LOCALAPPDATA%\Wonder\dotnet\x64\10.0.15\` | `${XDG_DATA_HOME:-$HOME/.local/share}/Wonder/dotnet/x64/10.0.15/` |
| 随单文件携带的应用和发行资料 | `%LOCALAPPDATA%\Wonder\bootstrap\<应用摘要>\` | `${XDG_CACHE_HOME:-$HOME/.cache}/Wonder/bootstrap/<应用摘要>/` |

入口会按 SHA-256 检查缓存的应用。再次使用相同发行文件时，可复用缓存和运行库。查看随附许可证与帮助文档时，在应用所在目录执行 `.\Wonder-0.9.0-win-x64-lightweight.exe --show-licenses`（Windows PowerShell）或 `./Wonder-0.9.0-linux-x64-lightweight --show-licenses`（Linux）。Linux 终端会打印资料所在目录。

## 离线使用与故障处理

| 情况 | 操作 |
| --- | --- |
| 第一次使用且无网络 | 已安装兼容的 .NET 10 x64 时，可直接运行轻量版。未安装时可使用自带 .NET 的便携版。 |
| 下载失败或校验不通过 | 查看启动窗口或终端里的错误，检查网络连接、磁盘空间与用户缓存目录的写入权限，然后重新运行同一文件。 |
| 希望释放缓存空间 | 退出使用该缓存的 Wonder 副本后，可清理上表的应用缓存。若同时移除私有运行库，且系统缺少兼容版本，下次启动会重新下载。保留应用旁的 `WonderData/`。 |

用发行页的 `Wonder-0.9.0-SHA256SUMS` 核对下载的 Wonder 文件；运行库下载包的 SHA-512 由入口自动检查。[.NET 10 官方发行元数据](https://builds.dotnet.microsoft.com/dotnet/release-metadata/10.0/releases.json)

## 从源码构建

自行构建轻量版需要 .NET 10 SDK、PowerShell 7.4+ 和 Go 1.23 或更高版本。确认终端能运行 `go version`，在源码根目录执行以下命令，即可从同一份快照生成 Windows/Linux 的便携版、轻量版、对应源码与校验清单。

```powershell
& ./packaging/Wonder.Publish.ps1 -Runtime @('win-x64','linux-x64') -IncludeLightweight
```

已有相应的源码归档时，也可单独重建轻量版。

```powershell
pwsh -File packaging/Wonder.PublishLightweight.ps1 -SourceArchive artifacts/Wonder-0.9.0-source.tar.gz
```

产物位于 `artifacts/`。轻量版入口包含 Go 运行时和标准库，第三方许可随应用和源码提供。[第三方声明](../THIRD-PARTY-NOTICES.md) · [平台构建说明](32-native-cross-platform.md)
