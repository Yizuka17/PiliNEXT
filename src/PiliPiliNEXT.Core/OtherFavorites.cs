using System.Collections.ObjectModel;
using System.ComponentModel;

namespace PiliPiliNEXT.Core;

public enum OtherFavoriteKind{Article,PrivateNote,PublishedNote,Topic,Course}
public sealed record OtherFavorite(string Id,string Title,string Cover="",string Subtitle="",string Meta="",string Url="",string Badge=""):INotifyPropertyChanged
{
    private bool _selected;
    public bool IsSelected{get=>_selected;set{if(_selected==value)return;_selected=value;PropertyChanged?.Invoke(this,new(nameof(IsSelected)));}}
    public event PropertyChangedEventHandler? PropertyChanged;
    public Uri? CoverUri=>Uri.TryCreate(Cover,UriKind.Absolute,out var uri)?uri:null;
    public bool HasCover=>CoverUri is not null;
    public bool HasBadge=>Badge.Length>0;
    public bool CanRemove{get;init;}=true;
    public override string ToString()=>Title;
}
public sealed record OtherFavoritePage(List<OtherFavorite> Items,bool HasMore);
public sealed partial class BiliClient
{
    // http/fav.dart::favArticle,noteList,userNoteList,favTopic,favPugv.
    public async Task<OtherFavoritePage> OtherFavoritesAsync(OtherFavoriteKind kind,int page,CancellationToken ct=default)
    {
        switch(kind)
        {
            case OtherFavoriteKind.Article:
            {
                var data=await GetAsync("/x/polymer/web-dynamic/v1/opus/feed/fav",new(){["page_size"]="20",["page"]=page.ToString()},ct:ct);
                return new(data["items"].Items().Select(x=>new OtherFavorite(x.Str("opus_id"),x.Str("content"),Json.ImageUrl(x["cover"].Str("url")),x["author"].Str("name"),x["stat"].Str("like")+"  ·  "+x.Str("pub_time"))).ToList(),data["has_more"]?.GetValue<bool>()==true);
            }
            case OtherFavoriteKind.PrivateNote:case OtherFavoriteKind.PublishedNote:
            {
                var published=kind==OtherFavoriteKind.PublishedNote;var data=await GetAsync(published?"/x/note/publish/list/user":"/x/note/list",new(){["pn"]=page.ToString(),["ps"]="10",["csrf"]=_backup.Csrf()},ct:ct);
                var items=data["list"].Items().Select(x=>new OtherFavorite(x.Str(published?"cvid":"note_id"),x.Str("title"),Json.ImageUrl(x["arc"].Str("pic")),x.Str("summary"),x.Str("message"),x.Str("web_url")){CanRemove=false}).ToList();return new(items,items.Count>=10);
            }
            case OtherFavoriteKind.Topic:
            {
                var data=await GetAsync("/x/topic/web/fav/list",new(){["page_size"]="24",["page_num"]=page.ToString(),["web_location"]="333.1387"},ct:ct);var list=data["topic_list"];
                var items=list?["topic_items"].Items().Select(x=>new OtherFavorite(x.Str("id"),x.Str("name"))).ToList()??[];return new(items,page*24<list?["page_info"].Long("total"));
            }
            case OtherFavoriteKind.Course:
            {
                var data=await GetAsync("/pugv/app/web/favorite/page",new(){["mid"]=_backup.Mid(),["ps"]="20",["pn"]=page.ToString(),["web_location"]="333.1387"},ct:ct);
                var items=data["items"].Items().Select(x=>new OtherFavorite(x.Str("season_id"),x.Str("title"),Json.ImageUrl(x.Str("cover")),x.Str("status"),long.TryParse(x.Str("ctime"),out var time)?"收藏于"+DateTimeOffset.FromUnixTimeSeconds(time).ToLocalTime().ToString("yyyy-MM-dd"):"",Badge:string.Join('|',x["marks"].Items().Select(v=>v.ToString())))).ToList();return new(items,data["page"]?["next"]?.GetValue<bool>()==true);
            }
            default:throw new ArgumentOutOfRangeException(nameof(kind));
        }
    }
    public Task<System.Text.Json.Nodes.JsonNode> RemoveOtherFavoritesAsync(OtherFavoriteKind kind,IEnumerable<string> ids,CancellationToken ct=default)
    {
        var values=ids.Distinct().ToArray();if(values.Length==0)throw new ArgumentException("请先选择条目。",nameof(ids));
        var (path,key)=kind switch{OtherFavoriteKind.Article=>("/x/article/favorites/del","id"),OtherFavoriteKind.PrivateNote=>("/x/note/del","note_ids"),OtherFavoriteKind.PublishedNote=>("/x/note/publish/del","cvids"),OtherFavoriteKind.Topic=>("/x/topic/fav/sub/cancel","topic_id"),OtherFavoriteKind.Course=>("/pugv/app/web/favorite/del","season_id"),_=>throw new ArgumentOutOfRangeException(nameof(kind))};
        if(kind is not (OtherFavoriteKind.PrivateNote or OtherFavoriteKind.PublishedNote)&&values.Length!=1)throw new ArgumentException("该分类需要逐条移除。",nameof(ids));return PostAsync(path,new(){[key]=string.Join(',',values)},ct:ct);
    }
}
public sealed class OtherFavoritesController(BiliClient api,OtherFavoriteKind kind):IDisposable
{
    public ObservableCollection<OtherFavorite> Items{get;}=[];
    public HashSet<string> Selected{get;}=[];
    public bool Loading{get;private set;}
    public bool HasMore{get;private set;}=true;
    public bool Ready{get;private set;}
    private CancellationTokenSource? _load;
    private int _page=1;
    private long _generation;
    public void Cancel(){_generation++;_load?.Cancel();Loading=false;}
    public void Dispose(){Cancel();_load?.Dispose();}
    public async Task LoadAsync(CancellationToken ct,bool refresh=false)
    {
        if(refresh){Cancel();Items.Clear();Selected.Clear();_page=1;HasMore=true;Ready=false;}if(Loading||!HasMore)return;
        var generation=_generation;_load?.Dispose();_load=CancellationTokenSource.CreateLinkedTokenSource(ct);var token=_load.Token;Loading=true;
        try{var data=await api.OtherFavoritesAsync(kind,_page,token);token.ThrowIfCancellationRequested();if(generation!=_generation)return;var added=0;foreach(var item in data.Items)if(!Items.Any(x=>x.Id==item.Id)){Items.Add(item);added++;}HasMore=data.HasMore&&added>0;_page++;Ready=true;}
        finally{if(generation==_generation)Loading=false;}
    }
    public async Task RemoveAsync(IEnumerable<OtherFavorite> items,CancellationToken ct)
    {var removed=items.ToArray();var generation=_generation;await api.RemoveOtherFavoritesAsync(kind,removed.Select(x=>x.Id),ct);ct.ThrowIfCancellationRequested();if(generation!=_generation)return;foreach(var item in removed){Items.Remove(item);Selected.Remove(item.Id);}}
}
