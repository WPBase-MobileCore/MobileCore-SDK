# 第三方依赖

| 构建组件 | 版本与用途 | 授权和交付范围 |
|---|---|---|
| Microsoft.NETCore.UniversalWindowsPlatform | 5.4.4，UAP 编译、.NET Native 1.7 | NuGet 还原。运行库和工具链按微软对应版本条款使用和分发 |
| Newtonsoft.Json | 13.0.3，JSON 序列化 | MIT。许可证副本见源码包中的 `docs/sdk/Newtonsoft.Json-LICENSE.md` |
| Microsoft.NET.Test.Sdk | 18.12.0，桌面协议测试 | 仅测试项目引用 |
| xunit 与 xunit.runner.visualstudio | 2.9.3 与 3.1.5 | 仅测试时还原和使用 |
| Windows 10 SDK 与 Visual Studio 2017 | 平台元数据、编译和打包 | 由开发者本机提供，受对应 Microsoft 软件许可条款约束 |

此源码交付不捆绑 NuGet 缓存、测试运行库或 Visual Studio 工具。使用者可查看还原后各包的 `.nuspec`、许可证文件和项目 `obj/project.assets.json` 中的实际传递依赖。
