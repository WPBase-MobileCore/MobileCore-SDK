using System;
using System.Globalization;
using System.IO;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using System.Text.RegularExpressions;

namespace MegaApp.Sdk.Uwp
{
    // Portable projection of CardEnvelopeDto. Never use inline data as a verified share_ref.
    public sealed class PortableCard
    {
        public const string Format = "MobileCore.Card.2.0";
        public const string Marker = "[MobileCore Card 2.0]\n";
        public string Title, Description, Type, Web, Link, Comment, Wire;
        public JObject Payload;
        public static string Create(string app,string type,string id,string title,string description,string cover,string web,string deep,JObject details=null)
        {
            var obj=new JObject {
                ["schema_version"]="2.0",["app_id"]=app,["card_type_id"]=type,
                ["content_ref"]=new JObject {["app_id"]=app,["content_type_id"]=type,["provider_content_id"]=id},
                ["payload"]=new JObject {["title"]=title,["description"]=description,["cover"]=cover,["original_url"]=web,["deep_link"]=deep,["details"]=details},
                ["fallback_title"]=title,["fallback_url"]=web
            };
            return Marker+obj.ToString(Newtonsoft.Json.Formatting.None);
        }
        public static bool TryParse(string text,out PortableCard result)
        {
            return TryParse(text,null,out result);
        }
        public static bool TryParse(string text,MegaCardType expectedRegistration,out PortableCard result)
        {
            result=null;
            if (text==null || text.Length>8192) return false;
            text=text.Replace("\r\n","\n");
            int i=text.LastIndexOf(Marker,StringComparison.Ordinal);
            if(i<0)return false;
            try {
                var json=text.Substring(i+Marker.Length);
                JObject o;
                using(var reader=new JsonTextReader(new StringReader(json)) {DateParseHandling=DateParseHandling.None})
                    o=JObject.Load(reader);
                var p=o["payload"] as JObject;
                if(p==null)return false;
                string title=(string)o["fallback_title"], type=(string)o["card_type_id"];
                if(string.IsNullOrWhiteSpace(title)||title.Length>200||string.IsNullOrWhiteSpace(type)||type.Length>96)return false;
                var web=(string)o["fallback_url"];
                var schema=(string)o["schema_version"]??"";
                if(schema!="2.0" && schema!="2.1")return false;
                if(schema=="2.1" && !TryValidateEnvelope(o,type,title,ref web))return false;
                Uri url;
                if(!Uri.TryCreate(web,UriKind.Absolute,out url)||url.Scheme!="https"||!url.IsDefaultPort||url.UserInfo.Length>0)web=null;
                var isStore=type=="store.app"||type=="store.wish";
                var deep=schema=="2.1" ? (isStore ? StoreActionUri(o,type) : FirstActionUri(o)) : (string)p["deep_link"]??"";
                bool safe=false;
                if(isStore) {
                    if(schema!="2.0" && schema!="2.1")return false;
                    if(schema=="2.0")
                    {
                        foreach(var name in o.Properties())
                            if(name.Name!="schema_version" && name.Name!="app_id" && name.Name!="card_type_id" &&
                                name.Name!="content_ref" && name.Name!="payload" && name.Name!="fallback_title" && name.Name!="fallback_url")return false;
                        if(!PortableStoreReferenceMatches(o,type,deep,web))return false;
                    }
                    bool deepSafe=type=="store.app"
                        ? Regex.IsMatch(deep,@"\Amobilecore://store/app/"+StoreCard.SlugBody+@"\z")
                        : Regex.IsMatch(deep,@"\Amobilecore://store/wish/[0-9a-fA-F]{8}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{12}\z") &&
                          Guid.Parse(deep.Substring("mobilecore://store/wish/".Length))!=Guid.Empty;
                    bool webSafe=web!=null && StoreWebMatches(type,web);
                    if(!webSafe || !deepSafe)return false;
                    if(schema=="2.1" && !StoreReferenceMatches(o,type,deep,web))return false;
                    safe=true;
                } else if(schema=="2.1") {
                    if(expectedRegistration!=null)
                    {
                        if(!DynamicCardProtocol.TryVerifyCardType(expectedRegistration,out _))return false;
                        foreach(var action in (JArray)o["actions"])
                        {
                            var actionId=(string)action["action_id"];
                            var actionUri=(string)action["uri"];
                            var actionKind=(string)action["kind"];
                            if(!StoreCard.TemplateContainsAction(expectedRegistration.Template,actionId))return false;
                            if(!DynamicCardProtocol.TryValidateActionUri(actionUri,actionKind,expectedRegistration.ProtocolUris,expectedRegistration.AllowedDomains,out _))return false;
                        }
                        safe=!string.IsNullOrEmpty(deep);
                    }
                    else
                    {
                        safe=DynamicCardProtocol.IsSafeHttpsUrl(deep);
                    }
                } else {
                    safe=schema=="2.0" && (
                        ((type=="amap.place"||type=="amap.route") && Regex.IsMatch(deep,@"\Amobilecore-maps://share/v1/[a-zA-Z0-9._/-]{1,1300}(?:\?via=[a-zA-Z0-9._/-]{1,480})?\z")) ||
                        ((type=="bilibili.video"||type=="bilibili.episode"||type=="bilibili.live") && Regex.IsMatch(deep,@"\Avoyage://(?:video/BV[A-Za-z0-9]{10}/[1-9][0-9]{0,3}|episode/[1-9][0-9]{0,17}/BV[A-Za-z0-9]{10}/[1-9][0-9]{0,3}|live/[1-9][0-9]{0,17})\z")) ||
                        ((type=="petrichor.track"||type=="petrichor.album"||type=="petrichor.song") && Regex.IsMatch(deep,@"\Apetrichor://(?:song|track|album)/[0-9]{1,18}\z")) ||
                        (type=="web.link" && web!=null));
                }
                var description=(string)p["description"]??(string)p["shortDescription"]??(string)p["summary"]??"";
                result=new PortableCard {Wire=text.Substring(i),Comment=text.Substring(0,i).Trim(),Title=title,Type=type,
                    Payload=p,Description=description.Length>500?description.Substring(0,500):description,Web=web,Link=safe?(type=="web.link"?web:deep):null};
                if(schema=="2.1" && expectedRegistration!=null &&
                    ((string)o["app_id"]!=expectedRegistration.AppId || type!=expectedRegistration.CardTypeId ||
                    (string)o["template_version"]!=expectedRegistration.TemplateVersion ||
                    (string)o["template_hash"]!=expectedRegistration.TemplateHash))
                {
                    result=null;
                    return false;
                }
                if(schema=="2.1" && expectedRegistration!=null && isStore)
                {
                    foreach(var action in (JArray)o["actions"])
                        if(!StoreCard.TemplateContainsAction(expectedRegistration.Template,(string)action["action_id"]))
                        {
                            result=null;
                            return false;
                        }
                }
                return true;
            } catch(Exception){return false;}
        }

