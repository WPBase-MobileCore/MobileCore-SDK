using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using MegaApp.Sdk.Uwp;
using Newtonsoft.Json.Linq;
using Xunit;

namespace MegaApp.Client.Core.Tests
{
    public sealed class DiscoveryTests
    {
        private const string Map = @"MobileCore/1
revision=1
Identity=https://api.mobilecore.win
OAuth=https://api.mobilecore.win
Social=https://api.mobilecore.win
Store=https://api.mobilecore.win
Activity=https://api.mobilecore.win
Storage=https://api.mobilecore.win
Sync=https://api.mobilecore.win
Updates=https://api.mobilecore.win";
        [Fact]
        public void PinOriginsAndRetainExplicitDevelopmentOverrides()
        {
            var map = ServiceDirectory.Parse(Map.Replace("OAuth=https://api.", "OAuth=https://oauth."));
            Assert.Equal(1, map.Revision);
            Assert.Equal("https://oauth.mobilecore.win", map.Origin(MobileService.OAuth));
            Assert.Equal(ServiceDirectory.Bootstrap, map.Origin(MobileService.Store));
            Assert.Equal("http://localhost", map.Origin(MobileService.Sync, "http://localhost"));
            Assert.Equal(MobileService.Identity, ServiceDirectory.Route("/api/v2/activity/privacy/app"));
            Assert.Equal(MobileService.Activity, ServiceDirectory.Route("/api/v2/activities/live"));
            Assert.Equal(MobileService.Sync, ServiceDirectory.Route("/api/v1/sync?after=2"));
        }
        [Fact]
        public void RejectPartialInvalidOrExpiredMaps()
        {
            foreach (var bad in new[] { "http://api.mobilecore.win", "https://api.mobilecore.win:444",
                "https://api.mobilecore.win.evil", "https://api.mobilecore.win@evil", "https://api.mobilecore.win/foo" })
                Assert.Null(ServiceDirectory.Parse(Map.Replace(ServiceDirectory.Bootstrap, bad)));
            Assert.Null(ServiceDirectory.Parse(Map.Replace("OAuth=", "Store=")));
            Assert.Null(ServiceDirectory.Parse(Map.Replace("/1", "/2")));
            Assert.Null(ServiceDirectory.Parse(Map.Substring(0, 100)));
            var cache = "5\n" + Map;
            Assert.Equal(1, ServiceDirectory.Restore(cache, 6).Revision);
            Assert.Same(ServiceDirectory.Default, ServiceDirectory.Restore(cache, 4));
            Assert.Same(ServiceDirectory.Default, ServiceDirectory.Restore(cache, 5 + TimeSpan.FromDays(7).Ticks));
        }
    }
    public sealed class MobileCoreClientTests
    {
        private sealed class MemoryTokens : IOAuthTokenStore
        {
            public OAuthTokenSet Tokens = new OAuthTokenSet("initial", "Bearer", 600, "rotate", "profile.read", "consent");
            public Task<OAuthTokenSet> LoadAsync() => Task.FromResult(Tokens);
            public Task SaveAsync(OAuthTokenSet tokens) { Tokens = tokens; return Task.CompletedTask; }
            public Task ClearAsync() { Tokens = null; return Task.CompletedTask; }
        }

        private sealed class Browser : IOAuthBrowserLauncher
        {
            public bool Succeeds = true;
            public Uri Launched;
            public Task<bool> LaunchAsync(Uri authorizationUri) { Launched = authorizationUri; return Task.FromResult(Succeeds); }
        }

