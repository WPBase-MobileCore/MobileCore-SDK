using System;
using System.Linq;
using MegaApp.Sdk.Uwp;
using Newtonsoft.Json.Linq;
using Xunit;

namespace MegaApp.Client.Core.Tests
{
    public sealed class UpdateProtocolTests
    {
        private const string Name = "MobileCore.Demo";
        private const string Publisher = "CN=Demo";
        private static readonly Version Installed = new Version("1.0.0.2");
        private static JObject Release(string version, string minimum, string channel = "Stable", string arch = "ARM")
        {
            return new JObject
            {
                ["identityName"] = Name, ["applicationSlug"] = "demo", ["latestVersion"] = version,
                ["installedVersion"] = Installed.ToString(), ["architecture"] = arch, ["channel"] = channel,
                ["package"] = new JObject
                {
                    ["id"] = Guid.NewGuid().ToString(), ["identityName"] = Name, ["architecture"] = arch,
                    ["publisher"] = Publisher, ["version"] = version, ["minSystemVersion"] = minimum
                }
            };
        }

        private static UpdateResult Select(UpdateChannel channel, params JObject[] items) =>
            UpdateProtocol.Select(new JObject { ["items"] = new JArray(items.Cast<object>()) }.ToString(),
                Name, Installed, "arm", "10.0.10586.0", Publisher, channel);

        [Fact]
        public void PicksHighestCompatibleReleaseIncludingOlderVersionsAcrossChannels()
        {
            var entries = new[]
            {
                Release("2.0.0.0", "10.0.14393.0"),
                Release("1.0.0.9", "10.0.10240.0"),
                Release("1.0.0.10", "10.0.10586.0", "Beta"),
                Release("1.0.0.11", "10.0.10240.0", "Stable", "x86")
            };
            Assert.Equal("1.0.0.9", Select(UpdateChannel.Stable, entries).Version);
            Assert.Equal("1.0.0.10", Select(UpdateChannel.Beta, entries).Version);
        }

        [Theory]
        [InlineData("publisher", "CN=Wrong")]
        [InlineData("id", "not-an-id")]
        [InlineData("version", "3.1.0.0")]
        [InlineData("identityName", "Other")]
        [InlineData("maxSystemVersion", "10.0.10240.0")]
        [InlineData("architecture", "ARM64")]
        public void DiscardsUnrelatedOrIncompatiblePackages(string key, string value)
        {
            var entry = Release("2.0.0.0", "10.0.10240.0");
            entry["package"][key] = value;
            Assert.Null(Select(UpdateChannel.Stable, entry));
        }

        [Fact]
        public void RequestIncludesPublisherAndOptionalRolloutDevice()
        {
            var device = Guid.NewGuid();
            var body = JObject.Parse(UpdateProtocol.CreateRequest(Name, Installed, "x86", "10.0.10240.0", Publisher, UpdateChannel.Beta, device));
            Assert.Equal("Beta", (string)body["channel"]);
            Assert.Equal(device.ToString(), (string)body["deviceId"]);
            Assert.Equal(Publisher, (string)body["installedPackages"][0]["publisher"]);
        }

        private static UpdateResult ForFamily(string family, params JObject[] entries) =>
            UpdateProtocol.Select(new JObject { ["items"] = new JArray(entries.Cast<object>()) }.ToString(),
                Name, Installed, "arm", "10.0.10586.0", Publisher, UpdateChannel.Stable, family);

        private static JObject Family(string name, string min) =>
            new JObject { ["name"] = name, ["minVersion"] = min, ["maxVersionTested"] = "10.0.10240.0" };

        [Theory]
        [InlineData("Windows.Mobile")]
        [InlineData("Windows.Desktop")]
        [InlineData("Windows.Universal")]
        public void OptionalFamilyPreservesLegacyRequestAndExistingRolloutDevice(string family)
        {
            var device = Guid.NewGuid();
            var old = JObject.Parse(UpdateProtocol.CreateRequest(Name, Installed, "arm", "10.0.10586.0", Publisher, UpdateChannel.Stable, device));
            Assert.Null(old["deviceFamily"]);
            var request = JObject.Parse(UpdateProtocol.CreateRequest(Name, Installed, "arm", "10.0.10586.0", Publisher, UpdateChannel.Stable, device, family));
            Assert.Equal(family, (string)request["deviceFamily"]);
            request.Remove("deviceFamily");
            Assert.True(JToken.DeepEquals(old, request));
        }

        [Fact]
        public void FamilyMinimumOverridesGeneralFloorAndMaxVersionTestedIsNotAnUpperBound()
        {
            var item = Release("2.0.0.0", "10.0.15063.0");
            item["package"]["targetDeviceFamilies"] = new JArray(
                Family("Windows.Universal", "10.0.15063.0"), Family("Windows.Mobile", "10.0.10240.0"));
            item["package"]["bundleVersion"] = "9.9.9.9";
            var selected = ForFamily("Windows.Mobile", item);
            Assert.Equal("10.0.10240.0", selected.MinimumSystemVersion);
            Assert.Equal("2.0.0.0", selected.Version);
            Assert.Null(Select(UpdateChannel.Stable, item));
            Assert.Null(ForFamily("Windows.Desktop", item));
            item["package"]["maxSystemVersion"] = "10.0.10240.0";
            Assert.Null(ForFamily("Windows.Mobile", item));
        }