        // Platform v2.1 rejects unknown envelope/action fields. Keep the legacy
        // portable 2.0 projection above independent rather than upgrading its wire format.
        private static bool TryValidateEnvelope(JObject card,string type,string title,ref string web)
        {
            foreach(var name in card.Properties())
                if(name.Name!="schema_version" && name.Name!="app_id" && name.Name!="card_type_id" &&
                    name.Name!="template_version" && name.Name!="template_hash" && name.Name!="content_ref" &&
                    name.Name!="payload" && name.Name!="fallback_title" && name.Name!="fallback_url" &&
                    name.Name!="actions" && name.Name!="issued_at" && name.Name!="expires_at")return false;
            var app=(string)card["app_id"];
            if(string.IsNullOrWhiteSpace(app)||app.Length>64)return false;
            if(!Regex.IsMatch((string)card["template_version"]??"",@"\A[0-9]+\.[0-9]+\.[0-9]+\z"))return false;
            if(!Regex.IsMatch((string)card["template_hash"]??"",@"\A[0-9a-f]{16}\z"))return false;
            var reference=card["content_ref"] as JObject;
            if(reference==null || (string)reference["app_id"]!=app || (string)reference["content_type_id"]!=type)return false;
            foreach(var name in reference.Properties())
                if(name.Name!="app_id" && name.Name!="content_type_id" && name.Name!="provider_content_id" && name.Name!="owner_user_id")return false;
            var contentId=(string)reference["provider_content_id"];
            if(string.IsNullOrWhiteSpace(contentId)||contentId.Length>256)return false;
            var owner=(string)reference["owner_user_id"];
            if(reference["owner_user_id"]!=null && reference["owner_user_id"].Type!=JTokenType.Null &&
                (string.IsNullOrWhiteSpace(owner)||!Guid.TryParseExact(owner,"D",out _)))return false;
            var actions=card["actions"] as JArray;
            if(actions==null||actions.Count>8)return false;
            foreach(var action in actions)
            {
                var item=action as JObject;
                if(item==null || !Regex.IsMatch((string)item["action_id"]??"",@"\A[a-z0-9][a-z0-9._-]{0,63}\z"))return false;
                var label=(string)item["label"];
                if(string.IsNullOrWhiteSpace(label)||label.Length>80)return false;
                if((type=="store.app" && ((string)item["action_id"]!=StoreCard.OpenAppActionId || label!="在 Store 中打开")) ||
                    (type=="store.wish" && ((string)item["action_id"]!=StoreCard.OpenWishActionId || label!="查看许愿")))return false;
                var uri=(string)item["uri"];
                Uri parsed;
                if(string.IsNullOrEmpty(uri)||uri.Length>2048||uri.Contains("..")||uri.Contains("@")||
                    !Uri.TryCreate(uri,UriKind.Absolute,out parsed)||!Regex.IsMatch(uri,@"\A[a-z][a-z0-9+.-]*://"))return false;
                if(item["requires_installed_app"]!=null && item["requires_installed_app"].Type!=JTokenType.Boolean)return false;
                foreach(var name in item.Properties())
                    if(name.Name!="action_id" && name.Name!="label" && name.Name!="uri" && name.Name!="requires_installed_app" &&
                        name.Name!="kind" && name.Name!="fallback_url")return false;
            }
            DateTimeOffset issued;
            if(!TryParseTimestamp((string)card["issued_at"],out issued))return false;
            if(card["expires_at"]!=null && card["expires_at"].Type!=JTokenType.Null)
            {
                DateTimeOffset expires;
                if(!TryParseTimestamp((string)card["expires_at"],out expires)||expires<=issued)return false;
            }
            if(web!=null)
            {
                Uri parsed;
                if(!Uri.TryCreate(web,UriKind.Absolute,out parsed)||parsed.Scheme!="https"||!parsed.IsDefaultPort||parsed.UserInfo.Length>0)return false;
            }
            return true;
        }

