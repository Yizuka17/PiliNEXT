using System.IO.Compression;
using System.Text;
using System.Text.Json.Nodes;
namespace PiliPiliNEXT.Core;

public sealed record ConfigArchiveData(string? Settings,string? Accounts,JsonArray? Blacklist,JsonArray? Search,string[] Unsupported);
public static class ConfigArchive
{
    public const int Limit=64*1024*1024;
    private const int Version=0x00010000;
    public static void Export(Stream output,BackupDocument backup,JsonArray search,string version)
    {
        using var zip=new ZipArchive(output,ZipArchiveMode.Create,true);
        var entries=new Dictionary<string,string>{{"setting.json",backup.ExportSettings()},{"account.json",backup.ExportAccounts()},{"blacklist.json",(backup.Settings["blackMids"] as JsonArray??new JsonArray()).ToJsonString()},{"search.json",search.ToJsonString()}};
        var meta=new JsonObject{["type"]="data_archive",["formatVersion"]=Version,["appName"]="PiliPiliNEXT",["versionName"]=version,["versionCode"]=0,["platform"]="windows",["exportTime"]=DateTimeOffset.Now.ToString("O"),["files"]=new JsonArray(entries.Keys.Select(x=>(JsonNode?)JsonValue.Create(x)).ToArray())};
        entries["meta.json"]=meta.ToJsonString();
        if(entries.Values.Sum(x=>(long)Encoding.UTF8.GetByteCount(x))>Limit)throw new FormatException("数据包过大。");
        foreach(var (name,text) in entries){using var stream=zip.CreateEntry(name,CompressionLevel.Optimal).Open();var bytes=Encoding.UTF8.GetBytes(text);stream.Write(bytes);}
    }
    public static ConfigArchiveData Read(Stream input)
    {
        if(input.CanSeek&&input.Length>Limit)throw new FormatException("数据包过大。");
        using var zip=new ZipArchive(input,ZipArchiveMode.Read,true);
        if(zip.Entries.Count>256||zip.Entries.Sum(x=>x.Length)>Limit)throw new FormatException("数据包过大。");
        var files=new Dictionary<string,ZipArchiveEntry>(StringComparer.Ordinal);foreach(var entry in zip.Entries){if(!files.TryAdd(entry.FullName,entry))throw new FormatException("数据包包含重复文件。");}
        long remaining=Limit;
        string? ReadText(string name)
        {
            if(!files.TryGetValue(name,out var entry))return null;
            using var source=entry.Open();using var buffer=new MemoryStream();var bytes=new byte[8192];
            while(true){var count=source.Read(bytes);if(count==0)break;remaining-=count;if(remaining<0)throw new FormatException("数据包过大。");buffer.Write(bytes,0,count);}
            return Encoding.UTF8.GetString(buffer.ToArray());
        }
        var meta=JsonNode.Parse(ReadText("meta.json")??throw new FormatException("缺少 meta.json。")) as JsonObject??throw new FormatException("归档元数据无效。");
        if(meta.Str("type")!="data_archive"||meta.Long("formatVersion")<Version||meta.Long("formatVersion")>>16!=1)throw new FormatException("数据包格式不兼容。");
        var settings=ReadText("setting.json");var accounts=ReadText("account.json");
        var validation=new BackupDocument();if(settings is not null)validation.ImportSettings(settings);if(accounts is not null)validation.ImportAccounts(accounts);
        JsonArray? ReadArray(string name)
        {var value=ReadText(name);return value is null?null:JsonNode.Parse(value) as JsonArray??throw new FormatException(name+" 格式无效。");}
        var blacklist=ReadArray("blacklist.json");var search=ReadArray("search.json");
        if(blacklist is not null&&blacklist.Any(x=>x is not JsonValue v||!v.TryGetValue<long>(out var id)||id<=0))throw new FormatException("黑名单格式无效。");
        if(search is not null&&search.Any(x=>x is not JsonValue v||!v.TryGetValue<string>(out _)))throw new FormatException("搜索历史格式无效。");
        if(settings is null&&accounts is null&&blacklist is null&&search is null)throw new FormatException("数据包无可导入内容。");
        var unsupported=files.Keys.Where(x=>x is not ("meta.json" or "setting.json" or "account.json" or "blacklist.json" or "search.json")).ToArray();
        return new(settings,accounts,blacklist,search,unsupported);
    }
}