        private sealed class Portal : HttpMessageHandler
        {
            public readonly List<Uri> Visits = new List<Uri>();
            public int Status = 302;
            public int PublicStatus = 200;
            public bool Marker = true;
            public string Redirect = "/account/login?returnUrl=%2Faccount%2Fsecurity";
            public bool Credentials;
            protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
            {
                Visits.Add(request.RequestUri);
                Credentials |= request.Headers.Authorization != null || request.Headers.Contains("Cookie") ||
                    request.RequestUri.Query.Length != 0 || request.Method != HttpMethod.Get || request.Content != null;
                var signIn = request.RequestUri.AbsolutePath != "/account/security";
                var message = new HttpResponseMessage((HttpStatusCode)(signIn ? PublicStatus : Status))
                {
                    Content = new StringContent("", System.Text.Encoding.UTF8, "text/html"), RequestMessage = request
                };
                if (Marker) message.Headers.Add("X-MobileCore-Account", "1");
                if (!signIn && Status == 302) message.Headers.Location = new Uri(Redirect, UriKind.RelativeOrAbsolute);
                return Task.FromResult(message);
            }
        }

        [Theory]
        [InlineData(404, 200, true, AccountOpenResult.NotPublished)]
        [InlineData(410, 200, true, AccountOpenResult.NotPublished)]
        [InlineData(503, 200, true, AccountOpenResult.Unavailable)]
        [InlineData(200, 200, true, AccountOpenResult.Unavailable)]
        [InlineData(302, 404, true, AccountOpenResult.NotPublished)]
        [InlineData(302, 200, false, AccountOpenResult.Unavailable)]
        [InlineData(302, 302, true, AccountOpenResult.Unavailable)]
        [InlineData(302, 200, true, AccountOpenResult.Opened)]
        public async Task PortalChecksPageAndLoginWithoutSendingCredentials(int status, int form, bool marker, AccountOpenResult expected)
        {
            var portal = new Portal { Status = status, PublicStatus = form, Marker = marker };
            var browser = new Browser();
            using (var client = new HttpClient(portal))
            {
                var account = new AccountCenter(browser, "https://api.example.org", client);
                Assert.Equal(expected, await account.TryOpenAsync(AccountPage.Security));
                Assert.Equal(status == 302 ? 2 : 1, portal.Visits.Count);
                Assert.All(portal.Visits, uri => Assert.Equal("api.example.org", uri.Host));
                Assert.False(portal.Credentials);
                Assert.Equal(expected == AccountOpenResult.Opened ? account.GetUri(AccountPage.Security) : null, browser.Launched);
            }
        }

        [Theory]
        [InlineData("//evil.example.org/account/login?returnUrl=%2Faccount%2Fsecurity")]
        [InlineData("https://api.example.org:444/account/login?returnUrl=%2Faccount%2Fsecurity")]
        [InlineData("http://api.example.org/account/login?returnUrl=%2Faccount%2Fsecurity")]
        [InlineData("/account/login?returnUrl=%2Faccount%2Fsecurity&returnUrl=%2Fother")]
        [InlineData("/account/login?returnUrl=%2Faccount%2Fapps")]
        [InlineData("/account/login?returnUrl=%2F%2Fevil.example.org")]
        public async Task PortalDoesNotFollowForeignOrChangedRedirects(string next)
        {
            var portal = new Portal { Redirect = next };
            var browser = new Browser();
            using (var client = new HttpClient(portal))
            {
                Assert.False(await new AccountCenter(browser, "https://api.example.org", client).OpenAsync(AccountPage.Security));
                Assert.Single(portal.Visits);
                Assert.Null(browser.Launched);
            }
        }

        [Theory]
        [InlineData(AccountPage.Login)]
        [InlineData(AccountPage.Recovery)]
        [InlineData(AccountPage.Register)]
        public async Task PublicFormsCheckAvailabilityAndHonorCancellation(AccountPage page)
        {
            var portal = new Portal();
            var browser = new Browser { Succeeds = false };
            using (var client = new HttpClient(portal))
            {
                var account = new AccountCenter(browser, null, client);
                await Assert.ThrowsAnyAsync<OperationCanceledException>(() => account.TryOpenAsync(page, new CancellationToken(true)));
                Assert.Empty(portal.Visits);
                Assert.Equal(AccountOpenResult.BrowserUnavailable, await account.TryOpenAsync(page));
                Assert.Equal(account.GetUri(page), browser.Launched);
                Assert.Single(portal.Visits);
                portal.PublicStatus = 404;
                Assert.Equal(AccountOpenResult.NotPublished, await account.TryOpenAsync(page));
            }
        }

