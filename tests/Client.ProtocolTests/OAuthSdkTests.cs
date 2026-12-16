using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using MegaApp.Sdk.Uwp;
using Xunit;

namespace MegaApp.Client.Core.Tests
{
    public sealed class OAuthSdkTests
    {
        [Fact]
        public void Pkce_MatchesRfc7636AppendixBVector()
        {
            const string verifier = "dBjftJeZ4CVP-mB92K27uhbUJU1p1r_wW1gFWFOEjXk";
            const string expected = "E9Melhoa2OwvFrEMTJguCHaoeK1t8URWbuGJSstw-cM";

            Assert.Equal(expected, OAuthPkce.CreateChallenge(verifier));
            Assert.True(OAuthPkce.IsValidVerifier(verifier));
        }

        [Fact]
        public void Pkce_GeneratesUrlSafeStateAndVerifier()
        {
            var state = OAuthPkce.NewState();
            var verifier = OAuthPkce.NewVerifier();

            Assert.Equal(43, state.Length);
            Assert.True(OAuthPkce.IsValidVerifier(verifier));
            Assert.DoesNotContain("=", state, StringComparison.Ordinal);
            Assert.DoesNotContain("+", state, StringComparison.Ordinal);
            Assert.DoesNotContain("/", state, StringComparison.Ordinal);
        }

        [Fact]
        public void AuthorizationUri_ContainsPkceAndEncodedScope()
        {
            var uri = OAuthPkce.BuildAuthorizationUri(
                "https://megaapp.example/oauth/authorize",
                "petrichor",
                "petrichor://auth/callback",
                "state-value",
                "challenge-value",
                new[] { "profile.read", "activity.write" });

            var parsed = new Uri(uri);
            var query = ParseQuery(parsed.Query);

            Assert.Equal("code", query["response_type"]);
            Assert.Equal("petrichor", query["client_id"]);
            Assert.Equal("petrichor://auth/callback", query["redirect_uri"]);
            Assert.Equal("state-value", query["state"]);
            Assert.Equal("challenge-value", query["code_challenge"]);
            Assert.Equal("S256", query["code_challenge_method"]);
            Assert.Equal("profile.read activity.write", query["scope"]);
        }

        [Fact]
        public void Callback_AcceptsMatchingStateAndCode()
        {
            var callback = new Uri("petrichor://auth/callback?code=abc123&state=expected-state");

            var result = OAuthPkce.ParseCallback(callback, "expected-state");

            Assert.True(result.Success);
            Assert.Equal("abc123", result.Code);
            Assert.Null(result.Error);
        }

        [Fact]
        public void Callback_RejectsStateMismatchErrorAndDuplicateParameters()
        {
            var mismatch = OAuthPkce.ParseCallback(
                new Uri("petrichor://auth/callback?code=abc123&state=other"),
                "expected-state");
            Assert.False(mismatch.Success);
            Assert.Equal("state_mismatch", mismatch.Error);

            var denied = OAuthPkce.ParseCallback(
                new Uri("petrichor://auth/callback?error=access_denied&state=expected-state"),
                "expected-state");
            Assert.False(denied.Success);
            Assert.Equal("access_denied", denied.Error);

            var duplicate = OAuthPkce.ParseCallback(
                new Uri("petrichor://auth/callback?code=one&code=two&state=expected-state"),
                "expected-state");
            Assert.False(duplicate.Success);
            Assert.Equal("invalid_response", duplicate.Error);
        }

        [Fact]
        public void CallbackRedirect_RequiresExactSchemeHostAndPath()
        {
            var callback = new Uri("megasocial://auth/callback?code=abc&state=expected-state");

            Assert.True(OAuthPkce.IsMatchingRedirect(callback, "megasocial://auth/callback"));
            Assert.False(OAuthPkce.IsMatchingRedirect(callback, "megasocial://other/callback"));
            Assert.False(OAuthPkce.IsMatchingRedirect(callback, "https://auth/callback"));
        }

        [Fact]
        public async Task UserInfo_ReadsApplicationAndConsentFromWireNames()
        {
            var token = new OAuthTokenSet("access", "Bearer", 600, "refresh",
                "profile.read", "consent-id", DateTimeOffset.UtcNow.AddMinutes(10));
            var client = new OAuthClient(Options(), new FakeTransport(), new FakeTokenStore(token), new FakeBrowser());
            var user = await client.GetUserInfoAsync();
            Assert.Equal("user-id", user.Subject);
            Assert.Equal("mega-social", user.AppId);
            Assert.Equal("consent-id", user.ConsentId);
        }

