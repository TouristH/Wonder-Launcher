# 三个平台的原生发行包

Wonder Launcher 0.9.0 的桌面、功能区、组件、账户、实例与启动计划共用 `Wonder.slnx` 和 `src/Wonder.*`。应用使用 .NET 10 与 Avalonia，分别以 Windows PE、Linux ELF 和 macOS Mach-O 启动。运行游戏时仍须准备适配本机的 Java 和 Minecraft 原生库。

## 应用与源码

| 目标 | 0.9.0 应用文件 | 启动方法 |
| --- | --- | --- |
| Windows x64 便携版 | `Wonder-0.9.0-win-x64.exe` | 双击 EXE |
| Windows x64 轻量版 | `Wonder-0.9.0-win-x64-lightweight.exe` | 双击 EXE |
| Linux x64 便携版 | `Wonder-0.9.0-linux-x64` | 赋予执行权限后运行 `./Wonder-0.9.0-linux-x64` |
| Linux x64 轻量版 | `Wonder-0.9.0-linux-x64-lightweight` | 赋予执行权限后运行 `./Wonder-0.9.0-linux-x64-lightweight` |
| macOS Intel 本地试发行 | `Wonder-0.9.0-osx-x64-preview.tar.gz` | 解压后打开 `Wonder Launcher.app` |
| macOS Apple Silicon 本地试发行 | `Wonder-0.9.0-osx-arm64-preview.tar.gz` | 解压后打开 `Wonder Launcher.app` |

0.9.0 为 Windows/Linux x64 分别提供便携版和轻量版单文件。便携版自带 .NET。轻量版会查找可用的 .NET 10 x64；缺少时，自动下载固定版本的微软运行库，校验 SHA-512 后安装到当前用户目录。Linux 需 X11 或 XWayland 会话。macOS 两个架构的包用于本地试用。[便携版与轻量版](37-lightweight-distribution.md) · [Linux 安装说明](31-linux-trial.md)

各目标共享 `Wonder-0.9.0-source.tar.gz`，其中包含对应源码、构建与发布材料、公开文档及适用的项目和第三方许可、版权与通知。`Wonder-0.9.0-SHA256SUMS` 给出相应产物的 SHA-256。分发应用时请提供同一快照的源码和适用通知。

## Windows x64 可选最小版

需要自行管理依赖时，可在本地构建 Windows x64 最小版。它内置七个 Wonder 程序集，包含桌面、功能区、组件、实例及启动功能。使用 .NET 10 SDK 和 PowerShell 7.4+，在源码根目录运行：

```powershell
pwsh -File packaging/Wonder.PublishMinimal.ps1
```

1. 取出 `artifacts/Wonder-0.9.0-win-x64-minimal.exe` 和 `artifacts/Wonder-0.9.0-win-x64-minimal.dependencies.json`。
2. 在系统安装 **.NET 10 x64 Runtime**。
3. 按 JSON 清单将 Avalonia、SkiaSharp、HarfBuzz 等托管与原生 DLL 放在最小版 EXE 旁，再启动应用。

如需从发布结果直接收集 DLL，使用以下命令，从额外生成的 `artifacts/Wonder-minimal-dependencies-win-x64/` 复制文件。系统运行库仍按第 2 步安装。

```powershell
pwsh -File packaging/Wonder.PublishMinimal.ps1 -PrepareDependencies
```

## macOS 本地试发行

目标系统为 macOS 14 及以上。请选用仍获 Apple 和 .NET 支持的版本。Intel Mac 选择 `osx-x64`，M 系列 Mac 选择 `osx-arm64`。游戏和 Java 由使用者准备，架构应与实例的原生依赖匹配。

在本地构建清单中核对压缩包的 SHA-256。若只取了其中一个包，可用 `shasum -a 256 文件名` 单独核对，再在当前用户可写的目录中解压。以下以 Apple Silicon 且拥有完整清单所列文件为例。

```bash
shasum -a 256 -c Wonder-0.9.0-SHA256SUMS
tar -xzf Wonder-0.9.0-osx-arm64-preview.tar.gz
cd Wonder-osx-arm64
./sign-Wonder-macos.sh
open "Wonder Launcher.app"
```

