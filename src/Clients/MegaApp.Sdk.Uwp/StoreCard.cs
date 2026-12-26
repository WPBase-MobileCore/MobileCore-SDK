using System;
using System.Text.RegularExpressions;
using Newtonsoft.Json.Linq;

namespace MegaApp.Sdk.Uwp
{
    /// <summary>Builds portable 2.0 store cards and canonical 2.1 cards from server registry metadata.</summary>
    public static class StoreCard
    {
        public const string Prefix = "[MobileCore Card 2.0]\n";
        public const string StoreWeb = "https://store.wpbase.org";
        public const string OpenAppActionId = "open_app";
        public const string OpenWishActionId = "open_wish";
        internal const string SlugPattern = @"\A[a-z0-9]+(?:-[a-z0-9]+)*\z";
        internal const string SlugBody = @"[a-z0-9]+(?:-[a-z0-9]+)*";
        private static readonly Regex SlugRegex = new Regex(SlugPattern, RegexOptions.CultureInvariant);
        private static readonly string[] TargetPlatforms = { "windows-10-mobile", "windows-10-desktop", "android", "ios", "web", "other" };

        internal static bool IsValidSlug(string value) => value != null && SlugRegex.IsMatch(value);

        public static string ForApp(string slug, string title, string description = null, string sourceLabel = null)
        {
            var clean = (slug ?? string.Empty).Trim().ToLowerInvariant();
            if (!SlugRegex.IsMatch(clean)) throw new ArgumentException("Invalid store application slug.", nameof(slug));
            var name = Clean(title, 200);
            if (name.Length == 0) name = clean;
            var web = StoreWeb + "/Apps/" + clean;
            var payload = new JObject
            {
                ["title"] = name,
                ["description"] = Clean(description, 500),
                ["deep_link"] = "mobilecore://store/app/" + clean,
                ["original_url"] = web,
                ["source_label"] = Clean(sourceLabel, 80)
            };
            return Build("mobilecore-store-uwp", "store.app", clean, name, web, payload);
        }

        public static string ForWish(Guid id, string title, string description = null, string status = null, string linkedSlug = null)
        {
            if (id == Guid.Empty) throw new ArgumentException("A wish identifier is required.", nameof(id));
            var cleanId = id.ToString("D");
            var name = Clean(title, 200);
            if (name.Length == 0) name = "MobileCore 许愿池";
            var web = StoreWeb + "/Wishes/" + cleanId;
            var payload = new JObject
            {
                ["title"] = name,
                ["description"] = Clean(description, 500),
                ["deep_link"] = "mobilecore://store/wish/" + cleanId,
                ["original_url"] = web,
                ["status"] = Clean(status, 40)
            };
            var slug = (linkedSlug ?? string.Empty).Trim().ToLowerInvariant();
            if (SlugRegex.IsMatch(slug)) payload["linked_app_slug"] = slug;
            return Build("mobilecore-social", "store.wish", cleanId, name, web, payload);
        }

        /// <summary>Builds a canonical card using metadata returned by GET /api/v2/cards/{appId}/store.app.</summary>
        public static string ForAppV21(MegaCardType registration, string emitterAppId, string slug, string title,
            string shortDescription, string developerName, string categoryName, string sourceLabel = null,
            DateTimeOffset? issuedAt = null, string actionId = OpenAppActionId)
        {
            var clean=(slug ?? string.Empty).Trim().ToLowerInvariant();
            if(!SlugRegex.IsMatch(clean))throw new ArgumentException("Invalid store application slug.",nameof(slug));
            var name=Clean(title,200);
            if(name.Length==0)name=clean;
            var payload=new JObject
            {
                ["slug"]=clean,["name"]=name,["shortDescription"]=Clean(shortDescription,500),
                ["developerName"]=Clean(developerName,120),["categoryName"]=Clean(categoryName,80)
            };
            if(!string.IsNullOrWhiteSpace(sourceLabel))payload["sourceLabel"]=Clean(sourceLabel,80);
            var action=new JObject
            {
                ["action_id"]=actionId,["label"]="在 Store 中打开",["uri"]="mobilecore://store/app/"+clean,
                ["requires_installed_app"]=true
            };
            return BuildV21(registration,emitterAppId,"store.app",clean,name,StoreWeb+"/Apps/"+clean,payload,action,issuedAt);
        }

