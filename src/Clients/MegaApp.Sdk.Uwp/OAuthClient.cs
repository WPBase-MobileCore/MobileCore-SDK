using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Newtonsoft.Json;

namespace MegaApp.Sdk.Uwp
{
    public sealed class OAuthClient
    {
        private readonly OAuthSdkOptions _options;
        private readonly IOAuthHttpTransport _transport;
        private readonly IOAuthTokenStore _tokenStore;
        private readonly IOAuthBrowserLauncher _browser;
        private readonly IOAuthAuthorizationStore _authorizationStore;
        private readonly SemaphoreSlim _refreshGate = new SemaphoreSlim(1, 1);
        private string _pendingState;
        private string _pendingVerifier;

        public OAuthClient(
            OAuthSdkOptions options,
            IOAuthHttpTransport transport,
            IOAuthTokenStore tokenStore,
            IOAuthBrowserLauncher browser,
            IOAuthAuthorizationStore authorizationStore = null)
        {
            if (options == null)
            {
                throw new ArgumentNullException(nameof(options));
            }

            ValidateOptions(options);
            _options = options;
            _transport = transport ?? throw new ArgumentNullException(nameof(transport));
            _tokenStore = tokenStore ?? throw new ArgumentNullException(nameof(tokenStore));
            _browser = browser ?? throw new ArgumentNullException(nameof(browser));
            _authorizationStore = authorizationStore;
        }

        public OAuthAuthorizationRequest CreateAuthorizationRequest(IEnumerable<string> scopes)
        {
            var state = OAuthPkce.NewState();
            var verifier = OAuthPkce.NewVerifier();
            var challenge = OAuthPkce.CreateChallenge(verifier);
            var uri = OAuthPkce.BuildAuthorizationUri(
                _options.AuthorizationEndpoint,
                _options.ClientId,
                _options.RedirectUri,
                state,
                challenge,
                scopes);

            _pendingState = state;
            _pendingVerifier = verifier;
            return new OAuthAuthorizationRequest(uri, state, verifier);
        }

        public async Task<OAuthAuthorizationRequest> LaunchAuthorizationAsync(IEnumerable<string> scopes)
        {
            var request = CreateAuthorizationRequest(scopes);
            if (_authorizationStore != null)
            {
                await _authorizationStore.SaveAsync(new PendingAuthorization(
                    request.State,
                    request.CodeVerifier,
                    _options.RedirectUri,
                    DateTimeOffset.UtcNow));
            }

            if (!await _browser.LaunchAsync(new Uri(request.AuthorizationUri)))
            {
                _pendingState = null;
                _pendingVerifier = null;
                if (_authorizationStore != null)
                {
                    await _authorizationStore.ClearAsync();
                }

                throw new OAuthClientException("browser_launch_failed", "The system browser could not be opened.");
            }

            return request;
        }

        public async Task<OAuthTokenSet> CompleteAuthorizationAsync(Uri callback)
        {
            if (string.IsNullOrEmpty(_pendingState) || string.IsNullOrEmpty(_pendingVerifier))
            {
                var pending = _authorizationStore == null ? null : await _authorizationStore.LoadAsync();
                if (pending == null || DateTimeOffset.UtcNow - pending.CreatedAtUtc > TimeSpan.FromMinutes(10))
                {
                    throw new OAuthClientException("no_pending_authorization", "No authorization request is pending.");
                }

                _pendingState = pending.State;
                _pendingVerifier = pending.CodeVerifier;
            }

            try
            {
                if (!OAuthPkce.IsMatchingRedirect(callback, _options.RedirectUri))
                {
                    throw new OAuthClientException("invalid_redirect", "The authorization callback URI did not match.");
                }

                var result = OAuthPkce.ParseCallback(callback, _pendingState);
                if (!result.Success)
                {
                    throw new OAuthClientException(result.Error, "The authorization callback was rejected.");
                }

                var json = JsonConvert.SerializeObject(new
                {
                    grant_type = "authorization_code",
                    code = result.Code,
                    redirect_uri = _options.RedirectUri,
                    code_verifier = _pendingVerifier,
                    client_id = _options.ClientId
                });
                var response = await _transport.PostJsonAsync(_options.TokenEndpoint, json);
                var tokens = JsonConvert.DeserializeObject<TokenResponse>(response).ToTokenSet();
                await _tokenStore.SaveAsync(tokens);
                return tokens;
            }
            finally
            {
                _pendingState = null;
                _pendingVerifier = null;
                if (_authorizationStore != null)
                {
                    await _authorizationStore.ClearAsync();
                }
            }
        }

