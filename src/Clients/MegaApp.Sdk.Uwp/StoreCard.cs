using System;
using System.Text.RegularExpressions;
using Newtonsoft.Json.Linq;

namespace MegaApp.Sdk.Uwp
{
    /// <summary>Builds store.app and store.wish cards for MobileCore Social and other share-capable apps.</summary>
    public static class StoreCard
    {
        public const string Prefix = "[MobileCore Card 2.0]\n";
        public const string StoreWeb = "https://store.wpbase.org";
        private static readonly Regex SlugPattern = new Regex(@"\A[a-z0-9][a-z0-9_-]{0,79}\z", RegexOptions.CultureInvariant);

        public static string ForApp(string slug, string title, string description = null, string sourceLabel = null)
        {
            var clean = (slug ?? string.Empty).Trim().ToLowerInvariant();
            if (!SlugPattern.IsMatch(clean)) throw new ArgumentException("Invalid store application slug.", nameof(slug));
            var name = Clean(title, 200);
            if (name.Length == 0) name = clean;
            var web = StoreWeb + "/Apps/" + clean;
            var deep = "mobilecore://store/app/" + clean;
            var payload = new JObject
            {
                ["title"] = name,
                ["description"] = Clean(description, 500),
                ["deep_link"] = deep,
                ["original_url"] = web,
                ["source_label"] = Clean(sourceLabel, 80)
            };
            return Build("mobilecore-store", "store.app", clean, name, web, deep, payload);
        }

        public static string ForWish(Guid id, string title, string description = null, string status = null, string linkedSlug = null)
        {
            if (id == Guid.Empty) throw new ArgumentException("A wish identifier is required.", nameof(id));
            var cleanId = id.ToString("D");
            var name = Clean(title, 200);
            if (name.Length == 0) name = "MobileCore 许愿池";
            var web = StoreWeb + "/Wishes/" + cleanId;
            var deep = "mobilecore://store/wish/" + cleanId;
            var payload = new JObject
            {
                ["title"] = name,
                ["description"] = Clean(description, 500),
                ["deep_link"] = deep,
                ["original_url"] = web,
                ["status"] = Clean(status, 40)
            };
            var slug = (linkedSlug ?? string.Empty).Trim().ToLowerInvariant();
            if (SlugPattern.IsMatch(slug)) payload["linked_app_slug"] = slug;
            return Build("mobilecore-social", "store.wish", cleanId, name, web, deep, payload);
        }

        private static string Build(string providerAppId, string cardType, string contentId, string title,
            string web, string deep, JObject payload)
        {
            var card = new JObject
            {
                ["schema_version"] = "2.1",
                ["app_id"] = providerAppId,
                ["card_type_id"] = cardType,
                ["content_ref"] = new JObject
                {
                    ["app_id"] = providerAppId,
                    ["content_type_id"] = cardType,
                    ["provider_content_id"] = contentId
                },
                ["fallback_title"] = title,
                ["fallback_url"] = web,
                ["fallback"] = new JObject { ["title"] = title, ["url"] = web },
                ["payload"] = payload,
                ["actions"] = new JArray(new JObject { ["type"] = "open", ["uri"] = deep })
            };
            return Prefix + card.ToString(Newtonsoft.Json.Formatting.None);
        }

        private static string Clean(string value, int limit)
        {
            if (string.IsNullOrWhiteSpace(value)) return string.Empty;
            var clean = value.Trim();
            return clean.Length > limit ? clean.Substring(0, limit) : clean;
        }
    }

    public static class StoreRoutes
    {
        public const string Wishes = "/api/v1/wishes";
        public const string Dependencies = "/api/v1/dependencies";
        public const string Categories = "/api/v1/categories";

        public static string Wish(Guid id)
        {
            if (id == Guid.Empty) throw new ArgumentException("A wish identifier is required.", nameof(id));
            return Wishes + "/" + id.ToString("D");
        }

        public static string WishLikes(Guid id) => Wish(id) + "/likes";

        public static string AppWishes(string idOrSlug)
        {
            var value = (idOrSlug ?? string.Empty).Trim();
            if (value.Length == 0 || value.Length > 160) throw new ArgumentException("An application id or slug is required.", nameof(idOrSlug));
            return "/api/v1/apps/" + Uri.EscapeDataString(value) + "/wishes";
        }

        public static string Dependency(Guid id)
        {
            if (id == Guid.Empty) throw new ArgumentException("A dependency identifier is required.", nameof(id));
            return Dependencies + "/" + id.ToString("D");
        }

        public static string DependencyDownload(Guid id) => Dependency(id) + "/download";
    }
}
