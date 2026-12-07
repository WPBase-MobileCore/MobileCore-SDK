using System;
using System.Threading.Tasks;
using Windows.Security.Credentials;
using Newtonsoft.Json;

namespace MegaApp.Sdk.Uwp
{
    public sealed class PasswordVaultTokenStore : IOAuthTokenStore
    {
        private const string UserName = "current-user";
        private readonly string _resource;

        public PasswordVaultTokenStore(string clientId)
        {
            if (string.IsNullOrWhiteSpace(clientId))
            {
                throw new ArgumentException("A client id is required.", nameof(clientId));
            }

            _resource = "MegaApp.Sdk." + clientId;
        }

        public Task<OAuthTokenSet> LoadAsync()
        {
            var vault = new PasswordVault();
            PasswordCredential credential;
            try
            {
                credential = vault.Retrieve(_resource, UserName);
            }
            catch (Exception exception) when (unchecked((uint)exception.HResult) == 0x80070490)
            {
                return Task.FromResult<OAuthTokenSet>(null);
            }

            credential.RetrievePassword();
            var payload = JsonConvert.DeserializeObject<TokenPayload>(credential.Password);
            return Task.FromResult(payload == null ? null : payload.ToTokenSet());
        }

        public Task SaveAsync(OAuthTokenSet tokens)
        {
            if (tokens == null)
            {
                throw new ArgumentNullException(nameof(tokens));
            }

            RemoveExisting();
            var payload = TokenPayload.FromTokenSet(tokens);
            new PasswordVault().Add(new PasswordCredential(
                _resource,
                UserName,
                JsonConvert.SerializeObject(payload)));
            return Task.CompletedTask;
        }

        public Task ClearAsync()
        {
            RemoveExisting();
            return Task.CompletedTask;
        }

        private void RemoveExisting()
        {
            try
            {
                var vault = new PasswordVault();
                var credential = vault.Retrieve(_resource, UserName);
                vault.Remove(credential);
            }
            catch
            {
                // Missing credentials are already clear.
            }
        }

        private sealed class TokenPayload
        {
            public string AccessToken { get; set; }

            public string TokenType { get; set; }

            public int ExpiresIn { get; set; }

            public string RefreshToken { get; set; }

            public string Scope { get; set; }

            public string ConsentId { get; set; }

            public DateTimeOffset ExpiresAtUtc { get; set; }

            public static TokenPayload FromTokenSet(OAuthTokenSet tokens)
            {
                return new TokenPayload
                {
                    AccessToken = tokens.AccessToken,
                    TokenType = tokens.TokenType,
                    ExpiresIn = tokens.ExpiresIn,
                    RefreshToken = tokens.RefreshToken,
                    Scope = tokens.Scope,
                    ConsentId = tokens.ConsentId,
                    ExpiresAtUtc = tokens.ExpiresAtUtc
                };
            }

            public OAuthTokenSet ToTokenSet()
            {
                return new OAuthTokenSet(
                    AccessToken,
                    TokenType,
                    ExpiresIn,
                    RefreshToken,
                    Scope,
                    ConsentId,
                    ExpiresAtUtc);
            }
        }
    }
}
