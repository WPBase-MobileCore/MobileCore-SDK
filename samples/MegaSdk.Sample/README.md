# MobileCore SDK 示例应用

该应用的 UWP 最低版本为 10.0.10240.0，编译目标为 15063。ARM 指 ARM32。使用 VS2017、C# 7.3 和 .NET Native 1.7，项目通过相对路径引用 SDK，支持用发布包内的 DLL 交叉检查。

## 构建

1. 解压到可写入的短路径，例如 `C:\Dev\MobileCore`。
2. 在根目录运行 `powershell -NoProfile -File scripts\build-sdk.ps1`。可传入 `-MsBuildPath` 指定 VS2017 的 32 位 MSBuild。SDK 和示例构建不依赖现代 .NET。
3. 若源码包同时包含 `lib`，加 `-UsePackagedDll` 可使示例直接引用相应架构的 SDK DLL。
4. 示例的 APPX 默认未签名。调试部署时使用开发者自己的证书并匹配发布者。不得复用其他应用的证书、包名、PhoneProductId 或 OAuth Client ID。

## 运行演示

浏览账号中心、创建账户、找回密码和公开更新检查不要求安装 Social 或 Store。示例包名没有对应公开商店条目时，检查更新会提示无适用新版。

登录演示需要独立注册的公共客户端。主题同步演示还须在服务端为该客户端的 `SyncSettingKeys` 登记 `theme`。登记 `megasdk-sample://auth/callback` 及 `profile.read activity.write activity.read presence.write content.share offline_access`，将分配的公共 Client ID 填入 `App.xaml.cs` 的 `AppSettings.MobileCoreClientId`。生产应用应同时替换 manifest 协议名及回调，并只申请所需权限。应用无需收集用户密码或保管客户端密钥。

首次启动或升级后，先选择本机外观，再登录并查看此应用的共享选项。可以跳过，之后从设置重新打开。参见[首次设置与升级](../../docs/sdk/SETUP.md)。

运行后可演示 PKCE 授权与冷启动回跳、分应用共享、活动离线队列、系统分享、主题偏好同步和更新检查。活动、卡片、内容类型还须由开发者登记。未解决的同步冲突会保留，需用户选择。退出登录清除本机 SDK 会话及活动队列。