        private static bool TryParseTimestamp(string value,out DateTimeOffset result)
        {
            result=default(DateTimeOffset);
            return value!=null && value.Length>=20 && value.Length<=35 &&
                Regex.IsMatch(value,@"\A[0-9]{4}-[0-9]{2}-[0-9]{2}T[0-9]{2}:[0-9]{2}:[0-9]{2}(\.[0-9]{1,7})?(Z|[+-][0-9]{2}:[0-9]{2})\z") &&
                DateTimeOffset.TryParse(value,CultureInfo.InvariantCulture,DateTimeStyles.None,out result);
        }

        private static string FirstActionUri(JObject card)
        {
            var actions=card["actions"] as JArray;
            if(actions==null || actions.Count==0)return null;
            return (string)actions[0]["uri"];
        }

        private static string StoreActionUri(JObject card,string type)
        {
            var actions=card["actions"] as JArray;
            if(actions==null)return null;
            foreach(var action in actions)
            {
                var uri=(string)action["uri"]??"";
                if((type=="store.app" && Regex.IsMatch(uri,@"\Amobilecore://store/app/"+StoreCard.SlugBody+@"\z")) ||
                    (type=="store.wish" && Regex.IsMatch(uri,@"\Amobilecore://store/wish/[0-9a-fA-F]{8}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{12}\z") &&
                    Guid.Parse(uri.Substring("mobilecore://store/wish/".Length))!=Guid.Empty))return uri;
            }
            return null;
        }

        private static bool StoreReferenceMatches(JObject card,string type,string deep,string web)
        {
            var contentId=(string)card["content_ref"]["provider_content_id"];
            if(type=="store.app")
                return contentId==deep.Substring("mobilecore://store/app/".Length) &&
                    web==StoreCard.StoreWeb+"/Apps/"+contentId;
            Guid id;
            return Guid.TryParseExact(contentId,"D",out id) && id!=Guid.Empty &&
                deep=="mobilecore://store/wish/"+contentId && web==StoreCard.StoreWeb+"/Wishes/"+contentId;
        }

        private static bool PortableStoreReferenceMatches(JObject card,string type,string deep,string web)
        {
            var reference=card["content_ref"] as JObject;
            if(reference==null || (string)reference["app_id"]!=(string)card["app_id"] ||
                (string)reference["content_type_id"]!=type)return false;
            var contentId=(string)reference["provider_content_id"]??"";
            if(type=="store.app")return contentId==deep.Substring("mobilecore://store/app/".Length) && web==StoreCard.StoreWeb+"/Apps/"+contentId;
            Guid id;
            return Guid.TryParseExact(contentId,"D",out id) && id!=Guid.Empty && contentId==id.ToString("D") &&
                deep=="mobilecore://store/wish/"+contentId && web==StoreCard.StoreWeb+"/Wishes/"+contentId;
        }

        private static bool StoreWebMatches(string type,string web)
        {
            Uri url;
            if(!Uri.TryCreate(web,UriKind.Absolute,out url)||url.Scheme!="https"||!url.IsDefaultPort||
                url.UserInfo.Length>0||url.Query.Length>0||url.Fragment.Length>0||
                !string.Equals(url.Host,"store.wpbase.org",StringComparison.OrdinalIgnoreCase))return false;
            if(type=="store.app")
                return Regex.IsMatch(url.AbsolutePath,@"\A/Apps/"+StoreCard.SlugBody+@"\z");
            return Regex.IsMatch(url.AbsolutePath,@"\A/Wishes/[0-9a-fA-F]{8}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{12}\z");
        }
    }
}
