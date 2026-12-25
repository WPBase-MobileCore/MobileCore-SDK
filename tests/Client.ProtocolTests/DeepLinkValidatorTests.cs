using MegaApp.Sdk.Uwp;
using Xunit;

namespace MegaApp.Client.Core.Tests
{
    public sealed class DeepLinkValidatorTests
    {
        [Fact]
        public void DeepLink_AcceptsRegisteredCustomScheme()
        {
            Assert.True(DeepLinkValidator.TryValidate("petrichor://track/track-123", out var normalized));
            Assert.Equal("petrichor://track/track-123", normalized);
        }

        [Fact]
        public void DeepLink_RejectsTraversalUserInfoRelativeAndControlCharacters()
        {
            Assert.False(DeepLinkValidator.TryValidate("petrichor://track/../secret", out _));
            Assert.False(DeepLinkValidator.TryValidate("petrichor://user@host/track", out _));
            Assert.False(DeepLinkValidator.TryValidate("/track/track-123", out _));
            Assert.False(DeepLinkValidator.TryValidate("file:///track/track-123", out _));
            Assert.False(DeepLinkValidator.TryValidate("petrichor://track/%2e%2e/secret", out _));
            Assert.False(DeepLinkValidator.TryValidate("petrichor://track/secret%0a", out _));
            Assert.False(DeepLinkValidator.TryValidate("petrichor://track/track-123\r\n", out _));
        }
    }
}
