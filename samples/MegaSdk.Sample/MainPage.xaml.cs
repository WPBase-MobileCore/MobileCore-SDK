using System;
using System.Collections.Generic;
using System.Threading;
using MegaApp.Sdk.Uwp;
using Newtonsoft.Json.Linq;
using Windows.ApplicationModel.DataTransfer;
using Windows.UI.Xaml;
using Windows.UI.Xaml.Controls;

namespace MegaSdk.Sample
{
    public sealed partial class MainPage : Page
    {
        private readonly CancellationTokenSource _cts = new CancellationTokenSource();

        public MainPage()
        {
            InitializeComponent();
        }

        internal void ShowStatus(string message) => Status.Text = message;

        private async void AccountClick(object sender, RoutedEventArgs e)
        {
            try
            {
                var page = (AccountPage)Enum.Parse(typeof(AccountPage), (string)((Button)sender).Tag);
                var result = await App.MobileCore.Account.TryOpenAsync(page);
                ShowStatus(result == AccountOpenResult.Opened ? "请在系统浏览器中完成操作。" :
                    result == AccountOpenResult.NotPublished ? "当前服务尚未开放这个账号页面。" :
                    result == AccountOpenResult.BrowserUnavailable ? "无法打开系统浏览器。" : "无法连接账号中心，请稍后重试。");
            }
            catch (Exception) { ShowStatus("账号中心暂不可用。"); }
        }

        private async void SignOutClick(object sender, RoutedEventArgs e)
        {
            try { await App.SignOutAsync(); ShowStatus("已退出登录。"); }
            catch (Exception) { ShowStatus("无法确认远程授权已撤销，请在账号中心检查。"); }
        }

        private string _slug;
        private async void CheckClick(object sender, RoutedEventArgs e)
        {
            UpdateButton.Visibility = Visibility.Collapsed;
            try
            {
                var result = await UpdateCheckService.CurrentAsync(_cts.Token);
                _slug = result?.Slug;
                UpdateButton.Visibility = result == null ? Visibility.Collapsed : Visibility.Visible;
                ShowStatus(result == null ? "没有适合此设备的新版。" : "发现新版 " + result.Version);
            }
            catch (Exception) { ShowStatus("更新检查失败，请稍后重试。"); }
        }

        private async void UpdateClick(object sender, RoutedEventArgs e)
        {
            if (!await StoreLauncher.OpenAsync(_slug)) ShowStatus("无法打开商店或浏览器。");
        }

        private async void SyncClick(object sender, RoutedEventArgs e)
        {
            try
            {
                var sync = await App.MobileCore.CreateSyncClientAsync("SDK 示例", new WindowsSyncStateStore(), new[] { "theme" });
                await sync.QueueAsync("setting", "theme", "Light", _cts.Token);
                var snapshot = await sync.SynchronizeAsync(_cts.Token);
                if (snapshot.Conflicts.Count != 0)
                {
                    var dialog = new ContentDialog
                    {
                        Title = "主题偏好发生冲突", Content = "其他设备已修改此偏好。请选择要保留的版本。",
                        PrimaryButtonText = "保留本机", SecondaryButtonText = "使用云端"
                    };
                    var choice = await dialog.ShowAsync();
                    if (choice == ContentDialogResult.None) { ShowStatus("下次可继续解决冲突。"); return; }
                    await sync.ResolveAsync(snapshot.Conflicts[0].MutationId, choice == ContentDialogResult.Primary, _cts.Token);
                    snapshot = await sync.SynchronizeAsync(_cts.Token);
                }
                ShowStatus(snapshot.Conflicts.Count == 0 ? "已同步示例主题。" : "主题仍有冲突。");
            }
            catch (Exception) { ShowStatus("同步未完成，请检查登录状态和网络。"); }
        }

        private async void SignInClick(object sender, RoutedEventArgs e)
        {
            try
            {
                if (App.AppId == "app-your-client-id")
                {
                    ShowStatus("请先在 AppSettings 中填写为示例登记的 Client ID。");
                    return;
                }
                await App.MobileCore.LaunchSignInAsync(new[]
                {
                    "profile.read", "activity.write", "activity.read",
                    "presence.write", "content.share", "offline_access"
                });
                Status.Text = "已打开系统浏览器，请确认授权。";
            }
            catch (Exception)
            {
                Status.Text = "无法发起授权，请检查应用注册和系统浏览器。";
            }
        }

