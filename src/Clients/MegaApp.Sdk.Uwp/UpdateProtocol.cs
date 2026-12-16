using System;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace MegaApp.Sdk.Uwp
{
    public enum UpdateChannel { Stable, Beta }
    public enum UpdatePresentationPolicy { Automatic, PreferStore, Web }

    public sealed class UpdateResult
    {
        public string Slug, Version, Notes;
        public Guid PackageId;
        public UpdateChannel Channel { get; internal set; }
        public string MinimumSystemVersion { get; internal set; }
    }

    /// <summary>Device-independent update selection for the public Store protocol.</summary>
    public static class UpdateProtocol
    {
        internal static bool ValidSlug(string slug) =>
            slug != null && Regex.IsMatch(slug, @"\A[a-z0-9][a-z0-9_-]{0,79}\z");

        public static Uri StoreUri(string slug, bool web)
        {
            if (!ValidSlug(slug)) throw new ArgumentException("An application slug is required.", nameof(slug));
            return new Uri(web ? "https://store.wpbase.org/Apps/" + slug + "#versions" : "mobilecore://store/update/" + slug);
        }

        private static bool ValidVersion(string text, out Version value)
        {
            return Version.TryParse(text, out value) && value.Revision >= 0 && value.Major <= 65535 &&
                value.Minor <= 65535 && value.Build <= 65535 && value.Revision <= 65535 && value.ToString() == text;
        }

        // Historical Store records used a five-digit Windows build, sometimes with
        // a revision. Only OS fields accept these forms. Package versions stay strict.
        private static bool ValidSystemVersion(string text, out Version value)
        {
            value = null;
            if (string.IsNullOrEmpty(text) || text.Length > 16) return false;
            var match = Regex.Match(text, @"\A(?:10\.0\.)?([1-9][0-9]{4})(?:\.(0|[1-9][0-9]{0,4}))?\z");
            if (match.Success)
                text = "10.0." + match.Groups[1].Value + "." + (match.Groups[2].Success ? match.Groups[2].Value : "0");
            return text.StartsWith("10.0.", StringComparison.Ordinal) && ValidVersion(text, out value);
        }

        internal static bool KnownDeviceFamily(string family) =>
            family == "Windows.Mobile" || family == "Windows.Desktop" || family == "Windows.Universal";

        // An exact family can carry a different minimum from the general package.
        // MaxVersionTested describes testing coverage, not a compatibility ceiling.
        private static bool TryMinimum(JObject package, string deviceFamily, out Version minimum)
        {
            minimum = null;
            var targets = package["targetDeviceFamilies"];
            if (deviceFamily == null || targets == null || targets.Type == JTokenType.Null ||
                (targets is JArray empty && empty.Count == 0))
                return package["minSystemVersion"]?.Type == JTokenType.String &&
                    ValidSystemVersion((string)package["minSystemVersion"], out minimum);
            var families = targets as JArray;
            if (families == null) return false;
            JObject exact = null, universal = null;
            foreach (var token in families)
            {
                var target = token as JObject;
                if (target == null || target["name"]?.Type != JTokenType.String) return false;
                var name = (string)target["name"];
                if (string.Equals(name, deviceFamily, StringComparison.OrdinalIgnoreCase))
                {
                    if (exact != null) return false;
                    exact = target;
                }
                else if (string.Equals(name, "Windows.Universal", StringComparison.OrdinalIgnoreCase))
                {
                    if (universal != null) return false;
                    universal = target;
                }
            }
            var match = exact ?? universal;
            return match?["minVersion"]?.Type == JTokenType.String && ValidSystemVersion((string)match["minVersion"], out minimum);
        }

        public static string CreateRequest(string name, Version installed, string arch, string system,
            string publisher, UpdateChannel channel, Guid? deviceId = null) =>
            CreateRequest(name, installed, arch, system, publisher, channel, deviceId, null);

        public static string CreateRequest(string name, Version installed, string arch, string system,
            string publisher, UpdateChannel channel, Guid? deviceId, string deviceFamily)
        {
            if (deviceFamily != null && !KnownDeviceFamily(deviceFamily))
                throw new ArgumentException("Unknown Windows device family.", nameof(deviceFamily));
            if (string.IsNullOrWhiteSpace(name) || string.IsNullOrWhiteSpace(publisher) ||
                !ValidVersion(installed?.ToString(), out _) || !ValidSystemVersion(system, out var os) ||
                !new[] { "arm", "x86", "x64", "arm64", "neutral" }.Contains(arch, StringComparer.OrdinalIgnoreCase) ||
                (channel != UpdateChannel.Stable && channel != UpdateChannel.Beta) || deviceId == Guid.Empty)
                throw new ArgumentException("Invalid installed package or system version.");
            system = os.ToString();
            var request = JObject.FromObject(new
            {
                systemVersion = system, channel = channel.ToString(), deviceId,
                installedPackages = new[]
                {
                    new { identityName = name, version = installed.ToString(), architecture = arch, systemVersion = system, publisher }
                }
            });
            if (deviceFamily != null) request["deviceFamily"] = deviceFamily;
            return request.ToString(Formatting.None);
        }

        public static UpdateResult Select(string json, string name, Version installed, string arch, string system,
            string publisher, UpdateChannel channel) =>
            Select(json, name, installed, arch, system, publisher, channel, null);

        public static UpdateResult Select(string json, string name, Version installed, string arch, string system,
            string publisher, UpdateChannel channel, string deviceFamily)
        {
            if (deviceFamily != null && !KnownDeviceFamily(deviceFamily))
                throw new ArgumentException("Unknown Windows device family.", nameof(deviceFamily));
            if (string.IsNullOrEmpty(json) || json.Length > 262144 || !ValidSystemVersion(system, out var os) ||
                string.IsNullOrWhiteSpace(name) || string.IsNullOrWhiteSpace(publisher) || !ValidVersion(installed?.ToString(), out _) ||
                string.IsNullOrWhiteSpace(arch) || (channel != UpdateChannel.Stable && channel != UpdateChannel.Beta))
                throw new InvalidDataException("Incomplete update response.");
            var items = JObject.Parse(json)["items"] as JArray;
            if (items == null || items.Count > 100) throw new InvalidDataException("Unexpected response to a single-app query.");
            var best = installed;
            UpdateResult selected = null;
            foreach (var entry in items.OfType<JObject>())
            {
                var package = entry["package"] as JObject;
                if (package == null || (string)entry["identityName"] != name || (string)package["identityName"] != name ||
                    (string)package["publisher"] != publisher || !ValidSlug((string)entry["applicationSlug"]) ||
                    (string)entry["installedVersion"] != installed.ToString() ||
                    !Guid.TryParse((string)package["id"], out var id) || id == Guid.Empty) continue;
                var actual = (string)entry["channel"];
                var beta = string.Equals(actual, "Beta", StringComparison.OrdinalIgnoreCase);
                if (beta ? channel != UpdateChannel.Beta : !string.Equals(actual, "Stable", StringComparison.OrdinalIgnoreCase)) continue;
                var targetArch = (string)package["architecture"];
                if (!string.Equals(targetArch, (string)entry["architecture"], StringComparison.OrdinalIgnoreCase) ||
                    !(string.Equals(targetArch, arch, StringComparison.OrdinalIgnoreCase) ||
                      string.Equals(targetArch, "Neutral", StringComparison.OrdinalIgnoreCase))) continue;
                var maxToken = package["maxSystemVersion"];
                if (maxToken != null && maxToken.Type != JTokenType.Null && maxToken.Type != JTokenType.String) continue;
                var maxText = (string)maxToken;
                if (!ValidVersion((string)entry["latestVersion"], out var latest) ||
                    (string)package["version"] != latest.ToString() || latest <= best ||
                    !TryMinimum(package, deviceFamily, out var minimum) || minimum > os ||
                    (!string.IsNullOrEmpty(maxText) && (!ValidSystemVersion(maxText, out var maximum) || maximum < os))) continue;
                var notes = (string)entry["releaseNotes"] ?? "";
                best = latest;
                selected = new UpdateResult
                {
                    Slug = (string)entry["applicationSlug"], Version = latest.ToString(), PackageId = id,
                    MinimumSystemVersion = minimum.ToString(), Channel = beta ? UpdateChannel.Beta : UpdateChannel.Stable,
                    Notes = notes.Length > 1000 ? notes.Substring(0, 1000) : notes
                };
            }
            return selected;
        }
    }
}
