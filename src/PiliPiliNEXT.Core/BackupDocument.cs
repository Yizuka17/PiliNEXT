using System.Text.Json;
using System.Text.Json.Nodes;

namespace PiliPiliNEXT.Core;

/// <summary>Lossless storage for the original GStorage and LoginAccount JSON contracts.</summary>
public sealed class BackupDocument
{
    public static readonly JsonSerializerOptions JsonOptions = new() { WriteIndented = true };
    public JsonObject Settings { get; private set; } = new();
    public JsonObject Video { get; private set; } = new();
    public JsonObject Accounts { get; private set; } = new();
    private JsonObject _settingsRoot = new();
    public string ExportSettings()
    {
        var root = (JsonObject)_settingsRoot.DeepClone();
        root["setting"] = Settings.DeepClone(); root["video"] = Video.DeepClone();
        return root.ToJsonString(JsonOptions);
    }
    public string ExportAccounts() => Accounts.ToJsonString(JsonOptions);
    public void ImportSettings(string json)
    {
        var root = ParseObject(json);
        if (root["setting"] is not JsonObject setting || root["video"] is not JsonObject video)
            throw new FormatException("设置备份必须包含 setting 和 video 对象。");
        // Validate before replacing either section; a malformed import leaves current state intact.
        _settingsRoot = (JsonObject)root.DeepClone();
        Settings = (JsonObject)setting.DeepClone(); Video = (JsonObject)video.DeepClone();
    }
    public void ImportAccounts(string json)
    {
        var incoming = ParseObject(json);
        foreach (var (id, node) in incoming)
        {
            if (!long.TryParse(id, out var mid) || mid <= 0 || node is not JsonObject account || account["cookies"] is not JsonObject cookies)
                throw new FormatException("账户备份应以用户 ID 为键，并包含 cookies 对象。");
            foreach (var (name, value) in cookies)
                if (value is not JsonValue v || !v.TryGetValue<string>(out _)) throw new FormatException($"Cookie {name} 必须是字符串。");
            if (cookies["DedeUserID"]?.GetValue<string>() != id)
                throw new FormatException("账户 ID 与 DedeUserID 不一致。");
            if (account["type"] is JsonNode roles && (roles is not JsonArray array || array.Any(x => x is not JsonValue v || !v.TryGetValue<int>(out var role) || role < 0)))
                throw new FormatException("账户角色必须为非负整数。");
        }
        var merged = (JsonObject)Accounts.DeepClone();
        foreach (var (id, account) in incoming) merged[id] = account?.DeepClone();
        // Original import merges accounts; duplicate roles resolve to the imported account.
        foreach (var (id, node) in incoming)
            if (node?["type"] is JsonArray roles)
                foreach (var other in merged.Where(x => x.Key != id))
                    if (other.Value?["type"] is JsonArray otherRoles)
                        for (var i = otherRoles.Count - 1; i >= 0; i--)
                            if (roles.Any(r => JsonNode.DeepEquals(r, otherRoles[i]))) otherRoles.RemoveAt(i);
        Accounts = merged;
    }
    public JsonObject? AccountFor(int role) => Accounts.Select(x => x.Value).OfType<JsonObject>()
        .LastOrDefault(x => x["type"] is JsonArray types && types.Any(t => t?.GetValue<int>() == role));
    public string CookieHeader(int role) => AccountFor(role)?["cookies"] is JsonObject cookies
        ? string.Join("; ", cookies.Select(x => $"{x.Key}={x.Value!.GetValue<string>()}")) : "";
    public string Csrf(int role = 0) => AccountFor(role)?["cookies"]?["bili_jct"]?.GetValue<string>() ?? "";
    public string Mid(int role = 0) => AccountFor(role)?["cookies"]?["DedeUserID"]?.GetValue<string>() ?? "0";
    public bool Bool(string key, bool fallback = false) => Settings[key] is JsonValue v && v.TryGetValue<bool>(out var result) ? result : fallback;
    public double Number(string key,double fallback=0)
    {
        if(Settings[key] is not JsonValue value||value.GetValueKind()!=JsonValueKind.Number)return fallback;
        return double.TryParse(value.ToJsonString(),System.Globalization.NumberStyles.Float,System.Globalization.CultureInfo.InvariantCulture,out var result)&&double.IsFinite(result)?result:fallback;
    }
    public string Text(string key, string fallback = "") => Settings[key] is JsonValue v && v.TryGetValue<string>(out var result) ? result : fallback;
    public void Set(string key, bool value) => Settings[key] = value;
    public void Set(string key, double value) => Settings[key] = value;
    public void Set(string key, string value) => Settings[key] = value;
    private static JsonObject ParseObject(string json)
    {
        if (json.Length > 16 * 1024 * 1024) throw new FormatException("备份文件超过 16 MB。");
        try { return JsonNode.Parse(json, documentOptions: new() { MaxDepth = 64 }) as JsonObject ?? throw new FormatException("备份必须是 JSON 对象。"); }
        catch (JsonException) { throw new FormatException("备份 JSON 格式无效。"); }
    }
}
