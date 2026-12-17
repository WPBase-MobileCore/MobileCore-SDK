# MobileCore SDK 接入指南（Windows Phone / UWP）

面向 Windows 10 Mobile 1511 和更高版本。技术基线为 10.0.10240.0，编译目标为 10.0.15063.0，支持 ARM32、x86 和 C# 7.3。设备验证范围见 [兼容性记录](COMPATIBILITY.md)。
生产服务地址统一由 `MobileCoreServiceEndpoints.ProductionApiBaseUrl`（`https://api.mobilecore.win`）集中管理，不再依赖旧测试 IP 端口或私有测试 CA 证书；开发环境可通过显式配置切换回本机回环服务。

## 1. 引用

- 项目：`src/Clients/MegaApp.Sdk.Uwp/MegaApp.Sdk.Uwp.csproj`
- 目标：`TargetPlatformMinVersion` 保持 10.0.10240.0，不要提高最低系统版本。
- 依赖：`Microsoft.NETCore.UniversalWindowsPlatform 5.4.4`、`Newtonsoft.Json 13.0.3`。

## 2. 初始化

```csharp
var options = new MobileCoreClientOptions
{
    // 默认即为 MobileCoreServiceEndpoints.ProductionApiBaseUrl ("https://api.mobilecore.win")；
    // 本地联调可改为 MobileCoreServiceEndpoints.DevelopmentLoopbackBaseUrl + AllowInsecureTransport = true。
    ApiBaseUrl = MobileCoreServiceEndpoints.ProductionApiBaseUrl,
    ClientId = AppConfig.MobileCoreClientId,           // 开发者平台签发
    RedirectUri = "yourapp://auth/callback",
    DeviceId = "phone",
    ActivityQueueCapacity = 128,
    AllowInsecureTransport = false               // 仅本地调试可 true
};

var mobileCore = new MobileCoreClient(
    options,
    new WindowsMegaApiTransport(),
    new PasswordVaultTokenStore(options.ClientId),
    new WindowsOAuthBrowserLauncher(),
    new PasswordVaultAuthorizationStore(options.ClientId));
```

`WindowsMegaApiTransport` 是默认实现；测试或自定义网络层可实现 `IMegaApiTransport`。

## 3. 登录与授权

```csharp
await mobileCore.LaunchSignInAsync(new[]
{
    "profile.read", "activity.write", "activity.read",
    "presence.write", "content.share", "offline_access"
});

// 在协议激活回调中：
var tokens = await mobileCore.CompleteSignInAsync(callbackUri);
```

- PKCE S256、state、精确 redirect、refresh token 轮换均由 `OAuthClient` 处理。
- Token 存于 `PasswordVault`。
- 退出时调用 `await mobileCore.SignOutAsync()`。离线时仍清除本机凭据和 SDK 活动队列，服务器撤销结果需联网核对。
- 登录页、授权页由系统浏览器承载，SDK 不内嵌 WebView。

## 4. 首次设置和分应用共享

新安装或四段包版本升级后的第一次普通启动，应先展示应用设置，再展示 MobileCore 账号设置。沿用用户已经保存的选项。账号登录、授权和应用设置保存分开处理。完整示例见[首次设置指南](SETUP.md)。

新账号的在线状态、活动共享与历史记录默认开启。用户在系统浏览器确认授权后，应用才可使用获批的权限。首次授权的活动默认仅自己可见。旧账号关闭的选项不会自动打开。应用只修改自己的设置，在账号中心关闭总开关会暂停对应能力，原有分应用选择仍保留。

```csharp
var sharing = await mobileCore.GetAppSharingAsync(ct);
var live = sharing.CanPublishLive("petrichor.playback.started");
var history = sharing.CanPublishHistory("petrichor.playback.started");
// 仅在用户明确操作开关后执行下面的写入。
if (userTurnedOffLive && sharing.Find("petrichor.playback.started") != null)
    sharing = await mobileCore.UpdateAppSharingAsync(sharing,
        "petrichor.playback.started", realtime: false, cancellationToken: ct);
```

