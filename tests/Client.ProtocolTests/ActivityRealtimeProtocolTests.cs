using MegaApp.Sdk.Uwp;
using Xunit;

namespace MegaApp.Client.Core.Tests
{
    public sealed class ActivityRealtimeProtocolTests
    {
        [Fact]
        public void SnapshotFrame_ParsesV2EnvelopeAndPayload()
        {
            const string json = @"{
              ""v"": 2,
              ""type"": ""snapshot"",
              ""payload"": { ""items"": [], ""next_cursor"": null },
              ""ts"": ""2026-12-07T00:00:00Z""
            }";

            Assert.True(ActivityRealtimeProtocol.TryParseFrame(json, out var frame));
            Assert.Equal(2, frame.Value<int>("v"));
            Assert.Equal("snapshot", frame.Value<string>("type"));
            Assert.Empty(frame["payload"]["items"]);
        }

        [Fact]
        public void FrameParser_RejectsMissingVersionTypeAndMalformedJson()
        {
            Assert.False(ActivityRealtimeProtocol.TryParseFrame("{\"type\":\"snapshot\"}", out _));
            Assert.False(ActivityRealtimeProtocol.TryParseFrame("{\"v\":2}", out _));
            Assert.False(ActivityRealtimeProtocol.TryParseFrame("not-json", out _));
        }
    }
}
