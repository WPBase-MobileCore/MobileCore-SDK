using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using MegaApp.Sdk.Uwp;
using Newtonsoft.Json.Linq;
using Xunit;

public class DynamicCardSdkTests
{
    private static JObject LoadFixtures()
    {
        var path = Path.Combine(AppContext.BaseDirectory, "dynamic-card-conformance.v2.json");
        Assert.True(File.Exists(path), "Missing shared conformance fixture at " + path);
        return JObject.Parse(File.ReadAllText(path));
    }

    [Fact]
    public void PinnedTemplatesAndValidFixtureTemplatesPassHashAndSchemaVerification()
    {
        var root = LoadFixtures();
        var pinned = (JObject)root["pinned_first_party_templates"];
        foreach (var prop in pinned.Properties())
        {
            var raw = (string)prop.Value["raw_json"];
            var hash = (string)prop.Value["expected_hash"];
            var version = (string)prop.Value["expected_version"];
            Assert.Equal(hash, DynamicCardProtocol.ComputeTemplateHash(raw));
            Assert.True(DynamicCardProtocol.TryValidateTemplate(JObject.Parse(raw), raw, version, hash, out var err), err);
        }

        foreach (var item in root["valid_templates"].OfType<JObject>())
        {
            var raw = (string)item["raw_json"];
            var hash = (string)item["expected_hash"];
            Assert.Equal(hash, DynamicCardProtocol.ComputeTemplateHash(raw));
            Assert.True(DynamicCardProtocol.TryValidateTemplate(JObject.Parse(raw), raw, null, hash, out var err), err);
        }

        foreach (var item in root["invalid_templates"].OfType<JObject>())
        {
            var raw = (string)item["raw_json"];
            Assert.False(DynamicCardProtocol.TryValidateTemplate(JObject.Parse(raw), raw, null, null, out _),
                "Expected invalid template to be rejected: " + (string)item["name"]);
        }
    }

    [Fact]
    public void TemplateBuilderBuildsValidProtocolV2AllComponentTemplate()
    {
        var builder = new DynamicCardTemplateBuilder("acme.demo.v2", "2.0.0", 2)
            .AddStack("horizontal", 8, row => row
                .AddIcon("location", "md", "accent")
                .AddText("city", style: "title", weight: "bold", maxLines: 1)
                .AddBadge("condition", tone: "accent"), align: "center")
            .AddDivider()
            .AddGrid(2, 8, grid => grid
                .AddMetric("温度", "tempC", "°C", "accent")
                .AddMetric("湿度", "humidity", "%", "default"))
            .AddKeyValue("空气质量", "aqiLabel", "success")
            .AddProgress("uvIndex", 0, 11, "紫外线", "warning")
            .AddSpacer("sm")
            .AddAvatar("station.avatarUrl", "station.name", "sm")
            .AddImage("heroUrl", aspect: "wide", radius: "md")
            .AddImageGallery("radarImages", columns: 2, maxItems: 2)
            .AddAction("open_forecast", "打开预报", style: "primary", icon: "open");

        var template = builder.Build();
        var hash = builder.ComputeHash();
        Assert.Equal(16, hash.Length);
        Assert.True(DynamicCardProtocol.TryValidateTemplate(template, builder.ToJson(), "2.0.0", hash, out var err), err);
    }