        [Fact]
        public void SpecificFamilyTooNewFallsBackToOlderReleaseInsteadOfUniversalFloor()
        {
            var newest = Release("3.0.0.0", "10.0.10240.0");
            newest["package"]["targetDeviceFamilies"] = new JArray(
                Family("Windows.Mobile", "10.0.14393.0"), Family("Windows.Universal", "10.0.10240.0"));
            var older = Release("2.0.0.0", "10.0.10240.0");
            older["package"]["targetDeviceFamilies"] = new JArray(Family("Windows.Universal", "10.0.10586.0"));
            Assert.Equal("2.0.0.0", ForFamily("Windows.Mobile", newest, older).Version);
            Assert.Equal("3.0.0.0", ForFamily("Windows.Desktop", newest, older).Version);
        }

        [Fact]
        public void MissingFamilyInformationUsesLegacyMinimumAndInvalidInformationIsRejected()
        {
            var item = Release("2.0.0.0", "10.0.10240.0");
            Assert.NotNull(ForFamily("Windows.Mobile", item));
            item["package"]["targetDeviceFamilies"] = new JArray();
            Assert.NotNull(ForFamily("Windows.Mobile", item));
            item["package"]["targetDeviceFamilies"] = new JArray(Family("Windows.Desktop", "10.0.10240.0"));
            Assert.Null(ForFamily("Windows.Mobile", item));
            item["package"]["targetDeviceFamilies"] = new JArray(Family("Windows.Mobile", "invalid"));
            Assert.Null(ForFamily("Windows.Mobile", item));
            item["package"]["targetDeviceFamilies"] = new JObject();
            Assert.Null(ForFamily("Windows.Mobile", item));
            Assert.Throws<ArgumentException>(() => ForFamily("unknown", item));
            Assert.Throws<ArgumentException>(() => UpdateProtocol.CreateRequest(Name, Installed, "arm",
                "10.0.10586.0", Publisher, UpdateChannel.Stable, null, "unknown"));
        }

        [Theory]
        [InlineData("10240", "10.0.10240.0")]
        [InlineData("10586.318", "10.0.10586.318")]
        [InlineData("10.0.14393", "10.0.14393.0")]
        [InlineData("15063.0", "10.0.15063.0")]
        [InlineData("10.0.15254.603", "10.0.15254.603")]
        [InlineData("65535.65535", "10.0.65535.65535")]
        public void ShortSystemVersionsAreCanonicalInRequestsAndLimits(string system, string canonical)
        {
            var request = JObject.Parse(UpdateProtocol.CreateRequest(Name, Installed, "arm", system, Publisher, UpdateChannel.Stable));
            Assert.Equal(canonical, (string)request["systemVersion"]);
            Assert.Equal(canonical, (string)request["installedPackages"][0]["systemVersion"]);
            var entry = Release("2.0.0.0", system);
            entry["package"]["maxSystemVersion"] = system;
            var json = new JObject { ["items"] = new JArray(entry) }.ToString();
            var selection = UpdateProtocol.Select(json, Name, Installed, "arm", system, Publisher, UpdateChannel.Stable);
            Assert.Equal(canonical, selection.MinimumSystemVersion);
        }

        [Fact]
        public void ShortFamilyAndRevisionBoundsStillFilterBeforePickingTheLatestPackage()
        {
            var old = Release("2.0.0.0", "10240");
            var newer = Release("3.0.0.0", "10240");
            newer["package"]["targetDeviceFamilies"] = new JArray(Family("Windows.Mobile", "10586.1"));
            var expired = Release("4.0.0.0", "10240");
            expired["package"]["maxSystemVersion"] = "10240";
            var numeric = Release("5.0.0.0", "10240");
            numeric["package"]["minSystemVersion"] = 10240;
            var numericMax = Release("6.0.0.0", "10240");
            numericMax["package"]["maxSystemVersion"] = 15254;
            Assert.Equal("2.0.0.0", ForFamily("Windows.Mobile", old, newer, expired, numeric, numericMax).Version);
            newer["package"]["targetDeviceFamilies"] = new JArray(Family("Windows.Mobile", "10586"));
            Assert.Equal("10.0.10586.0", ForFamily("Windows.Mobile", old, newer).MinimumSystemVersion);
        }

        [Fact]
        public void PackageVersionsRemainFourPartEvenWhenSystemVersionsAreShort()
        {
            foreach (var text in new[] { "10240", "10586.318", "10.0.15254", "01.0.0.3", "1.0.0.65536" })
                Assert.Null(Select(UpdateChannel.Stable, Release(text, "10240")));
            Assert.Throws<ArgumentException>(() => UpdateProtocol.CreateRequest(Name, new Version(10586, 1),
                "arm", "10240", Publisher, UpdateChannel.Stable));
            Assert.Throws<System.IO.InvalidDataException>(() => UpdateProtocol.Select("{\"items\":[]}", Name,
                new Version(10586, 1), "arm", "10240", Publisher, UpdateChannel.Stable));
        }

