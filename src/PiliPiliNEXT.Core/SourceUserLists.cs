using System.Collections.ObjectModel;
using System.Text.Json.Nodes;
namespace PiliPiliNEXT.Core;

public sealed record SourceUserRow(long Id,string Title,string Cover,string Secondary,string Meta="",int Kind=0,bool Available=true,string Bvid="",long Owner=0)
{
    public Uri? CoverUri=>Uri.TryCreate(Cover,UriKind.Absolute,out var uri)?uri:null;
    public string Key=>$"{Kind}:{Id}:{Bvid}";
}
public sealed record SourceUserPage(SourceUserRow[] Items,bool HasMore);
public sealed record FollowTag(long? Id,string Name,long Count=0)
{
    public string Label=>Count>0?$"{Name} ({Count})":Name;
}
public sealed record RelationQuery(long Mid,bool Fans=false,long? Tag=null,bool Attention=false,string Keyword="");

public sealed partial class BiliClient
{
    public static SourceUserPage DecodeRelations(JsonNode data,int page,int size)
    {
        var raw=(data is JsonArray?data:data["list"]).Items().OfType<JsonObject>().ToArray();
        var items=raw.Select(x=>new SourceUserRow(x.Long("mid"),x.Str("uname",x.Str("name")),Json.ImageUrl(x.Str("face")),x.Str("sign"),Kind:(int)x.Long("attribute"))).Where(x=>x.Id>0).ToArray();
        var total=data.Long("total",-1);
        return new(items,raw.Length>0&&(total>=0?page*(long)size<total:raw.Length>=size));
    }
    public async Task<SourceUserPage> RelationPageAsync(RelationQuery query,int page,CancellationToken ct=default)
    {
        const int size=20;var order=query.Attention?"attention":"";
        var values=new Dictionary<string,string>{["pn"]=page.ToString(),["ps"]=size.ToString(),["order_type"]=order};
        string path;bool signed=false;
        if(query.Tag is {} tag&&!query.Fans&&query.Keyword.Length==0){path="/x/relation/tag";values["mid"]=query.Mid.ToString();values["tagid"]=tag.ToString();}
        else
        {
            values["vmid"]=query.Mid.ToString();values["order"]="desc";
            if(query.Fans)path="/x/relation/fans";
            else if(query.Keyword.Length>0){path="/x/relation/followings/search";signed=true;values["order_type"]="attention";values["name"]=query.Keyword;values["gaia_source"]="main_web";values["web_location"]="333.999";}
            else path="/x/relation/followings";
        }
        return DecodeRelations(await GetAsync(path,values,wbi:signed,ct:ct),page,size);
    }
    public async Task<FollowTag[]> FollowTagsAsync(CancellationToken ct=default)
    {
        var data=await GetAsync("/x/relation/tags",ct:ct);
        return new[]{new FollowTag(null,"全部关注")}.Concat(data.Items().OfType<JsonObject>().Select(x=>new FollowTag(x.Long("tagid"),x.Str("name"),x.Long("count")))).ToArray();
    }
    public Task<JsonNode> ChangeFollowTagAsync(string action,long id,string name,CancellationToken ct=default)
    {
        if(Incognito||!HasMainAccount)throw new InvalidOperationException("请先登录并退出无痕模式。");
        if(action is not ("create" or "update" or "del"))throw new ArgumentOutOfRangeException(nameof(action));
        if(action!="create"&&id<=0)throw new ArgumentException("不能修改默认分组。");
        if(action!="del"&&string.IsNullOrWhiteSpace(name))throw new ArgumentException("请输入分组名称。");
        var form=new Dictionary<string,string>();if(action=="create")form["tag"]=name;else{form["tagid"]=id.ToString();if(action=="update")form["name"]=name;}
        return PostAsync("/x/relation/tag/"+action+"?x-bili-device-req-json="+Uri.EscapeDataString("{\"platform\":\"web\",\"device\":\"pc\",\"spmid\":\"333.1387\"}"),form,ct:ct);
    }
    public static SourceUserPage DecodeSubscriptionPage(JsonNode data,int page,bool collected)
    {
        var raw=data["list"].Items().OfType<JsonObject>().ToArray();
        var rows=raw.Select(x=>{var type=collected?(int)x.Long("type"):11;var owner=x["upper"];return new SourceUserRow(x.Long("id"),x.Str("title"),Json.ImageUrl(x.Str("cover")),owner.Str("name"),$"{x.Long("media_count")}个视频 · "+(type==11?"收藏夹":type==21?"合集":"其它("+type+")"),type,x.Long("state")!=1,Owner:owner.Long("mid",x.Long("mid")));}).Where(x=>x.Id>0).ToArray();
        return new(rows,raw.Length>0&&data.Bool("has_more",raw.Length>=20));
    }
    public async Task<SourceUserPage> SubscriptionPageAsync(long mid,int page,bool collected,CancellationToken ct=default)
    {
        var values=new Dictionary<string,string>{["up_mid"]=mid.ToString(),["pn"]=page.ToString(),["ps"]="20"};
        if(collected)values["platform"]="web";
        return DecodeSubscriptionPage(await GetAsync(collected?"/x/v3/fav/folder/collected/list":"/x/v3/fav/folder/created/list",values,ct:ct),page,collected);
    }
    public async Task<SourceUserPage> SubscriptionVideosAsync(SourceUserRow folder,int page,CancellationToken ct=default)
    {
        var values=new Dictionary<string,string>{["pn"]=page.ToString(),["ps"]="20"};
        if(folder.Kind==11){values["media_id"]=folder.Id.ToString();values["order"]="mtime";values["type"]="0";values["platform"]="web";}
        else values["season_id"]=folder.Id.ToString();
        var data=await GetAsync(folder.Kind==11?"/x/v3/fav/resource/list":"/x/space/fav/season/list",values,ct:ct);
        var items=data["medias"].Items().OfType<JsonObject>().Select(x=>
        {
            var card=VideoCard.From(x);return new SourceUserRow(card.Aid,card.Title,card.Cover,x["upper"].Str("name",folder.Secondary),card.Duration+" · "+Json.Count(x["cnt_info"].Long("play")),Kind:2,Available:card.Aid>0||card.Bvid.Length>0,Bvid:card.Bvid,Owner:x["upper"].Long("mid",folder.Owner));
        }).ToArray();var total=data["info"].Long("media_count",-1);
        return new(items,items.Length>0&&data.Bool("has_more",total>=0?page*20L<total:items.Length>=20));
    }
    public Task<JsonNode> CancelSubscriptionAsync(SourceUserRow folder,CancellationToken ct=default)
    {
        if(Incognito||!HasMainAccount)throw new InvalidOperationException("请先登录并退出无痕模式。");
        return folder.Kind==11?PostAsync("/x/v3/fav/folder/unfav",new(){["media_id"]=folder.Id.ToString()},ct:ct):PostAsync("/x/v3/fav/season/unfav",new(){["platform"]="web",["season_id"]=folder.Id.ToString()},ct:ct);
    }
}

