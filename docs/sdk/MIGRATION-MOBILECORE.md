# 旧版 UWP 项目迁移到 MobileCore SDK

本文适用于 `2.2.0-beta.1`。
适用平台：Windows 10 Mobile 1511 及更高版本，最低技术基线 10240，C# 7.3，ARM32 和 x86。

升级时按[首次设置指南](SETUP.md)接入应用与账号两步设置。旧应用明确关闭的选项应保留。旧服务器未实现分应用接口时，暂停相关上报，保留应用本机功能。

## 1. 兼容承诺

- 程序集仍为 `MegaApp.Sdk.Uwp.dll`，命名空间仍为 `MegaApp.Sdk.Uwp`。
- 现有 `MegaClient`、`MegaClientOptions`、`MegaServiceEndpoints` 及全部 `Mega*` DTO、接口、异常和枚举保持可用。
- OAuth Client ID、Redirect URI、Scope、Subject、令牌存储键、PasswordVault 资源名和离线队列文件名不变。
- 不引入第二套实现；新入口继承同一 `MegaClient` 实现。

## 2. 新项目推荐入口

```csharp
var options = new MobileCoreClientOptions
{
    ApiBaseUrl = MobileCoreServiceEndpoints.ProductionApiBaseUrl,
    ClientId = "your-existing-client-id",
    RedirectUri = "yourapp://auth/callback",
    DeviceId = "phone"
};

var client = new MobileCoreClient(
    options,
    new WindowsMegaApiTransport(),
    new PasswordVaultTokenStore(options.ClientId),
    new WindowsOAuthBrowserLauncher(),
    new PasswordVaultAuthorizationStore(options.ClientId));
```

`WindowsMegaApiTransport`、`IMegaApiTransport`、`PasswordVaultTokenStore` 等既有类型名保持不变，以免破坏现有项目。

## 3. 现有项目迁移

现有项目可以继续使用：

```csharp
var options = new MegaClientOptions();
var client = new MegaClient(...);
```

只需把面向用户的文案改为 `MobileCore SDK`、`MobileCore 账户`、`MobileCore Activity`。无需重新注册 OAuth 应用，无需修改 Redirect URI，无需清除本地令牌。

## 4. 协议与数据兼容

以下值必须继续使用原值：

- `mega-social`
- `megasocial://auth/callback`
- `app-7e9847e9ec7080a7`
- `mobilecore-web`
- `MegaApp.ShareEnvelope`
- JWT Issuer `MegaApp.Server`
- JWT Audience `MegaApp.Clients`

这些是协议标识，不是用户可见品牌。不要因更名而修改数据库、Client ID、Redirect URI 或本地键。

## 5. 打包与发布

- 当前发布包为 `MobileCore.Sdk.Uwp-2.2.0-beta.1.zip`；旧发布包保留其发布时的名称和许可。
- 包内 DLL 仍为 `MegaApp.Sdk.Uwp.dll`。
- 旧发布包和旧标签不覆盖、不删除。
- SDK 源码及类库不包含应用签名私钥。宿主应用按原有发布者身份签名。

## 6. 验证清单

1. 现有项目不改代码仍可编译。
2. 新项目可使用 `MobileCoreClient` / `MobileCoreClientOptions`。
3. 旧令牌可恢复，Refresh Token 可刷新。
4. Activity、Content、Share 和离线队列行为不变。
5. 将 `TargetPlatformMinVersion` 和应用清单设为 `10.0.10240.0`，保留可用的 `TargetPlatformVersion`。核对 ARM32 与 x86 的 .NET Native Release 输出及依赖。
