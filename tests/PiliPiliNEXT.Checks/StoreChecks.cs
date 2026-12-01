using System.Text;
using System.Text.Json.Nodes;
using System.Security.Cryptography;
using PiliPiliNEXT.Core;
using PiliPiliNEXT.Services;

internal static class StoreChecks
{
    public static int Run()
    {
        if(!OperatingSystem.IsWindows())return 0;
        var failures=0;void Check(bool condition,string name){Console.WriteLine((condition?"PASS ":"FAIL ")+name);if(!condition)failures++;}
        var root=Path.GetFullPath(Path.Combine(Path.GetTempPath(),"PiliPiliNEXT.StoreFixture."+Guid.NewGuid().ToString("N")));Directory.CreateDirectory(root);
        const string source="""{"setting":{"webdavPassword":"fixture-only-secret","unknown":{"nested":[1,true,null]}},"video":{"playRepeat":3},"futureRoot":{"format":9}}""";
        try
        {
            File.WriteAllText(Path.Combine(root,"settings.json"),source);var store=new AppStore(root);
            Check(!File.Exists(Path.Combine(root,"settings.json"))&&File.Exists(Path.Combine(root,"settings.dpapi")),"legacy local settings migrate to encrypted storage after verification");
            Check(JsonNode.DeepEquals(JsonNode.Parse(source),JsonNode.Parse(store.Backup.ExportSettings())),"encrypted settings migration preserves unknown backup fields and original JSON types");
            var bytes=File.ReadAllBytes(Path.Combine(root,"settings.dpapi"));Check(!Encoding.UTF8.GetString(bytes).Contains("fixture-only-secret")&&JsonNode.DeepEquals(JsonNode.Parse(ProtectedData.Unprotect(bytes,null,DataProtectionScope.CurrentUser)),JsonNode.Parse(source)),"settings credentials are DPAPI protected while source export stays compatible");
            store.Backup.Set("webdavPassword","updated-fixture-secret");store.Save();var restored=new AppStore(root);Check(restored.Backup.Text("webdavPassword")=="updated-fixture-secret"&&!File.Exists(Path.Combine(root,"settings.json")),"subsequent save and restart retain encrypted settings without recreating plaintext");
            restored.SaveDanmakuRules(new(){["fixture"]=true});Check(restored.ReadDanmakuRules()?.Bool("fixture")==true,"encrypted local rule cache retains its existing contract");
            restored.Set("material","MicaAlt");restored.BeginVerification();restored.Backup.Set("themeMode",1);restored.Set("material","Acrylic");restored.Save();
            var recovered=new AppStore(root);Check(recovered.Backup.Number("themeMode",-1)==-1&&recovered.Text("material")=="MicaAlt"&&recovered.Backup.Text("webdavPassword")=="updated-fixture-secret"&&!File.Exists(Path.Combine(root,"ui-verification.dpapi")),"native verification crash recovery restores encrypted original settings and appearance on next launch");
            recovered.BeginVerification();var checkpoint=File.ReadAllBytes(Path.Combine(root,"ui-verification.dpapi"));Check(!Encoding.UTF8.GetString(checkpoint).Contains("updated-fixture-secret"),"native verification checkpoint does not store plaintext credentials");recovered.Backup.Set("themeMode",0);recovered.RestoreVerification();Check(recovered.Backup.Number("themeMode",-1)==-1&&recovered.Text("material")=="MicaAlt","normal native verification restores the same settings contract without restart");
        }
        finally
        {
            foreach(var file in Directory.EnumerateFiles(root)){if(Path.GetDirectoryName(Path.GetFullPath(file))!=root)throw new InvalidOperationException("Unexpected fixture path.");File.Delete(file);}Directory.Delete(root);
        }
        return failures;
    }
}
