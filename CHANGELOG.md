# 版本记录

## [Unreleased]

### Added

- 添加 Windows UWP ARM/x86 与桌面协议测试 GitHub Actions，调用组织共享工作流。
- 补齐 AGENTS、SECURITY、CODEOWNERS、Issue/PR 模板及编辑器和忽略规则。
- 新增 `StoreCard`、`StoreRoutes`、portable 2.0 商店卡片、基于服务端注册元数据的 canonical 2.1 构建/严格解析，并把许愿池、依赖组件和分类路径路由到 Store 服务。
- SDK UWP CI 使用发布流程相同的 `self-hosted` / `Windows` / `UWP-2017` runner，保留 VS2017、UAP15063、10240 最低版本及原有依赖断言。
- Canonical 商店卡片要求显式认证 emitter app ID、注册模板版本/哈希和模板声明的动作；许愿目标平台使用受限 `string[]`。新增 developer ownership-claims 路由到 Store，未知 schema 一律拒绝。

### Changed

- 完善 README 的徽章、支持范围、构建测试、发布许可和贡献入口；修正 SDK 文档中的旧版本标记，不新增未实测的设备或测试结论。

## 2.2.0-beta.1

- 新增八类服务的版本化发现、七天本地缓存和稳定网关回退。保持旧 OAuth 客户端标识、程序集版本、命名空间和最低系统要求。Windows Phone 真机待测。

## 2.1.0-beta.5

- 修复应用窗口主题与系统主题不一致时初始设置可能白底白字的问题。背景跟随当前视图的主题资源，按键和正文随系统控件切换。
- 在 Windows 10 桌面 19044 的 NovReader x86 中用浅色系统、深色应用复现，再原位升级验证两步设置和离线完成。未将桌面结果外推至旧版手机。
- 保持 `0.0.0.0` 程序集版本、10240 最低版本和原有 API。

## 2.1.0-beta.4

- 新增两步首次设置。安装或升级后可调整应用偏好和 MobileCore 账号设置，支持跳过、返回及从设置中重开。
- `GetAppSharingAsync` 读取当前应用在本账号下的授权，`UpdateAppSharingAsync` 只提交发生变化的选项。旧修订发生冲突时，重新读取并由用户确认。
- SDK 示例演示浏览器回跳、实时活动权限检查、账号与应用设置联动。启动与后台更新默认使用 Stable，产品仍为 Public Beta。
- 最低系统保持 10.0.10240.0，目标 SDK 15063，ARM32 和 x86。旧版手机运行待验证。

## 2.1.0-beta.3

- 账号入口先匿名检查网页和登录回跳。遇到尚未开放的页面、异常响应和外部跳转时留在原应用。
- 新增 `TryOpenAsync`、资料、登录历史和验证邮箱入口。保留 `OpenAsync` 和原枚举值。
- 旧服务可用 `OAuthClient.LaunchRegistrationAsync` 启动注册并回到本应用的 PKCE 授权流程。
- 文件版本 2.1.0.3，程序集版本保持 0.0.0.0。新增 25 项账号和 OAuth 测试。

## 2.1.0-beta.2

- 更新筛选跳过明确撤回、归档、审核未通过或下载元数据异常的候选，继续检查同一响应内较早的版本。兼容省略可选字段的旧接口。
- 保持上一版的五位系统 Build 和修订号兼容逻辑。应用版本仍须采用严格的四段数字格式。
- 契约标题统一为 MobileCore，保留原有协议标识。新增 27 项更新协议测试。
- 文件版本为 2.1.0.2，程序集版本保持 0.0.0.0。可通过构建参数 `-Candidate` 隔离不同候选的报告和压缩包。

## 2.1.0-beta.1

- 统一 10240 技术基线。编译目标 15063，VS2017、C# 7.3、UWP 5.4.4，ARM32 和 x86。
- 增加 MobileCore 品牌入口，保留原有程序集、命名空间、客户端类型及 OAuth 协议值。
- 增加系统浏览器账号入口、持久化授权回跳示例、令牌轮换协调及离线退出清理。
- 增加可选主题同步、设备撤销、增量分页、离线队列、显式冲突处置和墓碑删除。
- 增加统一更新查询、设备系列优先级、Bundle 内包版本比较及原生商店和网页回退。检查接口不执行安装。
- 修复示例资源和 PhoneIdentity，增加独立测试及对直接 DLL 引用的构建验证。

## 2.0.0-r10-prod.1

保留原版 MegaApp.Sdk.Uwp 消费方式，提供 OAuth、Activity、Presence、Content、Cards、DeepLink、Share 与实时活动。
