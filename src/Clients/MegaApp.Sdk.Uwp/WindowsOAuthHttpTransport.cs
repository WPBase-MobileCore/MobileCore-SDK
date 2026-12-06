using System;
using System.Text;
using System.Threading.Tasks;
using Windows.Web.Http;

namespace MegaApp.Sdk.Uwp
{
    public sealed class WindowsOAuthHttpTransport : IOAuthHttpTransport, IDisposable
    {
        private readonly HttpClient _client = new HttpClient();

        public async Task<string> PostJsonAsync(string url, string json)
        {
            if (string.IsNullOrWhiteSpace(url))
            {
                throw new ArgumentException("A URL is required.", nameof(url));
            }

            using (var content = new HttpStringContent(json, Windows.Storage.Streams.UnicodeEncoding.Utf8, "application/json"))
            using (var response = await _client.PostAsync(new Uri(url), content))
            {
                var body = await response.Content.ReadAsStringAsync();
                if (!response.IsSuccessStatusCode)
                {
                    throw new OAuthClientException("oauth_http_error", body);
                }

                return body;
            }
        }

        public async Task<string> GetJsonAsync(string url, string accessToken)
        {
            if (string.IsNullOrWhiteSpace(url))
            {
                throw new ArgumentException("A URL is required.", nameof(url));
            }

            using (var request = new HttpRequestMessage(Windows.Web.Http.HttpMethod.Get, new Uri(url)))
            {
                request.Headers.Authorization = new Windows.Web.Http.Headers.HttpCredentialsHeaderValue(
                    "Bearer",
                    accessToken);
                using (var response = await _client.SendRequestAsync(request))
                {
                    var body = await response.Content.ReadAsStringAsync();
                    if (!response.IsSuccessStatusCode)
                    {
                        throw new OAuthClientException("oauth_http_error", body);
                    }

                    return body;
                }
            }
        }

        public void Dispose()
        {
            _client.Dispose();
        }
    }
}
