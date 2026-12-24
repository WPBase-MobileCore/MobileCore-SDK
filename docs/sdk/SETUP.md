# 安装和升级后的两步设置

适用于 MobileCore SDK 2.2.0-beta.1，支持 C# 7.3 和 UWP 10.0.10240.0。SDK 以视图的主题资源绘制背景。宿主可单独覆盖主题时，请给主内容容器设置 `Background="{ThemeResource ApplicationPageBackgroundThemeBrush}"`，防止关闭引导后显示另一主题的窗口底色。验收时同时测试浅色系统配深色应用、深色系统配浅色应用，以及系统高对比度。完整代码见 [MainPage.xaml.cs](../../samples/MegaSdk.Sample/MainPage.xaml.cs) 和 [App.xaml.cs](../../samples/MegaSdk.Sample/App.xaml.cs)。

## 启动与返回

1. 在主页面根布局中放置一个名为 `SetupHost` 的 Grid。将它放在主内容上层。显示引导期间隐藏底层可交互控件，避免键盘或读屏误操作。
2. 正常前台启动后调用 `SetupPage.Show`。预启动、后台任务、分享和深链不要抢占用户的操作。处理深链前可调用 `Dismiss(false)`，下次普通启动仍会显示未完成的引导。
3. SDK 读取当前包的四段版本号，使用本机 LocalSettings 保存已完成或跳过的最高版本。第一次接入没有旧标记，会显示初始页。后续升级显示升级提示。只在设置入口传入 `manual: true`。设备之间不要同步这个标记。
4. 系统返回先调用 `HandleBack()`，返回 true 时将事件标为已处理。第二步返回第一步仍保留应用选择。完成会先保存账号设置，再保存本机偏好。跳过不调用保存回调。用户已在系统浏览器中完成的操作独立有效。
5. 账号回跳应先验证协议、state 和 PKCE。若登录来自引导，调用 `RefreshAccountAsync()` 重新读取账号。进程可能被回收，可临时记录从哪个界面发起和过期时间，冷启动回跳后重建页面。退出、失败或超时后清理标记。不要保存明文令牌。

```csharp
// 在 UI 线程调用。LoadAccountAsync 见下方。
var setup = SetupPage.Show(SetupHost, "应用名称", section =>
{
    var values = Windows.Storage.ApplicationData.Current.LocalSettings.Values;
    var option = section.Option("启动时检查更新", values["check"] as bool? ?? true);
    section.SaveAsync = () =>
    {
        values["check"] = option.IsChecked == true;
        return Task.CompletedTask;
    };
}, LoadAccountAsync);
```

## 读取和保存账号选项

下面的示例仅请求应用已登记的活动类型。完整示例还处理登录、匿名访问和多个活动类型。应用没有申请活动权限时，第二步可展示账号登录、同步选项与账号中心链接。

```csharp
async Task LoadAccountAsync(SetupSection section)
{
    var state = await mobileCore.GetAppSharingAsync(ct);
    var item = state.Find("petrichor.playback.started");
    if (item == null)
    {
        section.Text("未授权此应用共享收听活动。");
        return;
    }
    var live = section.Option("显示正在收听", item.RealtimeEnabled);
    var history = section.Option("记录收听历史", item.HistoryEnabled);
    section.SaveAsync = async () =>
    {
        bool? a = live.IsChecked != item.RealtimeEnabled ? live.IsChecked : null;
        bool? b = history.IsChecked != item.HistoryEnabled ? history.IsChecked : null;
        if (a.HasValue || b.HasValue)
            state = await mobileCore.UpdateAppSharingAsync(state, item.ActivityTypeId,
                a, b, cancellationToken: ct);
    };
}
```

- 服务端按账号和 OAuth 应用保存开关。新账号默认允许活动、历史和在线状态。用户批准授权后，应用只能调整自己已获授权的项目。初次授权的活动和历史默认仅自己可见。可见范围由用户在账号中心决定。
- 前台恢复、切换账号和上传前重新读取。检查 `CanPublishPresence`、`CanPublishLive(type)` 和 `CanPublishHistory(type)`。账号关闭活动时，实时和历史都暂停。活动开关不代表用户同意同步应用库、公开内容或接收付费服务。
- 读取失败时可先完成本机设置，保持暂停上报。收到 409 时请重新读取并提示冲突。不要拿本地缓存覆盖服务端。关闭实时活动或历史会清空 SDK 的待上传活动队列。其他存储由宿主按同样规则处理。
- 用户手动关闭或撤销过的设置应保留。旧版独立开关迁移时如本机已明确关闭，继续暂停发送，待用户确认或成功同步关闭。不得通过跳过设置、登录或升级擅自重开。