应用通过 `GET /api/v2/activity/privacy/app` 读取当前账号、应用和修订号。只在用户修改时通过 `PATCH` 写回，不能代用户扩大可见范围。收到 409 时重新读取，提示用户重新确认。切换账号、断网或获取授权失败时暂停上报。普通应用请使用账号中心管理总开关。

## 5. 在线状态

```csharp
if (!(await mobileCore.GetAppSharingAsync(ct)).CanPublishPresence) return;
await mobileCore.SetPresenceAsync("online", 60, "phone", ct);
await mobileCore.SetPresenceAsync("away", 60, "phone", ct);
await mobileCore.SetPresenceAsync("invisible", 60, "phone", ct);
```

多设备：每个设备使用独立 `device_id`，各自 TTL 与心跳。有效状态为
busy > away > online > invisible；过期设备自动退出聚合。

## 6. 活动生命周期

先完成该活动类型的用户授权，再上报：

```csharp
if (!(await mobileCore.GetAppSharingAsync(ct)).CanPublishLive("petrichor.playback.started")) return;
var contentRef = new MegaContentRef(appId, "petrichor.track", trackId, userId);
var live = await mobileCore.StartActivityAsync(new MegaActivityStartRequest
{
    ActivityTypeId = "petrichor.playback.started",
    ClientActivityId = Guid.NewGuid().ToString("N"),
    ContentRef = contentRef,
    StartedAtUtc = DateTimeOffset.UtcNow,
    Payload = JObject.FromObject(new { title = song.Title, artist = song.Artist }),
    DeviceId = "phone"
}, queueIfOffline: true, ct);

if (live == null) return; // 已进入离线队列
await mobileCore.UpdateActivityAsync(live.ActivityId, new MegaActivityUpdateRequest
{
    State = "paused", OccurredAtUtc = DateTimeOffset.UtcNow, Payload = payload
}, ct);

await mobileCore.HeartbeatActivityAsync(live.ActivityId, new MegaActivityHeartbeatRequest
{
    OccurredAtUtc = DateTimeOffset.UtcNow, Payload = payload
}, ct);

await mobileCore.EndActivityAsync(live.ActivityId, ct);
```

- Pause/Resume 用 `State = "paused"` / `"active"`。
- Heartbeat 只续期，不写历史。
- 客户端异常退出后活动按 TTL 过期。
- 重复的 `client_activity_id` 幂等；乱序时间被拒绝为 `ACTIVITY_OUT_OF_ORDER`。

历史活动（仅用户开启 History 后）：

```csharp
await mobileCore.PublishEventAsync(new MegaActivityEventRequest
{
    ActivityTypeId = "acme.article.finished",
    ClientEventId = Guid.NewGuid().ToString("N"),
    ContentRef = contentRef,
    OccurredAtUtc = DateTimeOffset.UtcNow,
    Payload = new JObject { ["title"] = title },
    DeviceId = "phone"
}, queueIfOffline: true, ct);
```

`queueIfOffline` 把失败写入有界离线队列（默认 128 条），包含幂等 ID。
队列在网络恢复后 `await mobileCore.Queue.FlushAsync(mobileCore, ct)`；权限/隐私失败会丢弃，
不会在关闭共享后继续上报。应用可在启动/恢复时调用 flush。

## 7. 实时活动

```csharp
var realtime = mobileCore.CreateActivityRealtimeClient();
realtime.SnapshotReceived += (_, e) => Render(e.Payload);
realtime.DeltaReceived += (_, e) => ApplyDelta(e.Changes);
realtime.UpToDateReceived += (_, e) => MarkCaughtUp(e.Sequence);
await realtime.StartAsync();
```

