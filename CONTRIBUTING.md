# 参与 MobileCore SDK 开发

提交修改时请注明 SDK 和目标系统版本、受影响的调用、预期行为及测试结果。请使用专用开发账号或合成数据。问题记录中不要附上令牌、密码、私钥或真实用户数据。

在 Windows 上按 README 安装 UWP 工具链。可在 .NET 10 环境先运行协议测试，再按目标设备构建 ARM 和 x86。

~~~powershell
dotnet test tests/Client.ProtocolTests/SdkOnly/MobileCore.Sdk.Tests.csproj
~~~

保持已有方法签名、程序集名称、服务 URL 和应用标识兼容。更新面向开发者的用法时，同步核对示例、兼容性说明和变更记录。
