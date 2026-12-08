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

        private async void SignInClick(object sender, RoutedEventArgs e)
        {
            try
            {
                var request = await App.Mega.LaunchSignInAsync(new[]
                {
                    "profile.read", "activity.write", "activity.read",
                    "presence.write", "content.share", "offline_access"
                });
                Status.Text = "已打开系统浏览器，完成授权后回到应用。state=" + request.State;
            }
            catch (Exception exception)
            {
                Status.Text = "登录启动失败：" + exception.Message;
            }
        }

        private async void PrivacyClick(object sender, RoutedEventArgs e)
        {
            try
            {
                var privacy = await App.Mega.UpdatePrivacyAsync(new MegaPrivacySettingsUpdate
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
                var activity = await App.Mega.StartActivityAsync(new MegaActivityStartRequest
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
        }

        private async void FlushQueueClick(object sender, RoutedEventArgs e)
        {
            try
            {
                await App.Mega.Queue.FlushAsync(App.Mega, _cts.Token);
                Status.Text = "队列剩余：" + await App.Mega.Queue.CountAsync(_cts.Token);
            }
            catch (Exception exception)
            {
                Status.Text = "刷新失败：" + exception.Message;
            }
        }

        private async void ShareClick(object sender, RoutedEventArgs e)
        {
            try
            {
                var contentRef = new MegaContentRef(App.AppId, "sample.article", "article-1");
                await App.Mega.RegisterContentAsync(new MegaContentRegistration
                {
                    ContentRef = contentRef,
                    CardTypeId = "sample.article",
                    Payload = new JObject
                    {
                        ["title"] = "示例文章",
                        ["summary"] = "来自 Mega SDK 第三方示例"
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

                var share = await App.Mega.CreateShareAsync(new MegaShareCreateRequest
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
                manager.DataRequested += (s, args) =>
                {
                    args.Request.Data = MegaSystemShare.CreatePackage(envelope);
                };
                DataTransferManager.ShowShareUI();
                Status.Text = "已打开系统分享，share_ref 已隐藏。";
            }
            catch (MegaApiException exception)
            {
                Status.Text = "分享失败：" + exception.Code;
            }
        }
    }
}
