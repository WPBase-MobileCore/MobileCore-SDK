# 统一账户和 OAuth

应用可以在未安装 Social 和 Store 时独立完成注册、登录、账号管理与恢复。系统浏览器负责输入密码和敏感操作。公共 UWP 客户端不持有应用密钥。生产服务使用 HTTPS/WSS，明文仅限显式开启的回环开发环境。

## 账号入口

```csharp
var center = new AccountCenter(new WindowsOAuthBrowserLauncher());
bool opened = await center.OpenAsync(AccountPage.Register);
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

账号页面只接收页面地址，不附加令牌。应用登录需另行调用 OAuth 流程。

## 授权码与 PKCE

1. 登记应用自己的 Client ID、精确回调和最少必要的 scope。在 Package.appxmanifest 注册对应 `windows.protocol` 并声明 internetClient。
2. 实例化客户端时传入 `PasswordVaultTokenStore` 和 `PasswordVaultAuthorizationStore`。后者保存短期 state、verifier、回调地址和时间，浏览器打开期间应用被系统回收仍可找回。
3. 调用 `LaunchSignInAsync(scopes)` 后，系统浏览器打开 `/api/v2/oauth/authorize`，使用 PKCE S256。
4. 在 `OnActivated` 中先创建或恢复应用客户端与页面，核对 `OAuthPkce.IsMatchingRedirect`，再调用 `CompleteSignInAsync(uri)`。有效授权请求保留 10 分钟。拒绝不匹配的回调、过期请求与重复参数。
5. `GetUserInfoAsync()` 调用 `/api/v2/oauth/userinfo`，可读取 Subject、AppId、ConsentId、Scope、Username、DisplayName、AvatarUrl。字段可见性取决于用户授权和服务端。

## 轮换、撤销与故障恢复

访问令牌到期前 60 秒尝试刷新。收到 401 后至多重试一次。共享 Windows 令牌存储通过应用本地文件锁协调前台和进程外后台任务，自定义令牌存储可实现 `IOAuthTokenStoreLock`。每个客户端还使用内存互斥。并发请求必须按旧访问令牌判断是否已经完成轮换。

无效授权或永久撤销会清理失效凭据，超时和网络异常保留凭据供重试。退出使用 `SignOutAsync`，调用 `/api/v2/oauth/revoke`，离线时也会尝试清理本地凭据和活动队列。远程撤销失败需告知用户并引导其到账号中心核实。账号切换时停止旧同步和实时连接。不要写入授权 URI、验证码、token、PKCE verifier 或 state 到日志。
