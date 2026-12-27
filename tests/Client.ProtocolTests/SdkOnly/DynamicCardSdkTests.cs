using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using MegaApp.Sdk.Uwp;
using Newtonsoft.Json;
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

    [Fact]
    public void CardTypeReadsActionPolicyObjectsAndLegacyStringArrays()
    {
        var policies = JsonConvert.DeserializeObject<MegaCardType>("{\"allowed_actions\":[" +
            "{\"action_id\":\"open_forecast\",\"kind\":\"open_app\",\"fallback_web\":true," +
            "\"allowed_schemes\":[\"acmeweather://\"],\"allowed_domains\":[\"weather.acme.example\"]}]}");
        var policy = Assert.Single(policies.ActionPolicies);
        Assert.Equal("open_forecast", policy.ActionId);
        Assert.Equal("open_app", policy.Kind);
        Assert.True(policy.FallbackWeb);
        Assert.Equal(new[] { "acmeweather://" }, policy.AllowedSchemes);
        Assert.Equal(new[] { "weather.acme.example" }, policy.AllowedDomains);
        Assert.Equal(new[] { "open_app" }, policies.AllowedActions);

        var roundTrip = JsonConvert.DeserializeObject<MegaCardType>(JsonConvert.SerializeObject(policies));
        Assert.Equal("open_forecast", Assert.Single(roundTrip.ActionPolicies).ActionId);
        Assert.Equal(new[] { "open_app" }, roundTrip.AllowedActions);

        var legacy = JsonConvert.DeserializeObject<MegaCardType>("{\"allowed_actions\":[\"open_app\",\"copy\"]}");
        Assert.Equal(new[] { "open_app", "copy" }, legacy.AllowedActions);
        Assert.Equal(new[] { "open_app", "copy" }, legacy.ActionPolicies.Select(item => item.Kind));
        Assert.Equal("[\"open_app\",\"copy\"]",
            JObject.Parse(JsonConvert.SerializeObject(legacy))["allowed_actions"].ToString(Formatting.None));

        var projected = new MegaCardType { AllowedActions = new[] { "open_url" } };
        Assert.Equal("open_url", Assert.Single(projected.ActionPolicies).Kind);
    }

    [Fact]
    public void ActionPolicyObjectsConstrainIdKindSchemeDomainAndFallback()
    {
        var registration = CreateWeatherRegistration();
        registration.ProtocolUris = registration.ProtocolUris.Concat(new[] { "otherapp://" }).ToArray();
        registration.AllowedDomains = registration.AllowedDomains.Concat(new[] { "evil.example" }).ToArray();
        registration.ActionPolicies = new[]
        {
            new MegaCardActionPolicy
            {
                ActionId = "open_forecast", Kind = "open_app", FallbackWeb = true,
                AllowedSchemes = new[] { "acmeweather://" }, AllowedDomains = new[] { "weather.acme.example" }
            },
            new MegaCardActionPolicy { ActionId = "copy_link", Kind = "copy", FallbackWeb = false }
        };
        var builder = DynamicCardBuilder.ForRegistration(registration, "policy-test");
        builder.WithAction("open_forecast", "打开", "acmeweather://forecast/wuhan", "open_app", true,
            "https://weather.acme.example/forecast/wuhan");
        builder.WithAction("open_forecast", "省略类型", "acmeweather://forecast/wuhan");
        Assert.Throws<ArgumentException>(() => builder.WithAction("open_forecast", "错误类型", "acmeweather://forecast/wuhan", "copy"));
        Assert.Throws<ArgumentException>(() => builder.WithAction("open_forecast", "错误协议", "otherapp://forecast/wuhan", "open_app"));
        Assert.Throws<ArgumentException>(() => builder.WithAction("open_forecast", "错误回退", "acmeweather://forecast/wuhan", "open_app", true,
            "https://evil.example/forecast"));
        Assert.Throws<ArgumentException>(() => builder.WithAction("copy_link", "禁止回退", "https://weather.acme.example/forecast/wuhan", "copy", false,
            "https://weather.acme.example/forecast/wuhan"));
    }

    [Fact]
    public void CanonicalEnvelopeRejectsUnknownMissingMalformedAndMisorderedFields()
    {
        var registration = CreateWeatherRegistration();
        var wire = BuildCanonicalWire(registration);
        Assert.True(DynamicCardProtocol.TryParseCardEnvelope(wire, registration, out _, out var validError), validError);

        Action<JObject>[] invalidCards =
        {
            card => card["unexpected"] = true,
            card => card.Remove("payload"),
            card => card.Remove("issued_at"),
            card => card["issued_at"] = "not-a-time",
            card => card["issued_at"] = DateTimeOffset.UtcNow.AddHours(1).ToString("o"),
            card => card["expires_at"] = (string)card["issued_at"],
            card => ((JObject)card["content_ref"])["unexpected"] = true,
            card => card["content_ref"]["owner_user_id"] = "not-a-guid",
            card => card["payload"] = "not-an-object",
            card => card["fallback_title"] = new string('x', 201),
            card => ((JObject)card["actions"][0])["unexpected"] = true,
            card => ((JObject)card["actions"][0]).Remove("label"),
            card => ((JObject)card["actions"][0])["label"] = new string('x', 81),
            card => ((JObject)card["actions"][0])["requires_installed_app"] = "yes",
            card => ((JObject)card["actions"][0])["kind"] = "launch_now",
            card => ((JObject)card["actions"][0])["fallback_url"] = "http://weather.acme.example/fallback"
        };
        foreach (var mutate in invalidCards)
        {
            var card = CardObject(wire);
            mutate(card);
            Assert.False(DynamicCardProtocol.TryParseCardEnvelope(card.ToString(Formatting.None), registration, out _, out var error), error);
        }

        var duplicate = wire.Replace("\"schema_version\":\"2.1\"", "\"schema_version\":\"2.0\",\"schema_version\":\"2.1\"");
        Assert.False(DynamicCardProtocol.TryParseCardEnvelope(duplicate, registration, out _, out _));
    }

    [Fact]
    public void CanonicalEnvelopeRequiresRegistrationForCustomSchemesButKeepsLegacyCard20Parsing()
    {
        var registration = CreateWeatherRegistration();
        var wire = BuildCanonicalWire(registration);
        Assert.False(DynamicCardProtocol.TryParseCardEnvelope(wire, null, out _, out var unregisteredError));
        Assert.Contains("registered policy", unregisteredError);

        var legacy = new JObject
        {
            ["schema_version"] = "2.0", ["app_id"] = "acme-weather", ["card_type_id"] = "weather.forecast",
            ["fallback_title"] = "Legacy card"
        };
        Assert.True(DynamicCardProtocol.TryParseCardEnvelope(legacy.ToString(Formatting.None), null, out _, out var legacyError), legacyError);
    }

    [Fact]
    public void AppRegistryCardTemplateReferenceResolvesToDeclaredSchemaDefinition()
    {
        var registry = LoadSchema("app-registry.schema.json");
        var reference = (string)registry["$defs"]["cardTypeDefinition"]["properties"]["template"]["$ref"];
        var parts = reference.Split('#');
        Assert.Equal("content-card.schema.json", parts[0]);
        var target = LoadSchema(parts[0]);
        foreach (var segment in parts[1].TrimStart('/').Split('/'))
            target = (JObject)target[segment];
        Assert.Equal("object", (string)target["type"]);
        Assert.NotNull(target["properties"]["nodes"]);

        var common = LoadSchema("common.schema.json");
        var action = common["$defs"]["deepLinkAction"];
        Assert.NotNull(action["properties"]["kind"]);
        Assert.NotNull(action["properties"]["fallback_url"]);
    }

    private static JObject LoadSchema(string name)
    {
        var path = Path.Combine(AppContext.BaseDirectory, name);
        Assert.True(File.Exists(path), "Missing schema at " + path);
        return JObject.Parse(File.ReadAllText(path));
    }

    private static MegaCardType CreateWeatherRegistration()
    {
        var scenario = (JObject)LoadFixtures()["zero_client_update_scenario"];
        var raw = (string)scenario["v2_template_raw"];
        return new MegaCardType
        {
            AppId = (string)scenario["app_id"], CardTypeId = (string)scenario["card_type_id"],
            ContentTypeId = (string)scenario["content_type_id"], TemplateVersion = "2.0.0",
            TemplateHash = (string)scenario["v2_template_hash"], Template = JObject.Parse(raw), RawTemplateJson = raw,
            ProtocolVersion = 2, Status = "active", CacheTtlSeconds = 300,
            ProtocolUris = scenario["protocol_uris"].Values<string>().ToArray(),
            AllowedDomains = scenario["allowed_domains"].Values<string>().ToArray()
        };
    }

    private static string BuildCanonicalWire(MegaCardType registration) =>
        DynamicCardBuilder.ForRegistration(registration, "strict-test")
            .WithPayload(payload => payload.Set("city", "武汉"))
            .WithFallback("武汉", "https://weather.acme.example/forecast/wuhan")
            .WithAction("open_forecast", "打开预报", "acmeweather://forecast/wuhan", "open_app", true,
                "https://weather.acme.example/forecast/wuhan")
            .BuildWire(DateTimeOffset.UtcNow.AddMinutes(-1));

    private static JObject CardObject(string wire) =>
        JObject.Parse(wire.Substring(PortableCard.Marker.Length));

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
