using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using MegaApp.Sdk.Uwp;
using Newtonsoft.Json.Linq;
using Xunit;

namespace MegaApp.Client.Core.Tests
{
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
            public Task<bool> LaunchAsync(Uri authorizationUri) => Task.FromResult(true);
        }

        private sealed class Transport : IMegaApiTransport
        {
            public int RefreshCount;
            public string Reject;
            public bool Offline;
            public readonly List<string> Requests = new List<string>();
            public async Task<MegaApiResponse> SendAsync(string method, string url, string token, string json, CancellationToken ct)
            {
                Requests.Add(url);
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
        [InlineData(AccountPage.Register, "/account/register")]
        [InlineData(AccountPage.Overview, "/account")]
        [InlineData(AccountPage.Recovery, "/account/recovery")]
        [InlineData(AccountPage.Security, "/account/security")]
        [InlineData(AccountPage.Devices, "/account/devices")]
        [InlineData(AccountPage.Privacy, "/account/privacy")]
        [InlineData(AccountPage.Apps, "/account/apps")]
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