    [Fact]
    public void GenericDynamicCardBuilderWorksForThirdPartyCardWithoutDedicatedSdkClass()
    {
        var root = LoadFixtures();
        var scenario = (JObject)root["zero_client_update_scenario"];
        var v2Raw = (string)scenario["v2_template_raw"];
        var v2Hash = (string)scenario["v2_template_hash"];

        var registration = new MegaCardType
        {
            AppId = (string)scenario["app_id"],
            Name = (string)scenario["app_name"],
            CardTypeId = (string)scenario["card_type_id"],
            ContentTypeId = (string)scenario["content_type_id"],
            TemplateVersion = "2.0.0",
            TemplateHash = v2Hash,
            Template = JObject.Parse(v2Raw),
            RawTemplateJson = v2Raw,
            ProtocolVersion = 2,
            Status = "active",
            CacheTtlSeconds = 300,
            ProtocolUris = scenario["protocol_uris"].Values<string>().ToArray(),
            AllowedDomains = scenario["allowed_domains"].Values<string>().ToArray(),
            AllowedActions = new[] { "open_app", "open_url", "copy" }
        };

        var cardBuilder = DynamicCardBuilder.ForRegistration(registration, "wuhan-2026-12-26")
            .WithPayload(p => p
                .Set("city", "武汉")
                .Set("condition", "晴转多云")
                .Set("tempC", 23)
                .Set("humidity", 54)
                .Set("uvIndex", 5)
                .SetObject("station", s => s.Set("name", "东湖观测站"))
                .SetList("radarImages", new[] { "https://weather.acme.example/radar/wuhan-1.png" }))
            .WithFallback("武汉 · 晴转多云 23°C", "https://weather.acme.example/forecast/wuhan")
            .WithAction("open_forecast", "查看完整预报", "acmeweather://forecast/wuhan", "open_app", true, "https://weather.acme.example/forecast/wuhan")
            .WithAction("copy_link", "复制链接", "https://weather.acme.example/forecast/wuhan", "copy");

        var wire = cardBuilder.BuildWire(new DateTimeOffset(2026, 12, 26, 8, 0, 0, TimeSpan.Zero));
        Assert.True(DynamicCardProtocol.TryParseCardEnvelope(wire, registration, out var parsed, out var err), err);
        Assert.Equal("acme-weather", parsed.AppId);
        Assert.Equal("weather.forecast", parsed.CardTypeId);
        Assert.Equal(v2Hash, parsed.TemplateHash);
        Assert.Equal(2, parsed.Actions.Count);

        // PortableCard also accepts verified third-party Card 2.1 registration
        Assert.True(PortableCard.TryParse(wire, registration, out var portable));
        Assert.Equal("acmeweather://forecast/wuhan", portable.Link);

        // Unregistered action ID or unauthorized scheme is rejected
        Assert.Throws<ArgumentException>(() =>
            cardBuilder.WithAction("undeclared_action", "Bad", "acmeweather://forecast/wuhan", "open_app"));
        Assert.Throws<ArgumentException>(() =>
            cardBuilder.WithAction("open_forecast", "Evil", "evilapp://steal", "open_app"));
        Assert.Throws<ArgumentException>(() =>
            cardBuilder.WithAction("copy_link", "Phishing", "https://evil.example/phish", "copy"));
    }

    [Fact]
    public void SecurityActionVectorsMatchSharedConformanceFixtures()
    {
        var root = LoadFixtures();
        foreach (var item in root["security_action_vectors"].OfType<JObject>())
        {
            var name = (string)item["name"];
            var uri = (string)item["uri"];
            var protocols = item["protocols"].Values<string>().ToArray();
            var domains = item["allowed_domains"].Values<string>().ToArray();
            var expected = item.Value<bool>("expected_allowed");
            var actual = DynamicCardProtocol.TryValidateActionUri(uri, null, protocols, domains, out _);
            Assert.True(expected == actual, "Vector mismatch for " + name + ": expected " + expected + ", got " + actual);
        }
    }

