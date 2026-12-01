using System.Collections.ObjectModel;
using System.Text.Json.Nodes;

namespace PiliPiliNEXT.Core;

public sealed record PgcCard(long SeasonId,string Title,string Cover,string Badge,string Subtitle,string Overlay="",long EpisodeId=0,string Description="",string UpdateText="",string Progress=""):System.ComponentModel.INotifyPropertyChanged
{
    private bool _selected;
    public bool IsSelected{get=>_selected;set{if(_selected==value)return;_selected=value;PropertyChanged?.Invoke(this,new(nameof(IsSelected)));}}
    public event System.ComponentModel.PropertyChangedEventHandler? PropertyChanged;
    public Uri? CoverUri=>Uri.TryCreate(Cover,UriKind.Absolute,out var uri)?uri:null;
    public bool HasBadge=>Badge.Length>0;
    public bool HasOverlay=>Overlay.Length>0;
    public override string ToString()=>Title;
    public VideoCard ToVideo()=>new("",0,Title,Cover,Subtitle,0,Badge,"",SeasonId:SeasonId,EpisodeId:EpisodeId);
    internal static PgcCard Index(JsonNode x)=>new(x.Long("season_id"),x.Str("title"),Json.ImageUrl(x.Str("cover")),x.Str("badge"),x.Str("index_show"),x.Str("order"));
    internal static PgcCard Follow(JsonNode x)=>new(x.Long("season_id"),x.Str("title"),Json.ImageUrl(x.Str("cover")),x.Str("badge"),x.Str("progress") is {Length:>0} progress?progress:x["new_ep"].Str("index_show"),x.Long("is_finish")==0?x.Str("renewal_time"):"",Description:x.Str("evaluate",x.Str("desc")),UpdateText:x["new_ep"].Str("index_show")+(x.Long("is_finish")==0&&x.Str("renewal_time").Length>0?"，"+x.Str("renewal_time"):""),Progress:x.Str("progress"));
    internal static PgcCard Timeline(JsonNode x)=>new(x.Long("season_id"),x.Str("title"),Json.ImageUrl(x.Str("cover")),x.Long("follow")==1?"已追番":"",x.Str("pub_index"),x.Str("pub_time"),x.Long("episode_id"));
}
public sealed record PgcDay(string Date,long Timestamp,int DayOfWeek,bool Today,List<PgcCard> Episodes)
{public string Label=>Date+" "+(Today?"今天":"周"+"一二三四五六日"[Math.Clamp(DayOfWeek,1,7)-1]);}
public sealed record PgcPage(List<PgcCard> Cards,long Total=0,bool HasMore=false);
public sealed record PgcOption(string Label,string Value);
public sealed record PgcCondition(string Key,List<PgcOption> Options);

