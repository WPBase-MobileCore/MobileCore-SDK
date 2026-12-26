using System;
using MegaApp.Sdk.Uwp;
using Newtonsoft.Json.Linq;
using Xunit;

public class StoreCardTests
{
    [Fact]
    public void StoreAppCardRoundTripsWithDeepAndWebFallback()
    {
        var wire = StoreCard.ForApp("demo-app", "Demo App", "A sample application.", "GitHub");
        Assert.StartsWith(StoreCard.Prefix, wire);
        PortableCard card;
        Assert.True(PortableCard.TryParse(wire, out card));
        Assert.Equal("store.app", card.Type);
        Assert.Equal("Demo App", card.Title);
        Assert.Equal("mobilecore://store/app/demo-app", card.Link);
        Assert.Equal("https://store.wpbase.org/Apps/demo-app", card.Web);
        Assert.Equal("A sample application.", card.Description);
        Assert.True(DeepLinkValidator.TryValidate(card.Link, out _));
        Assert.Equal("https://store.wpbase.org/Apps/demo-app#versions", UpdateProtocol.StoreUri("demo-app", true).AbsoluteUri);
    }

    [Fact]
    public void StoreWishCardRoundTripsWithSchema21()
    {
        var id = Guid.NewGuid();
        var wire = StoreCard.ForWish(id, "Bring app to Windows", "Please bring this app.", "开发中", "demo-app");
        var card = Parse(wire);
        Assert.Equal("store.wish", card.Type);
        Assert.Equal("mobilecore://store/wish/" + id.ToString("D"), card.Link);
        Assert.Equal("https://store.wpbase.org/Wishes/" + id.ToString("D"), card.Web);
        Assert.Equal("开发中", (string)card.Payload["status"]);
        Assert.Equal("demo-app", (string)card.Payload["linked_app_slug"]);
    }

    [Fact]
    public void StoreCardsRejectWrongHostsCustomDeepLinksAndMissingFallback()
    {
        PortableCard card;
        var forgedWeb = StoreCard.ForApp("demo", "Demo").Replace("https://store.wpbase.org/Apps/demo", "https://evil.example/Apps/demo");
        Assert.True(PortableCard.TryParse(forgedWeb, out card));
        Assert.Equal("https://store.wpbase.org/Apps/demo", card.Web);
        var wrongDeep = StoreCard.ForApp("demo", "Demo").Replace("mobilecore://store/app/demo", "https://evil.example/app/demo");
        Assert.True(PortableCard.TryParse(wrongDeep, out card));
        Assert.Null(card.Link);
        Assert.Equal("https://store.wpbase.org/Apps/demo", card.Web);
        var badSlug = StoreCard.ForApp("demo", "Demo").Replace("mobilecore://store/app/demo", "mobilecore://store/app/../secret");
        Assert.True(PortableCard.TryParse(badSlug, out card));
        Assert.Null(card.Link);
        var missingFallback = StoreCard.ForApp("demo", "Demo")
            .Replace("https://store.wpbase.org/Apps/demo", "https://evil.example/Apps/demo")
            .Replace("mobilecore://store/app/demo", "mobilecore://store/app/../secret");
        Assert.False(PortableCard.TryParse(missingFallback, out card));
        var badSchema = StoreCard.ForApp("demo", "Demo").Replace("\"schema_version\":\"2.1\"", "\"schema_version\":\"9.0\"");
        Assert.True(PortableCard.TryParse(badSchema, out card));
        Assert.Null(card.Link);
    }

    [Fact]
    public void StoreRoutesAndServiceDirectoryUseStore()
    {
        var id = Guid.NewGuid();
        Assert.Equal("/api/v1/wishes", StoreRoutes.Wishes);
        Assert.Equal("/api/v1/wishes/" + id.ToString("D") + "/likes", StoreRoutes.WishLikes(id));
        Assert.Equal(MobileService.Store, ServiceDirectory.Route("/api/v1/wishes?sort=hot"));
        Assert.Equal(MobileService.Store, ServiceDirectory.Route(StoreRoutes.Wish(id)));
        Assert.Equal(MobileService.Store, ServiceDirectory.Route("/api/v1/dependencies"));
        Assert.Equal(MobileService.Store, ServiceDirectory.Route(StoreRoutes.DependencyDownload(Guid.NewGuid())));
        Assert.Equal(MobileService.Store, ServiceDirectory.Route("/api/v1/categories"));
        Assert.Equal(MobileService.Store, ServiceDirectory.Route("/api/v1/apps/demo/wishes"));
        Assert.Equal(MobileService.Store, ServiceDirectory.Route("/api/v1/admin/wishes/" + id));
        Assert.Throws<ArgumentException>(() => StoreRoutes.Wish(Guid.Empty));
        Assert.Throws<ArgumentException>(() => StoreRoutes.Dependency(Guid.Empty));
    }

    private static PortableCard Parse(string wire)
    {
        PortableCard card;
        Assert.True(PortableCard.TryParse(wire, out card));
        return card;
    }
}