        private sealed class Transport : IMegaApiTransport
        {
            public int RefreshCount;
            public string Reject;
            public Func<string, string, MegaApiResponse> Sharing;
            public bool Offline;
            public readonly List<string> Requests = new List<string>();
            public async Task<MegaApiResponse> SendAsync(string method, string url, string token, string json, CancellationToken ct)
            {
                Requests.Add(url);
                if (Sharing != null && url.EndsWith("/api/v2/activity/privacy/app", StringComparison.Ordinal))
                    return Sharing(method, json);
                if (Offline) throw new System.Net.Http.HttpRequestException("offline");
                if (url.EndsWith("/token", StringComparison.Ordinal))
                {
                    RefreshCount++;
                    await Task.Delay(10, ct);
                    if (Reject != null) return new MegaApiResponse(400, new JObject { ["code"] = Reject }.ToString());
                    return new MegaApiResponse(200, "{\"access_token\":\"rotated\",\"expires_in\":600,\"token_type\":\"Bearer\",\"refresh_token\":\"next\"}");
                }
                if (token == "initial") return new MegaApiResponse(401, "{}");
                return new MegaApiResponse(200, "{\"sub\":\"user\",\"display_name\":\"测试\",\"avatar_url\":\"https://example.org/image\"}");
            }
        }

        private static MobileCoreClient Create(MemoryTokens tokens, Transport transport, int capacity = 128) =>
            new MobileCoreClient(new MobileCoreClientOptions
            {
                ClientId = "sample", RedirectUri = "sample://auth/callback", ActivityQueueCapacity = capacity
            }, transport, tokens, new Browser());

        [Theory]
        [InlineData(null, SetupReason.FirstRun)]
        [InlineData("bad", SetupReason.FirstRun)]
        [InlineData("1.0.0.9", SetupReason.Upgrade)]
        [InlineData("1.0.0.10", SetupReason.None)]
        [InlineData("1.0.0.11", SetupReason.None)]
        public void SetupIsLocalVersionedAndCanReopen(string previous, SetupReason outcome)
        {
            var current = "1.0.0.10";
            Assert.Equal(outcome, SetupVersion.Reason(current, previous));
            var marked = SetupVersion.Mark(current, previous);
            Assert.Equal(SetupReason.None, SetupVersion.Reason(current, marked));
            Assert.Equal(SetupReason.Settings, SetupVersion.Reason(current, marked, true));
            Assert.Equal(SetupReason.Upgrade, SetupVersion.Reason("1.0.1.0", marked));
            Assert.Throws<ArgumentException>(() => SetupVersion.Reason("1.0", previous));
            Assert.Throws<ArgumentException>(() => SetupVersion.Reason("1.0.65536.0", previous));
        }

