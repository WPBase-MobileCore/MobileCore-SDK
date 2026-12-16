# 显式配置和应用库同步

## 首次连接

```csharp
var sync = await client.CreateSyncClientAsync(
    "阅读器", new WindowsSyncStateStore(), new[] { "theme" });
var state = await sync.SynchronizeAsync(ct);
await sync.QueueAsync("setting", "theme", "Dark", ct);
state = await sync.SynchronizeAsync(ct);
```

第一步需要在线获得账号主体。已有实例可在离线时向本机队列写入。宿主如需从离线冷启动恢复，应使用先前已验证的账号与应用分区构造 `SyncClient`，仅在联网且核对当前主体后发送。切换账号需重建对象。未选择加入时不要创建连接或读取应用设置。同步的字段必须由宿主逐项指定，禁止设备扫描、令牌、密码、私信、草稿、密钥、诊断或第三方应用数据。

默认无白名单，传入明确键名才启用偏好同步。SDK 限定小写字母、数字、点、下划线和连字符，最长 64 个字符。值为短字符串，最多 128 个字符。示例使用 `theme` 及 `System`、`Light`、`Dark`。应用和服务端各自有白名单。服务端默认仅允许 Store、Social 的 `theme`。示例与第三方应用需要先登记各自的 OAuth Client ID 和 `SyncSettingKeys`，服务端显式授权后才能提交。`notifications.enabled` 接受 `true` 或 `false`，`reading.font-size` 接受 8 至 96 的整数。SDK 与服务端都会校验这些内置偏好值。变化后的白名单会在下一次读取对应分区时丢弃被移除字段的本地缓存和待发变更。要删除云端偏好，先将值为 null 的变更同步并核对墓碑，再停止同步。

## 请求与回执

`POST /api/v1/sync` 需要有效 Bearer，提交 `deviceId`、`deviceName`、`cursor` 和 `changes`。随机设备 ID 与快照一起保存在本机，设备名称不超过 64 个字符。Windows 实现用 LOCAL=user 加密，通过临时文件替换提交。每个账号和应用使用独立分区。

每批至多 50 项。每项含 mutationId、kind、key、baseVersion、value 和可选 origin。首次 baseVersion 为 0。返回的 cursor、hasMore、items、accepted 与 conflicts 必须一致，缺失回执不会丢弃队列。按游标增量读取，仅保留同一记录的较高版本。失败后再次调用 `SynchronizeAsync`，原 mutationId 与载荷保留供幂等重试。宿主负责在恢复网络时重新触发和控制退避。

冲突会暂停该键的自动提交并出现在 `state.Conflicts`。向用户展示 Local 与 Current，再调用 `ResolveAsync(conflict.MutationId, keepLocal, ct)`。保留本机时生成新的 mutationId，以最新云端版本为基线。再次同步，以确认是否出现新冲突。

只有商店令牌可用 `enableLibrary: true`。favorite 的值为 `true`，download、installed、update 的值为四段版本号。后面三类按设备区分，favorite 和 setting 跨设备共享。installed 可选来源包括 store、manual、preinstalled、sideload 和 unknown。删除使用 value=null。

设备列表通过 `GET /api/v1/sync/devices` 获取，撤销通过 `DELETE /api/v1/sync/devices/{deviceId}`。收到 403 时停止提交并检查授权，不自动生成新 ID 来绕过撤销。