public sealed partial class BiliClient
{
    public bool HasMainAccount=>_backup.Mid()!="0";
    // pages/pgc/controller.dart and http/pgc.dart::pgcIndex: cinema uses index_type 102, not season_type 2.
    public async Task<PgcPage> PgcHomeRecommendationsAsync(bool cinema,int page,CancellationToken ct=default)
    {
        var query=new Dictionary<string,string>{["st"]="1",["order"]="3",["season_version"]="-1",["spoken_language_type"]="-1",["area"]="-1",["is_finish"]="-1",["copyright"]="-1",["season_status"]="-1",["season_month"]="-1",["year"]="-1",["style_id"]="-1",["sort"]="0",["season_type"]="1",["pagesize"]="20",["type"]="1",["page"]=page.ToString()};if(cinema)query["index_type"]="102";
        var data=await GetAsync("/pgc/season/index/result",query,role:2,ct:ct);var cards=data["list"].Items().Select(PgcCard.Index).ToList();return new(cards,data.Long("total"),cards.Count>=20);
    }
    public async Task<PgcPage> PgcFollowsAsync(int type,int page,int? status=null,CancellationToken ct=default)
    {
        var query=new Dictionary<string,string>{["vmid"]=_backup.Mid(),["type"]=type.ToString(),["pn"]=page.ToString()};if(status is not null)query["follow_status"]=status.ToString()!;
        var data=await GetAsync("/x/space/bangumi/follow/list",query,ct:ct);var cards=data["list"].Items().Select(PgcCard.Follow).ToList();return new(cards,data.Long("total"),cards.Count>0);
    }
    public async Task<List<PgcDay>> PgcTimelineAsync(int type,CancellationToken ct=default)
    {
        var data=await GetAsync("/pgc/web/timeline",new(){["types"]=type.ToString(),["before"]="6",["after"]="6"},ct:ct);
        return (data is JsonArray?data.Items():data["result"].Items()).Select(x=>new PgcDay(x.Str("date"),x.Long("date_ts"),(int)x.Long("day_of_week"),x.Long("is_today")==1,x["episodes"].Items().Select(PgcCard.Timeline).ToList())).ToList();
    }
    public async Task<List<PgcCondition>> PgcConditionsAsync(int? indexType,CancellationToken ct=default)
    {
        var query=new Dictionary<string,string>{["type"]="0",[indexType is null?"season_type":"index_type"]=(indexType??1).ToString()};var data=await GetAsync("/pgc/season/index/condition",query,ct:ct);var conditions=new List<PgcCondition>();
        var order=data["order"].Items().Select(x=>new PgcOption(x.Str("name"),x.Str("field"))).ToList();if(order.Count>0)conditions.Add(new("order",order));
        conditions.AddRange(data["filter"].Items().Select(x=>new PgcCondition(x.Str("field"),x["values"].Items().Select(v=>new PgcOption(v.Str("name"),v.Str("keyword"))).ToList())));return conditions;
    }
    public async Task<PgcPage> PgcIndexAsync(int? indexType,int page,IReadOnlyDictionary<string,string> filters,CancellationToken ct=default)
    {
        var query=filters.ToDictionary(x=>x.Key,x=>x.Value);query["sort"]="0";query["page"]=page.ToString();query["pagesize"]="20";query["type"]="0";query[indexType is null?"season_type":"index_type"]=(indexType??1).ToString();
        var data=await GetAsync("/pgc/season/index/result",query,role:2,ct:ct);return new(data["list"].Items().Select(PgcCard.Index).ToList(),data.Long("total"),data.Long("has_next")!=0);
    }
}

