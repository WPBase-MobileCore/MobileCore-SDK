# MobileCore SDK 2.2.0-beta.1 兼容性记录

本页按当前 `2.2.0-beta.1` 源码基线维护。下述构建、包检查和 API 审计是 2026 年 12 月 18 日的历史记录，不是本次治理 PR 重新执行的结果。没有连接以下旧版手机或模拟器。10586 的基础功能运行仍是 1.0.0 生态发布前的验收项。Actions 结果必须按具体 commit 引用，不能从历史“通过”外推当前 runner 或设备已验收。

| 组件 | 10240 | 10586 · 1511 | 14393 · 1607 | 15063 · 1703 | 15254 · Mobile 1709 |
|---|---|---|---|---|---|
| SDK 及 Account、OAuth | 未实测 | 未实测 | 未实测 | 未实测 | 未实测 |
| Activity、Presence、Content、Cards、Share、实时与离线队列 | 未实测 | 未实测 | 未实测 | 未实测 | 未实测 |
| 设置、设备与应用库同步 | 未实测 | 未实测 | 未实测 | 未实测 | 未实测 |
| 更新、商店 URI 和网页回退 | 未实测 | 未实测 | 未实测 | 未实测 | 未实测 |
| 示例应用（源码与 DLL 宿主） | 未实测 | 未实测 | 未实测 | 未实测 | 未实测 |

## 构建和依赖

| 工程 | ARM32 Release | x86 Release | 核对范围 |
|---|---|---|---|
| MegaApp.Sdk.Uwp | 通过（历史） | 通过（历史） | UAP 类库，架构匹配，程序集版本 0.0.0.0，当前源码文件版本 2.2.0.1 |
| MegaSdk.Sample | 通过 | 通过 | .NET Native APPX，主程序与应用 DLL，Windows.Universal 最低 10.0.10240.0 |
| MobileCore.Sdk.Tests | 桌面运行（历史） | 桌面运行（历史） | 链接同一组 C# 7.3 协议源码，使用 .NET 10 测试宿主。测试集合及数量以测试项目实际执行输出为准；历史“129 项”不作为当前测试统计 |

项目采用 VS2017 Build Tools 15.9、32 位 MSBuild、C# 7.3、TargetPlatformVersion 10.0.15063.0 和 TargetPlatformMinVersion 10.0.10240.0。SDK 类库由 UWP 宿主最终 AOT 编译。构建程序核对 `project.assets.json` 的 UAP 10.0.10240 还原目标，Microsoft.NETCore.UniversalWindowsPlatform 5.4.4、Microsoft.Net.Native.Compiler 1.7.1 和 Newtonsoft.Json 13.0.3。实际 JSON 资产来自 `lib/netstandard1.3`。传递包 NETStandard.Library 1.6.1 的包版本不表示采用该版本作为宿主目标框架。未选用 netstandard2.x 的编译或运行 DLL。

示例包依赖 Microsoft.NET.Native.Framework.1.7 和 Microsoft.NET.Native.Runtime.1.7，附带版本 1.7.25531.0，清单最低 10.0.10049.0。VCLibs.140.00 要求至少 14.0.22929.0，附带 14.0.26706.0，最低 10.0.10042.0。部署请使用目标架构的依赖及匹配发布者的签名，示例默认不签名。

ARM32 AOT 输出的 EXE、应用 DLL 和 clrcompression.dll 均为 PE 0x01C4，无 CLR 头，PE 操作系统及子系统字段为 6.2。导入表包含 SharedLibrary.dll、mrt100_app.dll、OleAut32、bcrypt、ntdll，以及 WinRT、COM、线程池、文件和缓冲区 API 集。检查过 CreateFile2、ReadFile、WriteFile、CreateThreadpoolIo、BCrypt、RoInitialize 等静态导入。尚未使用 10240 或 10586 系统映像逐项验证转发和动态装载。

## API 审计和降级

历史 beta.5 检查对 ARM32、x86 两种架构的 AOT 前程序集按 Windows SDK 15063 的 UniversalApiContract 元数据检查类型和成员。每种架构 SDK 索引到 260 项，示例 85 项，已识别引用均未超过 v1。另有四项 .NET 投影成员无法按同名 WinRT 成员解析，分别为 Thickness 的四参数构造函数、GridLength.Auto、HttpClient.Dispose 和 MessageWebSocket.Dispose。示例未解析项为 0。另检查了示例 XAML 与包内清单。这些统计未被本次治理重新执行，也不代表 2.2.0-beta.1 的完整 API 审计。此方法无法覆盖所有资源、动态反射、TLS、证书、系统策略和真实部署行为。

| 领域 | 现有路径 | 待验证的旧机行为 |
|---|---|---|
| 首次配置、升级与共享同步 | 通过 LocalSettings 保存本机版本，使用 Grid、CheckBox、ScrollViewer 和 Button。无法读取账号时允许先完成本地设置 | 窄屏、横屏、系统返回、冷启动回跳、撤销后重新授权和多设备并发 |
| Account、OAuth | 独立系统浏览器、PKCE S256、PasswordVault、协议冷启动、跨进程刷新协调。系统浏览器不可用时返回错误 | TLS 1.2、证书链、拒绝、过期、回收后回跳、设备锁定、撤销及密码重置 |
| Activity、Presence、Content、Cards | 通过平台接口发送。授权关闭时停止上报，离线活动交由有界队列 | 飞行模式、重连、撤销、模板渲染、AOT 序列化 |
| Share、DeepLink、实时 | DataPackage 和系统分享，校验 URI 与信封，WebSocket 使用增量或快照恢复 | 未安装处理器、恶意输入拒绝、前后台切换、网络切换 |
| 配置、设备和库同步 | 默认关闭，仅显式授权字段，LOCAL=user 加密快照。失败保留请求，冲突交由宿主确认 | 两台设备、同账号隔离、跨账号、撤销、断网上传、删除和冲突 |
| 更新 | 检查发布渠道、架构、设备系列及系统上下限。ApiInformation 检测 URI 查询能力，商店不存在或启动失败时打开网页。部署由商店与系统负责 | 已安装和未安装商店两条路径、不支持自动部署时的下载与用户确认 |

## 复现

解压至全新短路径，在 Windows PowerShell 中运行 `.\scripts\build-sdk.ps1 -RunTests`。含预编译库的版本额外使用 `-UsePackagedDll`，直接引用 `lib\ARM` 或 `lib\x86`。没有 .NET 10 SDK 时省略 `-RunTests` 仍可编译 UWP。检查 `artifacts\sdk\build.json`、示例 APPX 及其 Dependencies 目录。桌面测试、构建及哈希校验都不能代替设备验收。