- 首次连接或需要校准会收到 `snapshot`：**替换**本地列表。
- 之后是 `delta`：按 `activityId` 合并；`remove` 删除；`seq` 不大于已应用值的变更忽略。
- 断线自动重连并携带 `streamId`/`since`；服务端可重放或发新快照。
- Token/授权撤销时连接以 `ACTIVITY_AUTH_REVOKED` 关闭，SDK 停止重连并触发
  `ErrorReceived`。

## 8. 内容与分享

```csharp
var content = await mobileCore.RegisterContentAsync(new MegaContentRegistration
{
    ContentRef = contentRef,
    CardTypeId = "acme.article",
    Payload = JObject.FromObject(new { title = "开放生态", summary = "…" }),
    FallbackTitle = "开放生态",
    FallbackUrl = "acme://article/1",
    Actions = new List<MegaCardAction>
    {
        new MegaCardAction { ActionId = "open", Label = "打开", Uri = "acme://article/1", RequiresInstalledApp = true }
    },
    Audience = "public"
}, ct);

var share = await mobileCore.CreateShareAsync(new MegaShareCreateRequest
{
    ContentRef = contentRef,
    CardTypeId = "acme.article",
    Channel = "system",
    Audience = "public",
    Actions = new List<MegaCardAction>()
}, ct);
```

- 卡片渲染由宿主完成；SDK 只传递服务端模板/信封。模板缓存键为
  `(app_id, card_type_id, template_version, template_hash)`。
- 系统分享：

```csharp
var package = MegaSystemShare.CreatePackage(envelope);
DataTransferManager.GetForCurrentView().DataRequested += (s, e) =>
    e.Request.Data = package;
```

- 接收方通过 `ShareEnvelope.TryParse` 读取自定义格式，然后用
  `mobileCore.ResolveShareAsync(shareRef, ct)` 获取权威卡片。
- 跳转动作只使用 `DeepLinkValidator` 验证过的 URI；不得自动执行登录、播放或绕过来源应用权限。

## 9. 错误处理

`MegaApiException` 带 `StatusCode` 与稳定 `Code`：

| 场景 | 处理 |
|---|---|
| `AUTH_REQUIRED` / `AUTH_SESSION_REVOKED` | 清除 token，重新登录 |
| `ACTIVITY_SHARING_DISABLED` / `ACTIVITY_HISTORY_DISABLED` | 停止上报、清除队列、提示用户 |
| `ACTIVITY_CONSENT_REQUIRED` | 引导用户重新授权该应用/类型 |
| `ACTIVITY_OUT_OF_ORDER` | 丢弃旧事件，使用当前状态 |
| 429 / 5xx / 网络失败 | 保留队列，指数退避后 flush |
| 4xx 其他 | 丢弃该条离线操作并记录 |

## 10. 账号、同步与更新

- [账号与 OAuth](OAUTH.md) 说明注册、设备管理、令牌轮换及冷启动回跳。
- [配置与应用库同步](SYNC.md) 说明白名单、离线队列、冲突处理和删除。
- [应用更新](UPDATES.md) 说明通道、架构、系统版本和商店网页回退。

## 11. 兼容性与构建

- 使用 VS2017 15.9、C# 7.3 和 UWP 5.4.4。SDK 是 UAP 类库，未使用 .NET Standard 2.0。
- 在源码包根目录运行 `scripts/build-sdk.ps1`，脚本构建 ARM32 和 x86 及使用 .NET Native 的示例 APPX。
- 示例位于 `samples/MegaSdk.Sample`，演示独立登录、显式授权、同步、更新、离线活动和系统分享。开发者需为自己的示例登记公共 Client ID 并配置精确回调。
- 宿主应在 `Properties/Default.rd.xml` 中保留 SDK DTO 的反射元数据，例如 `<Assembly Name="MegaApp.Sdk.Uwp" Dynamic="Required All" />`。示例使用 `*Application*` 保留整个应用的动态访问。
- 参考 [API 说明](API-REFERENCE.zh-CN.md)、[兼容性矩阵](COMPATIBILITY.md) 和 [迁移说明](MIGRATION-MOBILECORE.md)。