        [Fact]
        public async Task SharingUsesCurrentGrantAndRejectsStaleChanges()
        {
            var state = new JObject {
                ["app_id"] = "sample", ["revision"] = "first", ["presence_enabled"] = true,
                ["account"] = new JObject {
                    ["user_id"] = Guid.NewGuid(), ["activity_sharing_enabled"] = true,
                    ["history_sharing_enabled"] = false, ["presence_sharing_enabled"] = true
                },
                ["activity_choices"] = new JArray(new JObject {
                    ["activity_type_id"] = "sample.track", ["realtime_enabled"] = true,
                    ["history_enabled"] = true, ["audience"] = "self"
                })
            };
            int changes = 0;
            var transport = new Transport { Sharing = (method, json) =>
            {
                if (method == "PATCH")
                {
                    changes++;
                    var patch = JObject.Parse(json);
                    if (patch.Value<string>("revision") != state.Value<string>("revision"))
                        return new MegaApiResponse(409, "{}");
                    Assert.Equal(3, patch.Count);
                    Assert.Equal("sample.track", patch.Value<string>("activity_type_id"));
                    if (patch["audience"] != null)
                    {
                        Assert.Equal("friends", patch.Value<string>("audience"));
                        state["revision"] = "audience";
                        state["activity_choices"][0]["audience"] = "friends";
                        return new MegaApiResponse(200, state.ToString());
                    }
                    Assert.False(patch.Value<bool>("realtime_enabled"));
                    Assert.Null(patch["audience"]);
                    state["revision"] = "next";
                    state["activity_choices"][0]["realtime_enabled"] = false;
                }
                else { Assert.Equal("GET", method); Assert.Null(json); }
                return new MegaApiResponse(200, state.ToString());
            }};
            using (var client = Create(new MemoryTokens(), transport))
            {
                var initial = await client.GetAppSharingAsync(CancellationToken.None);
                Assert.True(initial.CanPublishPresence);
                Assert.True(initial.CanPublishLive("sample.track"));
                Assert.False(initial.CanPublishHistory("sample.track"));
                Assert.False(initial.CanPublishLive("other"));
                await Assert.ThrowsAsync<ArgumentException>(() => client.UpdateAppSharingAsync(initial));
                await Assert.ThrowsAsync<ArgumentException>(() => client.UpdateAppSharingAsync(initial, "unknown", true));
                var saved = await client.UpdateAppSharingAsync(initial, "sample.track", false);
                Assert.False(saved.CanPublishLive("sample.track"));
                Assert.Equal("next", saved.Revision);
                var error = await Assert.ThrowsAsync<MegaApiException>(() => client.UpdateAppSharingAsync(initial, "sample.track", true));
                Assert.Equal(409, error.StatusCode);
                Assert.Equal(2, changes);
                await Assert.ThrowsAsync<ArgumentException>(() => client.UpdateActivityAudienceAsync(saved, "sample.track", "everyone"));
                await Assert.ThrowsAsync<ArgumentException>(() => client.UpdateActivityAudienceAsync(saved, "unknown", "friends"));
                var scoped = await client.UpdateActivityAudienceAsync(saved, "sample.track", "friends");
                Assert.Equal("friends", scoped.Find("sample.track").Audience);
                Assert.Equal(3, changes);
                state["account"]["history_sharing_enabled"] = true;
                var history = await client.GetAppSharingAsync(CancellationToken.None);
                Assert.True(history.CanPublishHistory("sample.track"));
                Assert.False(history.CanPublishLive("sample.track"));
                state["account"]["activity_sharing_enabled"] = false;
                var blocked = await client.GetAppSharingAsync(CancellationToken.None);
                Assert.False(blocked.CanPublishHistory("sample.track"));
                Assert.False(blocked.CanPublishLive("sample.track"));
                Assert.True(blocked.CanPublishPresence);
                state["app_id"] = "other";
                await Assert.ThrowsAsync<Newtonsoft.Json.JsonSerializationException>(() => client.GetAppSharingAsync(CancellationToken.None));
            }
        }

        [Fact]
        public void EmptyHeartbeatOmitsOptionalPayload()
        {
            var request = new MegaActivityHeartbeatRequest();
            Assert.Null(JObject.FromObject(request)["payload"]);
            request.Payload = new JObject { ["title"] = "book" };
            Assert.Equal("book", (string)JObject.FromObject(request)["payload"]["title"]);
        }

