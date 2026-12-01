using System.Collections.ObjectModel;
using System.Text.Json.Nodes;

namespace PiliPiliNEXT.Core;

public enum LibraryKind { Folders, Favorite, History, Later, Playlist }
public sealed record LibraryQuery(LibraryKind Kind,long Folder=0,string Keyword="",string Order="mtime",int Viewed=0,bool Ascending=false,string HistoryType="all");
public sealed record LibraryCursor(int Page=1,long Max=0,long ViewAt=0);
public sealed record LibraryEntry(string Key,string Title,string Cover,string Subtitle,string Footer,VideoCard? Video,long Folder=0,long Progress=0)
{public Uri? CoverUri=>Uri.TryCreate(Cover,UriKind.Absolute,out var uri)?uri:null;}
public sealed record LibraryCategory(string Name,string Type);
public sealed record LibraryPage(List<LibraryEntry> Entries,LibraryCursor Next,bool HasMore,long Total,List<LibraryCategory>? Categories=null,FavoriteFolder? Folder=null);

public sealed partial class BiliClient
{
    public int HistoryRole=>_backup.Mid(1)!="0"?1:0;
    // http/user.dart::historyList/seeYouLater, http/fav.dart::userfavFolder/userFavFolderDetail.
    public async Task<LibraryPage> LibraryAsync(LibraryQuery query,LibraryCursor cursor,CancellationToken ct)
    {
        if(query.Kind==LibraryKind.Playlist)throw new ArgumentException("播放列表应使用媒体队列接口。");
        JsonNode data;IEnumerable<JsonNode> items;long total;bool more;
        var paging=new Dictionary<string,string>{["pn"]=cursor.Page.ToString(),["ps"]="20"};
        switch(query.Kind)
        {
            case LibraryKind.Folders:
                paging["up_mid"]=_backup.Mid();data=await GetAsync("/x/v3/fav/folder/created/list",paging,ct:ct);items=data["list"].Items();total=data.Long("count");more=data["has_more"]?.GetValue<bool>()??cursor.Page*20<total;
                return new(items.Select(x=>new LibraryEntry(x.Str("id"),x.Str("title"),Json.ImageUrl(x.Str("cover")),x.Str("intro"),$"{x.Long("media_count")}个内容 · {((x.Long("attr")&1)==0?"公开":"私密")}",null,x.Long("id"))).ToList(),cursor with{Page=cursor.Page+1},more,total);
            case LibraryKind.Favorite:
                paging["media_id"]=query.Folder.ToString();paging["keyword"]=query.Keyword;paging["order"]=query.Order;paging["type"]="0";paging["platform"]="web";
                data=await GetAsync("/x/v3/fav/resource/list",paging,ct:ct);items=data["medias"].Items();total=data["info"].Long("media_count");more=data["has_more"]?.GetValue<bool>()??cursor.Page*20<total;break;
            case LibraryKind.Later:
                paging["viewed"]=query.Viewed.ToString();paging["key"]=query.Keyword;paging["asc"]=query.Ascending?"true":"false";paging["need_split"]="true";paging["web_location"]="333.881";
                data=await GetAsync("/x/v2/history/toview/web",paging,wbi:true,ct:ct);items=data["list"].Items();total=data.Long("count");more=cursor.Page*20<total;break;
            default:
                if(query.Keyword.Length>0)
                {paging["keyword"]=query.Keyword;data=await GetAsync("/x/web-interface/history/search",paging,role:HistoryRole,ct:ct);}
                else data=await GetAsync("/x/web-interface/history/cursor",new(){["type"]=query.HistoryType,["ps"]="20",["max"]=cursor.Max.ToString(),["view_at"]=cursor.ViewAt.ToString()},role:HistoryRole,ct:ct);
                items=data["list"].Items();total=data.Long("total",data.Long("count"));more=items.Any();break;
        }
        var raw=items.ToList();var entries=raw.Select(x=>
        {
            var card=VideoCard.From(x);
            if(query.Kind==LibraryKind.Favorite)card=card with{Cid=x["ugc"].Long("first_cid"),Owner=x["upper"].Str("name",card.Owner),Mid=x["upper"].Long("mid",card.Mid),Stats=Json.Count(x["cnt_info"].Long("play"))};
            if(query.Kind==LibraryKind.History && x["history"].Str("business")=="live")card=card with{RoomId=x["history"].Long("oid")};
            var key=query.Kind==LibraryKind.History?x["history"].Str("business","archive")+"_"+x.Str("kid",x["history"].Str("oid")):query.Kind==LibraryKind.Favorite?card.Aid+":"+x.Long("type",2):card.Aid.ToString();
            var footer=query.Kind==LibraryKind.History?DateTimeOffset.FromUnixTimeSeconds(Math.Max(0,x.Long("view_at"))).ToLocalTime().ToString("yyyy-MM-dd HH:mm"):card.Stats;
            return new LibraryEntry(key,card.Title,card.Cover,card.Owner,footer,card,Progress:x.Long("progress"));
        }).ToList();
        var last=raw.LastOrDefault();var next=query.Kind==LibraryKind.History?new LibraryCursor(cursor.Page+1,last?["history"].Long("oid")??0,last.Long("view_at")):cursor with{Page=cursor.Page+1};
        return new(entries,next,more&&raw.Count>0,total,data["tab"].Items().Select(x=>new LibraryCategory(x.Str("name"),x.Str("type"))).ToList(),query.Kind==LibraryKind.Favorite&&data["info"] is {} info?FavoriteFolder.From(info):null);
    }
    public Task<JsonNode> RemoveLibraryAsync(LibraryQuery query,IEnumerable<string> keys,CancellationToken ct=default)
    {
        var values=keys.Distinct().ToList();if(values.Count==0)throw new ArgumentException("没有选择条目。");
        return query.Kind switch{
            LibraryKind.History=>PostAsync("/x/v2/history/delete",new(){["kid"]=string.Join(',',values),["jsonp"]="jsonp"},HistoryRole,ct),
            LibraryKind.Later=>PostAsync("/x/v2/history/toview/v2/dels",new(){["resources"]=string.Join(',',values)},ct:ct),
            LibraryKind.Favorite=>PostAsync("/x/v3/fav/resource/batch-deal",new(){["resources"]=string.Join(',',values),["del_media_ids"]=query.Folder.ToString(),["platform"]="web"},ct:ct),
            _=>throw new InvalidOperationException("请选择收藏夹中的内容。")};
    }
    public Task<JsonNode> ClearLibraryAsync(LibraryKind kind,int? cleanType=null,CancellationToken ct=default)=>kind switch{
        LibraryKind.History=>PostAsync("/x/v2/history/clear",new(){["jsonp"]="jsonp"},HistoryRole,ct),
        LibraryKind.Later=>PostAsync("/x/v2/history/toview/clear",cleanType is int type?new(){["clean_type"]=type.ToString()}:new(),ct:ct),
        _=>throw new InvalidOperationException()};
    public async Task<bool> HistoryPausedAsync(CancellationToken ct=default)
    {var data=await GetAsync("/x/v2/history/shadow",new(){["jsonp"]="jsonp"},role:HistoryRole,ct:ct);return data.GetValue<bool>();}
    public Task<JsonNode> SetHistoryPausedAsync(bool paused,CancellationToken ct=default)=>PostAsync("/x/v2/history/shadow/set",new(){["switch"]=paused?"true":"false",["jsonp"]="jsonp"},HistoryRole,ct);
    // http/fav.dart::copyOrMoveFav. Watch-later resources are aids; favorites retain id:type.
    public Task<JsonNode> TransferLibraryAsync(LibraryQuery query,IEnumerable<string> keys,long target,bool copy,CancellationToken ct=default)
    {
        if(query.Kind is not (LibraryKind.Later or LibraryKind.Favorite))throw new InvalidOperationException("此列表不支持复制或移动。");
        var resources=keys.Distinct().ToArray();if(resources.Length==0)throw new ArgumentException("没有选择条目。");
        if(target<=0 || query.Kind==LibraryKind.Favorite&&target==query.Folder)throw new ArgumentException("请选择其它收藏夹。");
        var fields=new Dictionary<string,string>{["tar_media_id"]=target.ToString(),["resources"]=string.Join(',',resources),["platform"]="web"};
        if(query.Kind==LibraryKind.Favorite)fields["src_media_id"]=query.Folder.ToString();
        if(copy)fields["mid"]=_backup.Mid();
        return PostAsync((query.Kind==LibraryKind.Favorite?"/x/v3/fav/resource/":"/x/v2/history/toview/")+(copy?"copy":"move"),fields,ct:ct);
    }
}

