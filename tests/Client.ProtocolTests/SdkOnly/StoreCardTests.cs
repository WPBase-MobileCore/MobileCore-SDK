using System;
using MegaApp.Sdk.Uwp;
using Newtonsoft.Json.Linq;
using Xunit;

public class StoreCardTests
{
    private static readonly DateTimeOffset Issued = new DateTimeOffset(2026, 12, 26, 0, 0, 0, TimeSpan.Zero);

    [Fact]
    public void PortableStoreAppCardUsesOnlyPortable20Fields()
    {
        var wire = StoreCard.ForApp("demo-app", "Demo App", "A sample application.", "GitHub");
        Assert.StartsWith(StoreCard.Prefix, wire);
        var envelope = Envelope(wire);
        Assert.Equal("2.0", (string)envelope["schema_version"]);
        Assert.Equal(6, envelope.Count);
        Assert.Null(envelope["fallback"]);
        Assert.Null(envelope["actions"]);
        Assert.Null(envelope["template_version"]);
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
    public void PortableStoreWishCardRoundTrips()
    {
        var id = Guid.NewGuid();
        var wire = StoreCard.ForWish(id, "Bring app to Windows", "Please bring this app.", "开发中", "demo-app");
        Assert.Equal("2.0", (string)Envelope(wire)["schema_version"]);
        var card = Parse(wire);
        Assert.Equal("store.wish", card.Type);
        Assert.Equal("mobilecore://store/wish/" + id.ToString("D"), card.Link);
        Assert.Equal("https://store.wpbase.org/Wishes/" + id.ToString("D"), card.Web);
        Assert.Equal("开发中", (string)card.Payload["status"]);
        Assert.Equal("demo-app", (string)card.Payload["linked_app_slug"]);
    }

    [Fact]
    public void CanonicalStoreAppCardUsesExplicitRegistryMetadata()
    {
        // Synthetic registry metadata: no first-party registration is assumed by this test.
        var wire = StoreCard.ForAppV21(Registration("store.app", "open_app"), "mobilecore-store-uwp", "demo-app",
            "Demo App", "A sample application.", "Demo Developer", "Tools", "GitHub", Issued);
        var envelope = Envelope(wire);
        Assert.Equal("2.1", (string)envelope["schema_version"]);
        Assert.Equal("1.0.0", (string)envelope["template_version"]);
        Assert.Equal("0123456789abcdef", (string)envelope["template_hash"]);
        Assert.Equal("2026-12-26T00:00:00.0000000+00:00", (string)envelope["issued_at"]);
        Assert.Null(envelope["fallback"]);
        var action = Assert.IsType<JObject>(envelope["actions"][0]);
        Assert.Equal("open_app", (string)action["action_id"]);
        Assert.Equal("在 Store 中打开", (string)action["label"]);
        Assert.Equal("mobilecore://store/app/demo-app", (string)action["uri"]);
        Assert.Null(action["type"]);
        var card = Parse(wire);
        Assert.Equal("mobilecore://store/app/demo-app", card.Link);
        Assert.Equal("https://store.wpbase.org/Apps/demo-app", card.Web);
        Assert.Equal("demo-app", (string)card.Payload["slug"]);
        Assert.Equal("Demo App", (string)card.Payload["name"]);
        Assert.Equal("A sample application.", (string)card.Payload["shortDescription"]);
        Assert.Equal("Demo Developer", (string)card.Payload["developerName"]);
        Assert.Equal("Tools", (string)card.Payload["categoryName"]);
    }

    [Fact]
    public void CanonicalStoreWishCardRoundTrips()
    {
        var id = Guid.NewGuid();
        var wire = StoreCard.ForWishV21(Registration("store.wish", "open_wish"), "mobilecore-social", id,
            "Bring app to Windows", "Please bring this app.", "开发中", "新应用", "工具", "Demo User",
            new[] { "windows-10-desktop" }, "demo-app", "Demo App", Issued);
        var card = Parse(wire);
        Assert.Equal("store.wish", card.Type);
        Assert.Equal("mobilecore://store/wish/" + id.ToString("D"), card.Link);
        Assert.Equal("https://store.wpbase.org/Wishes/" + id.ToString("D"), card.Web);
        Assert.Equal("开发中", (string)card.Payload["statusLabel"]);
        Assert.Equal("demo-app", (string)card.Payload["linkedAppSlug"]);
        Assert.Equal("Demo App", (string)card.Payload["linkedAppName"]);
        Assert.Equal(new[] { "windows-10-desktop" }, card.Payload["targetPlatforms"].ToObject<string[]>());
    }

    [Fact]
    public void CanonicalCardsRejectMissingMetadataAndNonSchemaFields()
    {
        var wire = StoreCard.ForAppV21(Registration("store.app", "open_app"), "mobilecore-store-uwp", "demo-app",
            "Demo App", "Short", "Developer", "Tools", issuedAt: Issued);
        foreach (var field in new[] { "template_version", "template_hash", "issued_at", "actions", "content_ref" })
        {
            var envelope = Envelope(wire);
            envelope.Remove(field);
            Assert.False(PortableCard.TryParse(Serialize(envelope), out _));
        }
        var extra = Envelope(wire);
        extra["fallback"] = new JObject { ["title"] = "Demo App" };
        Assert.False(PortableCard.TryParse(Serialize(extra), out _));
        var typeOnly = Envelope(wire);
        ((JObject)typeOnly["actions"][0]).Remove("label");
        typeOnly["actions"][0]["type"] = "open";
        Assert.False(PortableCard.TryParse(Serialize(typeOnly), out _));
    }

    [Fact]
    public void StoreCardsRejectWrongHostsDeepLinksAndContentMismatch()
    {
        PortableCard card;
        var forgedWeb = StoreCard.ForApp("demo-app", "Demo").Replace("https://store.wpbase.org/Apps/demo-app", "https://evil.example/Apps/demo-app");
        Assert.False(PortableCard.TryParse(forgedWeb, out card));
        var wrongDeep = StoreCard.ForApp("demo-app", "Demo").Replace("mobilecore://store/app/demo-app", "https://evil.example/app/demo-app");
        Assert.False(PortableCard.TryParse(wrongDeep, out card));
        var badSlug = StoreCard.ForApp("demo-app", "Demo").Replace("mobilecore://store/app/demo-app", "mobilecore://store/app/../secret");
        Assert.False(PortableCard.TryParse(badSlug, out card));
        var mismatch = Envelope(StoreCard.ForAppV21(Registration("store.app", "open_app"), "mobilecore-store-uwp", "demo-app",
            "Demo App", "Short", "Developer", "Tools", issuedAt: Issued));
        mismatch["content_ref"]["provider_content_id"] = "another-app";
        Assert.False(PortableCard.TryParse(Serialize(mismatch), out card));
        var badSchema = Envelope(StoreCard.ForApp("demo-app", "Demo"));
        badSchema["schema_version"] = "9.0";
        Assert.False(PortableCard.TryParse(Serialize(badSchema), out card));
    }

    [Fact]
    public void PortableStoreCardsRejectPseudoCanonicalActions()
    {
        var envelope = Envelope(StoreCard.ForApp("demo-app", "Demo"));
        envelope["actions"] = new JArray(new JObject { ["type"] = "open", ["uri"] = "mobilecore://store/app/demo-app" });
        Assert.False(PortableCard.TryParse(Serialize(envelope), out _));
    }

    [Fact]
    public void CanonicalActionsAreAuthoritativeOverPayloadDeepLink()
    {
        var envelope = Envelope(StoreCard.ForAppV21(Registration("store.app", "open_app"), "mobilecore-store-uwp", "demo-app",
            "Demo App", "Short", "Developer", "Tools", issuedAt: Issued));
        envelope["payload"]["deep_link"] = "https://evil.example/app/demo-app";
        var card = Parse(Serialize(envelope));
        Assert.Equal("mobilecore://store/app/demo-app", card.Link);
    }

    [Fact]
    public void CanonicalParserCanPinAuthenticatedRegistryMetadata()
    {
        var registration = Registration("store.app", "open_app");
        var wire = StoreCard.ForAppV21(registration, "mobilecore-store-uwp", "demo-app",
            "Demo App", "Short", "Developer", "Tools", issuedAt: Issued);
        PortableCard card;
        Assert.True(PortableCard.TryParse(wire, registration, out card));
        Assert.Equal("mobilecore://store/app/demo-app", card.Link);
        registration.TemplateHash = "fedcba9876543210";
        Assert.False(PortableCard.TryParse(wire, registration, out card));
        Assert.Null(card);
    }

    [Fact]
    public void CanonicalBuildersRequireRegisteredTemplateAndAction()
    {
        Assert.Throws<ArgumentNullException>(() => StoreCard.ForAppV21(null, "mobilecore-store-uwp", "demo-app", "Demo App", "Short", "Developer", "Tools"));
        Assert.Throws<ArgumentException>(() => StoreCard.ForAppV21(Registration("store.app", "open_app"), "mobilecore-store-uwp", "demo-app", "Demo App", "Short", "Developer", "Tools", actionId: "unregistered"));
        Assert.Throws<ArgumentException>(() => StoreCard.ForAppV21(Registration("store.app", "open_app"), "another-app", "demo-app", "Demo App", "Short", "Developer", "Tools"));
        var missing = Registration("store.app", "open_app");
        missing.TemplateHash = null;
        Assert.Throws<ArgumentException>(() => StoreCard.ForAppV21(missing, "mobilecore-store-uwp", "demo-app", "Demo App", "Short", "Developer", "Tools"));
        missing = Registration("store.app", "open_app");
        missing.Template = null;
        Assert.Throws<ArgumentException>(() => StoreCard.ForAppV21(missing, "mobilecore-store-uwp", "demo-app", "Demo App", "Short", "Developer", "Tools"));
        missing = Registration("store.app", "open_app");
        missing.Template["version"] = "9.9.9";
        Assert.Throws<ArgumentException>(() => StoreCard.ForAppV21(missing, "mobilecore-store-uwp", "demo-app", "Demo App", "Short", "Developer", "Tools"));
    }

    [Fact]
    public void StoreSlugsAndRoutesRequireHyphenatedSegments()
    {
        foreach (var slug in new[] { "demo_app", "-demo", "demo-", "demo--app", "Demo", "demo/app" })
            Assert.Throws<ArgumentException>(() => StoreCard.ForApp(slug, "Demo"));
        Assert.Throws<ArgumentException>(() => StoreRoutes.AppWishes("demo_app"));
        Assert.Equal("/api/v1/apps/demo-app/wishes", StoreRoutes.AppWishes("demo-app"));
        var id = Guid.NewGuid();
        Assert.Equal("/api/v1/apps/" + id.ToString("D") + "/wishes", StoreRoutes.AppWishes(id.ToString("D")));
        Assert.Throws<ArgumentException>(() => UpdateProtocol.StoreUri("demo_app", true));
    }

    [Fact]
    public void LegacyPortable20CardsRemainSupported()
    {
        var wire = PortableCard.Create("petrichor", "petrichor.track", "42", "Rain", "Song", null,
            "https://petrichor.example/track/42", "petrichor://track/42");
        var card = Parse(wire);
        Assert.Equal("petrichor.track", card.Type);
        Assert.Equal("petrichor://track/42", card.Link);
        var unknown = Envelope(wire);
        unknown["schema_version"] = "3.0";
        Assert.False(PortableCard.TryParse(Serialize(unknown), out _));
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
        Assert.Equal(MobileService.Store, ServiceDirectory.Route("/api/v1/apps/demo-app/wishes"));
        Assert.Equal(MobileService.Store, ServiceDirectory.Route("/api/v1/admin/wishes/" + id));
        Assert.Equal(MobileService.Store, ServiceDirectory.Route("/api/v1/developer/ownership-claims"));
        Assert.Equal(MobileService.Store, ServiceDirectory.Route("/api/v1/developer/apps/" + id + "/ownership-claims"));
        Assert.Throws<ArgumentException>(() => StoreRoutes.Wish(Guid.Empty));
        Assert.Throws<ArgumentException>(() => StoreRoutes.Dependency(Guid.Empty));
    }

    private static MegaCardType Registration(string cardType, string actionId)
    {
        return new MegaCardType
        {
            AppId = cardType == "store.app" ? "mobilecore-store-uwp" : "mobilecore-social",
            CardTypeId = cardType,
            ContentTypeId = cardType,
            TemplateVersion = "1.0.0",
            TemplateHash = "0123456789abcdef",
            Template = JObject.Parse("{\"template_id\":\"" + cardType + ".default\",\"version\":\"1.0.0\",\"nodes\":[{\"type\":\"action\",\"action_id\":\"" + actionId + "\"}]}")
        };
    }

    private static JObject Envelope(string wire) => JObject.Parse(wire.Substring(StoreCard.Prefix.Length));
    private static string Serialize(JObject envelope) => StoreCard.Prefix + envelope.ToString(Newtonsoft.Json.Formatting.None);

    private static PortableCard Parse(string wire)
    {
        PortableCard card;
        Assert.True(PortableCard.TryParse(wire, out card));
        return card;
    }
}
