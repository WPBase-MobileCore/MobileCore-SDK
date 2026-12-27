# MobileCore SDK API 参考（v2）

命名空间为 `MegaApp.Sdk.Uwp`。参数 `ct` 是 `CancellationToken`，具体重载见源码。

新项目可使用 `MobileCoreClient`、`MobileCoreClientOptions` 与 `MobileCoreServiceEndpoints`；它们继承或委托现有 `Mega*` 实现。旧类型、程序集名和 DTO 名称保持兼容。详见 `MIGRATION-MOBILECORE.md`。

## MobileCoreServiceEndpoints / MegaServiceEndpoints

| 常量 / 方法 | 说明 |
|---|---|
| `ProductionApiBaseUrl` | 统一正式 API 入口：`https://api.mobilecore.win` |
| `LegacyTestApiBaseUrl` | 旧测试实例地址：`https://103.236.91.136:6680`（自动迁移） |
| `DevelopmentLoopbackBaseUrl` | 本地开发默认地址：`http://127.0.0.1:5312` |
| `IsLegacyEndpoint(address)` | 判断是否为已退役的测试端口地址 |
| `MigrateLegacyApiBaseUrl(address)` | 将旧测试端口地址归一化为 `ProductionApiBaseUrl` |
| `ResolveApiBaseUrl(configured, allowInsecure)` | 解析并校验 SDK 请求基地址 |

## MobileCoreClientOptions / MegaClientOptions

| 属性 | 说明 |
|---|---|
| `ApiBaseUrl` | 默认 `MobileCoreServiceEndpoints.ProductionApiBaseUrl`（`https://api.mobilecore.win`）；仅在显式开发模式下允许回环 HTTP |
| `ClientId` | 开发者平台签发的公开 app_id |
| `RedirectUri` | 已注册的精确回调 |
| `DeviceId` | 设备标识，用于多设备活动/在线状态 |
| `ActivityWebSocketUri` | 可选；默认由 API 基地址派生 `wss://…/api/v2/activity/ws` |
| `AllowInsecureTransport` | 仅供本地开发 |
| `ActivityQueueCapacity` | 离线队列上限，默认 128 |

`GetApiBase()`、`GetActivityWebSocketUri()`、`Validate()` 供宿主预检配置。

## MobileCoreClient / MegaClient

| 方法 | 说明 |
|---|---|
| `LaunchSignInAsync(scopes)` | 启动系统浏览器 OAuth + PKCE |
| `CompleteSignInAsync(callback)` | 校验回调并保存 token |
| `SignOutAsync()` | 撤销 token 与会话 |
| `GetUserInfoAsync()` | 当前授权用户 |
| `SetPresenceAsync(state, ttl, deviceId, ct)` | 在线/离开/忙碌/隐身 |
| `GetOwnPresenceAsync(ct)` | 本人聚合在线状态 |
| `GetPersonPresenceAsync(userId, ct)` | 他人状态；未共享返回 `unshared` |
| `GetAppSharingAsync(ct)` | 当前 OAuth 应用和账号的共享选项、修订号和授权范围 |
| `UpdateAppSharingAsync(snapshot, activityType, realtime, history, presence, ct)` | 只写明确变化的字段。409 表示先重读，不能覆盖另一台设备 |
| `AppSharing.CanPublishPresence` | 账号及应用均允许在线状态 |
| `AppSharing.CanPublishLive(type)` | 账号允许活动且应用允许该类型实时上报 |
| `AppSharing.CanPublishHistory(type)` | 账号允许活动及历史且应用允许该类型历史上报 |
| `GetPrivacyAsync(ct)` | 账号总开关 |
| `UpdatePrivacyAsync(update, ct)` | 仅账号管理身份修改总开关，普通应用使用分应用接口 |
| `DeleteHistoryAsync(appId, typeId, ct)` | 删除历史 |
| `StartActivityAsync(request, queueIfOffline, ct)` | 开始实时活动 |
| `UpdateActivityAsync(id, request, ct)` | 暂停/恢复/结束状态更新 |
| `HeartbeatActivityAsync(id, request, ct)` | 续期，不写历史 |
| `EndActivityAsync(id, ct)` | 结束 |
| `PublishEventAsync(request, queueIfOffline, ct)` | 历史事件 |
| `GetPeopleAsync(limit, ct)` | People 聚合 |
| `GetTimelineAsync(appId, typeId, limit, cursor, ct)` | 全局时间线 |
| `RegisterContentAsync(registration, ct)` | 注册内容/卡业务负载 |
| `CreateShareAsync(request, ct)` | 创建 share_ref |
| `ResolveShareAsync(shareRef, ct)` | 解析权威卡片/深链 |
| `RevokeContentAsync(ref, ct)` | 撤销内容与全部旧分享 |
| `RevokeShareAsync(shareRef, ct)` | 撤销单个分享 |
| `GetCardTypeAsync(appId, cardTypeId, ct)` | 模板分发/缓存 |
| `CreateActivityRealtimeClient()` | 配置好 token 刷新的实时客户端 |
| `SendRawAsync(method, path, body, ct)` | 带自动刷新的一次性 API 调用 |