        public Task CancelAuthorizationAsync()
        {
            _pendingState = null;
            _pendingVerifier = null;
            return _authorizationStore == null ? Task.CompletedTask : _authorizationStore.ClearAsync();
        }

        public async Task<OAuthTokenSet> RefreshAsync()
        {
            await _refreshGate.WaitAsync();
            try
            {
                return await RefreshCoreAsync();
            }
            finally
            {
                _refreshGate.Release();
            }
        }

        public async Task<string> GetValidAccessTokenAsync(bool forceRefresh = false)
        {
            var current = await _tokenStore.LoadAsync();
            if (current == null)
            {
                throw new OAuthClientException("not_authenticated", "The user is not authenticated.");
            }

            if (!forceRefresh && current.ExpiresAtUtc > DateTimeOffset.UtcNow.AddSeconds(60))
            {
                return current.AccessToken;
            }

            await _refreshGate.WaitAsync();
            try
            {
                current = await _tokenStore.LoadAsync();
                if (current == null)
                {
                    throw new OAuthClientException("not_authenticated", "The user is not authenticated.");
                }

                if (!forceRefresh && current.ExpiresAtUtc > DateTimeOffset.UtcNow.AddSeconds(60))
                {
                    return current.AccessToken;
                }

                var refreshed = await RefreshCoreAsync();
                return refreshed.AccessToken;
            }
            finally
            {
                _refreshGate.Release();
            }
        }

        private async Task<OAuthTokenSet> RefreshCoreAsync()
        {
            var current = await _tokenStore.LoadAsync();
            if (current == null || string.IsNullOrEmpty(current.RefreshToken))
            {
                throw new OAuthClientException("no_refresh_token", "No refresh token is available.");
            }

            var json = JsonConvert.SerializeObject(new
            {
                grant_type = "refresh_token",
                refresh_token = current.RefreshToken,
                client_id = _options.ClientId
            });
            var response = await _transport.PostJsonAsync(_options.TokenEndpoint, json);
            var tokens = JsonConvert.DeserializeObject<TokenResponse>(response).ToTokenSet();
            await _tokenStore.SaveAsync(tokens);
            return tokens;
        }

        public async Task RevokeAsync()
        {
            var current = await _tokenStore.LoadAsync();
            if (current == null)
            {
                return;
            }

            var token = string.IsNullOrEmpty(current.RefreshToken)
                ? current.AccessToken
                : current.RefreshToken;
            var json = JsonConvert.SerializeObject(new
            {
                token,
                client_id = _options.ClientId,
                token_type_hint = string.IsNullOrEmpty(current.RefreshToken) ? "access_token" : "refresh_token"
            });
            await _transport.PostJsonAsync(_options.RevokeEndpoint, json);
            await _tokenStore.ClearAsync();
            await CancelAuthorizationAsync();
        }

        public async Task<OAuthUserInfo> GetUserInfoAsync()
        {
            var accessToken = await GetValidAccessTokenAsync();
            var response = await _transport.GetJsonAsync(_options.UserInfoEndpoint, accessToken);
            return JsonConvert.DeserializeObject<OAuthUserInfo>(response);
        }

        private static void ValidateOptions(OAuthSdkOptions options)
        {
            if (string.IsNullOrWhiteSpace(options.AuthorizationEndpoint) ||
                string.IsNullOrWhiteSpace(options.TokenEndpoint) ||
                string.IsNullOrWhiteSpace(options.RevokeEndpoint) ||
                string.IsNullOrWhiteSpace(options.UserInfoEndpoint) ||
                string.IsNullOrWhiteSpace(options.ClientId) ||
                string.IsNullOrWhiteSpace(options.RedirectUri))
            {
                throw new ArgumentException("OAuth SDK options are incomplete.");
            }
        }

        private sealed class TokenResponse
        {
            [JsonProperty("access_token")]
            public string AccessToken { get; set; }

            [JsonProperty("token_type")]
            public string TokenType { get; set; }

            [JsonProperty("expires_in")]
            public int ExpiresIn { get; set; }

            [JsonProperty("refresh_token")]
            public string RefreshToken { get; set; }

            [JsonProperty("scope")]
            public string Scope { get; set; }

            [JsonProperty("consent_id")]
            public string ConsentId { get; set; }

            public OAuthTokenSet ToTokenSet()
            {
                return new OAuthTokenSet(
                    AccessToken,
                    TokenType,
                    ExpiresIn,
                    RefreshToken,
                    Scope,
                    ConsentId);
            }
        }
    }

    public sealed class OAuthClientException : Exception
    {
        public OAuthClientException(string code, string message)
            : base(message)
        {
            Code = code;
        }

        public string Code { get; private set; }
    }
}