        private async void PrivacyClick(object sender, RoutedEventArgs e)
        {
            try
            {
                var privacy = await App.MobileCore.UpdatePrivacyAsync(new MegaPrivacySettingsUpdate
                {
                    PresenceSharingEnabled = true,
                    ActivitySharingEnabled = true,
                    HistorySharingEnabled = false
                }, _cts.Token);
                Status.Text = "共享已开启：在线=" + privacy.PresenceSharingEnabled +
                    "，活动=" + privacy.ActivitySharingEnabled;
            }
            catch (MegaApiException exception)
            {
                Status.Text = "开启失败：" + exception.Code;
            }
            catch (Exception) { ShowStatus("操作未完成，请检查网络、登录和授权状态。"); }
        }

        private async void StartActivityClick(object sender, RoutedEventArgs e)
        {
            try
            {
                var contentRef = new MegaContentRef(
                    App.AppId,
                    "sample.article",
                    "article-1",
                    string.IsNullOrEmpty(App.UserId) ? (Guid?)null : Guid.Parse(App.UserId));
                var activity = await App.MobileCore.StartActivityAsync(new MegaActivityStartRequest
                {
                    ActivityTypeId = "sample.article.reading",
                    ClientActivityId = Guid.NewGuid().ToString("N"),
                    ContentRef = contentRef,
                    StartedAtUtc = DateTimeOffset.UtcNow,
                    Payload = new JObject { ["title"] = "示例文章" },
                    DeviceId = "sample-device"
                }, queueIfOffline: true, _cts.Token);

                Status.Text = activity == null
                    ? "当前离线，活动已进入离线队列。"
                    : "活动已开始：" + activity.ActivityId;
            }
            catch (MegaApiException exception)
            {
                Status.Text = "活动失败：" + exception.Code;
            }
            catch (Exception) { ShowStatus("操作未完成，请检查网络、登录和授权状态。"); }
        }

        private async void FlushQueueClick(object sender, RoutedEventArgs e)
        {
            try
            {
                await App.MobileCore.Queue.FlushAsync(App.MobileCore, _cts.Token);
                Status.Text = "队列剩余：" + await App.MobileCore.Queue.CountAsync(_cts.Token);
            }
            catch (Exception)
            {
                Status.Text = "本次未能刷新队列，请重试。";
            }
        }

        private ShareEnvelope _share;

        private void ShareRequested(DataTransferManager sender, DataRequestedEventArgs args)
        {
            sender.DataRequested -= ShareRequested;
            if (_share != null) args.Request.Data = MegaSystemShare.CreatePackage(_share);
            _share = null;
        }

        private async void ShareClick(object sender, RoutedEventArgs e)
        {
            try
            {
                var contentRef = new MegaContentRef(App.AppId, "sample.article", "article-1");
                await App.MobileCore.RegisterContentAsync(new MegaContentRegistration
                {
                    ContentRef = contentRef,
                    CardTypeId = "sample.article",
                    Payload = new JObject
                    {
                        ["title"] = "示例文章",
                        ["summary"] = "来自 MobileCore SDK 第三方示例"
                    },
                    FallbackTitle = "示例文章",
                    FallbackUrl = "megasdk-sample://article/1",
                    Actions = new List<MegaCardAction>
                    {
                        new MegaCardAction
                        {
                            ActionId = "open",
                            Label = "打开",
                            Uri = "megasdk-sample://article/1",
                            RequiresInstalledApp = true
                        }
                    },
                    Audience = "public"
                }, _cts.Token);

                var share = await App.MobileCore.CreateShareAsync(new MegaShareCreateRequest
                {
                    ContentRef = contentRef,
                    CardTypeId = "sample.article",
                    Channel = "system",
                    Audience = "public",
                    Actions = new List<MegaCardAction>()
                }, _cts.Token);

                var envelope = ShareEnvelope.TryParse(
                    new JObject
                    {
                        ["schema_version"] = "2.0",
                        ["share_ref"] = share.ShareRef,
                        ["source_app_id"] = share.AppId,
                        ["fallback_title"] = "示例文章",
                        ["fallback_url"] = "megasdk-sample://article/1"
                    }.ToString(), out var parsed) ? parsed : null;
                if (envelope == null)
                {
                    Status.Text = "分享信封校验失败。";
                    return;
                }

                var manager = DataTransferManager.GetForCurrentView();
                _share = envelope;
                manager.DataRequested -= ShareRequested;
                manager.DataRequested += ShareRequested;
                DataTransferManager.ShowShareUI();
                Status.Text = "已打开系统分享，share_ref 已隐藏。";
            }
            catch (MegaApiException exception)
            {
                Status.Text = "分享失败：" + exception.Code;
            }
            catch (Exception) { ShowStatus("操作未完成，请检查网络、登录和授权状态。"); }
        }
    }
}