/// <summary>Controller state corresponds to CommonListController and MultiSelectController.</summary>
public sealed class LibraryController(BiliClient api):IDisposable
{
    public ObservableCollection<LibraryEntry> Entries{get;}=[];
    public HashSet<string> Selected{get;}=[];
    public LibraryQuery Query{get;private set;}=new(LibraryKind.Folders);
    public LibraryCursor Cursor{get;private set;}=new();
    public bool HasMore{get;private set;}=true;
    public bool Loading{get;private set;}
    public long Total{get;private set;}
    public List<LibraryCategory> Categories{get;private set;}=[];
    public FavoriteFolder? Folder{get;private set;}
    private long _generation;
    private CancellationTokenSource? _load;
    public void Cancel(){_generation++;_load?.Cancel();Loading=false;}
    public void Dispose(){Cancel();_load?.Dispose();_load=null;}
    public async Task ResetAsync(LibraryQuery query,CancellationToken ct)
    {Cancel();Query=query;Cursor=new();HasMore=true;Total=0;Categories=[];Folder=null;Selected.Clear();Entries.Clear();await LoadMoreAsync(ct);}
    public async Task LoadMoreAsync(CancellationToken ct)
    {
        if(Loading||!HasMore)return;
        var generation=_generation;Loading=true;_load?.Dispose();_load=CancellationTokenSource.CreateLinkedTokenSource(ct);var token=_load.Token;
        try
        {
            var page=await api.LibraryAsync(Query,Cursor,token);token.ThrowIfCancellationRequested();if(generation!=_generation)return;
            foreach(var entry in page.Entries)if(!Entries.Any(x=>x.Key==entry.Key))Entries.Add(entry);
            Cursor=page.Next;HasMore=page.HasMore;Total=page.Total;
            if(page.Categories is {Count:>0})Categories=page.Categories;
            if(page.Folder is not null)Folder=page.Folder;
        }
        finally{if(generation==_generation)Loading=false;}
    }
    public async Task RemoveSelectedAsync(CancellationToken ct)
    {
        var generation=_generation;var keys=Selected.ToArray();await api.RemoveLibraryAsync(Query,keys,ct);
        if(generation!=_generation)return;
        RemoveLocal(keys);Selected.Clear();
    }
    public async Task TransferSelectedAsync(long target,bool copy,CancellationToken ct)
    {
        var generation=_generation;var keys=Selected.ToArray();await api.TransferLibraryAsync(Query,keys,target,copy,ct);
        if(generation!=_generation)return;
        if(!copy)RemoveLocal(keys);Selected.Clear();
    }
    private void RemoveLocal(IReadOnlyCollection<string> keys)
    {var rows=Entries.Where(x=>keys.Contains(x.Key)).ToArray();foreach(var row in rows)Entries.Remove(row);Total=Math.Max(0,Total-rows.Length);}
}
