using System;
using System.Threading.Tasks;

namespace MegaApp.Sdk.Uwp
{
    public enum AccountPage { Overview, Login, Register, Recovery, Security, Devices, Apps, Privacy }

    /// <summary>Opens sensitive account operations in the system browser without passing a token.</summary>
    public sealed class AccountCenter
    {
        private readonly IOAuthBrowserLauncher _browser;
        private readonly string _origin;
        public AccountCenter(IOAuthBrowserLauncher browser, string apiBaseUrl = null)
        {
            _browser = browser ?? throw new ArgumentNullException(nameof(browser));
            _origin = MobileCoreServiceEndpoints.ResolveApiBaseUrl(apiBaseUrl);
        }

        public Uri GetUri(AccountPage page)
        {
            var suffix = "";
            switch (page)
            {
                case AccountPage.Overview: break;
                case AccountPage.Login: suffix = "/login"; break;
                case AccountPage.Register: suffix = "/register"; break;
                case AccountPage.Recovery: suffix = "/recovery"; break;
                case AccountPage.Security: suffix = "/security"; break;
                case AccountPage.Devices: suffix = "/devices"; break;
                case AccountPage.Apps: suffix = "/apps"; break;
                case AccountPage.Privacy: suffix = "/privacy"; break;
                default: throw new ArgumentOutOfRangeException(nameof(page));
            }
            return new Uri(_origin + "/account" + suffix);
        }

        public Task<bool> OpenAsync(AccountPage page) => _browser.LaunchAsync(GetUri(page));
    }
}
