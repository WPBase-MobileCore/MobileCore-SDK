using MegaApp.Sdk.Uwp;
using Xunit;

namespace MegaApp.Client.Core.Tests
{
    public sealed class ShareEnvelopeTests
    {
        [Fact]
        public void ShareEnvelope_ParsesVersionedOpaqueReference()
        {
            const string json = @"{
              ""schema_version"": ""2.0"",
              ""share_ref"": ""abcdefghijklmnopqrstuvwxyz123456"",
              ""source_app_id"": ""petrichor"",
              ""fallback_title"": ""Rain"",
              ""fallback_url"": null
            }";

            Assert.True(ShareEnvelope.TryParse(json, out var envelope));
            Assert.Equal("abcdefghijklmnopqrstuvwxyz123456", envelope.ShareRef);
            Assert.Equal("Rain", envelope.FallbackTitle);
        }

        [Fact]
        public void ShareEnvelope_RejectsShortReferenceUnsafeUrlAndWrongVersion()
        {
            Assert.False(ShareEnvelope.TryParse("{\"schema_version\":\"2.0\",\"share_ref\":\"short\",\"source_app_id\":\"petrichor\",\"fallback_title\":\"Rain\"}", out _));
            Assert.False(ShareEnvelope.TryParse("{\"schema_version\":\"1.0\",\"share_ref\":\"abcdefghijklmnopqrstuvwxyz123456\",\"source_app_id\":\"petrichor\",\"fallback_title\":\"Rain\"}", out _));
            Assert.False(ShareEnvelope.TryParse("{\"schema_version\":\"2.0\",\"share_ref\":\"abcdefghijklmnopqrstuvwxyz123456\",\"source_app_id\":\"petrichor\",\"fallback_title\":\"Rain\",\"fallback_url\":\"petrichor://track/../secret\"}", out _));
        }
    }
}
