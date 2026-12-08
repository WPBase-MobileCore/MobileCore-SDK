using System;

namespace MegaApp.Sdk.Uwp
{
    /// <summary>
    /// Configuration for a third-party Mega app. The server address is always
    /// supplied by the app; the SDK never defaults to a loopback or production host.
    /// </summary>
    public sealed class MegaClientOptions
    {
        public string ApiBaseUrl { get; set; }

        public string ClientId { get; set; }

        public string RedirectUri { get; set; }

        public string DeviceId { get; set; } = "uwp";

        /// <summary>Optional explicit WSS endpoint; otherwise derived from ApiBaseUrl.</summary>
        public string ActivityWebSocketUri { get; set; }

        /// <summary>Allow http/ws only for local development.</summary>
        public bool AllowInsecureTransport { get; set; }

        public int ActivityQueueCapacity { get; set; } = 128;

        public string GetApiBase()
        {
            var value = (ApiBaseUrl ?? string.Empty).Trim().TrimEnd('/');
            if (!Uri.TryCreate(value, UriKind.Absolute, out var uri) ||
                (uri.Scheme != "https" && !(AllowInsecureTransport && uri.Scheme == "http")))
            {
                throw new ArgumentException("ApiBaseUrl must be an absolute HTTPS URL (HTTP is allowed only when AllowInsecureTransport=true).");
            }

            return value;
        }

        public string GetActivityWebSocketUri()
        {
            if (!string.IsNullOrWhiteSpace(ActivityWebSocketUri))
            {
                if (!Uri.TryCreate(ActivityWebSocketUri, UriKind.Absolute, out var explicitUri) ||
                    (explicitUri.Scheme != "wss" && !(AllowInsecureTransport && explicitUri.Scheme == "ws")))
                {
                    throw new ArgumentException("ActivityWebSocketUri must use wss (ws only when AllowInsecureTransport=true).");
                }

                return ActivityWebSocketUri;
            }

            var baseUri = new Uri(GetApiBase());
            var scheme = baseUri.Scheme == "https" ? "wss" : "ws";
            return scheme + "://" + baseUri.Authority + "/api/v2/activity/ws";
        }

        public void Validate()
        {
            GetApiBase();
            if (string.IsNullOrWhiteSpace(ClientId) || string.IsNullOrWhiteSpace(RedirectUri))
            {
                throw new ArgumentException("ClientId and RedirectUri are required.");
            }
        }
    }

    public sealed class MegaApiResponse
    {
        public MegaApiResponse(int statusCode, string body)
        {
            StatusCode = statusCode;
            Body = body ?? string.Empty;
        }

        public int StatusCode { get; private set; }
        public string Body { get; private set; }
        public bool IsSuccess => StatusCode >= 200 && StatusCode < 300;
    }

    public interface IMegaApiTransport
    {
        System.Threading.Tasks.Task<MegaApiResponse> SendAsync(
            string method,
            string url,
            string accessToken,
            string json,
            System.Threading.CancellationToken cancellationToken);
    }

    public sealed class MegaApiException : Exception
    {
        public MegaApiException(int statusCode, string code, string message)
            : base(message)
        {
            StatusCode = statusCode;
            Code = code;
        }

        public int StatusCode { get; private set; }
        public string Code { get; private set; }

        public bool IsAuthorizationFailure =>
            StatusCode == 401 || StatusCode == 403 ||
            Code == "AUTH_SESSION_REVOKED" ||
            Code == "ACTIVITY_SHARING_DISABLED" ||
            Code == "ACTIVITY_HISTORY_DISABLED" ||
            Code == "PRESENCE_SHARING_DISABLED" ||
            Code == "ACTIVITY_CONSENT_REQUIRED";

        public bool IsTransient => StatusCode == 408 || StatusCode == 429 || StatusCode >= 500;
    }
}
