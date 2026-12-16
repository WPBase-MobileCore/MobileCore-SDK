# 统一账户和 OAuth

账号中心上线后，应用可通过系统浏览器独立完成注册、登录、账号管理与恢复，无需安装 Social 或 Store。公共 UWP 客户端不持有应用密钥。生产服务使用 HTTPS/WSS，明文仅限显式开启的回环开发环境。

## 账号入口

```csharp
var center = new AccountCenter(new WindowsOAuthBrowserLauncher());
var result = await center.TryOpenAsync(AccountPage.Register, cancellationToken);
if (result == AccountOpenResult.NotPublished)
{
    // 仅对已登记本应用 OAuth 客户端的 MobileCore 服务启用。让用户选择是否继续。
    status.Text = "当前服务尚未开放独立注册，可从登录页注册。";
}
```

| AccountPage | 地址路径 |
|---|---|
| Overview | /account |
| Login | /account/login |
| Register | /account/register |
| Recovery | /account/recovery |
| Security | /account/security |
| Devices | /account/devices |
| Apps | /account/apps |
| Privacy | /account/privacy |
| Profile | /account/profile |
| History | /account/history |
| Verify | /account/verify |

账号页面只接收页面地址，不附加令牌。应用登录需另行调用 OAuth 流程。`GetUri` 仅构造地址，无法确认服务是否开放。建议使用 `TryOpenAsync`。原 `OpenAsync` 仅在返回 `Opened` 时为 true。

探测为匿名 HTTPS GET，不发送账号 Cookie 或令牌，禁止自动重定向。受保护的入口只接受同源登录页及完全匹配的 returnUrl，并再次确认登录页可用。公开页须返回 HTML 和 `X-MobileCore-Account: 1`。自托管服务需保留该响应头。404 和 410 返回 `NotPublished`，超时、错误响应或意外跳转返回 `Unavailable`，系统无法打开浏览器时返回 `BrowserUnavailable`。取消令牌可终止探测。浏览器启动不代表用户完成操作。

已有应用登录授权但尚未部署独立账号中心时，经用户点击注册，可调用 `await client.OAuth.LaunchRegistrationAsync(scopes)`。该方法要求同一 HTTPS 站点的 `/api/v2/oauth/authorize`，将原授权请求作为站内返回路径传给旧注册页，延续原回调、state 和 PKCE 存储。不要把用户重定向到没有返回路径的旧注册页。第三方应用不应收集账户密码，也不能用普通资料授权管理其他设备会话。

## 授权码与 PKCE

1. 登记应用自己的 Client ID、精确回调和最少必要的 scope。在 Package.appxmanifest 注册对应 `windows.protocol` 并声明 internetClient。
2. 实例化客户端时传入 `PasswordVaultTokenStore` 和 `PasswordVaultAuthorizationStore`。后者保存短期 state、verifier、回调地址和时间，浏览器打开期间应用被系统回收仍可找回。
3. 调用 `LaunchSignInAsync(scopes)` 后，系统浏览器打开 `/api/v2/oauth/authorize`，使用 PKCE S256。
4. 在 `OnActivated` 中先创建或恢复应用客户端与页面，核对 `OAuthPkce.IsMatchingRedirect`，再调用 `CompleteSignInAsync(uri)`。有效授权请求保留 10 分钟。拒绝不匹配的回调、过期请求与重复参数。
5. `GetUserInfoAsync()` 调用 `/api/v2/oauth/userinfo`，可读取 Subject、AppId、ConsentId、Scope、Username、DisplayName、AvatarUrl。字段可见性取决于用户授权和服务端。

## 轮换、撤销与故障恢复

访问令牌到期前 60 秒尝试刷新。收到 401 后至多重试一次。共享 Windows 令牌存储通过应用本地文件锁协调前台和进程外后台任务，自定义令牌存储可实现 `IOAuthTokenStoreLock`。每个客户端还使用内存互斥。并发请求必须按旧访问令牌判断是否已经完成轮换。

无效授权或永久撤销会清理失效凭据，超时和网络异常保留凭据供重试。退出使用 `SignOutAsync`，调用 `/api/v2/oauth/revoke`，离线时也会尝试清理本地凭据和活动队列。远程撤销失败需告知用户并引导其到账号中心核实。账号切换时停止旧同步和实时连接。不要写入授权 URI、验证码、token、PKCE verifier 或 state 到日志。
