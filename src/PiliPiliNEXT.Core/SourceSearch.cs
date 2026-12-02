using System.Text.Json.Nodes;
namespace PiliPiliNEXT.Core;
public sealed record TrendingWord(string Keyword,string Name,string Icon,bool Live,bool Pinned,string Reason);
public sealed record MemberSearchPage<T>(T[] Items,long Total,string Offset,bool HasMore);
public static class SourceSearch
{
    public static TrendingWord[] Trending(JsonNode data)
    {
        IEnumerable<TrendingWord> Decode(JsonNode? node,bool pinned)=>node.Items().OfType<JsonObject>().Take(100).Select(x=>new TrendingWord(x.Str("keyword"),x.Str("show_name",x.Str("keyword")),LiveRich.Image(x.Str("icon")),x.Bool("show_live_icon"),pinned,x.Str("recommend_reason").Replace('·',' '))).Where(x=>x.Keyword.Length>0);
        return Decode(data["top_list"],true).Concat(Decode(data["list"],false)).Take(100).ToArray();
    }
    public static MemberSearchPage<VideoCard> Videos(JsonNode data,int page)
    {
        var items=data["list"]?["vlist"].Items().OfType<JsonObject>().Select(VideoCard.From).ToArray()??[];
        var total=data["page"].Long("count",-1);return new(items,total,"",items.Length>0&&(total<0?items.Length>=20:page*20<total));
    }
    public static MemberSearchPage<DynamicEntry> Dynamics(JsonNode data)
    {
        var items=data["items"].Items().OfType<JsonObject>().Select(DynamicEntry.From).ToArray();return new(items,data.Long("total",-1),data.Str("offset"),data.Bool("has_more")&&items.Length>0);
    }
}
public sealed partial class BiliClient
{
    public async Task<TrendingWord[]> TrendingWordsAsync(CancellationToken ct)=>SourceSearch.Trending(await GetAsync("/x/v2/search/trending/ranking",new(){["limit"]="30"},role:Incognito?-1:0,ct:ct));
    public async Task<MemberSearchPage<VideoCard>> MemberVideoSearchAsync(long mid,string keyword,int page,CancellationToken ct)
    {
        var data=await GetAsync("/x/space/wbi/arc/search",new(){["mid"]=mid.ToString(),["pn"]=page.ToString(),["ps"]="20",["keyword"]=keyword,["order"]="pubdate",["tid"]="0",["platform"]="web",["web_location"]="333.1387",["order_avoided"]="true",["dm_img_list"]="[]",["dm_img_str"]=Convert.ToBase64String(System.Security.Cryptography.RandomNumberGenerator.GetBytes(32)).TrimEnd('='),["dm_cover_img_str"]=Convert.ToBase64String(System.Security.Cryptography.RandomNumberGenerator.GetBytes(64)).TrimEnd('='),["dm_img_inter"]="{\"ds\":[],\"wh\":[0,0,0],\"of\":[0,0,0]}"},wbi:true,ct:ct,headers:new(){["referer"]=$"https://space.bilibili.com/{mid}",["origin"]="https://space.bilibili.com"});
        return SourceSearch.Videos(data,page);
    }
    public async Task<MemberSearchPage<DynamicEntry>> MemberDynamicSearchAsync(long mid,string keyword,int page,string offset,CancellationToken ct)
        =>SourceSearch.Dynamics(await GetAsync("/x/polymer/web-dynamic/v1/feed/space/search",new(){["host_mid"]=mid.ToString(),["page"]=page.ToString(),["offset"]=offset,["keyword"]=keyword,["features"]="itemOpusStyle,listOnlyfans,opusBigCover,onlyfansVote,decorationCard,onlyfansAssetsV2,forwardListHidden,ugcDelete,onlyfansQaCard,commentsNewVersion,avatarAutoTheme,sunflowerStyle,cardsEnhance,eva3CardOpus,eva3CardVideo,eva3CardComment,eva3CardVote,eva3CardUser",["web_location"]="333.1387"},ct:ct));
}