        [Fact]
        public async Task ExpiredAccessToken_IsRefreshedAndPersisted()
        {
            var store = new FakeTokenStore(new OAuthTokenSet(
                "old-access",
                "Bearer",
                1,
                "refresh-token",
                "profile.read",
                "consent-id",
                DateTimeOffset.UtcNow.AddMinutes(-1)));
            var transport = new FakeTransport();
            var client = new OAuthClient(
                Options(),
                transport,
                store,
                new FakeBrowser());

            var accessToken = await client.GetValidAccessTokenAsync();

            Assert.Equal("new-access", accessToken);
            Assert.Equal("new-access", store.Current.AccessToken);
            Assert.True(store.Current.ExpiresAtUtc > DateTimeOffset.UtcNow.AddMinutes(4));
            Assert.Contains("refresh-token", transport.LastPost, StringComparison.Ordinal);
        }

        [Fact]
        public async Task AuthorizationCodeRequest_ContainsClientIdRedirectAndVerifier()
        {
            var store = new FakeTokenStore();
            var pendingStore = new FakeAuthorizationStore(new PendingAuthorization(
                "expected-state",
                "abcdefghijklmnopqrstuvwxyzABCDEFGHIJKLMNOPQRSTUVWXYZ0123456789-._~",
                "megasocial://auth/callback",
                DateTimeOffset.UtcNow));
            var transport = new FakeTransport();
            var client = new OAuthClient(Options(), transport, store, new FakeBrowser(), pendingStore);

            await client.CompleteAuthorizationAsync(
                new Uri("megasocial://auth/callback?code=auth-code&state=expected-state"));

            Assert.Contains("\"client_id\":\"mega-social\"", transport.LastPost, StringComparison.Ordinal);
            Assert.Contains("\"redirect_uri\":\"megasocial://auth/callback\"", transport.LastPost, StringComparison.Ordinal);
            Assert.Contains("\"code_verifier\":\"abcdefghijklmnopqrstuvwxyzABCDEFGHIJKLMNOPQRSTUVWXYZ0123456789-._~\"", transport.LastPost, StringComparison.Ordinal);
        }

        [Fact]
        public async Task PendingAuthorization_SurvivesColdStartAndIsClearedAfterCallback()
        {
            var store = new FakeTokenStore();
            var pendingStore = new FakeAuthorizationStore(new PendingAuthorization(
                "expected-state",
                "abcdefghijklmnopqrstuvwxyzABCDEFGHIJKLMNOPQRSTUVWXYZ0123456789-._~",
                "megasocial://auth/callback",
                DateTimeOffset.UtcNow));
            var transport = new FakeTransport();
            var client = new OAuthClient(
                Options(),
                transport,
                store,
                new FakeBrowser(),
                pendingStore);

            var tokens = await client.CompleteAuthorizationAsync(
                new Uri("megasocial://auth/callback?code=auth-code&state=expected-state"));

            Assert.Equal("new-access", tokens.AccessToken);
            Assert.Null(await pendingStore.LoadAsync());
        }

        [Fact]
        public void MegaClientOptions_DefaultsToProductionEndpointAndDerivesWss()
        {
            var options = new MegaApp.Sdk.Uwp.MegaClientOptions();

            Assert.Equal("https://api.mobilecore.win", options.GetApiBase());
            Assert.Equal("wss://api.mobilecore.win/api/v2/activity/ws", options.GetActivityWebSocketUri());
        }

        [Fact]
        public void MegaServiceEndpoints_MigratesLegacyTestEndpointToProduction()
        {
            var options = new MegaApp.Sdk.Uwp.MegaClientOptions
            {
                ApiBaseUrl = "https://103.236.91.136:6680/"
            };

            Assert.True(MegaApp.Sdk.Uwp.MegaServiceEndpoints.IsLegacyEndpoint("https://103.236.91.136:6680"));
            Assert.Equal("https://api.mobilecore.win", options.GetApiBase());
            Assert.Equal("wss://api.mobilecore.win/api/v2/activity/ws", options.GetActivityWebSocketUri());
        }

        [Fact]
        public void MegaClientOptions_AllowsLoopbackHttpOnlyWhenInsecureTransportEnabled()
        {
            var blocked = new MegaApp.Sdk.Uwp.MegaClientOptions
            {
                ApiBaseUrl = "http://127.0.0.1:5312",
                AllowInsecureTransport = false
            };
            Assert.Throws<ArgumentException>(() => blocked.GetApiBase());

            var dev = new MegaApp.Sdk.Uwp.MegaClientOptions
            {
                ApiBaseUrl = "http://127.0.0.1:5312",
                AllowInsecureTransport = true
            };
            Assert.Equal("http://127.0.0.1:5312", dev.GetApiBase());
            Assert.Equal("ws://127.0.0.1:5312/api/v2/activity/ws", dev.GetActivityWebSocketUri());
        }

