using System.Text;
using System.Globalization;
using System.Text.Json.Nodes;
namespace PiliPiliNEXT.Core;
public sealed record GuardEntry(long Mid,string Name,string Face,int Level)
{
    public string Pendant=>Level switch{1=>"https://i0.hdslb.com/bfs/live/a454275dea465ac15a03f121f0d7edaf96e30bcf.png",2=>"https://i0.hdslb.com/bfs/live/3b46129e796df42ec7356fcba77c8a79d47db682.png",3=>"https://i0.hdslb.com/bfs/live/80f732943cc3367029df65e267960d56736a82ee.png",_=>""};
}
public sealed record GuardPage(GuardEntry[] Items,bool HasMore);
public sealed record MutualPage(SourceUserRow[] Items,long Total,bool HasMore);
public sealed record ArticleCollectionEntry(long Id,string DynamicId,string Title,string Cover,string Summary,long Views,long Likes,long Replies);
public sealed record ArticleCollection(long Id,string Name,string Cover,long Updated,long Words,long Views,long Count,long Mid,string Author,string Face,ArticleCollectionEntry[] Articles);
public sealed record AccountProfile(long Mid,string Name,string Sign,string Face,string Birthday,int Sex,double Coins);
public static class MemberExtras
{
    public static GuardPage Guards(JsonNode data)=>new(data["guard_top_list"].Items().OfType<JsonObject>().Take(100).Select(x=>new GuardEntry(x.Long("uid"),x.Str("username"),LiveRich.Image(x.Str("face")),(int)x.Long("guard_level"))).Where(x=>x.Mid>0).ToArray(),data.Long("has_more")==1);
    public static ArticleCollection Collection(JsonNode data,long id)
    {
        var info=data["list"];var author=data["author"];
        var items=data["articles"].Items().OfType<JsonObject>().Take(1000).Select(x=>new ArticleCollectionEntry(x.Long("id"),x.Str("dyn_id_str"),x.Str("title"),LiveRich.Image(x["image_urls"].Items().FirstOrDefault()?.ToString()??""),x.Str("summary"),x["stats"].Long("view"),x["stats"].Long("like"),x["stats"].Long("reply"))).Where(x=>x.Id>0||x.DynamicId.Length>0).ToArray();
        return new(info.Long("id",id),info.Str("name"),LiveRich.Image(info.Str("image_url")),info.Long("update_time"),info.Long("words"),info.Long("read"),info.Long("articles_count",items.Length),author.Long("mid"),author.Str("name"),LiveRich.Image(author.Str("face")),items);
    }
    public static AccountProfile Profile(JsonNode data)=>new(data.Long("mid"),data.Str("name"),data.Str("sign"),LiveRich.Image(data.Str("face")),data.Str("birthday"),(int)data.Long("sex"),data.Double("coins"));
    public static bool ValidProfileField(string kind,string value)=>kind switch
    {
        "uname"=>!string.IsNullOrWhiteSpace(value)&&value.EnumerateRunes().Count()<=16,
        "sign"=>value.EnumerateRunes().Count()<=70,
        "sex"=>value is "0" or "1" or "2",
        "birthday"=>DateOnly.TryParseExact(value,"yyyy-MM-dd",CultureInfo.InvariantCulture,DateTimeStyles.None,out var date)&&date<=DateOnly.FromDateTime(DateTime.Today),
        _=>false
    };
    public static Dictionary<string,string> ProfileFields()=>new(){["build"]="2001100",["c_locale"]="zh_CN",["channel"]="master",["mobi_app"]="android_hd",["platform"]="android",["s_locale"]="zh_CN",["statistics"]="{\"appId\":5,\"platform\":3,\"version\":\"2.0.1\",\"abtest\":\"\"}"};
}
public sealed partial class BiliClient
{
    public async Task<GuardPage> MemberGuardAsync(long mid,int page,CancellationToken ct)=>MemberExtras.Guards(await GetAsync(LiveBase+"/xlive/app-ucenter/v1/guard/MainGuardCardAll",new(){["ruid"]=mid.ToString(),["page"]=page.ToString(),["page_size"]="20"},ct:ct));
    public async Task<MutualPage> MutualAsync(long mid,int page,bool followed,CancellationToken ct)
    {
        if(Incognito||!HasMainAccount)throw new InvalidOperationException("请先登录");
        var data=await GetAsync(followed?"/x/relation/followings/followed_upper":"/x/relation/same/followings",new(){["csrf"]=_backup.Csrf(),["pn"]=page.ToString(),["vmid"]=mid.ToString(),["web_location"]="333.789",["x-bili-device-req-json"]="{\"platform\":\"web\",\"device\":\"pc\",\"spmid\":\"333.789\"}"},ct:ct);
        var decoded=DecodeRelations(data,page,20);return new(decoded.Items,data.Long("total",-1),decoded.HasMore);
    }
    public async Task<ArticleCollection> ArticleCollectionAsync(long id,CancellationToken ct)=>MemberExtras.Collection(await GetAsync("/x/article/list/web/articles",new(){["id"]=id.ToString(),["web_location"]="333.1400"},ct:ct),id);
    public async Task<AccountProfile> AccountProfileAsync(CancellationToken ct)
    {
        if(Incognito||!HasMainAccount)throw new InvalidOperationException("请先登录");
        return MemberExtras.Profile(await GetAsync("https://app.bilibili.com/x/v2/account/myinfo",MemberExtras.ProfileFields(),ct:ct));
    }
    public async Task UpdateProfileAsync(string field,string value,CancellationToken ct)
    {
        if(Incognito||!HasMainAccount||!MemberExtras.ValidProfileField(field,value))throw new InvalidOperationException("资料无效或未登录");
        if(_backup.AccountFor(0).Str("accessKey") is not {Length:>0} access)throw new InvalidOperationException("请重新登录以获取 App 凭据");
        var values=MemberExtras.ProfileFields();values["access_key"]=access;values[field=="sign"?"user_sign":field]=value;
        await PostAsync("/x/member/app/"+field+"/update",values,ct:ct,appSign:true);
    }
}