        [Theory]
        [InlineData(AccountPage.Register, "/account/register")]
        [InlineData(AccountPage.Overview, "/account")]
        [InlineData(AccountPage.Recovery, "/account/recovery")]
        [InlineData(AccountPage.Security, "/account/security")]
        [InlineData(AccountPage.Devices, "/account/devices")]
        [InlineData(AccountPage.Privacy, "/account/privacy")]
        [InlineData(AccountPage.Apps, "/account/apps")]
        [InlineData(AccountPage.Profile, "/account/profile")]
        [InlineData(AccountPage.History, "/account/history")]
        [InlineData(AccountPage.Verify, "/account/verify")]
        [InlineData(AccountPage.Login, "/account/login")]
        public void AccountUrisContainNoCredentialsAndPreserveLegacyEntryPoint(AccountPage page, string path)
        {
            using (MegaClient client = Create(new MemoryTokens(), new Transport()))
            {
                var uri = client.Account.GetUri(page);
                Assert.Equal("https://api.mobilecore.win" + path, uri.AbsoluteUri);
                Assert.Equal(MegaServiceEndpoints.ProductionApiBaseUrl, MobileCoreServiceEndpoints.ProductionApiBaseUrl);
            }
        }

        [Fact]
        public async Task Concurrent401ResponsesRotateOnlyOnceAndRetainConsent()
        {
            var tokens = new MemoryTokens();
            var transport = new Transport();
            using (var client = Create(tokens, transport))
            {
                var responses = await Task.WhenAll(Enumerable.Range(0, 12).Select(_ => client.GetUserInfoAsync()));
                Assert.All(responses, user => Assert.Equal("user", user.Subject));
                Assert.All(responses, user => Assert.Equal("测试", user.DisplayName));
                Assert.Equal(1, transport.RefreshCount);
                Assert.Equal("consent", tokens.Tokens.ConsentId);
                Assert.Equal("next", tokens.Tokens.RefreshToken);
            }
        }

        [Fact]
        public async Task RefreshRejectionClearsTokensButTransientFailurePreservesThem()
        {
            var tokens = new MemoryTokens();
            var transport = new Transport { Offline = true };
            using (var client = Create(tokens, transport))
            {
                await Assert.ThrowsAsync<System.Net.Http.HttpRequestException>(() => client.OAuth.RefreshAsync());
                Assert.NotNull(tokens.Tokens);
                transport.Offline = false;
                transport.Reject = "OAUTH_INVALID_GRANT";
                await Assert.ThrowsAsync<MegaApiException>(() => client.OAuth.RefreshAsync());
                Assert.Null(tokens.Tokens);
            }
        }

        [Fact]
        public async Task ForegroundSignOutAlwaysClearsLocalCredentialsAndQueue()
        {
            var tokens = new MemoryTokens();
            var transport = new Transport { Offline = true };
            using (var client = Create(tokens, transport))
            {
                await client.Queue.EnqueueAsync("POST", "/api/v2/activities/events", "{}", "one", CancellationToken.None);
                await Assert.ThrowsAsync<System.Net.Http.HttpRequestException>(() => client.SignOutAsync());
                Assert.Null(tokens.Tokens);
                Assert.Equal(0, await client.Queue.CountAsync(CancellationToken.None));
            }
        }

        [Fact]
        public async Task DuplicateAtCapacityDoesNotEvictOtherPendingWrites()
        {
            using (var client = Create(new MemoryTokens(), new Transport(), 2))
            {
                foreach (var id in new[] { "one", "two", "two" })
                    await client.Queue.EnqueueAsync("POST", "/api/v2/activities/events", "{}", id, CancellationToken.None);
                Assert.Equal(2, await client.Queue.CountAsync(CancellationToken.None));
                Assert.Equal(0, client.Queue.DroppedCount);
            }
        }

        [Theory]
        [InlineData("//example.org/other")]
        [InlineData("@example.org")]
        [InlineData("https://example.org/other")]
        public async Task RawApiRequestsRemainWithinConfiguredOrigin(string path)
        {
            var transport = new Transport();
            using (var client = Create(new MemoryTokens(), transport))
            {
                await Assert.ThrowsAsync<ArgumentException>(() => client.SendRawAsync("GET", path, null, CancellationToken.None));
                Assert.Empty(transport.Requests);
            }
        }
    }
}
