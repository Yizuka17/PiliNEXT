using System.Collections.ObjectModel;

namespace PiliPiliNEXT.Core;

public sealed record QueueSource(LibraryKind Kind,long Id,string Title,bool Descending=true,int SortField=1);
public sealed record QueueItem(VideoCard Video,int Type)
{public string Key=>$"{Video.Aid}:{Type}";public bool Playable=>Video.Cid>0;}

public sealed partial class BiliClient
{
    // http/user.dart::getMediaList and models_new/media_list/media_list.dart.
    public async Task<List<QueueItem>> MediaQueueAsync(QueueSource source,QueueItem? anchor=null,bool previous=false,bool withCurrent=false,CancellationToken ct=default)
    {
        if(source.Kind is not (LibraryKind.Later or LibraryKind.Favorite or LibraryKind.Playlist))throw new ArgumentException("此来源不支持播放队列。");
        var query=new Dictionary<string,string>{["mobi_app"]="web",["type"]=source.Kind==LibraryKind.Later?"2":"3",["biz_id"]=source.Id.ToString(),["ps"]="20",["direction"]=previous?"true":"false",["desc"]=source.Descending?"true":"false",["sort_field"]=source.SortField.ToString(),["tid"]="0",["with_current"]=withCurrent?"true":"false"};
        if(anchor is not null){query["oid"]=anchor.Video.Aid.ToString();query["otype"]=anchor.Type.ToString();}
        var data=await GetAsync("/x/v2/medialist/resource/list",query,ct:ct);
        return data["media_list"].Items().Select(x=>new QueueItem(new(x.Str("bv_id"),x.Long("id"),Json.Clean(x.Str("title")),Json.ImageUrl(x.Str("cover")),x["upper"].Str("name"),x["upper"].Long("mid"),TimeSpan.FromSeconds(x.Long("duration")).ToString(@"m\:ss"),Json.Count(x["cnt_info"].Long("play")),x["pages"].Items().FirstOrDefault().Long("id")),(int)x.Long("type",2))).ToList();
    }
}

/// <summary>video/controller.dart::getMediaList: lazy loading in both directions, bounded metadata.</summary>
public sealed class PlaybackQueueController(BiliClient api):IDisposable
{
    public ObservableCollection<QueueItem> Items{get;}=[];
    public QueueSource? Source{get;private set;}
    public QueueItem? Current{get;private set;}
    public bool Loading{get;private set;}
    public bool HasNextPage{get;private set;}=true;
    public bool HasPreviousPage{get;private set;}
    private long _generation;
    private CancellationTokenSource _lifetime=new();
    public void Clear(){_generation++;_lifetime.Cancel();_lifetime.Dispose();_lifetime=new();Items.Clear();Current=null;Source=null;Loading=false;HasNextPage=true;HasPreviousPage=false;}
    public void Dispose(){Clear();_lifetime.Dispose();}
    public async Task StartAsync(QueueSource source,QueueItem? current=null,CancellationToken ct=default)
    {Clear();var generation=_generation;Source=source;Current=current;HasPreviousPage=current is not null;await LoadAsync(false,ct,true);ct.ThrowIfCancellationRequested();if(generation!=_generation)return;if(Current is null)Current=Items.FirstOrDefault(x=>x.Playable);else Current=Items.FirstOrDefault(x=>x.Key==current!.Key)??current;}
    public async Task LoadAsync(bool previous,CancellationToken ct=default,bool initial=false)
    {
        if(Source is null||Loading||(!initial&&!(previous?HasPreviousPage:HasNextPage)))return;
        var generation=_generation;using var linked=CancellationTokenSource.CreateLinkedTokenSource(_lifetime.Token,ct);Loading=true;
        try
        {
            var anchor=initial?Current:previous?Items.FirstOrDefault():Items.LastOrDefault();
            var page=await api.MediaQueueAsync(Source,anchor,previous,initial&&Current is not null,linked.Token);linked.Token.ThrowIfCancellationRequested();if(generation!=_generation)return;
            var additions=page.DistinctBy(x=>x.Key).Where(x=>!Items.Any(y=>y.Key==x.Key)).ToArray();
            if(previous){for(var i=additions.Length-1;i>=0;i--)Items.Insert(0,additions[i]);HasPreviousPage=additions.Length>0;}else{foreach(var item in additions)Items.Add(item);HasNextPage=additions.Length>0;}
            while(Items.Count>200){if(previous&&Items[^1].Key!=Current?.Key||!previous&&Items[0].Key==Current?.Key){Items.RemoveAt(Items.Count-1);HasNextPage=true;}else{Items.RemoveAt(0);HasPreviousPage=true;}}
        }
        finally{if(generation==_generation)Loading=false;}
    }
    public void Select(QueueItem item){if(!Items.Any(x=>x.Key==item.Key)||!item.Playable)throw new ArgumentException("条目无法播放。");Current=item;}
    public async Task<QueueItem?> MoveAsync(bool previous,bool cycle,CancellationToken ct=default)
    {
        var generation=_generation;var key=Current?.Key;
        while(true)
        {
            ct.ThrowIfCancellationRequested();if(generation!=_generation)return null;
            var index=Current is null?(previous?Items.Count:-1):Items.ToList().FindIndex(x=>x.Key==Current.Key);
            var candidates=previous?Items.Take(Math.Max(0,index)).Reverse():Items.Skip(index+1);
            if(candidates.FirstOrDefault(x=>x.Playable) is {} item){Current=item;return item;}
            if(previous?HasPreviousPage:HasNextPage){await LoadAsync(previous,ct);if(Loading)return null;continue;}
            if(!cycle)return null;
            var source=Source;if(source is null)return null;
            if(!(previous?HasNextPage:HasPreviousPage)&&((previous?Items.Reverse():Items).FirstOrDefault(x=>x.Playable) is {} cachedBoundary)){Current=cachedBoundary;return cachedBoundary;}
            if(previous)
            {
                using var linked=CancellationTokenSource.CreateLinkedTokenSource(_lifetime.Token,ct);
                QueueItem? anchor=null;var seen=new HashSet<string>();
                while(true)
                {
                    var page=await api.MediaQueueAsync(source with{Descending=!source.Descending},anchor,ct:linked.Token);linked.Token.ThrowIfCancellationRequested();if(generation!=_generation)return null;
                    var fresh=page.Where(x=>seen.Add(x.Key)).ToArray();if(fresh.Length==0)return null;
                    if(fresh.FirstOrDefault(x=>x.Playable) is {} last){Items.Clear();foreach(var row in fresh.Reverse())Items.Add(row);HasPreviousPage=true;HasNextPage=false;Current=last;return last;}
                    anchor=fresh[^1];
                }
            }
            // Restart from the source boundary rather than cycling only the cached window.
            await StartAsync(source,ct:ct);return Current;
        }
    }
}
