using System.Text.Json.Nodes;
namespace PiliPiliNEXT.Core;
public sealed record ArchiveTag(int Tid,string Special,string Name,long Count);
public sealed record WebArchivePage(VideoCard[] Items,long Total,ArchiveTag[] Tags);
public sealed record MemberCollection(long Id,bool Season,string Name,string Cover,long Total);
public sealed record MemberCollections(MemberCollection[] Items,long Total);
public static class WebArchivePort
{
    public static WebArchivePage Decode(JsonNode data,bool collection)
    {
        var items=(collection?data["archives"]:data["list"]?["vlist"]).Items().OfType<JsonObject>().Take(30).Select(VideoCard.From).Where(x=>x.Aid>0||x.Bvid.Length>0).ToArray();
        var tags=collection?Array.Empty<ArchiveTag>():data["list"]?["slist"].Items().Concat(data["list"]?["tlist"]?["196"] is JsonObject t?new JsonNode[]{t}:Array.Empty<JsonNode>()).OfType<JsonObject>().Take(50).Select(x=>new ArchiveTag((int)x.Long("tid"),x.Str("special_type"),x.Str("name"),x.Long("count"))).ToArray()??[];
        return new(items,data["page"].Long(collection?"total":"count",-1),tags);
    }
    public static MemberCollections Collections(JsonNode data)
    {
        var lists=data["items_lists"];IEnumerable<MemberCollection> Read(string key,bool season)=>lists?[key].Items().OfType<JsonObject>().Select(x=>x["meta"]).Select(x=>new MemberCollection(x.Long(season?"season_id":"series_id"),season,x.Str("name"),Json.ImageUrl(x.Str("cover")),x.Long("total"))).Where(x=>x.Id>0)??[];
        return new(Read("seasons_list",true).Concat(Read("series_list",false)).Take(20).ToArray(),lists?["page"].Long("total",-1)??-1);
    }
}
public sealed partial class BiliClient
{
    public async Task<WebArchivePage> WebArchiveAsync(long mid,int page,int order,ArchiveTag? tag,CancellationToken ct)
    {
        var query=new Dictionary<string,string>{{"mid",mid.ToString()},{"pn",page.ToString()},{"ps","30"},{"tid",(tag?.Tid??0).ToString()},{"order",new[]{"pubdate","click","stow"}[Math.Clamp(order,0,2)]},{"platform","web"},{"web_location","333.1387"},{"order_avoided","true"},{"dm_img_list","[]"},{"dm_img_str",Convert.ToBase64String(System.Security.Cryptography.RandomNumberGenerator.GetBytes(32)).TrimEnd('=')},{"dm_cover_img_str",Convert.ToBase64String(System.Security.Cryptography.RandomNumberGenerator.GetBytes(64)).TrimEnd('=')},{"dm_img_inter","{\"ds\":[],\"wh\":[0,0,0],\"of\":[0,0,0]}"}};
        if(tag?.Special is {Length:>0} special)query["special_type"]=special;
        return WebArchivePort.Decode(await GetAsync("/x/space/wbi/arc/search",query,wbi:true,ct:ct,headers:new(){["referer"]=$"https://space.bilibili.com/{mid}",["origin"]="https://space.bilibili.com"}),false);
    }
    public async Task<WebArchivePage> WebCollectionAsync(long mid,MemberCollection collection,int page,bool ascending,CancellationToken ct)
    {
        var query=new Dictionary<string,string>{{"mid",mid.ToString()},{"web_location","333.1387"}};
        if(collection.Season){query["season_id"]=collection.Id.ToString();query["sort_reverse"]=ascending?"true":"false";query["page_size"]="30";query["page_num"]=page.ToString();}
        else{query["series_id"]=collection.Id.ToString();query["sort"]=ascending?"asc":"desc";query["ps"]="30";query["pn"]=page.ToString();}
        return WebArchivePort.Decode(await GetAsync(collection.Season?"/x/polymer/web-space/seasons_archives_list":"/x/series/archives",query,ct:ct,headers:new(){["referer"]=$"https://space.bilibili.com/{mid}",["origin"]="https://space.bilibili.com"}),true);
    }
    public async Task<MemberCollections> WebCollectionsAsync(long mid,int page,CancellationToken ct)=>WebArchivePort.Collections(await GetAsync("/x/polymer/web-space/seasons_series_list",new(){["mid"]=mid.ToString(),["page_num"]=page.ToString(),["page_size"]="10"},ct:ct));
}
