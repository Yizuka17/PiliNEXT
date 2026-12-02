using System.Text.Json.Nodes;
namespace PiliPiliNEXT.Core;
public sealed record InboxItem(long Id,long Mid,string Name,string Avatar,string Content,string Secondary,string Time,string Link,long Counts=0);
public sealed record InboxPage(InboxItem[] Items,long Cursor,long Time,bool HasMore);
public static class InboxDecoder
{
    public static InboxPage Decode(string kind,JsonNode data)
    {
        var latest=kind=="like"?data["latest"]?["items"]:null;var total=kind=="like"?data["total"]:data;var rows=kind=="system"?data:total?["items"];
        var cursor=kind=="system"?null:total?["cursor"];var items=new List<InboxItem>();var ids=new HashSet<long>();
        foreach(var item in (latest.Items().Concat(rows.Items())).OfType<JsonObject>())
        {
            var id=item.Long("id");if(id>0&&!ids.Add(id))continue;
            if(kind=="system"){var body=item.Str("content");try{body=JsonNode.Parse(body).Str("web",body);}catch(System.Text.Json.JsonException){}items.Add(new(id,0,item.Str("title","系统通知"),"",Json.Clean(body),"",item.Str("time_at"),""));continue;}
            var user=item["user"]??item["users"].Items().FirstOrDefault();var content=item["item"];var name=user.Str("nickname",user.Str("name","用户"));var count=item.Long("counts");if(kind=="like"&&count>1)name+=$" 等 {count} 人";
            var stamp=item.Long(kind+"_time");var time=stamp is >0 and <253402300799?DateTimeOffset.FromUnixTimeSeconds(stamp).ToLocalTime().ToString("g"):"";
            items.Add(new(id,user.Long("mid"),name,Json.ImageUrl(user.Str("avatar")),kind=="like"?"赞了你的内容":content.Str("source_content",content.Str("title")),content.Str("target_reply_content",content.Str("title")),time,content.Str("native_uri"),count));
        }
        return new(items.ToArray(),kind=="system"?data.Items().LastOrDefault().Long("cursor"):cursor.Long("id"),cursor.Long("time"),kind=="system"?items.Count>=20:!cursor.Bool("is_end",true)&&cursor.Long("id")>0);
    }
}
public sealed partial class BiliClient
{
    public Task<JsonNode> MessageUnreadAsync(CancellationToken ct)=>GetAsync("/x/msgfeed/unread",new(){["build"]="0",["mobi_app"]="web",["web_location"]="333.1365"},ct:ct);
    public async Task<InboxPage> InboxAsync(string kind,long id,long time,CancellationToken ct)
    {
        if(kind is not ("reply" or "at" or "like" or "system"))throw new ArgumentOutOfRangeException(nameof(kind));
        var query=new Dictionary<string,string>{["build"]="0",["mobi_app"]="web",["platform"]="web",["web_location"]="333.40164"};
        if(kind=="system"){query["page_size"]="20";if(id>0)query["cursor"]=id.ToString();}
        else if(id>0){query["id"]=id.ToString();query[kind+"_time"]=time.ToString();}
        var data=await GetAsync(kind=="system"?"https://message.bilibili.com/x/sys-msg/query_notify_list":"/x/msgfeed/"+kind,query,ct:ct);
        return InboxDecoder.Decode(kind,data);
    }
    public Task<JsonNode> MemberInfoAsync(long mid,CancellationToken ct)=>GetAsync("/x/space/wbi/acc/info",new(){["mid"]=mid.ToString(),["token"]="",["platform"]="web",["web_location"]="1550101",["dm_img_list"]="[]",["dm_img_str"]=Convert.ToBase64String(System.Security.Cryptography.RandomNumberGenerator.GetBytes(32)).TrimEnd('='),["dm_cover_img_str"]=Convert.ToBase64String(System.Security.Cryptography.RandomNumberGenerator.GetBytes(64)).TrimEnd('='),["dm_img_inter"]="{\"ds\":[],\"wh\":[0,0,0],\"of\":[0,0,0]}"},wbi:true,ct:ct,headers:new(){["origin"]="https://space.bilibili.com",["referer"]=$"https://space.bilibili.com/{mid}/dynamic"});
    public Task<JsonNode> MemberStatsAsync(long mid,CancellationToken ct)=>GetAsync("/x/relation/stat",new(){["vmid"]=mid.ToString()},ct:ct);
}