- **签名与启动**。压缩包保留执行权限。`sign-Wonder-macos.sh` 需要 Mac 上的 `codesign`，为应用添加本地临时签名及 .NET JIT 权限并检查签名结构。本次试发行尚待 Developer ID 签名、Apple 公证和 Mac 实机验收。若 Gatekeeper 拦截已确认来源的应用，可在“系统设置 → 隐私与安全性”查看该应用的打开选项。[Apple 说明](https://support.apple.com/zh-cn/102445)
- **目录与诊断**。在 Finder 将整个解压目录移到可写位置，再打开应用，以免 App Translocation 影响位置。`WonderData/` 与 `.app` 同级。仅将应用拖入 `/Applications` 会改变数据位置，也可能无法写入。可从终端运行 `"Wonder Launcher.app/Contents/MacOS/Wonder.Desktop"` 查看错误。
- **账户**。`accounts.macos.dat` 的加密密钥存于当前用户钥匙串。首次使用、临时签名或更新后可能需要授权。取消授权或密钥缺失时，原账户文件保留。删除数据目录后，钥匙串条目仍需单独管理。
- **回收**。Wonder 通过 Finder 将实例移入废纸篓，首次可能需允许自动化控制 Finder。若拒绝、超时或操作失败，界面保留登记并提示。重试前核对原目录和废纸篓。
- **游戏启动**。选择 macOS Java，并在来源启动器中补全本机依赖。LWJGL 3 或版本元数据要求首线程的实例会使用 `-XstartOnFirstThread`。旧版 LWJGL 2 保留自身的线程设置。

## 数据互通边界

| 数据 | 更换目录或系统时如何处理 |
| --- | --- |
| 主题、工作区、组件状态与实例设置 | 三端使用相同的 JSON 格式和版本规则。退出旧进程并备份应用旁的 `WonderData/` 后再复制。最小版与便携版也遵循此规则。 |
| 游戏与 Java | 重新指定目标系统的绝对路径、Java 可执行文件，补全本机原生库。 |
| 账户 | Windows 的 `accounts.dat` 受 DPAPI 保护。Linux 的 `accounts.linux.dat` 和 macOS 的 `accounts.macos.dat` 使用 AES-GCM，密钥分别由 Secret Service 和钥匙串保存。文件复制不包括系统密钥，跨系统请重新登录。 |

Wonder 使用本地数据目录，尚无云同步。每个目录同时由一个进程写入。

## 构建与验收

需要 .NET 10 SDK 和 PowerShell 7.4+。同时生成轻量版时，还需安装 Go 1.23 或更高版本，并确保可以在终端运行 `go version`。从源码根目录运行以下命令。

```powershell
pwsh -File packaging/Wonder.Publish.ps1
# 单独制作 Apple Silicon 本地试发行
pwsh -File packaging/Wonder.Publish.ps1 -Runtime osx-arm64
```

默认目标 `all` 从同一份源码快照生成 Windows/Linux 便携版、两个 macOS 包、源码包和校验清单。追加 `-IncludeLightweight` 可同时生成所选 Windows/Linux 目标的轻量包。成品在 `artifacts/` 根目录，Windows/Linux 便携版的工作目录分别为 `artifacts/Wonder-win-x64/` 和 `artifacts/Wonder-linux-x64/`。单目标清单只列本次生成项。[Avalonia macOS 打包](https://docs.avaloniaui.net/docs/deployment/macos) · [.NET macOS 发布说明](https://learn.microsoft.com/en-us/dotnet/core/deploying/macos)

本次验证环境包括 Windows 和 Ubuntu 24.04 x64 的 WSL2/WSLg。Linux 已覆盖自动化回归、窗口中文绘制、主题图标、布局恢复及 Secret Service 的合成账户加密。裸机 GPU、其他发行版、桌面集成、真实在线账户和游戏启动仍需在目标桌面验收。[Linux 验证说明](31-linux-trial.md#本次-linux-验证范围)

平台划分参考 HMCL 的公开资料，平台接口和实现由 Wonder 独立编写。[HMCL 平台检测与 Java 选择](https://github.com/HMCL-dev/HMCL/blob/main/HMCLCore/src/main/java/org/jackhuang/hmcl/util/platform/OperatingSystem.java) · [HMCL 平台支持表](https://github.com/HMCL-dev/HMCL/blob/main/docs/PLATFORM.md)
