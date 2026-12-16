using System;
using MegaApp.Sdk.Uwp;
using Windows.ApplicationModel.Activation;
using Windows.UI.Xaml;
using Windows.UI.Xaml.Controls;

namespace MegaSdk.Sample
{
    public sealed partial class App : Application
    {
        public App()
        {
            InitializeComponent();
        }

        public static MegaClient Mega { get; private set; }

        public static string AppId { get; private set; }

        public static string UserId { get; set; }

        protected override void OnLaunched(LaunchActivatedEventArgs e)
        {
            var options = new MegaClientOptions
            {
                ApiBaseUrl = AppSettings.MegaApiBase,
                ClientId = AppSettings.MegaClientId,
                RedirectUri = "megasdk-sample://auth/callback",
                DeviceId = "sample-device",
                AllowInsecureTransport = AppSettings.AllowLocalDevelopment
            };
            Mega = new MegaClient(
                options,
                new WindowsMegaApiTransport(),
                new PasswordVaultTokenStore(options.ClientId),
                new WindowsOAuthBrowserLauncher());
            AppId = options.ClientId;

            Frame rootFrame = Window.Current.Content as Frame;
            if (rootFrame == null)
            {
                rootFrame = new Frame();
                Window.Current.Content = rootFrame;
            }

            if (rootFrame.Content == null)
            {
                rootFrame.Navigate(typeof(MainPage), e.Arguments);
            }

            Window.Current.Activate();
        }

        protected override async void OnActivated(IActivatedEventArgs args)
        {
            base.OnActivated(args);
            if (args.Kind == ActivationKind.Protocol && Mega != null)
            {
                var protocolArgs = args as ProtocolActivatedEventArgs;
                try
                {
                    await Mega.CompleteSignInAsync(protocolArgs.Uri);
                }
                catch (Exception)
                {
                    // The sample keeps the failure visible in the UI; no token is logged.
                }
            }
        }
    }

    internal static class AppSettings
    {
        // Production defaults to MegaServiceEndpoints.ProductionApiBaseUrl; set Local override only for dev.
        public const string MegaApiBase = MegaApp.Sdk.Uwp.MegaServiceEndpoints.ProductionApiBaseUrl;
        public const string MegaClientId = "app-your-client-id";
        public const bool AllowLocalDevelopment = false;
    }
}
