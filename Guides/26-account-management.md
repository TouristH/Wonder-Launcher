# 账户中心、登录与角色外观

## 使用

在组件库或桌面的“账户管理”卡片上点“管理账户”。窗口左侧可以搜索账户，右侧显示所浏览角色的玩家名、类型、UUID、认证来源与最近验证时间。UUID 可以复制。

- **浏览和切换。** 点卡片查看资料，再点“使用此账户”切换启动身份。桌面组件的下拉框可以直接切换，游戏启动卡会同步显示当前账户。
- **添加。** 点“添加账户”，从微软正版、第三方或离线中选一种。添加成功后会自动使用新账户。
- **刷新与重新登录。** 在线账户可以“刷新资料”或“重新登录”。重新登录需回到原角色。如要使用另一个角色，请另行添加。刷新其他条目时，当前启动身份保留。
- **移除。** 确认后删除本机账户凭据，存档和运行中的游戏保留。微软账户的云端授权可在 [Microsoft 应用权限页](https://account.live.com/consent/Manage)单独撤销。移除第三方账户时，Wonder 会尝试通知对应服务器使令牌失效，失败时显示提示。

账户库在后台读写。系统弹出密钥环或钥匙串窗口时，按系统提示解锁即可。

### 微软正版

1. 在“添加账户”中选择“微软正版”，点“登录 Microsoft 账户”获取本次设备码。Wonder 内置公开应用 ID，登录所需的密码与多因素验证由微软官方网页处理。
2. 核对自动打开的微软登录页和应用名 Wonder Launcher，输入**自己刚从 Wonder 取得的设备码**并授权。可用“复制设备码”或“重新打开登录页”回到流程。设备码请勿转发。
3. 回到 Wonder 等待 Xbox/XSTS、Minecraft 会话、游戏许可与玩家资料检查。通过后会保存账户。若停在某一步，复制诊断查看错误阶段。点“取消登录”或关闭账户窗口可取消等待。[微软登录诊断](28-login-diagnostics-and-default-skins.md#微软登录失败时)
4. 启动正版实例时，Wonder 会重新刷新并验证所选身份。缺少游戏权限或角色、账号受限及服务拒绝等情况，会在对应阶段显示错误。

Wonder 的公开 Client ID 为 `fab70daf-af0d-423d-9468-6b42edce3c81`。自行分发修改版时应在源代码与应用注册中配置自己的应用。应用需支持个人 Microsoft 账户、公共客户端设备授权及所需 Xbox 权限。申请新应用的服务访问权限时，以官方表单为准。[Minecraft Services AppID 申请表](https://aka.ms/mce-reviewappid)

#### 版本记录

维护者确认，Wonder 在 **0.5** 已用真实微软账户完成正版登录，并验证了 Minecraft Services AppID 访问。0.7.2 开发预览的 README 曾误写为尚未完成线上验收，`v0.7.2-preview.3` 标签仍保留了旧文。2026 年 11 月 14 日，两条开发历史中的 README 精简提交分别删去了这句笔误。[0.7.2 Preview 3 原文](https://github.com/WonderLauncher/Wonder-Launcher/blob/v0.7.2-preview.3/README.md) · [提交 9258f8f](https://github.com/WonderLauncher/Wonder-Launcher/commit/9258f8fd69932ef5184f4908fa04b2695ffcd5d2) · [提交 2ec2610](https://github.com/WonderLauncher/Wonder-Launcher/commit/2ec2610966412fb7785e1c8f1065b1cc2256d87f)

### 正版皮肤与披风

正版账户详情提供正面、背面的二维像素预览，支持经典和纤细模型。官方纹理取不到时，界面会标明当前显示的是示意图。

1. 点击“选择皮肤文件…”，选择不超过 1 MiB 的 **64×64 或 64×32 PNG**。此时可以先在本地查看效果。
2. 选择经典（Classic）或纤细（Slim）模型，点“上传到 Minecraft”提交。Wonder 会先验证账户，再上传并重读资料。
3. 想恢复原始皮肤时，点“恢复默认皮肤”并确认。更换披风时，从账户拥有的披风中选一项或选择隐藏，再点“应用披风选择”。
4. 如果提交时连接中断，服务器可能已接受变更。请先点“刷新资料”确认，再决定是否重试。运行中的游戏可能需要重新登录才能显示新外观。

第三方账户在认证网站改肤，离线账户可选择内置默认皮肤。桌面头像以及双层皮肤、高清外观和已选披风的显示方式见[角色外观与头像](30-layered-skins-capes-and-avatars.md)。

### 第三方 Yggdrasil 与认证服务器

**拖动导入。** 把认证网站提供的「拖动导入」入口拖到 Wonder 主窗口或账户管理窗口。Wonder 会打开「认证服务器」并读取公开信息。也可以把 HTTPS 服务主页或 API 链接拖到「认证服务器」页的导入框。[authlib-injector 拖放规范](https://yushijinhun.github.io/authlib-injector/en/launcher-technical-specification.html)

**手动添加。** 在「认证服务器」输入服务主页、API 地址或服务提供的 `authlib-injector:` 链接，点击「读取服务器信息」。API 需用 HTTPS，地址中不能含用户名、密码、查询参数或片段。

核对返回的名称和实际认证 API，例如 `https://skin.example.com/api/yggdrasil/`。若与最初输入的网站不同，请确认它属于目标服务，再点“信任此地址并保存”。返回第三方登录，从已保存的服务器中选取该服务，使用**为该服务创建的账号和密码**。该密码仅用于认证，不写入账户库，携带凭据的请求按确认地址发送。若服务返回多个角色，可选一个完成添加，也可再次添加另一角色。重命名服务器会保留认证地址，删除服务器前需先移除引用它的账户。

**在对应网站换肤后**，回到 Wonder 点“刷新资料”。程序先把该服务的现有 access token 和 client token 交给其 `validate` 接口。会话有效时保留原令牌并读取公开外观，只有服务明确判定令牌无效时才调用 `refresh`。遇到超时、限流或服务错误，可稍后重试。[设置皮肤管理网站](28-login-diagnostics-and-default-skins.md#第三方选择皮肤)

**首次用第三方身份启动时**，Wonder 从 `authlib-injector.yushi.moe` 准备 1.2.8（build 56）JAR，对照固定 SHA-256 并检查大小后写入缓存，以后每次使用都会校验。下载端点只提供适配器，认证凭据交给你选择的服务器。JAR 只在第三方游戏进程中运行，正版身份校验服务器需要另选微软账户。Wonder 可读取已有账户库中的手动路径与哈希字段。[authlib-injector 来源](https://github.com/yushijinhun/authlib-injector) · [第三方声明](../THIRD-PARTY-NOTICES.md)

启动前会刷新会话，核对角色身份一致后，先保存新凭据，再读取可选外观。此后取消会停止启动，已写入的会话继续有效。取消尚未完成的新增登录则保留原账户列表。

**如果提示新凭据已生效但本机保存失败**，请保持 Wonder 打开。检查数据目录写入权限和磁盘空间，再点“刷新资料”或重试启动。Wonder 会先尝试保存内存中的新会话，保存成功后才继续。恢复前退出可能需要重新登录。

### 第三方外观预览

添加第三方账户后，Wonder 根据所选认证服务器返回的角色资料，自动加载对应的头像、皮肤与披风。图片可以托管在公网、局域网或本机，均使用有效 HTTPS 证书。加载外观只请求资料中给出的图片地址，无需再配置来源许可。外观加载失败时，账户仍可使用。[角色外观与纹理请求](30-layered-skins-capes-and-avatars.md#数据和网络边界)

### 离线

输入 3–16 位字母、数字或下划线构成的玩家名。游戏全局页保存的离线用户名可作预填值，初次仍需添加账户。默认离线 UUID 按 Minecraft 的 `OfflinePlayer:<name>` 规则生成，名称区分大小写。

要改名，在详情中点“确认修改名字与 UUID”。**改名会改变离线身份**，原存档和服务器可能把新 UUID 当作另一玩家；目标名称已存在时可切换至已有条目。手动选取不同默认皮肤同样可能改变 UUID，提交前可预览其对游戏版本的影响。[离线默认皮肤](28-login-diagnostics-and-default-skins.md#离线默认皮肤)

离线身份在本机生成，适用于离线游戏，不进行微软认证或游戏所有权核验。Wonder 自身早期加密账户库中的已有第三方 API 地址可补入认证服务器列表，其中 0.7.0 支持读取 0.6.0 的账户库。

## 保护边界

账户库最多保存 256 个账户。内部账户 ID 上限为 128 字符，角色名上限为 16 字符；第三方登录邮箱或用户名与角色名分别校验。各平台账户库均为密文，临时写入文件也采用加密内容。

| 平台 | 账户库与解锁方式 |
| --- | --- |
| Windows | `WonderData/accounts.dat` 通过 DPAPI CurrentUser 绑定当前系统和用户。 |
| Linux | `accounts.linux.dat` 使用 AES-GCM，随机密钥保存在 Secret Service。保存任何账户（包括离线账户）都需要 `secret-tool` 和已解锁的桌面密钥环，如 GNOME Keyring。使用普通桌面用户解锁后，重新读取账户或重试保存。[Linux 发行说明](31-linux-trial.md) |
| macOS | `accounts.macos.dat` 使用 AES-GCM，经系统原生 API 向钥匙串读取随机密钥。数据目录在 `.app` 旁。首次访问或签名变化后可能需要重新授权。[三端发行说明](32-native-cross-platform.md) |

解密失败时保留原库并停止写入，先备份再修复钥匙环、钥匙串或数据文件。复制便携目录可带走布局和实例登记，账户解密仍依赖原系统用户的密钥。换机或换平台后请重新登录。Linux 与 macOS 的系统密钥需单独清理。[移除账户与数据](../PRIVACY.md#数据移除)

凭据单独保存于账户库，工作区、组件状态及 UI 错误详情不存放凭据。正版启动会拒绝认证路由、Java agent 与身份参数覆盖。游戏进程需要游戏 access token，刷新令牌留在账户流程中。Wonder 的输出日志过滤本次游戏令牌的原值及 URL 编码值。分享诊断前请检查外部游戏、模组写入的内容、路径和其他私人信息。请只运行可信的模组和本机程序，游戏进程内存中可能包含当前游戏令牌。

## 架构与协议依据

设备登录和系统加密的协议参见 [Microsoft 设备授权](https://learn.microsoft.com/en-us/entra/identity-platform/v2-oauth2-device-code) 与 [Windows DPAPI](https://learn.microsoft.com/en-us/windows/win32/api/dpapi/nf-dpapi-cryptprotectdata)。第三方服务与游戏适配的接口参见 [Yggdrasil 服务规范](https://yushijinhun.github.io/authlib-injector/en/yggdrasil-server-technical-specification.html) 和 [authlib-injector 启动器规范](https://yushijinhun.github.io/authlib-injector/en/launcher-technical-specification.html)。

Wonder 独立实现账户与认证流程。Minecraft 请求路径的互操作参考为 [PrismLauncher 认证实现](https://github.com/PrismLauncher/PrismLauncher/tree/develop/launcher/minecraft/auth/steps)，账户列表、外观操作和服务器确认的组织参考为 [HMCL 账户界面](https://github.com/HMCL-dev/HMCL/tree/main/HMCL/src/main/java/org/jackhuang/hmcl/ui/account)。