// CommonListController semantics: only advance after acknowledged page, suppress
// stale responses after reset/navigation, and stop on empty or duplicate pages.
public sealed class SourceUserPager(Func<int,CancellationToken,Task<SourceUserPage>> fetch):IDisposable
{
    public ObservableCollection<SourceUserRow> Items{get;}=[];
    public bool Loading{get;private set;}
    public bool HasMore{get;private set;}=true;
    public int NextPage{get;private set;}=1;
    private long _generation;
    private CancellationTokenSource? _load;
    public void Reset(){_generation++;_load?.Cancel();Items.Clear();NextPage=1;HasMore=true;Loading=false;}
    public void Dispose(){_generation++;_load?.Cancel();_load?.Dispose();_load=null;Loading=false;}
    public async Task LoadAsync(CancellationToken ct=default,bool reset=false)
    {
        if(reset)Reset();
        if(Loading||!HasMore)return;
        var generation=_generation;_load?.Dispose();_load=CancellationTokenSource.CreateLinkedTokenSource(ct);var token=_load.Token;Loading=true;
        try
        {
            var data=await fetch(NextPage,token);token.ThrowIfCancellationRequested();if(generation!=_generation)return;
            var seen=Items.Select(x=>x.Key).ToHashSet();var added=0;
            foreach(var row in data.Items)if(seen.Add(row.Key)){Items.Add(row);added++;}
            NextPage++;HasMore=data.HasMore&&added>0;
        }
        finally{if(generation==_generation)Loading=false;}
    }
}