// pages/pgc/controller.dart: independent recommendation/follow/timeline state and paging.
public sealed class PgcHomeController(BiliClient api,bool cinema):IDisposable
{
    public ObservableCollection<PgcCard> Recommendations{get;}=[];
    public ObservableCollection<PgcCard> Follows{get;}=[];
    public List<PgcDay> Timeline{get;private set;}=[];
    public int TimelineIndex{get;set;}=-1;
    public long FollowCount{get;private set;}=-1;
    public bool RecommendationLoading{get;private set;}
    public bool FollowLoading{get;private set;}
    public bool TimelineLoading{get;private set;}
    public bool HasMoreRecommendations{get;private set;}=true;
    public bool HasMoreFollows{get;private set;}=true;
    public Exception? RecommendationError{get;private set;}
    public Exception? FollowError{get;private set;}
    public Exception? TimelineError{get;private set;}
    public Action? Updated{get;set;}
    private bool _recommendationReady,_followReady,_timelineReady;
    private int _recommendationPage=1,_followPage=1;
    private long _generation;
    private CancellationToken _parent;
    private CancellationTokenSource _load=new();
    public void Attach(CancellationToken ct){_parent=ct;Cancel();_load.Dispose();_load=CancellationTokenSource.CreateLinkedTokenSource(ct);}
    public void Cancel(){_generation++;_load.Cancel();RecommendationLoading=FollowLoading=TimelineLoading=false;Updated=null;}
    public void Dispose(){Cancel();_load.Dispose();}
    public async Task EnsureAsync(bool timeline,bool refresh=false)
    {
        if(refresh){var updated=Updated;Attach(_parent);Updated=updated;_recommendationReady=_followReady=_timelineReady=false;_recommendationPage=_followPage=1;HasMoreRecommendations=HasMoreFollows=true;Recommendations.Clear();Follows.Clear();Timeline=[];FollowCount=-1;}
        await Task.WhenAll(_recommendationReady?Task.CompletedTask:LoadRecommendationsAsync(),_followReady?Task.CompletedTask:LoadFollowsAsync(),timeline&&!_timelineReady?LoadTimelineAsync():Task.CompletedTask);
    }
    public async Task LoadRecommendationsAsync()
    {
        if(RecommendationLoading||!HasMoreRecommendations)return;var generation=_generation;var ct=_load.Token;RecommendationLoading=true;RecommendationError=null;Updated?.Invoke();
        try{var page=await api.PgcHomeRecommendationsAsync(cinema,_recommendationPage,ct);ct.ThrowIfCancellationRequested();if(generation!=_generation)return;foreach(var card in page.Cards)if(!Recommendations.Any(x=>x.SeasonId==card.SeasonId))Recommendations.Add(card);_recommendationPage++;HasMoreRecommendations=page.HasMore;_recommendationReady=true;}
        catch(OperationCanceledException){}catch(Exception ex){if(generation==_generation)RecommendationError=ex;}
        finally{if(generation==_generation){RecommendationLoading=false;Updated?.Invoke();}}
    }
    public async Task LoadFollowsAsync(bool refresh=false)
    {
        if(FollowLoading)return;if(refresh){_followPage=1;HasMoreFollows=true;Follows.Clear();}if(!HasMoreFollows)return;
        if(!api.HasMainAccount){_followReady=true;HasMoreFollows=false;return;}var generation=_generation;var ct=_load.Token;FollowLoading=true;FollowError=null;Updated?.Invoke();
        try{var page=await api.PgcFollowsAsync(cinema?2:1,_followPage,ct:ct);ct.ThrowIfCancellationRequested();if(generation!=_generation)return;foreach(var card in page.Cards)if(!Follows.Any(x=>x.SeasonId==card.SeasonId))Follows.Add(card);FollowCount=page.Total;_followPage++;HasMoreFollows=page.Cards.Count>0&&Follows.Count<FollowCount;_followReady=true;}
        catch(OperationCanceledException){}catch(Exception ex){if(generation==_generation)FollowError=ex;}
        finally{if(generation==_generation){FollowLoading=false;Updated?.Invoke();}}
    }
    public async Task LoadTimelineAsync()
    {
        if(TimelineLoading)return;var generation=_generation;var ct=_load.Token;TimelineLoading=true;TimelineError=null;Updated?.Invoke();
        async Task<(List<PgcDay>? Days,Exception? Error)> Read(int type){try{return(await api.PgcTimelineAsync(type,ct),null);}catch(OperationCanceledException){throw;}catch(Exception ex){return(null,ex);}}
        try
        {
            var replies=await Task.WhenAll(Read(1),Read(4));ct.ThrowIfCancellationRequested();if(generation!=_generation)return;
            var first=replies[0].Days;var second=replies[1].Days;
            if(first is {Count:>0}){Timeline=first;foreach(var day in first){var other=second?.FirstOrDefault(x=>x.Timestamp==day.Timestamp);if(other is not null)day.Episodes.AddRange(other.Episodes);}}
            else Timeline=second??first??[];
            if(first is null&&second is null)TimelineError=replies[0].Error;else _timelineReady=true;
            if(TimelineIndex<0||TimelineIndex>=Timeline.Count)TimelineIndex=Math.Max(0,Timeline.FindIndex(x=>x.Today));
        }
        catch(OperationCanceledException){}finally{if(generation==_generation){TimelineLoading=false;Updated?.Invoke();}}
    }
}
