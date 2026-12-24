# 参与 MobileCore SDK 开发

提交修改时请注明 SDK 和目标系统版本、受影响的调用、预期行为及测试结果。请使用专用开发账号或合成数据。问题记录中不要附上令牌、密码、私钥或真实用户数据。

在 Windows 上按 README 安装 UWP 工具链。可在 .NET 10 环境先运行协议测试，再按目标设备构建 ARM 和 x86。

~~~powershell
dotnet test tests/Client.ProtocolTests/SdkOnly/MobileCore.Sdk.Tests.csproj
~~~

保持已有方法签名、程序集名称、服务 URL 和应用标识兼容。更新面向开发者的用法时，同步核对示例、兼容性说明和变更记录。

## 提交与审阅

先检查现有 Issue、PR 和 Actions，使用专用分支，按 `docs:`、`ci:`、`test:` 等前缀提交聚焦的修改。PR 中说明问题、方案、兼容性、实际执行的命令及结果；需要 Windows、手机或生产凭据但未执行的检查必须明确标注。不要加入密钥、证书、本机配置、构建产物或真实用户数据。

桌面测试只覆盖测试项目实际链接的源码，不能替代设备验收。不要把未纳入测试项目的测试文件擅自纳入业务改动；先记录原因并与维护者确认。有关安全的报告请按 [SECURITY.md](SECURITY.md) 私下提交。
