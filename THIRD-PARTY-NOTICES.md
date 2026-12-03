# 第三方依赖与来源声明

本页列出 Wonder 使用的第三方组件、版本和来源。分发时，保留实际随包组件的许可、版权和通知。受 GPL 覆盖的发行物还需满足项目许可的适用要求。第三方商标归各自权利人所有。

桌面依赖通过 NuGet 引用，工作台随包提供固定版本的 Three.js 脚本。包内原文汇集在 [ThirdPartyLicenses](ThirdPartyLicenses/)。

## 运行与构建依赖

| 组件 | 版本 | 包内许可声明/说明 |
| --- | --- | --- |
| [Avalonia](https://github.com/AvaloniaUI/Avalonia) Desktop、Fluent 及相关组件 | 12.1.1 | MIT；BuildServices 为 11.3.2 |
| [SkiaSharp](https://github.com/mono/SkiaSharp) 与 NativeAssets | 3.119.4 | MIT；原生实现另含多项第三方许可和声明 |
| [HarfBuzzSharp](https://github.com/mono/SkiaSharp) 与 NativeAssets | 8.3.1.3 | MIT；原生实现另含多项第三方许可和声明 |
| Avalonia.Angle.Windows.Natives | 2.1.27548.20260419 | 包内 LICENSE 为 BSD 3-Clause；保留其原文 |
| [MicroCom](https://github.com/AvaloniaUI/MicroCom) Runtime | 0.11.6 | MIT |
| [Three.js](https://github.com/mrdoob/three.js/tree/r180) | r180 | MIT；随源码和工作台资源附带原许可 |
| WebView2 SDK 的 Core 与 Windows 加载器 | 1.0.4314.35 | Microsoft BSD 3-Clause；附原 LICENSE 和 NOTICE。浏览器运行时使用系统安装版本，不随包分发 |
| [Tmds.DBus.Protocol](https://github.com/tmds/Tmds.DBus) | 0.94.1 | MIT |
| [.NET runtime](https://github.com/dotnet/runtime) | 0.9.0 Windows/Linux 标准版打包 10.0.15；轻量版缺失时下载 10.0.15 | MIT 及其第三方声明；系统安装的 SDK 不属于本项目原创代码 |
| Go 运行时与标准库 | Windows/Linux 轻量版的原生入口 | BSD 3-Clause，Copyright 2009 The Go Authors。[包内原文](ThirdPartyLicenses/Go-LICENSE.txt) · [Go 官方许可证](https://go.dev/LICENSE) |

## 第三方认证运行时组件

自定义 Yggdrasil 游戏启动按需从官方端点下载 [authlib-injector 1.2.8](https://github.com/yushijinhun/authlib-injector/tree/v1.2.8)（build 56），不会把它加入微软正版启动，也不在源码仓库或本次 EXE 中打包其 JAR。版权及作者信息属于上游权利人。

该组件采用 **AGPL-3.0-or-later，附带 AUTHLIB-INJECTOR 例外**。[上游许可说明](https://github.com/yushijinhun/authlib-injector/blob/v1.2.8/COPYING.md)和[完整原文及例外](ThirdPartyLicenses/authlib-injector/1.2.8/AGPLv3-with-authlib-injector-exception.txt)均保留。例外覆盖原样二进制打包、通过其进程间接口交互和 Java Agent 加载的相应行为；若另行修改或重新分发该组件，仍须满足其原始许可要求。固定下载来源、校验值及许可原文来源见[组件来源记录](ThirdPartyLicenses/authlib-injector/1.2.8/SOURCE.md)。

账户管理功能组织参考 HMCL，Minecraft 认证和外观接口互操作参考 Prism Launcher 的公开实现；Wonder 的相关代码独立编写，没有复制这些项目的代码、图标或默认皮肤资源。链接见[账户中心说明](Guides/26-account-management.md#架构与协议依据)。

## 本地验证使用的依赖

下列组件用于维护者的本地测试。运行发行版无需安装它们。可在依赖清单中按包 ID 查到对应版本、作者和许可。

- Microsoft.NET.Test.Sdk 17.12.0 与相关测试平台包：按包内 MIT 及第三方声明授权。
- Avalonia.Headless.XUnit 12.1.1：MIT。
- xUnit 2.9.2、xUnit v3 3.2.2、runner 与 analyzer：当前包元数据声明 Apache-2.0；旧 xunit.abstractions 2.0.3 仅提供上游许可地址。
- Newtonsoft.Json 13.0.1 及其他传递依赖：按各包许可声明授权。完整包 ID、版本、作者、版权和许可链接见 [DEPENDENCIES.json](ThirdPartyLicenses/DEPENDENCIES.json)。
- 测试依赖可能携带字体或跨平台原生资源；包级许可摘要不扩大或替代具体资产的独立许可。本仓库不单独复制这些字体或原生资源。

## 原始许可与声明

此前 macOS 试发行所附 x64/arm64 `.NET runtime 10.0.13`、`SkiaSharp.NativeAssets.macOS 3.119.4`、`HarfBuzzSharp.NativeAssets.macOS 8.3.1.3` 的包内原始许可与第三方通知继续保留；同时补齐当前发布脚本所用 macOS x64/arm64 `.NET runtime 10.0.15` 的 NuGet 包内通知。0.8.0 交付时在 Windows/Linux 上进行了运行验收。0.9.0 的发行包同样面向这两个平台。源码组织方式参考 HMCL 的平台检测/分发思路，没有复制其实现；Wonder 使用自己的 .NET/Avalonia 工程与平台接口。

Windows/Linux x64 的 `.NET runtime 10.0.15` 原始许可和第三方通知保存在 `ThirdPartyLicenses/` 的同名版本目录中。轻量版首次缺少兼容运行库时，会自动下载微软原包并校验 SHA-512，安装的运行库保留上游包内许可。Linux 还包含 `SkiaSharp.NativeAssets.Linux 3.119.4` 与 `HarfBuzzSharp.NativeAssets.Linux 8.3.1.3` 的通知。系统提供的 X11、字体、GIO 与 Secret Service 工具由用户按发行版安装。

本仓库在 [ThirdPartyLicenses/](ThirdPartyLicenses/) 保留从当前 NuGet 包中复制的 SkiaSharp、HarfBuzzSharp、ANGLE、.NET runtime、Newtonsoft.Json 和 Microsoft 测试平台许可/第三方通知原文。版权归原文所列权利人。上游仅提供包元数据时，清单记录其中的许可表达式或许可链接。

制作新版本时，请按实际依赖更新清单，并随包分发相应的完整通知。

## 兼容格式参考

Wonder 的实例适配器依据 HMCL、PCL、Prism Launcher 和 MultiMC 的公开配置结构独立编写。各上游项目保留原许可。读取的文件和参考链接见[格式参考与代码来源](Guides/18-instance-management-and-launch.md#格式参考与代码来源)。

## 游戏与商标

下载中心独立实现了多连接传输、安装任务与分类浏览，参考 PCL、HMCL、Axolotl 的公开下载机制与交互设计，未纳入其源代码、图标或布局素材。具体参考链接见[下载帮助](Guides/33-download-center.md#参考与许可)。BMCLAPI、Mojang、Modrinth、CurseForge 及加载器官方服务提供下载元数据；服务内容、游戏、Java、加载器和用户下载资源各自的版权、许可及通知继续适用，不受 Wonder 品牌附加条款重新授权。

实例类型与加载器图标来自 Minecraft Java 稳定版官方资产和 FabricMC、Quilt、Minecraft Forge、NeoForged 官方站点。来源、校验值、作者与原始许可见[实例图标来源记录](ThirdPartyLicenses/InstanceIcons/SOURCE.md)。这些素材属于原权利人。整合包预设图标读取用户本地文件，Modrinth 和 CurseForge 浏览图标来自对应发布项目。

OptiFine 安装时从[官方目录](https://optifine.net/downloads)获取文件，适用 [OptiFine 版权规则](https://optifine.net/copyright)。Fabric API、QFAPI/QSL 及其他可下载内容各自适用发布方许可。

Minecraft、Mojang、Microsoft、Xbox、Java 及其他名称属于各自权利人。游戏客户端、资产、模组、存档、账号凭据和第三方启动器均不因本项目源码可见而取得任何额外授权。

NOT AN OFFICIAL MINECRAFT PRODUCT. NOT APPROVED BY OR ASSOCIATED WITH MOJANG OR MICROSOFT.
