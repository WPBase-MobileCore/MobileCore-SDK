# MobileCore SDK 2.2.0-beta.1

[![SDK CI](https://github.com/WPBase-MobileCore/MobileCore-SDK/actions/workflows/ci.yml/badge.svg)](https://github.com/WPBase-MobileCore/MobileCore-SDK/actions/workflows/ci.yml)
[![Latest release](https://img.shields.io/github/v/release/WPBase-MobileCore/MobileCore-SDK?include_prereleases)](https://github.com/WPBase-MobileCore/MobileCore-SDK/releases/latest)
[![License: MITNC-1.0](https://img.shields.io/badge/License-MITNC--1.0-red.svg)](LICENSE)
[![Platform: Windows UWP](https://img.shields.io/badge/platform-Windows%2010%20UWP-0078D6.svg)](docs/sdk/COMPATIBILITY.md)

MobileCore SDK 为 Windows 10 UWP 应用提供可选的客户端封装，覆盖 OAuth/PKCE、Account、Activity、Presence、Content/Cards、Share、实时活动、同步、更新与服务发现。新项目使用 `MobileCoreClient`；旧项目继续使用 `MegaClient` 和原有程序集身份。

[公开 HTTP 参考与 Windows Phone 8.x 指南](https://github.com/WPBase-MobileCore/MobileCore-Docs-Public)

## 支持范围与当前状态

- **Public Beta**：当前版本为 `2.2.0-beta.1`，不是正式稳定版。
- **最低系统**：Windows 10 version 1511，`10.0.10240.0`；编译目标 UAP SDK `10.0.15063.0`。
- **架构**：ARM32 与 x86。csproj 中的 x64 配置不属于已发布或已验收范围。
- **工具链**：Visual Studio 2017 15.9、C# 7.3、UWP 5.4.4、.NET Native 1.7。
- **兼容身份**：程序集仍为 `MegaApp.Sdk.Uwp.dll`，程序集版本固定 `0.0.0.0`，命名空间和既有 OAuth/存储键保持不变。
- **设备验证**：旧版手机矩阵仍未实测；桌面构建与协议测试不能代替手机验收。详见[兼容性记录](docs/sdk/COMPATIBILITY.md)。

## 安装或升级后的设置

第一次正常启动时通过 `SetupPage.Show` 打开两步配置。先设置本机应用偏好，再读取当前账号在此应用下的共享设置。登录后重新读取，在设置页可手动重开。请参考[接入示例](docs/sdk/SETUP.md)。

源码接入可引用 `src/Clients/MegaApp.Sdk.Uwp/MegaApp.Sdk.Uwp.csproj`。二进制接入使用 Release ZIP 中 `lib/ARM` 或 `lib/x86/MegaApp.Sdk.Uwp.dll`。**目前不发布 NuGet 包**，不要把 NuGet 当作受支持的安装渠道。

## 从源码构建

在 Windows 开发机安装 Visual Studio 2017 15.9 或对应 Build Tools，含 UWP C#、Windows 10 SDK 15063、.NET Native 1.7 工具及 ARM、x86 组件。解压到较短路径，在根目录运行下面的 PowerShell 命令。首次还原需要可用的 NuGet 源。

```powershell
.\scripts\build-sdk.ps1
```

默认构建 ARM 和 x86 的 SDK 与示例。可用 `-Platforms ARM`、`-Platforms x86` 分别构建；若自动定位工具失败，传入 `-MsBuildPath` 指定 VS2017 的 x86 MSBuild。`-SkipSample` 只构建 SDK；`-UsePackagedDll` 让示例验证预编译 DLL 接入。

输出包括 `src/Clients/MegaApp.Sdk.Uwp/bin/<平台>/Release/MegaApp.Sdk.Uwp.dll`、`samples/MegaSdk.Sample/AppPackages` 中的未签名示例包，以及 `artifacts/sdk/build.json`。脚本核对 UWP 依赖图、程序集身份、APPX 最低版本、架构和 native PE。

## 测试与持续集成

桌面协议测试需要 .NET 10 SDK，独立于 UWP 构建和手机运行环境：

```powershell
dotnet test tests/Client.ProtocolTests/SdkOnly/MobileCore.Sdk.Tests.csproj
.\scripts\build-sdk.ps1 -RunTests
.\scripts\package-sdk.ps1
```

测试项目直接链接同一批 C# 7.3 协议源码，不等同于旧 DLL 的二进制兼容测试。`-UsePackagedDll` 另外验证发布 DLL 能参与示例构建。测试数量以实际执行输出为准，不在文档中承诺未经 CI 核验的统计。

[SDK CI](https://github.com/WPBase-MobileCore/MobileCore-SDK/actions/workflows/ci.yml) 在 push、PR 和手工触发时调用组织共享的 Windows UWP 与 .NET 工作流。UWP 任务使用真实 `scripts/build-sdk.ps1` 参数构建 ARM/x86 未签名示例包；桌面任务运行实际协议测试项目。具体 runner 结果以 Actions 中的 commit 为准；hosted runner 缺少旧工具链或 self-hosted runner 不可用时，应修复基础设施，不得修改业务代码或放宽兼容性断言来伪造通过。

打包器生成限定路径的独立交付树；`SHA256SUMS` 列出解压后每个交付文件的哈希。源码包不含服务端、私钥、机器配置或用户令牌。

## 发布、文档与许可

- [发布与下载](https://github.com/WPBase-MobileCore/MobileCore-SDK/releases)：最新 Release 为 `v2.2.0-beta.1` 预发布，包含完整 ZIP、源码 ZIP 及 `.sha256`。
- **许可边界**：当前 `main` 中项目版权持有人有权重新授权的原创源码采用 [MIT + NO CLAUDE License（MITNC-1.0）](LICENSE)，属于源码可见许可证；此前已按 MIT 等许可发布的版本仍适用当时的授权，第三方组件沿用[原有许可证](THIRD-PARTY-NOTICES.md)。**旧 Release 资产适用其发布时随附的许可**；例如 `v2.2.0-beta.1` 早于 MIT 变更，其 ZIP 内 LICENSE 并非 MIT。不要将当前 MIT 套用于旧二进制资产。
- 历史治理变更不创建 Release、不覆盖旧标签或资产；本次仅更新当前分支的许可证。签名、SBOM、provenance 和自动发布仍是维护者事项。
- [接入指南](docs/sdk/README.zh-CN.md) · [API 参考](docs/sdk/API-REFERENCE.zh-CN.md) · [协议契约](src/Contracts/Schemas/README.md)
- [账户与 OAuth](docs/sdk/OAUTH.md) · [同步和冲突](docs/sdk/SYNC.md) · [更新和商店链接](docs/sdk/UPDATES.md)
- [旧项目迁移](docs/sdk/MIGRATION-MOBILECORE.md) · [版本记录](CHANGELOG.md)

## 贡献与安全

请先阅读[贡献说明](CONTRIBUTING.md)和 [Agent 指南](AGENTS.md)，使用专用分支和聚焦提交，并在 PR 中记录实际验证及未执行项。漏洞请按 [SECURITY.md](SECURITY.md) 私下报告；公开 Issue 和 PR 不得包含令牌、私钥或真实用户数据。