[首次设置与升级](SETUP.md)介绍 `SetupPage.Show`、`SetupSection`、`RefreshAccountAsync` 和 `HandleBack`。

`Queue` 属性是 `ActivityUploadQueue`；`OAuth` 暴露底层授权客户端。

## DTO

- `MegaContentRef`：`app_id, content_type_id, provider_content_id, owner_user_id?`
- `MegaActivityStartRequest`：活动类型、幂等 `client_activity_id`、内容引用、时间、payload、设备
- `MegaActivityUpdateRequest`：`state=active|paused|ended`、`occurred_at`、payload
- `MegaActivityEventRequest`：类型、幂等 `client_event_id`、内容引用、发生时间
- `MegaActivityResponse` / `MegaActivityEventResponse`
- `MegaPrivacySettings`、`MegaPrivacySettingsUpdate`
- `MegaPresenceResponse`、`MegaPresenceDevice`
- `MegaContentRegistration`、`MegaCardAction`
- `MegaShareCreateRequest`、`MegaShareRecord`
- `MegaShareEnvelope`、`MegaCardEnvelope`、`MegaCardFallback`、`MegaShareDeepLink`
- `MegaCardType`

协议契约位于 `src/Contracts/Schemas`。

`MegaCardType.ActionPolicies` 读取注册表的 `allowed_actions` 对象数组
（`MegaCardActionPolicy`：`action_id/kind/fallback_web/allowed_schemes/allowed_domains`）；
原有 `AllowedActions` 字符串数组属性保留为 `Kind` 投影，旧字符串数组响应和现有调用仍可读取。
`DynamicCardProtocol.TryParseCardEnvelope` 对 canonical 2.1 执行完整结构、字段、动作和时间校验；
未提供注册元数据时只接受 intrinsically safe 的 HTTPS 或固定 `mobilecore://` 路由动作。

## ActivityUploadQueue

| 成员 | 说明 |
|---|---|
| `EnqueueAsync(method, path, body, clientOperationId, ct)` | 入队；超过容量丢弃最旧并触发 `Dropped` |
| `FlushAsync(client, ct)` | 顺序发送；隐私/权限失败丢弃，瞬时失败保留 |
| `ClearAsync(ct)` | 关闭共享时清空 |
| `CountAsync(ct)` | 当前条数 |
| `DroppedCount` / `Dropped` | 丢弃观测 |

默认存储 `InMemoryActivityQueueStore` 可替换为 `ApplicationDataActivityQueueStore`
或自定义 `IActivityQueueStore`。

## ActivityRealtimeClient

| 成员 | 说明 |
|---|---|
| `StartAsync()` / `StopAsync()` | 连接/停止自动重连 |
| `RefreshAsync()` | 请求快照校准 |
| `Feed` | `ActivityFeedState`：`Snapshot()`、`LastSequence`、`StreamId` |
| `SnapshotReceived` | 完整替换 |
| `DeltaReceived` | 增量 upsert/remove + seq |
| `FeedChanged` | 单条变更 |
| `UpToDateReceived` | 重放完成 |
| `ErrorReceived` | 服务端错误/授权撤销 |
| `StateChanged` | 连接状态 |

## StoreCard / StoreRoutes / PortableCard

| 成员 | 说明 |
|---|---|
| `StoreCard.ForApp(slug, title, description, sourceLabel)` | 生成 portable schema 2.0 `store.app` 文本，含原生深链和 HTTPS 回退；不是 v2 协议信封 |
| `StoreCard.ForWish(id, title, description, status, linkedSlug)` | 生成 portable schema 2.0 `store.wish` 文本 |
| `StoreCard.ForAppV21(registration, emitterAppId, slug, title, shortDescription, developerName, categoryName, ...)` | 用 `GetCardTypeAsync` 返回的已注册模板元数据生成 canonical 2.1 `store.app`；`emitterAppId` 必须等于认证主体和注册元数据 app_id |
| `StoreCard.ForWishV21(registration, emitterAppId, id, title, description, statusLabel, requestTypeLabel, categoryName, authorDisplayName, targetPlatforms, ...)` | 用已注册模板元数据生成 canonical 2.1 `store.wish`；目标平台为 1–6 个 `string[]` |
| `PortableCard.TryParse(text, out card)` | 分别解析 portable 2.0 与 canonical 2.1。canonical 必须有 `template_version`、`template_hash`、`issued_at`、`content_ref` 和含 `action_id/label/uri` 的 actions；拒绝未知字段、缺失字段和类型-only action |

