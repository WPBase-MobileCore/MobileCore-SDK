# R2 服务发现

稳定入口为 `https://api.mobilecore.win/.well-known/mobilecore/v1`。当前八项服务均经同一网关访问。应用无需保存物理服务器地址。

```csharp
var services = ServiceDirectory.Current;
var social = services.Origin(MobileService.Social);
var account = services.Origin(MobileService.Identity);
await ServiceDirectory.RefreshAsync(cancellationToken);
```

在联网功能首次使用时刷新。当前进程继续使用同一份配置，避免在 OAuth、WebSocket 或下载途中切换源。刷新成功后，下次启动从本机 LocalSettings 读取。网络故障时缓存最多使用七天，过期、损坏或时间异常时使用稳定入口。未改变 OAuth 客户端标识、协议回调、用户令牌存储和 MegaApp.Sdk.Uwp 程序集名。

## v1 格式

按以下顺序返回纯文本，更新任一地址时递增 revision。旧协议保留现有网关路由。

```text
MobileCore/1
revision=1
Identity=https://api.mobilecore.win
OAuth=https://api.mobilecore.win
Social=https://api.mobilecore.win
Store=https://api.mobilecore.win
Activity=https://api.mobilecore.win
Storage=https://api.mobilecore.win
Sync=https://api.mobilecore.win
Updates=https://api.mobilecore.win
```

只允许稳定入口或各服务独立的 HTTPS 源，例如 Social 可使用 `https://social.mobilecore.win`。拒绝重定向、附加路径、端口和其他主机。请求不发送 Cookie，限制 2048 字节和 5 秒。显式测试地址由调用方控制。切换下载源前须验证所有历史客户端仍可从稳定域名直接获取包、依赖、元数据和 Range 响应。

桌面协议测试和 ARM、x86 编译不覆盖 Windows Phone 真机。