        private static OAuthSdkOptions Options() => new OAuthSdkOptions
        {
            AuthorizationEndpoint = "https://megaapp.example/api/v2/oauth/authorize",
            TokenEndpoint = "https://megaapp.example/api/v2/oauth/token",
            RevokeEndpoint = "https://megaapp.example/api/v2/oauth/revoke",
            UserInfoEndpoint = "https://megaapp.example/api/v2/oauth/userinfo",
            ClientId = "mega-social",
            RedirectUri = "megasocial://auth/callback"
        };

        private sealed class FakeTokenStore : IOAuthTokenStore
        {
            public FakeTokenStore(OAuthTokenSet tokens = null)
            {
                Current = tokens;
            }

            public OAuthTokenSet Current { get; private set; }

            public Task<OAuthTokenSet> LoadAsync() => Task.FromResult(Current);

            public Task SaveAsync(OAuthTokenSet tokens)
            {
                Current = tokens;
                return Task.CompletedTask;
            }

            public Task ClearAsync()
            {
                Current = null;
                return Task.CompletedTask;
            }
        }

        private sealed class FakeAuthorizationStore : IOAuthAuthorizationStore
        {
            private PendingAuthorization _current;

            public FakeAuthorizationStore(PendingAuthorization current = null)
            {
                _current = current;
            }

            public Task SaveAsync(PendingAuthorization authorization)
            {
                _current = authorization;
                return Task.CompletedTask;
            }

            public Task<PendingAuthorization> LoadAsync() => Task.FromResult(_current);

            public Task ClearAsync()
            {
                _current = null;
                return Task.CompletedTask;
            }
        }

        private sealed class FakeTransport : IOAuthHttpTransport
        {
            public string LastPost { get; private set; }

            public Task<string> PostJsonAsync(string url, string json)
            {
                LastPost = json;
                return Task.FromResult("{\"access_token\":\"new-access\",\"token_type\":\"Bearer\",\"expires_in\":300,\"refresh_token\":\"new-refresh\",\"scope\":\"profile.read\",\"consent_id\":\"consent-id\"}");
            }

            public Task<string> GetJsonAsync(string url, string accessToken) =>
                Task.FromResult("{\"subject\":\"user-id\",\"app_id\":\"mega-social\",\"consent_id\":\"consent-id\",\"scope\":\"profile.read\"}");
        }

        [Fact]
        public async Task RegistrationReturnsToOriginalAuthorizationWithPersistedPkce()
        {
            var browser = new FakeBrowser();
            var pending = new FakeAuthorizationStore();
            var client = new OAuthClient(Options(), new FakeTransport(), new FakeTokenStore(null), browser, pending);
            var request = await client.LaunchRegistrationAsync(new[] { "profile.read", "offline_access" });
            Assert.Equal("https://megaapp.example/api/v2/oauth/register", browser.Opened.GetLeftPart(UriPartial.Path));
            Assert.Equal(new Uri(request.AuthorizationUri).PathAndQuery, ParseQuery(browser.Opened.Query)["returnUrl"]);
            var saved = await pending.LoadAsync();
            Assert.Equal(request.State, saved.State);
            Assert.Equal(request.CodeVerifier, saved.CodeVerifier);
            Assert.DoesNotContain(request.CodeVerifier, browser.Opened.AbsoluteUri, StringComparison.Ordinal);
            Assert.Equal("S256", ParseQuery(new Uri(request.AuthorizationUri).Query)["code_challenge_method"]);
        }

        [Theory]
        [InlineData("http://example.org/api/v2/oauth/authorize")]
        [InlineData("https://example.org/other")]
        [InlineData("https://test@example.org/api/v2/oauth/authorize")]
        public async Task RegistrationRejectsUnrelatedEndpointsAndClearsPendingState(string address)
        {
            var options = Options();
            options.AuthorizationEndpoint = address;
            var browser = new FakeBrowser();
            var pending = new FakeAuthorizationStore();
            var client = new OAuthClient(options, new FakeTransport(), new FakeTokenStore(null), browser, pending);
            await Assert.ThrowsAsync<ArgumentException>(() => client.LaunchRegistrationAsync(new[] { "profile.read" }));
            Assert.Null(browser.Opened);
            Assert.Null(await pending.LoadAsync());
        }

        private sealed class FakeBrowser : IOAuthBrowserLauncher
        {
            public Uri Opened;
            public Task<bool> LaunchAsync(Uri authorizationUri) { Opened = authorizationUri; return Task.FromResult(true); }
        }

        private static Dictionary<string, string> ParseQuery(string query)
        {
            return query.TrimStart('?')
                .Split('&')
                .Where(part => !string.IsNullOrEmpty(part))
                .Select(part => part.Split(new[] { '=' }, 2))
                .ToDictionary(
                    parts => Uri.UnescapeDataString(parts[0]),
                    parts => Uri.UnescapeDataString(parts[1]));
        }
    }
}
