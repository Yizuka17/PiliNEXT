using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Nodes;
using PiliPiliNEXT.Core;

namespace PiliPiliNEXT.Services;

[System.Runtime.Versioning.SupportedOSPlatform("windows")]
internal sealed class AppStore
{
    internal static string Root => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "PiliPiliNEXT");
    internal BackupDocument Backup { get; } = new();
    internal JsonObject Preferences { get; private set; } = new();
    internal event Action? Changed;
    private readonly string _root;
    internal AppStore(string? directory=null)
    {
        _root=directory??Root;Directory.CreateDirectory(_root);
        var settings=Path.Combine(_root,"settings.dpapi");var legacy=Path.Combine(_root,"settings.json");
        var accounts = Path.Combine(_root, "accounts.dpapi");
        var appearance = Path.Combine(_root, "preferences.json");
        if(File.Exists(settings))Backup.ImportSettings(Encoding.UTF8.GetString(ProtectedData.Unprotect(File.ReadAllBytes(settings),null,DataProtectionScope.CurrentUser)));
        else if(File.Exists(legacy))
        {
            Backup.ImportSettings(File.ReadAllText(legacy));var encrypted=ProtectedData.Protect(Encoding.UTF8.GetBytes(Backup.ExportSettings()),null,DataProtectionScope.CurrentUser);AtomicWrite(settings,encrypted);
            // Verify the new copy before removing the old plaintext cache. User backup files
            // selected through import/export are separate and retain the upstream JSON format.
            var verified=Encoding.UTF8.GetString(ProtectedData.Unprotect(File.ReadAllBytes(settings),null,DataProtectionScope.CurrentUser));if(verified!=Backup.ExportSettings())throw new CryptographicException("本地设置迁移校验失败。");File.Delete(legacy);
        }
        if (File.Exists(accounts)) Backup.ImportAccounts(Encoding.UTF8.GetString(ProtectedData.Unprotect(File.ReadAllBytes(accounts), null, DataProtectionScope.CurrentUser)));
        if (File.Exists(appearance)) Preferences = JsonNode.Parse(File.ReadAllText(appearance)) as JsonObject ?? new();
        RestoreVerification();
    }
    internal string Text(string key, string fallback = "") => Preferences.Str(key, fallback);
    internal double Number(string key, double fallback = 0) => Preferences.Double(key, fallback);
    internal bool Bool(string key, bool fallback = false) => bool.TryParse(Preferences.Str(key), out var result) ? result : fallback;
    internal void Set(string key, string value) { Preferences[key] = value; SavePreferences(); }
    internal void Set(string key, double value) { Preferences[key] = value; SavePreferences(); }
    internal void Set(string key, bool value) { Preferences[key] = value; SavePreferences(); }
    internal void Save()
    {
        AtomicWrite(Path.Combine(_root,"settings.dpapi"),ProtectedData.Protect(Encoding.UTF8.GetBytes(Backup.ExportSettings()),null,DataProtectionScope.CurrentUser));
        AtomicWrite(Path.Combine(_root,"accounts.dpapi"), ProtectedData.Protect(Encoding.UTF8.GetBytes(Backup.ExportAccounts()), null, DataProtectionScope.CurrentUser));
        AtomicWrite(Path.Combine(_root,"preferences.json"), Encoding.UTF8.GetBytes(Preferences.ToJsonString(BackupDocument.JsonOptions)));
        Changed?.Invoke();
    }
    internal JsonObject? ReadDanmakuRules()
    {
        var path=Path.Combine(_root,"danmaku-rules.dpapi");if(!File.Exists(path))return null;
        try{return JsonNode.Parse(ProtectedData.Unprotect(File.ReadAllBytes(path),null,DataProtectionScope.CurrentUser)) as JsonObject;}catch(System.Security.Cryptography.CryptographicException){return null;}catch(System.Text.Json.JsonException){return null;}
    }
    internal JsonArray ReadPrivateList(string name)
    {
        var path=Path.Combine(_root,name+".dpapi");if(!File.Exists(path))return new();
        try{return JsonNode.Parse(ProtectedData.Unprotect(File.ReadAllBytes(path),null,DataProtectionScope.CurrentUser)) as JsonArray??new();}catch(CryptographicException){return new();}catch(System.Text.Json.JsonException){return new();}
    }
    internal void SavePrivateList(string name,JsonArray data)=>AtomicWrite(Path.Combine(_root,name+".dpapi"),ProtectedData.Protect(Encoding.UTF8.GetBytes(data.ToJsonString()),null,DataProtectionScope.CurrentUser));
    internal void SaveDanmakuRules(JsonObject rules)=>AtomicWrite(Path.Combine(_root,"danmaku-rules.dpapi"),ProtectedData.Protect(Encoding.UTF8.GetBytes(rules.ToJsonString()),null,DataProtectionScope.CurrentUser));
    // Full UI verification temporarily exercises persisted appearance/player controls.
    // Keep the original settings encrypted outside the repository so a native process
    // crash cannot leave those test values behind on the next launch.
    internal void BeginVerification()
    {
        var path=Path.Combine(_root,"ui-verification.dpapi");if(File.Exists(path))throw new InvalidOperationException("尚有未恢复的界面验证设置。");
        var state=new JsonObject{["settings"]=JsonNode.Parse(Backup.ExportSettings()),["preferences"]=Preferences.DeepClone()};AtomicWrite(path,ProtectedData.Protect(Encoding.UTF8.GetBytes(state.ToJsonString()),null,DataProtectionScope.CurrentUser));
    }
    internal void RestoreVerification()
    {
        var path=Path.Combine(_root,"ui-verification.dpapi");if(!File.Exists(path))return;
        var state=JsonNode.Parse(ProtectedData.Unprotect(File.ReadAllBytes(path),null,DataProtectionScope.CurrentUser))??throw new FormatException("界面验证设置为空。");
        var original=state["settings"]?.ToJsonString()??throw new FormatException("界面验证设置不完整。");var preferences=state["preferences"] as JsonObject??throw new FormatException("界面验证外观设置不完整。");
        Backup.ImportSettings(original);Preferences=(JsonObject)preferences.DeepClone();Save();
        var restored=ProtectedData.Unprotect(File.ReadAllBytes(Path.Combine(_root,"settings.dpapi")),null,DataProtectionScope.CurrentUser);if(!JsonNode.DeepEquals(JsonNode.Parse(restored),state["settings"])||!JsonNode.DeepEquals(JsonNode.Parse(File.ReadAllText(Path.Combine(_root,"preferences.json"))),preferences))throw new CryptographicException("界面验证设置恢复校验失败。");File.Delete(path);
    }
    private void SavePreferences()
    {
        AtomicWrite(Path.Combine(_root,"preferences.json"), Encoding.UTF8.GetBytes(Preferences.ToJsonString(BackupDocument.JsonOptions)));
        Changed?.Invoke();
    }
    internal static void AtomicWrite(string path, byte[] bytes)
    {
        var temp = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try { File.WriteAllBytes(temp, bytes); File.Move(temp, path, true); }
        finally { if (File.Exists(temp)) File.Delete(temp); }
    }
}
