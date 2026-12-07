using System;
using Newtonsoft.Json.Linq;

namespace MegaApp.Sdk.Uwp
{
    public static class ActivityRealtimeProtocol
    {
        public static bool TryParseFrame(string json, out JObject frame)
        {
            frame = null;
            if (string.IsNullOrWhiteSpace(json))
            {
                return false;
            }

            try
            {
                var parsed = JObject.Parse(json);
                if (parsed["v"] == null || parsed["v"].Type != JTokenType.Integer ||
                    parsed["type"] == null || parsed["type"].Type != JTokenType.String)
                {
                    return false;
                }

                frame = parsed;
                return true;
            }
            catch (Newtonsoft.Json.JsonReaderException)
            {
                return false;
            }
        }
    }

    public sealed class ActivityRealtimeOptions
    {
        public string ServerUri { get; set; } = "ws://127.0.0.1:5310/api/v2/activity/ws";
        public string AccessToken { get; set; } = string.Empty;
        public string DeviceId { get; set; } = "uwp";
        public int InitialBackoffMilliseconds { get; set; } = 1000;
        public int MaxBackoffMilliseconds { get; set; } = 30000;
    }

    public enum ActivityRealtimeState
    {
        Disconnected,
        Connecting,
        Connected,
        Reconnecting,
        Stopped
    }

    public sealed class ActivitySnapshotEventArgs : EventArgs
    {
        public ActivitySnapshotEventArgs(JObject payload)
        {
            Payload = payload;
        }

        public JObject Payload { get; private set; }
    }

    public sealed class ActivityRealtimeErrorEventArgs : EventArgs
    {
        public ActivityRealtimeErrorEventArgs(string code, string message)
        {
            Code = code;
            Message = message;
        }

        public string Code { get; private set; }
        public string Message { get; private set; }
    }

    public sealed class ActivityRealtimeStateEventArgs : EventArgs
    {
        public ActivityRealtimeStateEventArgs(ActivityRealtimeState state)
        {
            State = state;
        }

        public ActivityRealtimeState State { get; private set; }
    }
}
