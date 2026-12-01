using System.Text.Json.Nodes;
namespace PiliPiliNEXT.Core;

// Original local blackMids is a set of integer UIDs. Import merges rather
// than replaces; a malformed file never changes existing settings.
public static class LocalBlacklist
{
    public static HashSet<long> Read(BackupDocument backup)=>backup.Settings["blackMids"].Items()
        .Select(x=>long.TryParse(x.ToString(),out var mid)?mid:0).Where(x=>x>0).ToHashSet();
    public static HashSet<long> Parse(string json)
    {
        if(json.Length>4*1024*1024)throw new FormatException("黑名单文件过大。");
        if(JsonNode.Parse(json) is not JsonArray array)throw new FormatException("黑名单必须为 UID 数组。");
        var result=new HashSet<long>();
        foreach(var node in array)
        {
            if(node is not JsonValue value||!value.TryGetValue<long>(out var mid)||mid<=0)throw new FormatException("黑名单包含无效 UID。");
            result.Add(mid);
        }
        return result;
    }
    public static void Write(BackupDocument backup,IEnumerable<long> values)=>backup.Settings["blackMids"]=new JsonArray(values.Where(x=>x>0).Distinct().Select(x=>(JsonNode?)JsonValue.Create(x)).ToArray());
}
public sealed partial class BiliClient
{
    public async Task<SourceUserPage> OnlineBlacklistAsync(int page,CancellationToken ct=default)
    {
        if(!HasMainAccount)throw new InvalidOperationException("账号未登录");
        var data=await GetAsync("/x/relation/blacks",new(){["pn"]=page.ToString(),["ps"]="50",["re_version"]="0",["jsonp"]="jsonp",["csrf"]=_backup.Csrf()},ct:ct);
        return DecodeRelations(data,page,50);
    }
    public Task<JsonNode> UnblockUserAsync(long mid,CancellationToken ct=default)
    {
        if(Incognito||!HasMainAccount)throw new InvalidOperationException("请先登录并退出无痕模式。");
        if(mid<=0)throw new ArgumentOutOfRangeException(nameof(mid));
        return PostAsync("/x/relation/modify",new(){["fid"]=mid.ToString(),["act"]="6",["re_src"]="11"},ct:ct);
    }
}
