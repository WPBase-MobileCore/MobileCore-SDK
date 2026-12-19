using MegaApp.Sdk.Uwp;
using System;
using Xunit;

public class SocialRoutesTests
{
    [Fact]
    public void RoutesStayOnSocialAndEscapeQueries()
    {
        var id = Guid.NewGuid();
        Assert.Equal(MobileService.Identity, ServiceDirectory.Route("/api/v1/users/search?q=alice"));
        Assert.Equal(MobileService.Identity, ServiceDirectory.Route("/api/v1/users/" + id));
        Assert.Equal(MobileService.Social, ServiceDirectory.Route("/api/v1/users/" + id + "/posts"));
        Assert.Equal(MobileService.Social, ServiceDirectory.Route("/api/v1/users/" + id + "/friend-requests"));
        var search = SocialRoutes.HistorySearch(id, "a&kind=file", "image", 42);
        Assert.EndsWith("?q=a%26kind%3Dfile&kind=image&before=42", search);
        Assert.Equal(MobileService.Social, ServiceDirectory.Route(search));
        Assert.Equal(MobileService.Social, ServiceDirectory.Route(SocialRoutes.Movement + "steps"));
        Assert.Equal("wss", SocialRoutes.CallMedia("https://social.example", id).Scheme);
        Assert.Throws<ArgumentException>(() => SocialRoutes.CallMedia("http://social.example", id));
        Assert.Throws<ArgumentException>(() => SocialRoutes.HistorySearch(id, "", "photo"));
    }
}
