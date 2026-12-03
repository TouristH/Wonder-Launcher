# Linux x64 试发行

Wonder Launcher 0.9.0 面向 Ubuntu 24.04 x64 等 glibc 桌面系统，使用原生 ELF 程序和 Avalonia 的 X11 后端。运行环境需有有效的 `DISPLAY`。Wayland 桌面请安装并启用 XWayland。当前试发行的架构为 x86-64，尚无 ARM64、Alpine/musl、AppImage、deb 或 rpm 版本。[Avalonia Linux 平台说明](https://docs.avaloniaui.net/docs/platform-specific-guides/linux)

## 准备系统

在 Ubuntu 24.04 以普通桌面用户登录，安装以下依赖。其他发行版请选用对应系统包。

```bash
sudo apt update
sudo apt install ca-certificates libc6 libgcc-s1 libgssapi-krb5-2 \
  libicu74 libssl3t64 libstdc++6 tzdata zlib1g \
  libx11-6 libxext6 libice6 libsm6 libfontconfig1 fonts-noto-cjk \
  libsecret-tools libglib2.0-bin xdg-utils
```

| 桌面功能 | 运行条件 |
| --- | --- |
| 界面和中文 | .NET 原生依赖、X11 或 XWayland、Fontconfig 和中文字体。纯终端或无图形会话的 SSH 无法显示窗口。[Ubuntu 运行库依赖](https://learn.microsoft.com/en-us/dotnet/core/install/linux-ubuntu-install#ubuntu-2404) · [Avalonia 原生依赖](https://docs.avaloniaui.net/docs/deployment/docker#required-packages) |
| 跨窗口拖动 | 桌面合成器提供透明背景，`libxext6` 的 Shape 输入区域让鼠标穿过预览，落到目标窗口。[X.Org Shape 扩展](https://www.x.org/archive/X11R7.5/doc/Xext/shape.pdf) |
| 账户保存 | 安装 `secret-tool` 并解锁当前桌面用户的 Secret Service，例如 GNOME Keyring。可在系统密码管理器查看状态。请使用该桌面用户启动 Wonder。[Ubuntu 的 libsecret-tools 包](https://packages.ubuntu.com/en/noble/libsecret-tools) |
| 浏览器、目录与回收站 | 配置浏览器和文件管理器的默认关联。目录回收使用 `gio trash`。[libglib2.0-bin](https://packages.ubuntu.com/noble/libglib2.0-bin) |

## 校验与运行

将所选应用和 `Wonder-0.9.0-SHA256SUMS` 下载到同一个可写目录。先运行校验，确认每个已下载文件均显示 `OK`。同版本的对应源码包 `Wonder-0.9.0-source.tar.gz` 也使用这份清单校验。

```bash
sha256sum --ignore-missing -c Wonder-0.9.0-SHA256SUMS
```

**便携版**是自带 .NET 运行时的单文件，赋予执行权限后直接启动。重新复制或下载应用后，若执行权限丢失，可再次执行第一条命令。

```bash
chmod +x Wonder-0.9.0-linux-x64
./Wonder-0.9.0-linux-x64
```

**轻量版**下载单文件后，执行以下两条命令。首次缺少兼容的 .NET 10 x64 时，Wonder 会自动从微软下载并验证运行库，随后打开桌面。[轻量版安装与离线使用](37-lightweight-distribution.md)

```sh
chmod +x Wonder-0.9.0-linux-x64-lightweight
./Wonder-0.9.0-linux-x64-lightweight
```

## 使用账户和游戏实例

- **账户**。包括离线玩家在内的账户资料都加密写入 `WonderData/accounts.linux.dat`，AES-GCM 随机密钥存于当前用户的 Secret Service。密钥环锁定或服务中断时，解锁或恢复服务后重试。原密钥丢失时，原账户文件会保留，但无法解密。[账户帮助](26-account-management.md) · [隐私说明](../PRIVACY.md)
- **迁移**。Windows 的 `accounts.dat` 使用另一套系统保护，迁移到 Linux 后请重新登录。复制 `WonderData/` 只会复制账户文件，删除数据目录后密钥环条目仍可在密码管理器中找到。
- **Java 和依赖**。在全局或实例设置中选择适合该游戏版本的 Linux `java`，也可以使用 `JAVA_HOME` 或 `PATH`。迁移时重新选择游戏目录并检查覆盖设置。导入已有实例前，请在来源启动器中补全 Linux 原生库、资源与加载器。直接启动缺少依赖的实例时，Wonder 会停下并提示缺失项。新实例可从下载中心安装。
- **目录回收**。先核对要删除的范围，再输入 `sure`。若 `gio trash` 不可用、回收站不支持该目录或操作超时，请检查原目录和回收站中的内容，再决定是否重试。失败时不会转为永久删除。

## 更新与便携数据

`WonderData/` 位于应用旁，从其他工作目录启动仍读取这里的数据。.NET 首次启动时可能将原生库解包到系统缓存或临时目录。更新前关闭旧版并备份 `WonderData/`，将新程序放到原目录并恢复执行权限。

每个数据目录同时允许一个进程写入。重复启动时，第二个进程会在终端提示并退出，请切回原窗口。不同便携目录可以各自运行。分享程序时请排除自己的数据目录。

## 从源码制作

在源码根目录使用 .NET 10 SDK 和 PowerShell 7.4 或更新版本运行：

```powershell
dotnet build Wonder.slnx -c Release
pwsh -File packaging/Wonder.Publish.ps1 -Runtime linux-x64
```

脚本创建统一源码快照并发布所选目标。便携版应用为 `artifacts/Wonder-0.9.0-linux-x64`，工作目录为 `artifacts/Wonder-linux-x64/`。追加 `-IncludeLightweight` 可同时制作轻量包。省略 `-Runtime` 时脚本构建全部原生目标。[三端发行说明](32-native-cross-platform.md)

`artifacts/` 中的源码包包含对应源码、构建与发布材料、公开文档和适用的项目与第三方许可、版权及通知。快照排除游戏、账户、测试数据、探针、编译缓存和 Git 历史。校验清单列出本次实际生成的应用和源码包。分发时应提供与二进制匹配的对应源码和必要声明。[项目许可](../LICENSE) · [附加条款](../ADDITIONAL_TERMS.md)

## 本次 Linux 验证范围

已在 Ubuntu 24.04 x64、WSL2/WSLg、.NET 10.0.15 上使用独立目录和合成数据完成下列检查。

| 项目 | 验证内容 |
| --- | --- |
| 自动化回归 | 游戏业务、工作区、插件与桌面测试。已修正涉及 Unix 只读文件和原子替换的两处夹具，并修复卡片按压缩小时的边缘点击。 |
| 图形和持久化 | 原生 X11 主窗口显示中文，`_NET_WM_ICON` 随主题和强调色变化，正常关闭重开后恢复主题与合成布局。 |
| 账户库 | 实际 Secret Service 保存并读取合成账户。账户文件加密且权限为 `0600`。服务中断时读写失败并保留原文件，恢复原会话后可重新读取。 |
| 轻量版 | 运行库检查、缓存位置、离线启动和错误处理见[轻量版帮助](37-lightweight-distribution.md)。 |

部分 WSLg 测试进程在虚拟 GPU 退出时阻塞，启用 Mesa 软件渲染后正常关闭。软件渲染仅用于这部分测试。

## 目标桌面后续验收

裸机 GPU、其他发行版、原生桌面集成、真实在线登录和游戏启动仍待目标桌面验证。请用独立试用目录和临时游戏副本逐项检查。

1. 校验程序并从含空格的路径启动，检查中文、缩放、窗口、菜单、文件选择器及默认浏览器。
2. 移动功能区和组件、编辑便笺、切换主题。重开应用并从另一工作目录启动，检查布局和数据。
3. 使用同一目录重复启动，再正常退出并重启，检查单实例锁能否正常释放。
4. 在已解锁的密钥环下添加合成离线账户并重启。锁定密钥环，检查报错和原文件，恢复密钥环后重试。
5. 使用自愿授权的测试账户检查微软与第三方登录、取消、刷新和皮肤预览。
6. 导入已补全 Linux 依赖的临时实例，指定 Linux Java，检查启动日志、原生库加载和游戏退出状态。
7. 在临时副本上移动并回收目录，验证可以恢复。记录桌面环境、发行版和错误，分享前移除令牌、账户库及个人路径。
