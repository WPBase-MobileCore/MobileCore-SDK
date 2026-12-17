using System;
using MegaApp.Sdk.Uwp;
using Windows.ApplicationModel.Activation;
using Windows.UI.Xaml;
using Windows.UI.Xaml.Controls;

namespace MegaSdk.Sample
{
    public sealed partial class App : Application
    {
        public App() { InitializeComponent(); }

        public static MobileCoreClient MobileCore { get; private set; }
        public static string AppId => AppSettings.MobileCoreClientId;
        public static string UserId { get; private set; }

        protected override async void OnLaunched(LaunchActivatedEventArgs e)
        {
            if (Windows.Foundation.Metadata.ApiInformation.IsPropertyPresent(
                "Windows.ApplicationModel.Activation.LaunchActivatedEventArgs", "PrelaunchActivated") && e.PrelaunchActivated) return;
            var page = EnsurePage();
            page.ShowSetup();
            try
            {
                UserId = (await MobileCore.GetUserInfoAsync()).Subject;
                page.ShowStatus("已恢复登录。");
            }
            catch (OAuthClientException error) when (error.Code == "not_authenticated") { }
            catch (Exception) { page.ShowStatus("暂时无法恢复登录，请联网后重试。"); }
        }

        private MainPage EnsurePage()
        {
            if (MobileCore == null)
            {
                var options = new MobileCoreClientOptions
                {
                    ApiBaseUrl = MobileCoreServiceEndpoints.ProductionApiBaseUrl,
                    ClientId = AppId,
                    RedirectUri = AppSettings.RedirectUri,
                    DeviceId = "sample-device"
                };
                MobileCore = new MobileCoreClient(options, new WindowsMegaApiTransport(),
                    new PasswordVaultTokenStore(AppId), new WindowsOAuthBrowserLauncher(),
                    new PasswordVaultAuthorizationStore(AppId));
            }

            var root = Window.Current.Content as Frame;
            if (root == null) Window.Current.Content = root = new Frame();
            if (root.Content == null) root.Navigate(typeof(MainPage));
            Window.Current.Activate();
            return (MainPage)root.Content;
        }

        protected override async void OnActivated(IActivatedEventArgs args)
        {
            if (!(args is ProtocolActivatedEventArgs protocol))
            {
                base.OnActivated(args);
                return;
            }
            // The OS may have terminated the foreground process while the browser was open.
            var page = EnsurePage();
            if (!OAuthPkce.IsMatchingRedirect(protocol.Uri, AppSettings.RedirectUri))
            {
                page.DismissForLink();
                page.ShowStatus(protocol.Uri.Host == "article" && protocol.Uri.AbsolutePath == "/1"
                    ? "已通过深链打开示例文章。" : "不支持此深链。");
                return;
            }
            try
            {
                await MobileCore.CompleteSignInAsync(protocol.Uri);
                UserId = (await MobileCore.GetUserInfoAsync()).Subject;
                page.ShowStatus("登录成功。");
                await page.AfterSignInAsync();
            }
            catch (Exception) { page.ShowStatus("授权未完成，请重新登录。"); }
        }

        internal static async System.Threading.Tasks.Task SignOutAsync()
        {
            try { await MobileCore.SignOutAsync(); }
            finally { UserId = null; }
        }
    }

    internal static class AppSettings
    {
        // Register an application-specific public client and callback. No client secret belongs in UWP.
        public const string MobileCoreClientId = "app-your-client-id";
        public const string RedirectUri = "megasdk-sample://auth/callback";
    }
}