| `StoreRoutes` | 生成 `/api/v1/wishes`、`/api/v1/dependencies`、`/api/v1/categories` 及关联应用许愿路径 |
| `ServiceDirectory.Route(path)` | `/api/v1/wishes/`、`/api/v1/dependencies/`、`/api/v1/categories/` 和 Store 管理路径路由到 `MobileService.Store` |
| `CardDraft.CreateAsync(client, wire, ct)` | 为卡片创建分享草稿；`store.app`/`store.wish` 使用 slug/GUID 作为 `provider_content_id` |

`/api/v1/developer/ownership-claims` 与 `/api/v1/developer/apps/{id}/ownership-claims` 路由到 Store，但属于开发者/管理员所有权声明流程；SDK 本轮不增加未核验的 typed 公共方法，调用方应使用已认证的 `SendRawAsync` 并遵循服务端授权与请求契约。

Canonical 构建器要求 `MegaCardType` 来自认证的 `GET /api/v2/cards/{appId}/{cardTypeId}`，并确认所选 `actionId` 存在于模板节点中、模板 `version` 与元数据 `template_version` 相同。第一方模板为 `store.app.default` / `store.wish.default`，版本 `1.0.0`，哈希分别为 `68e4154776d6eb87` / `b8d2a0b9a8271fd0`；动作 ID 为 `open_app` / `open_wish`，标签分别为“在 Store 中打开” / “查看许愿”。模板哈希由服务端按原始存储 JSON 计算；GET 可能重新序列化空白，因此 SDK 只接受 16 位小写哈希并原样写入信封，不能用响应 `JObject` 重算。`PortableCard.TryParse(text, registration, out card)` 可把信封与同一认证元数据的 app/type/version/hash 固定比较；服务端契约测试负责证明元数据哈希匹配存储定义。商店 slug 严格为 `^[a-z0-9]+(?:-[a-z0-9]+)*$`。

卡片深链只能来自固定商店命名空间。打开时先尝试原生 Store 深链，失败后回退到已验证 HTTPS 页面；不要接受任意外部主机、用户信息、查询串或路径穿越。

## ShareEnvelope / MegaSystemShare

- `ShareEnvelope.TryParse(json, out envelope)` 校验 `schema_version=2.0`、
  `share_ref`、来源 app_id、fallback 与深链。
- `MegaSystemShare.CreatePackage(envelope)` 生成 Windows `DataPackage`；
  自定义格式为 `MegaApp.ShareEnvelope`。
- 接收方必须先服务端解析 `share_ref`，不能信任来源 app_id 或 fallback。

## 错误

`MegaApiException`：`StatusCode`、`Code`、`IsAuthorizationFailure`、`IsTransient`。
`OAuthClientException`：`Code`（`not_authenticated`、`invalid_redirect`、
`browser_launch_failed` 等）。

## 账户、偏好与更新

| 方法 | 说明 |
|---|---|
| `client.Account.GetUri(page)` / `OpenAsync(page)` | 构造 HTTPS 地址或检查页面后打开系统浏览器，参阅 [账号与 OAuth](OAUTH.md) |
| `client.Account.TryOpenAsync(page, cancellationToken)` | 返回 Opened、NotPublished、Unavailable 或 BrowserUnavailable，取消时抛出 OperationCanceledException |
| `client.OAuth.LaunchRegistrationAsync(scopes)` | 从注册进入当前应用的授权码流程，保留 PKCE 和回跳校验 |
| `client.CreateSyncClientAsync(deviceName, store, allowedSettings, enableLibrary)` | 读取当前主体后创建同步实例，默认不启用应用库 |
| `SyncClient.ReadAsync(ct)` | 本机设备 ID、游标、云端记录、待发队列及冲突 |
| `QueueAsync(kind,key,value,ct,origin)` / `QueueBatchAsync(changes,ct)` | 本机入队，传入 null 值表示删除 |
| `SynchronizeAsync(ct)` | 合并增量和服务器回执，详见[同步说明](SYNC.md) |
| `ResolveAsync(mutationId,keepLocal,ct)` | 明确保留本机或云端值 |
| `GetDevicesAsync(ct)` / `RevokeDeviceAsync(id,ct)` | 读取设备列表或撤销指定设备 |
| `UpdateCheckService.CurrentAsync(channel,ct,deviceId,apiBaseUrl)` | 查询当前包的适用更新，详见[更新说明](UPDATES.md) |
| `StoreLauncher.OpenAsync(slug,policy)` | 启动原生商店或网页 |
| `UpdateProtocol.CreateRequest(...)` / `Select(...)` | 构造检查请求并按设备条件筛选版本 |

## 兼容性

- UWP 10240、C# 7.3、ARM32/x86，Release 宿主使用 .NET Native AOT。
- 不暴露服务端内部实现、数据库或私钥。
- 第一方应用与第三方应用使用同一公开 SDK/API。
