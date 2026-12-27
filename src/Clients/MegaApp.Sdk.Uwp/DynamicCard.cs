using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace MegaApp.Sdk.Uwp
{
    /// <summary>
    /// Universal Dynamic Card Protocol v1/v2 validator, template hash verifier, and security policy helper.
    /// Allows apps to register, build, verify, and parse arbitrary third-party card types without dedicated SDK classes.
    /// </summary>
    public static class DynamicCardProtocol
    {
        public const int SupportedProtocolVersion = 2;
        public const int MaxNodes = 200;
        public const int MaxDepth = 8;
        public const int MaxTemplateBytes = 32768;

        private static readonly HashSet<string> SupportedNodeTypes = new HashSet<string>(StringComparer.Ordinal)
        {
            "text", "image", "badge", "progress", "divider", "spacer", "action",
            "stack", "grid", "key_value", "image_gallery", "metric", "icon", "avatar"
        };

        private static readonly HashSet<string> SafeIcons = new HashSet<string>(StringComparer.Ordinal)
        {
            "open", "link", "play", "music", "book", "map", "route", "share", "copy",
            "store", "star", "info", "download", "chat", "external", "clock",
            "person", "location", "tag", "check", "warning"
        };

        private static readonly HashSet<string> ForbiddenSchemes = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "http", "file", "javascript", "data", "blob", "about", "shell",
            "powershell", "cmd", "windows", "intent", "content", "android-app",
            "tel", "sms", "mailto", "megasocial"
        };

        private static readonly HashSet<string> AllowedActionKinds = new HashSet<string>(StringComparer.Ordinal)
        {
            "open_app", "open_url", "internal_route", "share", "copy"
        };

        private static readonly Regex IdentifierPattern = new Regex(@"\A[a-z][a-z0-9._-]{0,95}\z", RegexOptions.CultureInvariant);
        private static readonly Regex AppIdPattern = new Regex(@"\A[a-z0-9][a-z0-9._-]{0,63}\z", RegexOptions.CultureInvariant);
        private static readonly Regex VersionPattern = new Regex(@"\A[0-9]+\.[0-9]+\.[0-9]+\z", RegexOptions.CultureInvariant);
        private static readonly Regex HashPattern = new Regex(@"\A[0-9a-f]{16}\z", RegexOptions.CultureInvariant);
        private static readonly Regex BindingPattern = new Regex(@"\A[a-zA-Z][a-zA-Z0-9_.-]{0,127}\z", RegexOptions.CultureInvariant);
        private static readonly Regex ActionIdPattern = new Regex(@"\A[a-z][a-z0-9._-]{0,63}\z", RegexOptions.CultureInvariant);
        private static readonly Regex InternalRoutePattern = new Regex(
            @"\Amobilecore://(?:store/app/[a-z0-9]+(?:-[a-z0-9]+)*|store/wish/[0-9a-fA-F]{8}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{12}|social/(?:post|user)/[0-9a-fA-F]{8}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{12})\z",
            RegexOptions.CultureInvariant);

        public static string ComputeTemplateHash(string rawTemplateJson)
        {
            if (string.IsNullOrEmpty(rawTemplateJson)) return string.Empty;
            using (var sha = SHA256.Create())
            {
                var bytes = sha.ComputeHash(Encoding.UTF8.GetBytes(rawTemplateJson));
                var sb = new StringBuilder(16);
                for (var i = 0; i < 8; i++) sb.Append(bytes[i].ToString("x2", CultureInfo.InvariantCulture));
                return sb.ToString();
            }
        }

        public static string ExtractRawJsonObjectProperty(string json, string propertyName)
        {
            if (string.IsNullOrEmpty(json) || string.IsNullOrEmpty(propertyName)) return null;
            var token = "\"" + propertyName + "\"";
            var depth = 0;
            var inString = false;
            var escaped = false;
            for (var i = 0; i < json.Length; i++)
            {
                var ch = json[i];
                if (inString)
                {
                    if (escaped) { escaped = false; continue; }
                    if (ch == '\\') { escaped = true; continue; }
                    if (ch == '"') inString = false;
                    continue;
                }
                if (ch == '"')
                {
                    if (depth == 1 && i + token.Length <= json.Length &&
                        string.Compare(json, i, token, 0, token.Length, StringComparison.Ordinal) == 0)
                    {
                        var cursor = i + token.Length;
                        while (cursor < json.Length && char.IsWhiteSpace(json[cursor])) cursor++;
                        if (cursor < json.Length && json[cursor] == ':')
                        {
                            cursor++;
                            while (cursor < json.Length && char.IsWhiteSpace(json[cursor])) cursor++;
                            if (cursor < json.Length && json[cursor] == '{')
                            {
                                var start = cursor;
                                var objDepth = 0;
                                var subStr = false;
                                var subEsc = false;
                                for (var j = start; j < json.Length; j++)
                                {
                                    var c = json[j];
                                    if (subStr)
                                    {
                                        if (subEsc) { subEsc = false; continue; }
                                        if (c == '\\') { subEsc = true; continue; }
                                        if (c == '"') subStr = false;
                                        continue;
                                    }
                                    if (c == '"') subStr = true;
                                    else if (c == '{') objDepth++;
                                    else if (c == '}')
                                    {
                                        objDepth--;
                                        if (objDepth == 0) return json.Substring(start, j - start + 1);
                                    }
                                }
                            }
                        }
                    }
                    inString = true;
                }
                else if (ch == '{' || ch == '[') depth++;
                else if (ch == '}' || ch == ']') depth--;
            }
            return null;
        }

        public static bool TryVerifyCardType(MegaCardType registration, out string error)
        {
            error = null;
            if (registration == null) { error = "Registration is null."; return false; }
            if (string.Equals(registration.Status, "disabled", StringComparison.OrdinalIgnoreCase))
            {
                error = "Card type is disabled.";
                return false;
            }
            if (string.IsNullOrEmpty(registration.AppId) || !AppIdPattern.IsMatch(registration.AppId))
            {
                error = "Invalid app_id.";
                return false;
            }
            if (string.IsNullOrEmpty(registration.CardTypeId) || !IdentifierPattern.IsMatch(registration.CardTypeId))
            {
                error = "Invalid card_type_id.";
                return false;
            }
            return TryValidateTemplate(
                registration.Template,
                registration.RawTemplateJson,
                registration.TemplateVersion,
                registration.TemplateHash,
                out error);
        }

        public static bool TryValidateTemplate(
            JObject template,
            string rawTemplateJson,
            string expectedVersion,
            string expectedHash,
            out string error)
        {
            error = null;
            if (template == null) { error = "Template is missing."; return false; }

            var effectiveRaw = string.IsNullOrEmpty(rawTemplateJson)
                ? template.ToString(Formatting.None)
                : rawTemplateJson;
            if (Encoding.UTF8.GetByteCount(effectiveRaw) > MaxTemplateBytes)
            {
                error = "Template exceeds maximum byte size.";
                return false;
            }

            foreach (var prop in template.Properties())
            {
                if (prop.Name != "template_id" && prop.Name != "version" &&
                    prop.Name != "protocol_version" && prop.Name != "nodes")
                {
                    error = "Unsupported template property: " + prop.Name;
                    return false;
                }
            }

            var templateId = SafeText(template["template_id"], 96);
            var version = SafeText(template["version"], 32);
            if (templateId == null || !IdentifierPattern.IsMatch(templateId)) { error = "Invalid template_id."; return false; }
            if (version == null || !VersionPattern.IsMatch(version)) { error = "Invalid template version."; return false; }
            if (!string.IsNullOrEmpty(expectedVersion) && !string.Equals(version, expectedVersion, StringComparison.Ordinal))
            {
                error = "Template version mismatch.";
                return false;
            }

            if (template["protocol_version"] != null)
            {
                if (template["protocol_version"].Type != JTokenType.Integer)
                {
                    error = "Invalid protocol_version.";
                    return false;
                }
                var proto = template["protocol_version"].Value<int>();
                if (proto < 1 || proto > SupportedProtocolVersion)
                {
                    error = "Unsupported protocol_version.";
                    return false;
                }
            }

            if (!string.IsNullOrEmpty(expectedHash))
            {
                if (!HashPattern.IsMatch(expectedHash)) { error = "Invalid template_hash format."; return false; }
                var rawOk = !string.IsNullOrEmpty(rawTemplateJson) &&
                    string.Equals(ComputeTemplateHash(rawTemplateJson), expectedHash, StringComparison.Ordinal);
                var compactOk = !rawOk &&
                    string.Equals(ComputeTemplateHash(template.ToString(Formatting.None)), expectedHash, StringComparison.Ordinal);
                if (!rawOk && !compactOk)
                {
                    error = "Template hash mismatch.";
                    return false;
                }
            }

            var nodes = template["nodes"] as JArray;
            if (nodes == null || nodes.Count < 1 || nodes.Count > 20)
            {
                error = "Template must define 1-20 root nodes.";
                return false;
            }

            var count = 0;
            var inferredProto = 1;
            foreach (var node in nodes)
            {
                if (!ValidateNode(node as JObject, 1, ref count, ref inferredProto, out error)) return false;
            }

            if (template["protocol_version"] != null && template["protocol_version"].Value<int>() < inferredProto)
            {
                error = "Declared protocol_version is lower than required by nodes.";
                return false;
            }

            return true;
        }

        private static bool ValidateNode(JObject node, int depth, ref int count, ref int inferredProto, out string error)
        {
            error = null;
            if (node == null) { error = "Node must be an object."; return false; }
            count++;
            if (depth > MaxDepth) { error = "Nesting depth exceeds limit."; return false; }
            if (count > MaxNodes) { error = "Node count exceeds limit."; return false; }

            var type = SafeText(node["type"], 24);
            if (type == null || !SupportedNodeTypes.Contains(type))
            {
                error = "Unsupported node type: " + (type ?? "null");
                return false;
            }

            if (type == "divider" || type == "spacer" || type == "key_value" ||
                type == "image_gallery" || type == "metric" || type == "icon" || type == "avatar")
            {
                inferredProto = Math.Max(inferredProto, 2);
            }

            switch (type)
            {
                case "text":
                    if (!OnlyAllowedKeys(node, out error, "type", "field", "text", "style", "max_lines", "weight", "tone", "align", "prefix", "suffix")) return false;
                    if (!HasValidBinding(node, "field") && SafeText(node["text"], 500) == null) { error = "text requires field or text."; return false; }
                    return true;
                case "image":
                    if (!OnlyAllowedKeys(node, out error, "type", "field", "url", "style", "aspect", "fit", "radius", "alt", "alt_field")) return false;
                    if (!HasValidBinding(node, "field"))
                    {
                        if (!IsSafeHttpsUrl(SafeText(node["url"], 2048))) { error = "image requires safe HTTPS url or field."; return false; }
                    }
                    else if (node["url"] != null && !IsSafeHttpsUrl(SafeText(node["url"], 2048)))
                    {
                        error = "image fallback url must be safe HTTPS.";
                        return false;
                    }
                    return true;
                case "badge":
                    if (!OnlyAllowedKeys(node, out error, "type", "field", "text", "style", "tone")) return false;
                    if (!HasValidBinding(node, "field") && SafeText(node["text"], 120) == null) { error = "badge requires field or text."; return false; }
                    return true;
                case "progress":
                    if (!OnlyAllowedKeys(node, out error, "type", "field", "value_field", "min", "max", "label", "label_field", "style", "tone")) return false;
                    if (!HasValidBinding(node, "field") && !HasValidBinding(node, "value_field")) { error = "progress requires field."; return false; }
                    return true;
                case "divider":
                    return OnlyAllowedKeys(node, out error, "type", "style", "spacing");
                case "spacer":
                    return OnlyAllowedKeys(node, out error, "type", "size");
                case "action":
                    if (!OnlyAllowedKeys(node, out error, "type", "action_id", "label", "label_field", "style", "icon")) return false;
                    var actionId = SafeText(node["action_id"], 64);
                    if (actionId == null || !ActionIdPattern.IsMatch(actionId)) { error = "Invalid action_id."; return false; }
                    var icon = SafeText(node["icon"], 32);
                    if (icon != null && !SafeIcons.Contains(icon)) { error = "Unsupported action icon."; return false; }
                    return true;
                case "key_value":
                    if (!OnlyAllowedKeys(node, out error, "type", "label", "label_field", "field", "value", "tone", "max_lines")) return false;
                    if (!HasValidBinding(node, "label_field") && SafeText(node["label"], 64) == null) { error = "key_value requires label."; return false; }
                    if (!HasValidBinding(node, "field") && SafeText(node["value"], 200) == null) { error = "key_value requires value."; return false; }
                    return true;
                case "metric":
                    if (!OnlyAllowedKeys(node, out error, "type", "label", "label_field", "field", "value", "unit", "tone")) return false;
                    if (!HasValidBinding(node, "label_field") && SafeText(node["label"], 64) == null) { error = "metric requires label."; return false; }
                    if (!HasValidBinding(node, "field") && SafeText(node["value"], 64) == null) { error = "metric requires value."; return false; }
                    return true;
                case "icon":
                    if (!OnlyAllowedKeys(node, out error, "type", "name", "size", "tone")) return false;
                    var name = SafeText(node["name"], 32);
                    if (name == null || !SafeIcons.Contains(name)) { error = "Unsupported icon name."; return false; }
                    return true;
                case "avatar":
                    if (!OnlyAllowedKeys(node, out error, "type", "field", "url", "name", "name_field", "size")) return false;
                    if (node["url"] != null && !IsSafeHttpsUrl(SafeText(node["url"], 2048))) { error = "avatar url must be safe HTTPS."; return false; }
                    return true;
                case "image_gallery":
                    if (!OnlyAllowedKeys(node, out error, "type", "field", "columns", "aspect", "max_items")) return false;
                    if (!HasValidBinding(node, "field")) { error = "image_gallery requires field."; return false; }
                    return true;
                case "stack":
                    if (!OnlyAllowedKeys(node, out error, "type", "direction", "style", "spacing", "align", "padding", "children")) return false;
                    return ValidateChildren(node, depth, ref count, ref inferredProto, 20, out error);
                case "grid":
                    if (!OnlyAllowedKeys(node, out error, "type", "columns", "spacing", "children")) return false;
                    return ValidateChildren(node, depth, ref count, ref inferredProto, 8, out error);
                default:
                    error = "Unsupported node type.";
                    return false;
            }
        }

        private static bool ValidateChildren(JObject node, int depth, ref int count, ref int inferredProto, int maxChildren, out string error)
        {
            error = null;
            var children = node["children"] as JArray;
            if (children == null || children.Count < 1 || children.Count > maxChildren)
            {
                error = "Invalid children array.";
                return false;
            }
            foreach (var child in children)
            {
                if (!ValidateNode(child as JObject, depth + 1, ref count, ref inferredProto, out error)) return false;
            }
            return true;
        }

        public static bool IsSafeHttpsUrl(string input, IEnumerable<string> allowedDomains = null)
        {
            if (!DeepLinkValidator.TryValidate(input, out var normalized)) return false;
            if (!Uri.TryCreate(normalized, UriKind.Absolute, out var uri)) return false;
            if (!string.Equals(uri.Scheme, "https", StringComparison.OrdinalIgnoreCase) ||
                !uri.IsDefaultPort || string.IsNullOrEmpty(uri.Host) || IsLocalOrPrivateHost(uri.Host))
            {
                return false;
            }
            if (allowedDomains != null)
            {
                var domains = allowedDomains.Where(d => !string.IsNullOrWhiteSpace(d)).ToArray();
                if (domains.Length > 0 && !DomainMatches(uri.Host, domains)) return false;
            }
            return true;
        }

        public static bool TryValidateActionUri(
            string input,
            string actionKind,
            IEnumerable<string> registeredProtocols,
            IEnumerable<string> allowedDomains,
            out Uri targetUri)
        {
            targetUri = null;
            if (!DeepLinkValidator.TryValidate(input, out var normalized)) return false;
            if (!Uri.TryCreate(normalized, UriKind.Absolute, out var uri) || string.IsNullOrEmpty(uri.Host)) return false;
            var scheme = uri.Scheme.ToLowerInvariant();
            if (scheme.StartsWith("ms-", StringComparison.Ordinal) || ForbiddenSchemes.Contains(scheme)) return false;
            if (!string.IsNullOrEmpty(actionKind) && !AllowedActionKinds.Contains(actionKind)) return false;

            if (string.Equals(actionKind, "internal_route", StringComparison.Ordinal) ||
                string.Equals(scheme, "mobilecore", StringComparison.Ordinal))
            {
                if (!InternalRoutePattern.IsMatch(normalized)) return false;
                if (registeredProtocols != null && registeredProtocols.Any() && !MatchesProtocol(normalized, registeredProtocols))
                {
                    return false;
                }
                targetUri = uri;
                return true;
            }

            if (string.Equals(scheme, "https", StringComparison.Ordinal))
            {
                if (!IsSafeHttpsUrl(normalized, allowedDomains)) return false;
                targetUri = uri;
                return true;
            }

            if (string.Equals(actionKind, "open_url", StringComparison.Ordinal)) return false;
            if (registeredProtocols == null || !MatchesProtocol(normalized, registeredProtocols)) return false;
            targetUri = uri;
            return true;
        }

        public static bool TryParseCardEnvelope(
            string wireOrJson,
            MegaCardType expectedRegistration,
            out MegaCardEnvelope envelope,
            out string error)
        {
            envelope = null;
            error = null;
            if (string.IsNullOrWhiteSpace(wireOrJson) || wireOrJson.Length > 16384)
            {
                error = "Card payload is empty or exceeds size limit.";
                return false;
            }

            var normalized = wireOrJson.Replace("\r\n", "\n");
            var markerIndex = normalized.LastIndexOf(PortableCard.Marker, StringComparison.Ordinal);
            var jsonBody = markerIndex >= 0 ? normalized.Substring(markerIndex + PortableCard.Marker.Length).Trim() : normalized.Trim();

            JObject obj;
            try
            {
                using (var reader = new JsonTextReader(new StringReader(jsonBody))
                {
                    DateParseHandling = DateParseHandling.None
                })
                {
                    obj = JObject.Load(reader, new JsonLoadSettings
                    {
                        DuplicatePropertyNameHandling = DuplicatePropertyNameHandling.Error
                    });
                }
            }
            catch (JsonException)
            {
                error = "Malformed card JSON.";
                return false;
            }

            var schema = SafeText(obj["schema_version"], 8);
            if (schema != "2.0" && schema != "2.1") { error = "Unsupported schema_version."; return false; }
            var appId = SafeText(obj["app_id"], 64);
            var cardTypeId = SafeText(obj["card_type_id"], 96);
            if (appId == null || !AppIdPattern.IsMatch(appId)) { error = "Invalid app_id."; return false; }
            if (cardTypeId == null || !IdentifierPattern.IsMatch(cardTypeId)) { error = "Invalid card_type_id."; return false; }

            var contentRefObj = obj["content_ref"] as JObject;
            if (contentRefObj != null)
            {
                if (!string.Equals(SafeText(contentRefObj["app_id"], 64), appId, StringComparison.Ordinal))
                {
                    error = "content_ref.app_id does not match app_id.";
                    return false;
                }
            }

            if (schema == "2.1")
            {
                if (!TryValidateCanonicalEnvelope(obj, out error)) return false;
                var tv = SafeText(obj["template_version"], 32);
                var th = SafeText(obj["template_hash"], 32);
                if (tv == null || !VersionPattern.IsMatch(tv)) { error = "Invalid template_version."; return false; }
                if (th == null || !HashPattern.IsMatch(th)) { error = "Invalid template_hash."; return false; }
                if (expectedRegistration != null)
                {
                    if (!TryVerifyCardType(expectedRegistration, out error)) return false;
                    if (!string.Equals(appId, expectedRegistration.AppId, StringComparison.Ordinal) ||
                        !string.Equals(cardTypeId, expectedRegistration.CardTypeId, StringComparison.Ordinal) ||
                        !string.Equals(tv, expectedRegistration.TemplateVersion, StringComparison.Ordinal) ||
                        !string.Equals(th, expectedRegistration.TemplateHash, StringComparison.Ordinal))
                    {
                        error = "Envelope metadata does not match server card registration.";
                        return false;
                    }
                }
            }

            var parsed = obj.ToObject<MegaCardEnvelope>();
            if (parsed == null || string.IsNullOrWhiteSpace(parsed.FallbackTitle))
            {
                error = "Missing fallback_title.";
                return false;
            }
            if (parsed.ExpiresAtUtc.HasValue && parsed.ExpiresAtUtc.Value <= DateTimeOffset.UtcNow)
            {
                error = "Card envelope has expired.";
                return false;
            }
            if (!string.IsNullOrEmpty(parsed.FallbackUrl) && !IsSafeHttpsUrl(parsed.FallbackUrl, expectedRegistration?.AllowedDomains))
            {
                error = "Invalid fallback_url.";
                return false;
            }
            if (parsed.Actions != null && expectedRegistration != null)
            {
                foreach (var action in parsed.Actions)
                {
                    if (!StoreCard.TemplateContainsAction(expectedRegistration.Template, action.ActionId))
                    {
                        error = "Action is not declared by registered template: " + action.ActionId;
                        return false;
                    }
                    if (!TryValidateRegisteredAction(expectedRegistration, action, out error))
                    {
                        return false;
                    }
                }
            }
            else if (schema == "2.1")
            {
                // Without registry metadata only intrinsically safe actions are accepted.
                foreach (var action in parsed.Actions ?? new List<MegaCardAction>())
                    if (!TryValidateActionUri(action.Uri, action.Kind, null, null, out _))
                    {
                        error = "Action URI requires a registered policy: " + action.ActionId;
                        return false;
                    }
            }

            envelope = parsed;
            return true;
        }

        private static bool TryValidateCanonicalEnvelope(JObject obj, out string error)
        {
            error = null;
            if (!OnlyAllowedKeys(obj, out error, "schema_version", "app_id", "card_type_id", "template_version",
                "template_hash", "content_ref", "payload", "fallback_title", "fallback_url", "actions", "issued_at", "expires_at"))
                return false;

            foreach (var required in new[] { "schema_version", "app_id", "card_type_id", "template_version",
                "template_hash", "content_ref", "payload", "fallback_title", "actions", "issued_at" })
                if (obj[required] == null || obj[required].Type == JTokenType.Null)
                {
                    error = "Missing required canonical envelope property: " + required;
                    return false;
                }

            var reference = obj["content_ref"] as JObject;
            if (reference == null) { error = "content_ref must be an object."; return false; }
            if (!OnlyAllowedKeys(reference, out error, "app_id", "content_type_id", "provider_content_id", "owner_user_id"))
                return false;
            if (!CanonicalText(reference["app_id"], 64) || !CanonicalText(reference["content_type_id"], 96) ||
                !CanonicalText(reference["provider_content_id"], 256))
            {
                error = "Canonical content_ref is incomplete.";
                return false;
            }
            if (!Regex.IsMatch((string)reference["content_type_id"], @"\A[a-z0-9][a-z0-9._-]{2,95}\z", RegexOptions.CultureInvariant))
            {
                error = "Invalid content_ref.content_type_id.";
                return false;
            }
            if (reference["owner_user_id"] != null && reference["owner_user_id"].Type != JTokenType.Null &&
                (!Guid.TryParseExact(SafeText(reference["owner_user_id"], 36), "D", out var owner) || owner == Guid.Empty))
            {
                error = "Invalid content_ref.owner_user_id.";
                return false;
            }

            if (!(obj["payload"] is JObject)) { error = "payload must be an object."; return false; }
            if (!CanonicalText(obj["fallback_title"], 200)) { error = "Invalid fallback_title."; return false; }
            if (obj["fallback_url"] != null && obj["fallback_url"].Type != JTokenType.Null &&
                obj["fallback_url"].Type != JTokenType.String)
            {
                error = "fallback_url must be a string or null.";
                return false;
            }

            var actions = obj["actions"] as JArray;
            if (actions == null || actions.Count > 8) { error = "actions must be an array with at most 8 items."; return false; }
            foreach (var token in actions)
            {
                var action = token as JObject;
                if (action == null) { error = "Action must be an object."; return false; }
                if (!OnlyAllowedKeys(action, out error, "action_id", "label", "uri", "requires_installed_app", "kind", "fallback_url"))
                    return false;
                if (!ActionIdPattern.IsMatch(SafeText(action["action_id"], 64) ?? ""))
                {
                    error = "Invalid action_id.";
                    return false;
                }
                if (!CanonicalText(action["label"], 80)) { error = "Action label is required and at most 80 characters."; return false; }
                if (SafeText(action["uri"], 2048) == null || !DeepLinkValidator.TryValidate((string)action["uri"], out _))
                {
                    error = "Invalid action URI.";
                    return false;
                }
                if (action["requires_installed_app"] != null && action["requires_installed_app"].Type != JTokenType.Boolean)
                {
                    error = "requires_installed_app must be a boolean.";
                    return false;
                }
                if (action["kind"] != null && (action["kind"].Type != JTokenType.String ||
                    !AllowedActionKinds.Contains((string)action["kind"])))
                {
                    error = "Invalid action kind.";
                    return false;
                }
                if (action["fallback_url"] != null && action["fallback_url"].Type != JTokenType.Null &&
                    (!CanonicalText(action["fallback_url"], 2048) ||
                     !IsSafeHttpsUrl(SafeText(action["fallback_url"], 2048))))
                {
                    error = "Invalid action fallback_url.";
                    return false;
                }
            }

            if (!CanonicalText(obj["issued_at"], 35) ||
                !TryParseCanonicalTimestamp((string)obj["issued_at"], out var issued))
            {
                error = "Invalid issued_at.";
                return false;
            }
            if (issued > DateTimeOffset.UtcNow.AddMinutes(5))
            {
                error = "issued_at is too far in the future.";
                return false;
            }
            if (obj["expires_at"] != null && obj["expires_at"].Type != JTokenType.Null)
            {
                if (obj["expires_at"].Type != JTokenType.String ||
                    !TryParseCanonicalTimestamp((string)obj["expires_at"], out var expires))
                {
                    error = "Invalid expires_at.";
                    return false;
                }
                if (expires <= issued) { error = "expires_at must be later than issued_at."; return false; }
            }
            return true;
        }

        private static bool CanonicalText(JToken token, int maximumLength) =>
            token != null && token.Type == JTokenType.String && !string.IsNullOrWhiteSpace((string)token) &&
            ((string)token).Length <= maximumLength;

        private static bool TryParseCanonicalTimestamp(string value, out DateTimeOffset result)
        {
            result = default(DateTimeOffset);
            return value != null && value.Length >= 20 && value.Length <= 35 &&
                Regex.IsMatch(value, @"\A[0-9]{4}-[0-9]{2}-[0-9]{2}T[0-9]{2}:[0-9]{2}:[0-9]{2}(\.[0-9]{1,7})?(Z|[+-][0-9]{2}:[0-9]{2})\z", RegexOptions.CultureInvariant) &&
                DateTimeOffset.TryParse(value, CultureInfo.InvariantCulture, DateTimeStyles.None, out result);
        }

        internal static bool TryValidateRegisteredAction(MegaCardType registration, MegaCardAction action, out string error)
        {
            error = null;
            if (registration == null || action == null) { error = "Action or registration is missing."; return false; }
            if (!StoreCard.TemplateContainsAction(registration.Template, action.ActionId))
            {
                error = "Action is not declared by registered template: " + action.ActionId;
                return false;
            }
            var policies = registration.ActionPolicies;
            if (policies != null && policies.Length > 0)
            {
                var allowed = false;
                foreach (var policy in policies)
                {
                    if (policy == null) continue;
                    var matchesId = !string.IsNullOrEmpty(policy.ActionId) && policy.ActionId == action.ActionId;
                    var matchesLegacyKind = string.IsNullOrEmpty(policy.ActionId) && policy.Kind == action.Kind;
                    if (!matchesId && !matchesLegacyKind) continue;
                    var effectiveKind = action.Kind ?? (matchesId ? policy.Kind : null);
                    if (!string.IsNullOrEmpty(policy.Kind) && policy.Kind != effectiveKind) continue;
                    if (!TryValidateActionUri(action.Uri, effectiveKind, registration.ProtocolUris, registration.AllowedDomains, out _))
                        continue;
                    if (policy.AllowedSchemes != null && policy.AllowedSchemes.Length > 0 &&
                        !policy.AllowedSchemes.Any(scheme => ActionSchemeMatches(scheme, action.Uri))) continue;
                    if (policy.AllowedDomains != null && policy.AllowedDomains.Length > 0)
                    {
                        string domainValue = action.FallbackUrl;
                        if (string.IsNullOrWhiteSpace(domainValue) && Uri.TryCreate(action.Uri, UriKind.Absolute, out var actionUri) &&
                            actionUri.Scheme == "https") domainValue = action.Uri;
                        if (!string.IsNullOrWhiteSpace(domainValue) &&
                            (!Uri.TryCreate(domainValue, UriKind.Absolute, out var domainUri) || domainUri.Scheme != "https" ||
                             !DomainMatches(domainUri.Host, policy.AllowedDomains))) continue;
                    }
                    if (policy.FallbackWeb == false && !string.IsNullOrWhiteSpace(action.FallbackUrl)) continue;
                    allowed = true;
                    break;
                }
                if (!allowed)
                {
                    error = "Action URI rejected by registered policy: " + action.ActionId;
                    return false;
                }
            }
            else if (!TryValidateActionUri(action.Uri, action.Kind, registration.ProtocolUris, registration.AllowedDomains, out _))
            {
                error = "Action URI rejected by registered policy: " + action.ActionId;
                return false;
            }
            if (!string.IsNullOrWhiteSpace(action.FallbackUrl) &&
                !IsSafeHttpsUrl(action.FallbackUrl, registration.AllowedDomains))
            {
                error = "Action fallback URL is not an allowed safe HTTPS URL.";
                return false;
            }
            return true;
        }

        private static bool ActionSchemeMatches(string configured, string uri)
        {
            if (string.IsNullOrWhiteSpace(configured)) return false;
            var scheme = configured.Trim();
            if (scheme.EndsWith("://", StringComparison.Ordinal)) scheme = scheme.Substring(0, scheme.Length - 3);
            else if (scheme.EndsWith(":", StringComparison.Ordinal)) scheme = scheme.TrimEnd(':');
            return Uri.TryCreate(uri, UriKind.Absolute, out var target) &&
                string.Equals(target.Scheme, scheme, StringComparison.OrdinalIgnoreCase);
        }

        internal static bool OnlyAllowedKeys(JObject obj, out string error, params string[] allowed)
        {
            error = null;
            foreach (var prop in obj.Properties())
            {
                if (Array.IndexOf(allowed, prop.Name) < 0)
                {
                    error = "Unsupported property: " + prop.Name;
                    return false;
                }
            }
            return true;
        }

        internal static bool HasValidBinding(JObject node, string key)
        {
            var binding = SafeText(node[key], 128);
            return binding != null && BindingPattern.IsMatch(binding);
        }

        internal static string SafeText(JToken token, int limit)
        {
            if (token == null || token.Type != JTokenType.String) return null;
            var text = token.Value<string>();
            if (string.IsNullOrWhiteSpace(text)) return null;
            foreach (var c in text)
            {
                if (char.IsControl(c) && c != '\n' && c != '\r' && c != '\t') return null;
            }
            return text.Length > limit ? text.Substring(0, limit) : text;
        }

        private static bool MatchesProtocol(string uri, IEnumerable<string> protocols)
        {
            foreach (var raw in protocols)
            {
                if (string.IsNullOrWhiteSpace(raw)) continue;
                var protocol = raw.Trim();
                if (protocol.EndsWith("://", StringComparison.Ordinal))
                {
                    if (uri.StartsWith(protocol, StringComparison.OrdinalIgnoreCase)) return true;
                }
                else if (protocol.EndsWith(":", StringComparison.Ordinal))
                {
                    if (uri.StartsWith(protocol + "//", StringComparison.OrdinalIgnoreCase)) return true;
                }
                else if (uri.StartsWith(protocol.TrimEnd('/') + "/", StringComparison.OrdinalIgnoreCase))
                {
                    return true;
                }
            }
            return false;
        }

        private static bool IsLocalOrPrivateHost(string host)
        {
            if (string.IsNullOrWhiteSpace(host) ||
                string.Equals(host, "localhost", StringComparison.OrdinalIgnoreCase) ||
                host.EndsWith(".local", StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
            IPAddress ip;
            if (IPAddress.TryParse(host, out ip))
            {
                if (IPAddress.IsLoopback(ip)) return true;
                var bytes = ip.GetAddressBytes();
                if (bytes.Length == 4)
                {
                    return bytes[0] == 10 || bytes[0] == 127 || bytes[0] == 0 ||
                        (bytes[0] == 169 && bytes[1] == 254) ||
                        (bytes[0] == 172 && bytes[1] >= 16 && bytes[1] <= 31) ||
                        (bytes[0] == 192 && bytes[1] == 168);
                }
                return ip.IsIPv6LinkLocal || ip.IsIPv6SiteLocal || ip.IsIPv6Multicast;
            }
            return false;
        }

        private static bool DomainMatches(string host, string[] allowedDomains)
        {
            foreach (var domain in allowedDomains)
            {
                if (string.Equals(host, domain, StringComparison.OrdinalIgnoreCase) ||
                    host.EndsWith("." + domain, StringComparison.OrdinalIgnoreCase))
                {
                    return true;
                }
            }
            return false;
        }
    }

    /// <summary>Fluent typed payload builder for arbitrary card schemas.</summary>
    public sealed class DynamicCardPayloadBuilder
    {
        private readonly JObject _payload = new JObject();

        public DynamicCardPayloadBuilder Set(string key, string value)
        {
            if (string.IsNullOrWhiteSpace(key)) throw new ArgumentException("Payload key is required.", nameof(key));
            if (value != null) _payload[key] = value;
            return this;
        }

        public DynamicCardPayloadBuilder Set(string key, double value)
        {
            if (string.IsNullOrWhiteSpace(key)) throw new ArgumentException("Payload key is required.", nameof(key));
            _payload[key] = value;
            return this;
        }

        public DynamicCardPayloadBuilder Set(string key, long value)
        {
            if (string.IsNullOrWhiteSpace(key)) throw new ArgumentException("Payload key is required.", nameof(key));
            _payload[key] = value;
            return this;
        }

        public DynamicCardPayloadBuilder Set(string key, bool value)
        {
            if (string.IsNullOrWhiteSpace(key)) throw new ArgumentException("Payload key is required.", nameof(key));
            _payload[key] = value;
            return this;
        }

        public DynamicCardPayloadBuilder SetList(string key, IEnumerable<string> values)
        {
            if (string.IsNullOrWhiteSpace(key)) throw new ArgumentException("Payload key is required.", nameof(key));
            if (values != null) _payload[key] = new JArray(values.Where(v => v != null));
            return this;
        }

        public DynamicCardPayloadBuilder SetObject(string key, Action<DynamicCardPayloadBuilder> configure)
        {
            if (string.IsNullOrWhiteSpace(key)) throw new ArgumentException("Payload key is required.", nameof(key));
            var nested = new DynamicCardPayloadBuilder();
            configure(nested);
            _payload[key] = nested.Build();
            return this;
        }

        public JObject Build() => (JObject)_payload.DeepClone();
    }

    /// <summary>Fluent typed builder for declarative Protocol v1/v2 card layout templates.</summary>
    public sealed class DynamicCardTemplateBuilder
    {
        private readonly string _templateId;
        private readonly string _version;
        private readonly int _protocolVersion;
        private readonly JArray _nodes = new JArray();

        public DynamicCardTemplateBuilder(string templateId, string version, int protocolVersion = 2)
        {
            _templateId = templateId;
            _version = version;
            _protocolVersion = protocolVersion;
        }

        public DynamicCardTemplateBuilder AddText(string field = null, string text = null, string style = "body",
            int? maxLines = null, string weight = null, string tone = null, string align = null, string prefix = null, string suffix = null)
        {
            var node = new JObject { ["type"] = "text" };
            if (!string.IsNullOrEmpty(field)) node["field"] = field;
            if (!string.IsNullOrEmpty(text)) node["text"] = text;
            if (!string.IsNullOrEmpty(style)) node["style"] = style;
            if (maxLines.HasValue) node["max_lines"] = maxLines.Value;
            if (!string.IsNullOrEmpty(weight)) node["weight"] = weight;
            if (!string.IsNullOrEmpty(tone)) node["tone"] = tone;
            if (!string.IsNullOrEmpty(align)) node["align"] = align;
            if (!string.IsNullOrEmpty(prefix)) node["prefix"] = prefix;
            if (!string.IsNullOrEmpty(suffix)) node["suffix"] = suffix;
            _nodes.Add(node);
            return this;
        }

        public DynamicCardTemplateBuilder AddBadge(string field = null, string text = null, string tone = "accent")
        {
            var node = new JObject { ["type"] = "badge", ["tone"] = tone };
            if (!string.IsNullOrEmpty(field)) node["field"] = field;
            if (!string.IsNullOrEmpty(text)) node["text"] = text;
            _nodes.Add(node);
            return this;
        }

        public DynamicCardTemplateBuilder AddImage(string field = null, string url = null, string aspect = "wide", string fit = null, string radius = null)
        {
            var node = new JObject { ["type"] = "image", ["aspect"] = aspect };
            if (!string.IsNullOrEmpty(field)) node["field"] = field;
            if (!string.IsNullOrEmpty(url)) node["url"] = url;
            if (!string.IsNullOrEmpty(fit)) node["fit"] = fit;
            if (!string.IsNullOrEmpty(radius)) node["radius"] = radius;
            _nodes.Add(node);
            return this;
        }

        public DynamicCardTemplateBuilder AddProgress(string valueField, double min = 0, double max = 100, string label = null, string tone = "accent")
        {
            var node = new JObject { ["type"] = "progress", ["value_field"] = valueField, ["min"] = min, ["max"] = max, ["tone"] = tone };
            if (!string.IsNullOrEmpty(label)) node["label"] = label;
            _nodes.Add(node);
            return this;
        }

        public DynamicCardTemplateBuilder AddDivider(int spacing = 6)
        {
            _nodes.Add(new JObject { ["type"] = "divider", ["spacing"] = spacing });
            return this;
        }

        public DynamicCardTemplateBuilder AddSpacer(string size = "sm")
        {
            _nodes.Add(new JObject { ["type"] = "spacer", ["size"] = size });
            return this;
        }

        public DynamicCardTemplateBuilder AddKeyValue(string label, string field, string tone = null)
        {
            var node = new JObject { ["type"] = "key_value", ["label"] = label, ["field"] = field };
            if (!string.IsNullOrEmpty(tone)) node["tone"] = tone;
            _nodes.Add(node);
            return this;
        }

        public DynamicCardTemplateBuilder AddMetric(string label, string field, string unit = null, string tone = "accent")
        {
            var node = new JObject { ["type"] = "metric", ["label"] = label, ["field"] = field, ["tone"] = tone };
            if (!string.IsNullOrEmpty(unit)) node["unit"] = unit;
            _nodes.Add(node);
            return this;
        }

        public DynamicCardTemplateBuilder AddIcon(string name, string size = "md", string tone = "accent")
        {
            _nodes.Add(new JObject { ["type"] = "icon", ["name"] = name, ["size"] = size, ["tone"] = tone });
            return this;
        }

        public DynamicCardTemplateBuilder AddAvatar(string field, string nameField = null, string size = "md")
        {
            var node = new JObject { ["type"] = "avatar", ["field"] = field, ["size"] = size };
            if (!string.IsNullOrEmpty(nameField)) node["name_field"] = nameField;
            _nodes.Add(node);
            return this;
        }

        public DynamicCardTemplateBuilder AddImageGallery(string field, int columns = 2, string aspect = "wide", int maxItems = 4)
        {
            _nodes.Add(new JObject { ["type"] = "image_gallery", ["field"] = field, ["columns"] = columns, ["aspect"] = aspect, ["max_items"] = maxItems });
            return this;
        }

        public DynamicCardTemplateBuilder AddAction(string actionId, string label = null, string labelField = null, string style = "primary", string icon = null)
        {
            var node = new JObject { ["type"] = "action", ["action_id"] = actionId, ["style"] = style };
            if (!string.IsNullOrEmpty(label)) node["label"] = label;
            if (!string.IsNullOrEmpty(labelField)) node["label_field"] = labelField;
            if (!string.IsNullOrEmpty(icon)) node["icon"] = icon;
            _nodes.Add(node);
            return this;
        }

        public DynamicCardTemplateBuilder AddStack(string direction, int spacing, Action<DynamicCardTemplateBuilder> children, string align = null)
        {
            var nested = new DynamicCardTemplateBuilder(_templateId, _version, _protocolVersion);
            children(nested);
            var node = new JObject { ["type"] = "stack", ["direction"] = direction, ["spacing"] = spacing, ["children"] = nested._nodes };
            if (!string.IsNullOrEmpty(align)) node["align"] = align;
            _nodes.Add(node);
            return this;
        }

        public DynamicCardTemplateBuilder AddGrid(int columns, int spacing, Action<DynamicCardTemplateBuilder> children)
        {
            var nested = new DynamicCardTemplateBuilder(_templateId, _version, _protocolVersion);
            children(nested);
            _nodes.Add(new JObject { ["type"] = "grid", ["columns"] = columns, ["spacing"] = spacing, ["children"] = nested._nodes });
            return this;
        }

        public JObject Build()
        {
            var template = new JObject
            {
                ["template_id"] = _templateId,
                ["version"] = _version
            };
            if (_protocolVersion > 1) template["protocol_version"] = _protocolVersion;
            template["nodes"] = (JArray)_nodes.DeepClone();
            if (!DynamicCardProtocol.TryValidateTemplate(template, null, _version, null, out var error))
            {
                throw new InvalidOperationException("Invalid card template: " + error);
            }
            return template;
        }

        public string ToJson() => Build().ToString(Formatting.None);

        public string ComputeHash() => DynamicCardProtocol.ComputeTemplateHash(ToJson());
    }

    /// <summary>
    /// Universal Card 2.1 envelope & content registration builder driven by server Card Registry metadata.
    /// Eliminates the need to add a dedicated SDK class for every new card type.
    /// </summary>
    public sealed class DynamicCardBuilder
    {
        private readonly MegaCardType _registration;
        private readonly string _providerContentId;
        private readonly List<MegaCardAction> _actions = new List<MegaCardAction>();
        private JObject _payload = new JObject();
        private string _fallbackTitle;
        private string _fallbackUrl;
        private string _audience = "friends";
        private DateTimeOffset? _expiresAtUtc;
        private Guid? _ownerUserId;

        private DynamicCardBuilder(MegaCardType registration, string providerContentId)
        {
            if (registration == null) throw new ArgumentNullException(nameof(registration));
            if (string.IsNullOrWhiteSpace(providerContentId) || providerContentId.Length > 256)
                throw new ArgumentException("Provider content id must be 1-256 characters.", nameof(providerContentId));
            if (!DynamicCardProtocol.TryVerifyCardType(registration, out var error))
                throw new ArgumentException("Card registration failed verification: " + error, nameof(registration));
            _registration = registration;
            _providerContentId = providerContentId.Trim();
        }

        public static DynamicCardBuilder ForRegistration(MegaCardType registration, string providerContentId) =>
            new DynamicCardBuilder(registration, providerContentId);

        public DynamicCardBuilder WithPayload(JObject payload)
        {
            _payload = payload != null ? (JObject)payload.DeepClone() : new JObject();
            return this;
        }

        public DynamicCardBuilder WithPayload(Action<DynamicCardPayloadBuilder> configure)
        {
            var builder = new DynamicCardPayloadBuilder();
            configure(builder);
            _payload = builder.Build();
            return this;
        }

        public DynamicCardBuilder WithFallback(string title, string fallbackUrl = null)
        {
            if (string.IsNullOrWhiteSpace(title) || title.Length > 200)
                throw new ArgumentException("Fallback title must be 1-200 characters.", nameof(title));
            if (!string.IsNullOrWhiteSpace(fallbackUrl) && !DynamicCardProtocol.IsSafeHttpsUrl(fallbackUrl, _registration.AllowedDomains))
                throw new ArgumentException("Fallback URL is not an allowed safe HTTPS URL.", nameof(fallbackUrl));
            _fallbackTitle = title.Trim();
            _fallbackUrl = string.IsNullOrWhiteSpace(fallbackUrl) ? null : fallbackUrl.Trim();
            return this;
        }

        public DynamicCardBuilder WithAudience(string audience)
        {
            _audience = string.IsNullOrWhiteSpace(audience) ? "friends" : audience.Trim();
            return this;
        }

        public DynamicCardBuilder WithOwner(Guid ownerUserId)
        {
            _ownerUserId = ownerUserId;
            return this;
        }

        public DynamicCardBuilder WithExpiry(DateTimeOffset expiresAtUtc)
        {
            _expiresAtUtc = expiresAtUtc;
            return this;
        }

        public DynamicCardBuilder WithAction(
            string actionId,
            string label,
            string uri,
            string kind = null,
            bool requiresInstalledApp = false,
            string fallbackUrl = null)
        {
            if (_actions.Count >= 8) throw new InvalidOperationException("A card supports at most 8 actions.");
            if (!StoreCard.TemplateContainsAction(_registration.Template, actionId))
                throw new ArgumentException("Action '" + actionId + "' is not declared by the registered template.", nameof(actionId));
            if (!string.IsNullOrWhiteSpace(label) && label.Trim().Length > 80)
                throw new ArgumentException("Action label must be at most 80 characters.", nameof(label));
            var action = new MegaCardAction { ActionId = actionId, Uri = uri, Kind = kind, FallbackUrl = fallbackUrl };
            if (!DynamicCardProtocol.TryValidateRegisteredAction(_registration, action, out var policyError))
                throw new ArgumentException(policyError, nameof(uri));

            _actions.Add(new MegaCardAction
            {
                ActionId = actionId,
                Label = string.IsNullOrWhiteSpace(label) ? "打开内容" : label.Trim(),
                Uri = uri.Trim(),
                Kind = kind,
                RequiresInstalledApp = requiresInstalledApp,
                FallbackUrl = string.IsNullOrWhiteSpace(fallbackUrl) ? null : fallbackUrl.Trim()
            });
            return this;
        }

        public MegaContentRef BuildContentRef() =>
            new MegaContentRef(_registration.AppId, _registration.ContentTypeId ?? _registration.CardTypeId, _providerContentId, _ownerUserId);

        public MegaContentRegistration BuildContentRegistration()
        {
            EnsureFallbackTitle();
            return new MegaContentRegistration
            {
                ContentRef = BuildContentRef(),
                CardTypeId = _registration.CardTypeId,
                Payload = (JObject)_payload.DeepClone(),
                FallbackTitle = _fallbackTitle,
                FallbackUrl = _fallbackUrl,
                Actions = new List<MegaCardAction>(_actions),
                Audience = _audience
            };
        }

        public MegaCardEnvelope BuildEnvelope(DateTimeOffset? issuedAtUtc = null)
        {
            EnsureFallbackTitle();
            var issued = issuedAtUtc ?? DateTimeOffset.UtcNow;
            if (_expiresAtUtc.HasValue && _expiresAtUtc.Value <= issued)
                throw new InvalidOperationException("expires_at must be later than issued_at.");
            return new MegaCardEnvelope
            {
                SchemaVersion = "2.1",
                AppId = _registration.AppId,
                CardTypeId = _registration.CardTypeId,
                TemplateVersion = _registration.TemplateVersion,
                TemplateHash = _registration.TemplateHash,
                ContentRef = BuildContentRef(),
                Payload = (JObject)_payload.DeepClone(),
                FallbackTitle = _fallbackTitle,
                FallbackUrl = _fallbackUrl,
                Actions = new List<MegaCardAction>(_actions),
                IssuedAtUtc = issued,
                ExpiresAtUtc = _expiresAtUtc
            };
        }

        public string BuildWire(DateTimeOffset? issuedAtUtc = null) =>
            PortableCard.Marker + JsonConvert.SerializeObject(BuildEnvelope(issuedAtUtc), Formatting.None);

        internal MegaCardType Registration => _registration;
        internal string FallbackTitle => _fallbackTitle;
        internal string FallbackUrl => _fallbackUrl;
        internal List<MegaCardAction> Actions => _actions;

        private void EnsureFallbackTitle()
        {
            if (string.IsNullOrWhiteSpace(_fallbackTitle))
                throw new InvalidOperationException("Call WithFallback(...) before building a card.");
        }
    }
}
