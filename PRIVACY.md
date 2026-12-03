# 隐私说明 / Privacy statement

适用于 Wonder Launcher 0.9.0，更新于 2026-12-03。维护者为 TouristH。关于个人数据或凭据的问题，请通过邮件联系。[维护者](https://github.com/TouristH) · [radiafidw@gmail.com](mailto:radiafidw@gmail.com)

Wonder 将设置、工作区与账户库保存在本机。项目没有自建云账户、同步服务或遥测上传。登录、下载、查看外观及使用在线插件仓库会访问相应服务，接收方和发送内容见下文。

## 本机保存什么

Windows 和 Linux 的 `WonderData/` 位于可执行文件旁，macOS 的位于 `Wonder Launcher.app` 同级。三个平台共用设置与工作区格式。

| 文件或位置 | 内容和用途 |
| --- | --- |
| `settings.json`、`workspace.json` | 主题、个性化、交互设置，以及功能区、组件快捷方式、便笺等工作区状态。 |
| `instances.json` | 用户登记的游戏路径、启动参数、所选实例及离线用户名。 |
| 实例内的 `.minecraft/wonder.instance.json` | Wonder 创建署名、实例身份和启动参数。实例内部路径使用相对位置，文件不含账户令牌。 |
| `downloads.json` | 下载任务、资源元数据、安装目标和恢复状态，不含账户凭据。Java、游戏文件、资源及未完成的下载片段保存在所选安装或下载目录附近。 |
| `plugins/`、`plugin-settings.json`、`plugin-data/` | 插件安装文件、启用状态、对指定文件指纹的同意记录、配置，以及各插件自行保存的数据。 |
| `accounts.dat`（Windows）、`accounts.linux.dat`（Linux）、`accounts.macos.dat`（macOS） | 加密账户库，包括账户资料、所选身份、刷新令牌与游戏令牌、公开 Client ID、皮肤 URL 和模型、自有披风、最近验证时间、认证服务器及第三方适配器路径与哈希。 |
| 缓存、运行日志与 `logs/` | 启动临时内容和本地诊断。游戏输出可能包含用户名、路径等信息。启动器自己的轮转异常日志记录异常类型、错误码及调用方法，省略异常原文和源文件路径。 |
| `CrashReports/` | 经你确认保存的本地 ZIP，可能包含启动及游戏日志、崩溃报告和运行信息。 |

选择游戏目录后，Wonder 在指定位置读取实例发现和启动所需的版本元数据、库及已有启动设置。它不会为此扫描整个磁盘，也不会将官方 profile 的账号字段或其他启动器的令牌导入为凭据。目录设置可实际移动同盘目录或改名。回收实例或目录前，请核对显示范围并输入 `sure`。[实例与目录操作](Guides/22-instance-selection-and-directory-actions.md)

## 登录与凭据

### 微软账户

点击登录后，Wonder 打开微软官方设备码页面。设备码使用启动器内置的公开 Wonder Client ID，请求 Xbox 登录和离线刷新权限。密码与多因素验证由微软网页接收。设备码仅显示在当前窗口，点击“复制设备码”后才进入系统剪贴板，布局和日志不会记录它。取消或关闭账户窗口会结束当前等待。

Wonder 向 Microsoft、Xbox 和 Minecraft Services 交换当前用户的会话，查询游戏所有权和角色。微软令牌只用于对应官方服务。启动在线实例前会刷新所选身份，刷新失败时停止。离线账户无需网络认证，创建离线身份不会验证游戏所有权。

### 第三方 Yggdrasil 账户

1. **发现服务器**。Wonder 向你输入或拖入的 HTTPS 地址发送公开元数据请求，按 HTTPS 重定向或服务器声明找到实际 API 地址。界面显示最终地址，供你确认和保存。这一步没有密码或令牌。
2. **登录**。请使用该第三方服务自己的账号与密码。Wonder 在发送请求前清空密码框，凭据只发送至选定服务的实际 HTTPS API 根地址，带凭据的请求禁止自动跟随 HTTP 重定向。账户库加密保存第三方令牌，不保存密码。
3. **刷新资料**。手动刷新时，该服务的 `validate` 接口接收自己的 access token 和 client token。仍有效时继续使用原令牌，只有服务器明确判定令牌无效才请求刷新。网络或服务错误不会触发令牌轮换。启动前仍会刷新所选会话。

首次使用第三方账户启动游戏时，Wonder 从 `authlib-injector.yushi.moe` 下载固定的 authlib-injector 1.2.8。下载有大小限制，通过预置 SHA-256 校验后原子写入本地缓存，每次使用前继续核验。请求没有认证服务器密码或账户令牌，下载服务可见来源 IP 等请求信息。该 JAR 在第三方游戏进程中执行，微软正版启动使用自己的启动命令。[组件来源与独立许可](THIRD-PARTY-NOTICES.md)

### 本机如何保护账户库

| 平台 | 加密与系统密钥 |
| --- | --- |
| Windows | 整个账户文件由 DPAPI CurrentUser 加密，解密依赖原系统用户。 |
| Linux | AES-GCM 的随机 256 位密钥由 `secret-tool` 交给桌面 Secret Service。条目标记为 `Wonder Launcher account vault`，属性包含应用名、用途和随机库 ID，没有游戏账户或用户名。 |
| macOS | 使用相同的 AES-GCM 库格式，通过原生 Security.framework API 将随机密钥存入当前用户钥匙串的通用密码项。服务名为 `org.wonderlauncher.account-vault`，账户字段为随机库 ID。系统可能要求解锁或授权。 |

AES-GCM 账户文件保存密文、非秘密标识、随机数和验证标签。密钥留在系统密钥服务，不写入程序目录、命令行参数或日志。各平台均原子替换密文，读取或解密失败时保留原文件，阻止覆盖。Linux 或 macOS 密钥服务不可用、拒绝授权或缺失原密钥时，账户操作会停止。复制数据目录只会复制账户文件，跨系统或更换用户需重新登录。

游戏进程需要 Minecraft access token，此令牌会通过启动参数传给游戏。Microsoft refresh token 留在启动器中。运行中会话可能被同用户权限程序、管理员、内存转储、游戏或模组读取。Wonder 展示的输出会过滤当前游戏令牌的原值及 URL 编码值，外部日志、其他秘密及自定义编码仍需使用者检查。

## 角色皮肤与披风

- **正版外观预览**。查看角色外观时，Wonder 从 `textures.minecraft.net` 读取官方皮肤或披风。请求没有账户令牌，服务仍能看到来源 IP 等信息。
- **修改正版外观**。选择本地 PNG 只会打开预览。点击上传后，应用才把图片与皮肤模型发往固定的 Minecraft Services 外观接口。恢复默认皮肤、应用或隐藏自有披风也由相应按钮触发。修改使用经刷新验证的本人游戏会话。如果请求超时，请刷新资料核对，服务器可能已接受修改。
- **第三方外观**。登录或刷新后，Wonder 使用所选 UUID 向认证服务器的公开 session profile 接口查询皮肤和披风属性。启动器自动请求该服务为当前角色返回的 HTTPS 图片地址，地址可以指向局域网或本机。资料查询和图片请求均不附账号密码或令牌，相关服务可见来源 IP。图片请求直接连接，禁用重定向、系统 HTTP 代理、Cookie 和自动凭据，并执行系统 TLS 证书校验。
- **外观资料存储**。纹理 URL、模型和当前披风资料保存在加密账户库。解码图像只在账户详情和账户组件头像的内存中显示，控件关闭时释放。工作区布局不保存这些资料。预览不会上传图片或向游戏注入皮肤。
- **离线皮肤**。默认皮肤选项及对应 UUID 保存在加密账户库。应用前会提示更换 UUID 的影响。预览优先读取已登记实例的客户端 JAR，若缺少纹理，则从 Mojang 固定的 Java 客户端地址请求所需文件片段。请求仅包含公开文件地址与字节范围，通过校验后在内存缓存。
- **打开第三方选肤网站**。按钮把保存的 HTTPS 网站地址交给默认浏览器，登录与上传由该网站处理。

## 下载与插件

**游戏和资源**。打开下载列表、搜索或创建安装任务时，Wonder 访问 Mojang/Microsoft、BMCLAPI、Fabric、Quilt、Forge、NeoForge、OptiFine、Modrinth、CurseForge 及元数据指定的 HTTPS 文件地址。项目图标来自相应平台 CDN，缓存在内存。服务可收到来源 IP、搜索词与请求的版本。下载请求不附 Wonder 账户令牌。镜像、默认平台和并发设置保存在本机。

**分享整合包**。导出 `.mrpack` 时，默认通过所选模组和资源包文件的 SHA-512 摘要向 Modrinth 查询公开下载引用。确认有权分发后，可选择直接打包资源文件。勾选存档、截图、服务器列表、游戏内命令历史或地图路标，会将对应内容写入你保存的整合包，收到该文件的人可以读取。

CurseForge 入口暂时隐藏。继续旧任务时，API 密钥只随 API 请求发送至 `api.curseforge.com`。通过环境变量提供的密钥由用户管理，下载、图标请求与任务记录中均不包含它。

**轻量版运行库**。打开轻量版时，若当前用户和系统中都找不到兼容的 .NET 10 x64，入口会自动连接 `builds.dotnet.microsoft.com` 下载微软 .NET Runtime 10.0.15，核对官方 SHA-512 后安装到当前用户目录。微软或 CDN 可以收到来源 IP 与文件请求。下载请求不携带 Minecraft 账户令牌或 `WonderData/` 内容。已有兼容运行库时直接复用。[安装、重试及移除](Guides/37-lightweight-distribution.md)

**插件仓库**。刷新时，Wonder 请求所选 HTTPS 索引，默认索引托管于 GitHub。安装时连接索引指定的 HTTPS 文件地址。这些服务可见来源 IP 与文件路径，请求不携带 Wonder 账户凭据。

**插件权限**。首次启用前，Wonder 在本地读取插件及附带程序集的元数据，列出检测到的敏感 API 引用和无法完整分析的部分。扫描既不执行插件，也不上传文件。你同意后，插件在启动器进程内以当前系统用户权限运行。文件变更需要再次确认。扫描结果、作者说明和人工验证供你判断，实际运行权限仍为当前用户权限。插件配置写入本地 JSON，各插件可自行联网并保存数据。

**启动器交互观察**。启用的插件可读取主窗口、组件库、所属窗口和弹出层的内存快照。可见信息包括光标坐标与停留时长、最近五次点击、最近 64 条近期交互、所选实例 ID 与名称、UTC 和单调时钟。交互摘要可包括滚动、拖放、窗口菜单、组件动作及发生过文字输入的标记。快照排除其他程序活动、键盘正文、密码、令牌及组件动作参数正文。指针离开可观测区域或窗口失活后，宿主停止提供位置。

**插件保存的数据**。各插件可在自己的 `WonderData/plugin-data/<id>/` 中保存配置、进度或其他记录。具体内容由插件作者决定。停用或卸载插件后，独立数据目录仍会保留。

## 诊断与分享

启动游戏时，Wonder 会过滤启动记录中的当前游戏访问令牌，记录暂存在系统临时目录，本次启动流程结束后移除。启动失败或游戏崩溃后，只有确认保存才会在本机生成诊断 ZIP。打包时会过滤诊断文本中的当前游戏令牌。

游戏进程、模组和游戏服务器各自处理网络请求、账号及日志。诊断包仍可能包含它们记录的用户名、私人路径和服务器地址。向 Issues 或邮箱主动分享诊断前，请检查文件并移除令牌、存档和其他个人信息。项目没有日志自动上传功能。

## 数据移除

| 想移除什么 | 如何操作与影响 |
| --- | --- |
| 单份诊断包 | 在 `WonderData/CrashReports/` 中删除对应 ZIP。 |
| 本机账户和保存的凭据 | 在账户窗口删除。已启动的游戏会继续运行。对第三方账户，Wonder 同时尝试调用 `invalidate`，网络失败时会提示服务器注销尚未确认。 |
| 微软云端应用授权 | 在微软账户中另行撤销。删除本机账户只移除本地记录。[Microsoft 账户的应用权限](https://account.live.com/consent/Manage) |
| 整个本地工作区 | 关闭 Wonder，先备份要保留的便笺、布局和其他数据，再删除应用旁的 `WonderData/`。外部游戏目录与在线服务账户需分别管理。本地删除不能安全擦除磁盘或其他备份。 |
| Linux/macOS 账户库的系统密钥 | 移除账户或数据目录后，系统密钥条目仍存在。确认弃用该库及其所有备份，再在 Linux 密码管理器中查找 `Wonder Launcher account vault`，或在 macOS“钥匙串访问”查找 `org.wonderlauncher.account-vault`。按随机库 ID 核对条目，删除后原库及备份将无法解密。 |

## English summary

Wonder 0.9.0 stores settings, workspace data and encrypted accounts in `WonderData/` beside the executable or the macOS app bundle. There is no project telemetry, cloud account service or automatic log upload. Windows uses CurrentUser DPAPI. Linux and macOS use AES-GCM with keys held by Secret Service and Keychain, respectively. An unavailable key store blocks account access. Copying the directory leaves system keys behind. Removing it also leaves the system key entry in place.

Microsoft device-code login uses the built-in public client ID. Enter your password and multifactor credentials on Microsoft's website. Yggdrasil discovery sends no credentials and asks you to confirm the HTTPS endpoint. Only that service receives its password, which Wonder does not store. Manual profile refresh validates the service's access token and client token, rotating only after an explicit invalid-token response. Online launch refreshes the selected session and stops on failure. Offline accounts do not verify game ownership. Wonder does not import other launchers' tokens.

Official texture requests carry no account token. Skin uploads, resets and cape changes require explicit actions and use fixed Minecraft Services endpoints. Third-party appearance lookup sends the UUID to the service's public session-profile endpoint, then requests textures over HTTPS without tokens or redirects. Texture metadata stays in the encrypted vault and decoded images stay in view memory. Third-party launches download and verify a pinned authlib-injector from its official host. These hosts may receive ordinary request metadata such as the source IP.

Enabled plugins run with the current user's permissions. They can read in-memory snapshots of launcher surfaces including pointer position and idle time, the last five clicks, up to 64 recent interactions, the selected instance and clock values. Snapshots exclude activity in other applications, typed content, passwords, tokens and component action argument text. Each plugin decides what data it stores in its own data directory. Disabling or uninstalling the plugin preserves that directory.

After a launch failure or crash, Wonder asks before saving a local diagnostic ZIP. Game processes receive the game access token. Programs running as the same user, mods and external logs can access information outside the encrypted vault. Review usernames, paths, server addresses and other sensitive data before sharing a ZIP. Deleting an account removes its saved credentials. Microsoft cloud consent must be revoked separately.