        [Fact]
        public void RejectsAmbiguousMalformedAndOutOfRangeSystemVersions()
        {
            foreach (var bad in new[] { "10.0", "1525", "+10240", "-10240", " 10586", "10586\n", "０１０２４",
                "10586.", "010240", "10586.00", "10240.1.0", "10.0.10240.-1", "10.1.10240.0", "65536",
                "10586.65536", "10.0.65536.0", "10.0.10586.65536", "1.0.0.0" })
            {
                Assert.Throws<ArgumentException>(() => UpdateProtocol.CreateRequest(Name, Installed, "arm",
                    bad, Publisher, UpdateChannel.Stable));
                Assert.Null(Select(UpdateChannel.Stable, Release("2.0.0.0", bad)));
                var item = Release("2.0.0.0", "10240");
                item["package"]["maxSystemVersion"] = bad;
                Assert.Null(Select(UpdateChannel.Stable, item));
            }
        }

        [Theory]
        [InlineData("format", "'Xap'")]
        [InlineData("format", "null")]
        [InlineData("signatureStatus", "'Unsigned'")]
        [InlineData("signatureStatus", "'Failed'")]
        [InlineData("signatureStatus", "'Unverifiable'")]
        [InlineData("signatureStatus", "null")]
        [InlineData("size", "0")]
        [InlineData("size", "-12")]
        [InlineData("size", "1.5")]
        [InlineData("size", "'1600'")]
        [InlineData("size", "9223372036854775808")]
        [InlineData("sha256", "null")]
        [InlineData("sha256", "'abc'")]
        [InlineData("sha256", "'0123456789abcdef0123456789abcdef0123456789abcdef0123456789abcdeg'")]
        [InlineData("publisher", "{}")]
        [InlineData("id", "[]")]
        [InlineData("version", "{}")]
        public void MalformedNewerPackageDoesNotHideAnEligibleOlderOne(string key, string json)
        {
            var old = Release("2.0.0.0", "10586");
            var next = Release("3.0.0.0", "10586");
            next["package"][key] = JToken.Parse(json);
            Assert.Null(Select(UpdateChannel.Stable, next));
            Assert.Equal("2.0.0.0", Select(UpdateChannel.Stable, next, old).Version);
        }

        [Theory]
        [InlineData("isWithdrawn", "true")]
        [InlineData("isArchived", "true")]
        [InlineData("isWithdrawn", "'false'")]
        [InlineData("reviewStatus", "'Pending'")]
        [InlineData("reviewStatus", "'Rejected'")]
        [InlineData("withdrawnAtUtc", "'2026-12-01T00:00:00Z'")]
        [InlineData("archivedAtUtc", "'2026-12-01T00:00:00Z'")]
        public void HonoursExplicitReleaseAndPackageState(string key, string json)
        {
            var item = Release("2.0.0.0", "10586");
            item[key] = JToken.Parse(json);
            Assert.Null(Select(UpdateChannel.Stable, item));
            item.Remove(key);
            item["package"][key] = JToken.Parse(json);
            Assert.Null(Select(UpdateChannel.Stable, item));
        }

        [Theory]
        [InlineData("Appx", "Present")]
        [InlineData("APPXBUNDLE", "Verified")]
        public void AcceptsWellFormedDownloadMetadata(string format, string status)
        {
            var item = Release("2.0.0.0", "10586");
            item["isArchived"] = false;
            item["isWithdrawn"] = false;
            item["withdrawnAtUtc"] = null;
            item["reviewStatus"] = "Approved";
            var package = item["package"];
            package["format"] = format;
            package["signatureStatus"] = status;
            package["sha256"] = new string('A', 64);
            package["size"] = 5000000000L;
            if (format == "APPXBUNDLE") package["variantSignatureStatus"] = "Unsigned";
            Assert.Equal("2.0.0.0", Select(UpdateChannel.Stable, item).Version);
        }

        [Fact]
        public void EmptyResponsesStayEmptyAndAmbiguousKeysAreRejected()
        {
            Assert.Null(Select(UpdateChannel.Beta));
            Assert.Throws<Newtonsoft.Json.JsonReaderException>(() =>
                UpdateProtocol.Select("{'items':[],'items':[]}", Name, Installed, "arm", "10586", Publisher, UpdateChannel.Beta));
        }

        [Fact]
        public void StoreLinksStayOnConfiguredHostsAndRejectMalformedSlugs()
        {
            Assert.Equal("mobilecore://store/update/demo", UpdateProtocol.StoreUri("demo", false).AbsoluteUri);
            Assert.Equal("https://store.wpbase.org/Apps/demo#versions", UpdateProtocol.StoreUri("demo", true).AbsoluteUri);
            Assert.Throws<ArgumentException>(() => UpdateProtocol.StoreUri("../other", false));
        }
    }
}