        /// <summary>Builds a canonical card using metadata returned by GET /api/v2/cards/{appId}/store.wish.</summary>
        public static string ForWishV21(MegaCardType registration, string emitterAppId, Guid id, string title, string description,
            string statusLabel, string requestTypeLabel, string categoryName, string authorDisplayName,
            string[] targetPlatforms, string linkedSlug = null, string linkedAppName = null,
            DateTimeOffset? issuedAt = null, string actionId = OpenWishActionId)
        {
            if(id==Guid.Empty)throw new ArgumentException("A wish identifier is required.",nameof(id));
            var cleanId=id.ToString("D");
            var name=Clean(title,200);
            if(name.Length==0)name="MobileCore 许愿池";
            if(targetPlatforms==null || targetPlatforms.Length==0 || targetPlatforms.Length>TargetPlatforms.Length)
                throw new ArgumentException("Provide between one and six target platforms.",nameof(targetPlatforms));
            foreach(var platform in targetPlatforms)
                if(Array.IndexOf(TargetPlatforms,platform)<0)throw new ArgumentException("Unknown target platform.",nameof(targetPlatforms));
            var payload=new JObject
            {
                ["id"]=cleanId,["title"]=name,["description"]=Clean(description,500),
                ["statusLabel"]=Clean(statusLabel,40),["requestTypeLabel"]=Clean(requestTypeLabel,80),
                ["categoryName"]=Clean(categoryName,80),["authorDisplayName"]=Clean(authorDisplayName,80),
                ["targetPlatforms"]=new JArray(targetPlatforms)
            };
            var slug=(linkedSlug ?? string.Empty).Trim().ToLowerInvariant();
            if(SlugRegex.IsMatch(slug))payload["linkedAppSlug"]=slug;
            if(!string.IsNullOrWhiteSpace(linkedAppName))payload["linkedAppName"]=Clean(linkedAppName,120);
            var action=new JObject
            {
                ["action_id"]=actionId,["label"]="查看许愿",["uri"]="mobilecore://store/wish/"+cleanId,
                ["requires_installed_app"]=true
            };
            return BuildV21(registration,emitterAppId,"store.wish",cleanId,name,StoreWeb+"/Wishes/"+cleanId,payload,action,issuedAt);
        }

        private static string Build(string providerAppId, string cardType, string contentId, string title,
            string web, JObject payload)
        {
            var card = new JObject
            {
                ["schema_version"] = "2.0",
                ["app_id"] = providerAppId,["card_type_id"] = cardType,
                ["content_ref"] = new JObject {["app_id"]=providerAppId,["content_type_id"]=cardType,["provider_content_id"]=contentId},
                ["fallback_title"] = title,
                ["fallback_url"] = web,
                ["payload"] = payload
            };
            return Prefix + card.ToString(Newtonsoft.Json.Formatting.None);
        }

        private static string BuildV21(MegaCardType registration,string emitterAppId,string cardType,string contentId,
            string title,string web,JObject payload,JObject action,DateTimeOffset? issuedAt)
        {
            if(registration==null)throw new ArgumentNullException(nameof(registration));
            if(string.IsNullOrWhiteSpace(emitterAppId)||emitterAppId!=registration.AppId)
                throw new ArgumentException("The authenticated emitter app ID must match the fetched registry app ID.",nameof(emitterAppId));
            if(!Regex.IsMatch(registration.AppId??"",@"\A[a-z0-9][a-z0-9._-]*\z"))
                throw new ArgumentException("Use canonical card-type metadata from the server registry.",nameof(registration));
            if(registration.CardTypeId!=cardType || registration.ContentTypeId!=cardType)
                throw new ArgumentException("The registered card type does not match this store card.",nameof(registration));
            if(!Regex.IsMatch(registration.TemplateVersion??"",@"\A[0-9]+\.[0-9]+\.[0-9]+\z") ||
                !Regex.IsMatch(registration.TemplateHash??"",@"\A[0-9a-f]{16}\z"))
                throw new ArgumentException("The registry template version/hash is missing or invalid.",nameof(registration));
            if((string)registration.Template?["version"]!=registration.TemplateVersion)
                throw new ArgumentException("The fetched template version does not match its registry metadata.",nameof(registration));
            if(!TemplateContainsAction(registration.Template,(string)action["action_id"]))
                throw new ArgumentException("The action is not declared by the registered template.",nameof(action));
            var card=new JObject
            {
                ["schema_version"]="2.1",["app_id"]=registration.AppId,["card_type_id"]=cardType,
                ["template_version"]=registration.TemplateVersion,["template_hash"]=registration.TemplateHash,
                ["content_ref"]=new JObject {["app_id"]=registration.AppId,["content_type_id"]=cardType,["provider_content_id"]=contentId},
                ["payload"]=payload,["fallback_title"]=title,["fallback_url"]=web,
                ["actions"]=new JArray(action),["issued_at"]=(issuedAt??DateTimeOffset.UtcNow).ToString("o",System.Globalization.CultureInfo.InvariantCulture)
            };
            return Prefix+card.ToString(Newtonsoft.Json.Formatting.None);
        }

        internal static bool TemplateContainsAction(JObject template,string actionId)
        {
            if(template==null || !Regex.IsMatch(actionId??"",@"\A[a-z0-9][a-z0-9._-]{0,63}\z"))return false;
            var nodes=template["nodes"] as JArray;
            return nodes!=null && NodesContainAction(nodes,actionId,0);
        }

        private static bool NodesContainAction(JArray nodes,string actionId,int depth)
        {
            if(depth>16)return false;
            foreach(var node in nodes)
            {
                var item=node as JObject;
                if(item==null)continue;
                if((string)item["type"]=="action" && (string)item["action_id"]==actionId)return true;
                var children=item["children"] as JArray;
                if(children!=null && NodesContainAction(children,actionId,depth+1))return true;
            }
            return false;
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
            Guid id;
            if ((!Guid.TryParseExact(value,"D",out id) || id==Guid.Empty) && !StoreCard.IsValidSlug(value))
                throw new ArgumentException("An application id or hyphenated slug is required.", nameof(idOrSlug));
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