    [Fact]
    public async Task MegaClientFetchesVerifiedCardTypePublishesShareAndLinksActivity()
    {
        var root = LoadFixtures();
        var scenario = (JObject)root["zero_client_update_scenario"];
        var v2Raw = (string)scenario["v2_template_raw"];
        var v2Hash = (string)scenario["v2_template_hash"];

        var requests = new List<string>();
        var transport = new FakeApiTransport((method, url, body) =>
        {
            requests.Add(method + " " + new Uri(url).PathAndQuery);
            if (method == "GET" && url.Contains("/api/v2/cards/acme-weather/weather.forecast"))
            {
                return new MegaApiResponse(
                    200,
                    "{\"app_id\":\"acme-weather\",\"name\":\"Acme Weather Station\",\"card_type_id\":\"weather.forecast\",\"content_type_id\":\"weather.forecast\",\"template_version\":\"2.0.0\",\"template_hash\":\"" + v2Hash + "\",\"protocol_version\":2,\"status\":\"active\",\"cache_ttl_seconds\":300,\"protocol_uris\":[\"acmeweather://\"],\"allowed_domains\":[\"weather.acme.example\"],\"allowed_actions\":[\"open_app\",\"copy\"],\"template\":" + v2Raw + "}");
            }
            if (method == "PUT" && url.EndsWith("/api/v2/content", StringComparison.Ordinal))
            {
                return new MegaApiResponse(200, "{\"status\":\"ok\"}");
            }
            if (method == "POST" && url.EndsWith("/api/v2/shares", StringComparison.Ordinal))
            {
                return new MegaApiResponse(
                    201,
                    "{\"share_ref\":\"draft_aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa\",\"app_id\":\"acme-weather\",\"card_type_id\":\"weather.forecast\",\"channel\":\"draft\",\"audience\":\"friends\"}");
            }
            if (method == "POST" && url.EndsWith("/api/v2/activities/live", StringComparison.Ordinal))
            {
                return new MegaApiResponse(
                    200,
                    "{\"activity_id\":\"11111111-1111-4111-8111-111111111111\",\"app_id\":\"acme-weather\",\"activity_type_id\":\"weather.watching\",\"state\":\"active\"}");
            }
            if (method == "GET" && url.EndsWith("/api/v2/activities/live/11111111-1111-4111-8111-111111111111", StringComparison.Ordinal))
            {
                return new MegaApiResponse(
                    200,
                    "{\"activity_id\":\"11111111-1111-4111-8111-111111111111\",\"app_id\":\"acme-weather\",\"activity_type_id\":\"weather.watching\",\"state\":\"active\"}");
            }
            return new MegaApiResponse(404, "{}");
        });

        var tokenStore = new InMemoryTokenStore(new OAuthTokenSet(
            "token-123",
            "refresh-123",
            3600,
            "Bearer",
            "content.share activity.write",
            "consent-1",
            DateTimeOffset.UtcNow.AddHours(1)));
        using (var client = new MegaClient(
            new MegaClientOptions { ApiBaseUrl = "http://127.0.0.1:5000", AllowInsecureTransport = true, ClientId = "acme-weather", RedirectUri = "acmeweather://auth" },
            transport,
            tokenStore,
            new StubBrowserLauncher()))
        {
            var cardType = await client.GetCardTypeAsync("acme-weather", "weather.forecast", CancellationToken.None);
            Assert.NotNull(cardType);
            Assert.Equal(v2Raw, cardType.RawTemplateJson);
            Assert.True(DynamicCardProtocol.TryVerifyCardType(cardType, out var err), err);

            var builder = DynamicCardBuilder.ForRegistration(cardType, "wuhan-now")
                .WithPayload(p => p.Set("city", "武汉").Set("condition", "晴").Set("tempC", 23))
                .WithFallback("武汉 · 晴 23°C", "https://weather.acme.example/forecast/wuhan")
                .WithAction("open_forecast", "查看完整预报", "acmeweather://forecast/wuhan", "open_app", true, "https://weather.acme.example/forecast/wuhan");

            var published = await client.PublishDynamicCardShareAsync(builder, "draft", "friends", null, CancellationToken.None);
            Assert.Equal("draft_aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa", published.Share.ShareRef);
            Assert.True(ShareEnvelope.TryParse(published.ShareEnvelopeJson, out var shareEnv));
            Assert.Equal("acme-weather", shareEnv.SourceAppId);

            var activity = await client.PublishDynamicCardActivityAsync(builder, "weather.watching", "act-1", "lumia-950", false, CancellationToken.None);
            Assert.Equal("active", activity.State);

            var fetchedLive = await client.GetLiveActivityAsync(Guid.Parse("11111111-1111-4111-8111-111111111111"), CancellationToken.None);
            Assert.Equal("active", fetchedLive.State);

            Assert.Contains("GET /api/v2/cards/acme-weather/weather.forecast?protocol_version=2", requests);
            Assert.Contains("PUT /api/v2/content", requests);
            Assert.Contains("POST /api/v2/shares", requests);
            Assert.Contains("POST /api/v2/activities/live", requests);
            Assert.Contains("GET /api/v2/activities/live/11111111-1111-4111-8111-111111111111", requests);
        }
    }

    private sealed class FakeApiTransport : IMegaApiTransport
    {
        private readonly Func<string, string, string, MegaApiResponse> _handler;
        public FakeApiTransport(Func<string, string, string, MegaApiResponse> handler) { _handler = handler; }
        public Task<MegaApiResponse> SendAsync(string method, string url, string accessToken, string body, CancellationToken cancellationToken) =>
            Task.FromResult(_handler(method, url, body));
    }

    private sealed class InMemoryTokenStore : IOAuthTokenStore
    {
        private OAuthTokenSet _token;
        public InMemoryTokenStore(OAuthTokenSet token) { _token = token; }
        public Task<OAuthTokenSet> LoadAsync() => Task.FromResult(_token);
        public Task SaveAsync(OAuthTokenSet tokens) { _token = tokens; return Task.CompletedTask; }
        public Task ClearAsync() { _token = null; return Task.CompletedTask; }
    }

    private sealed class StubBrowserLauncher : IOAuthBrowserLauncher
    {
        public Task<bool> LaunchAsync(Uri uri) => Task.FromResult(true);
    }
}
