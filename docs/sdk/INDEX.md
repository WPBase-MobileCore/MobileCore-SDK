# MobileCore SDK 2.2.0-beta.1

MobileCore SDK 为 Windows 10 UWP 应用提供可选的客户端封装。SDK 自本提交起采用 MIT 许可证，第三方组件沿用原有许可证。旧 Release 的归档和校验和按发布时的记录保留。

[公开 HTTP 参考与 Windows Phone 8.x 指南](https://github.com/WPBase-MobileCore/MobileCore-Docs-Public)

Windows 10 UWP 原生开发包，最低版本为 10.0.10240.0，面向 Windows 10 Mobile 1511 和更高版本。支持 ARM32 与 x86 编译。旧版手机尚未实机验收，请先查阅[兼容性记录](../../docs/sdk/COMPATIBILITY.md)。

[R2 服务发现与安全回退](../../docs/sdk/DISCOVERY.md)

## 安装或升级后的设置

第一次正常启动时通过 `SetupPage.Show` 打开两步配置。先设置本机应用偏好，再读取当前账号在此应用下的共享设置。登录后重新读取，在设置页可手动重开。请参考[接入示例](../../docs/sdk/SETUP.md)。

## 从源码构建

在 Windows 开发机安装 Visual Studio 2017 15.9 或对应 Build Tools，含 UWP C#、Windows 10 SDK 15063、.NET Native 1.7 工具及 ARM、x86 组件。解压到较短路径，在根目录运行下面的 PowerShell 命令。首次还原需要可用的 NuGet 源。

```powershell
.\scripts\build-sdk.ps1
```

输出为 `src/Clients/MegaApp.Sdk.Uwp/bin/<平台>/Release/MegaApp.Sdk.Uwp.dll` 和 `samples/MegaSdk.Sample/AppPackages` 中的未签名示例包。若自动定位工具失败，传入 `-MsBuildPath` 指定 VS2017 的 x86 MSBuild。含预编译 DLL 的包可加 `-UsePackagedDll` 验证直接引用。示例的 Client ID 是占位符，编译不要求网络账号。

桌面协议测试可选，需要 .NET 10 SDK。它独立于 UWP 构建和手机运行环境。

```powershell
dotnet test tests/Client.ProtocolTests/SdkOnly/MobileCore.Sdk.Tests.csproj
.\scripts\package-sdk.ps1
```

`SHA256SUMS` 列出解压后每个交付文件的哈希。打包器采用限定路径生成独立源码树，也能从该树再次打包。源码包不含服务端、私钥、机器配置或用户令牌。

## 开发资料

- [接入指南](../../docs/sdk/README.zh-CN.md)和[示例说明](../../samples/MegaSdk.Sample/README.md)
- [API 参考](../../docs/sdk/API-REFERENCE.zh-CN.md)和[协议契约](../../src/Contracts/Schemas/README.md)
- [账户与 OAuth](../../docs/sdk/OAUTH.md)、[同步和冲突](../../docs/sdk/SYNC.md)、[更新和商店链接](../../docs/sdk/UPDATES.md)
- [旧项目迁移](../../docs/sdk/MIGRATION-MOBILECORE.md)与[版本记录](CHANGELOG.md)
- [授权说明](LICENSE)与[第三方依赖](THIRD-PARTY-NOTICES.md)
