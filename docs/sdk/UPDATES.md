# 应用更新和商店深链

```csharp
var update = await UpdateCheckService.CurrentAsync(UpdateChannel.Stable, ct);
if (update != null)
{
    // 向用户展示版本和说明，确认后再打开。
    await StoreLauncher.OpenAsync(update.Slug);
}
```

`CurrentAsync(ct)` 默认 Stable。Beta 同时接受正式版和测试版。接口读取当前 UWP 包的 Identity、Publisher、架构、版本，以及实际系统版本。可传入非空随机设备 ID 参与分批更新。缺少 ID 时仅适用全量发布。

`POST /api/v1/updates/check` 的顶层字段为 systemVersion、channel、可选 deviceId、可选 deviceFamily 和 installedPackages。数组元素含 identityName、version、architecture、systemVersion 和 publisher。协议解析器检查每个候选项，校验包名、发布者、当前版本、目标版本、通道、架构、系统上下限、应用 slug 与包 ID。按四段数字选择适用的最高版本。没有结果不代表设备能安装其他版本。服务端负责审核、撤回和灰度范围。

从 2.1.0-beta.2 起，出现的 `format` 只接受 Appx、AppxBundle，外包 `signatureStatus` 只接受 Present、Verified，`sha256` 必须为 64 位十六进制文本，`size` 为正的 64 位整数。Present 表示含签名文件，仍须校验签名和信任链。显式撤回、归档或审核状态非 Approved 的候选会被跳过。旧服务器省略字段时仍可检查版本。空列表表示没有更新，客户端不会自行遍历历史接口绕过分批发布。重复的 JSON 属性名会使整次响应无效。

系统版本可使用 `10240`、`10586.318`、`10.0.15254` 或完整的 `10.0.15254.603`。请求、最低版本结果统一输出四段版本。此规则适用于系统版本、设备系列最低版本及包支持的系统上下限。已安装和候选应用包的版本仍须严格采用四段十进制格式。

设备系列可取 `Windows.Mobile`、`Windows.Desktop` 或 `Windows.Universal`。SDK 的系统包装从 `AnalyticsInfo.VersionInfo.DeviceFamily` 获取该值。直接调用协议方法时可在 `CreateRequest` 的 deviceId 后或 `Select` 的 channel 后添加 deviceFamily。原有重载仍保留。未传入系列，或历史包缺少非空 `package.targetDeviceFamilies` 数组时，按 `minSystemVersion` 判断。否则优先使用同系列声明的 `minVersion`，无专用声明时再查 `Windows.Universal`。不相符或最低要求过高时检查旧版候选。`maxVersionTested` 只表示测试范围，实际最高限值为 `maxSystemVersion`。Bundle 采用内包的 `version` 与 `latestVersion`，不以外层 `bundleVersion` 比较更新。

`StoreLauncher.OpenAsync` 先查询系统可用的 URI 处理器并尝试 `mobilecore://store/update/{slug}`，失败则回退到 `https://store.wpbase.org/Apps/{slug}#versions`。传入 `UpdatePresentationPolicy.Web` 可直接使用浏览器。URI 不含登录凭据。

`StoreCard.ForApp` / `StoreCard.ForWish` 生成 portable schema 2.0 分享文本；`ForAppV21` / `ForWishV21` 则用认证的 `GetCardTypeAsync` 元数据生成 canonical schema 2.1 信封。2.1 必须包含模板版本/哈希、签发时间和带 `action_id/label/uri` 的 actions，不得使用 `{type:"open"}` 或额外的 `fallback` 对象。`emitterAppId` 必须与认证应用及注册元数据一致。哈希由服务端按原始存储 JSON 计算，SDK 不根据可能重排空白的 GET 响应重算；信封哈希必须与该元数据一致。`PortableCard.TryParse` 严格拒绝未知 schema、不完整的 2.1，并分别校验两种格式的固定商店域名、slug/GUID、内容引用和深链。客户端优先使用原生 `mobilecore://store/...` 深链，Store 未安装或无法处理时回退到对应的 `https://store.wpbase.org/...` 页面。卡片不得指向任意主机或携带登录凭据。

SDK 只检查并引导查看，不执行后台安装。包校验、可用空间、证书和依赖由商店与系统部署层处理。Social 的 Beta 通道仅在部署明确缺少统一接口时尝试旧版 `/updates/social.json`，成功的空响应或服务器故障不会触发旧版推送。
