using System.Collections.ObjectModel;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace PiliPiliNEXT.Core;

public sealed record DynamicEntry(string Id,string Author,string Content,string Cover,VideoCard? Video,string Date,string Stats,string Fold="",JsonNode? Raw=null)
{
    public Uri? CoverUri=>Uri.TryCreate(Cover,UriKind.Absolute,out var uri)?uri:null;
    public double ImageHeight=>CoverUri is null?0:220;
    public JsonNode? Modules=>Raw?["modules"];
    public JsonNode? Major=>Modules?["module_dynamic"]?["major"];
    public long AuthorId=>Modules?["module_author"].Long("mid")??0;
    public string Face=>Json.ImageUrl(Modules?["module_author"].Str("face")??"");
    public long CommentId=>Raw?["basic"].Long("comment_id_str",long.TryParse(Id,out var id)?id:0)??0;
    public int CommentType=>(int)(Raw?["basic"].Long("comment_type",17)??17);
    public string Type=>Raw.Str("type");
    public override string ToString()=>Author;
    public static DynamicEntry From(JsonNode item)
    {
        var modules=item["modules"];var content=modules?["module_dynamic"];var major=content?["major"];var archive=major?["archive"]??major?["ugc_season"];var opus=major?["opus"];var stat=modules?["module_stat"];VideoCard? video=archive is null?null:VideoCard.From(archive);
        if(video is not null)video=video with{Duration=archive.Str("duration_text",video.Duration),Stats=Json.Count(archive?["stat"].Long("play")??0),DanmakuCount=Json.Count(archive?["stat"].Long("danmu")??0)};
        if(major?["pgc"] is {} pgc)video=new("",0,pgc.Str("title"),Json.ImageUrl(pgc.Str("cover")),pgc.Str("season_name"),0,pgc.Str("duration"),"",SeasonId:pgc.Long("season_id"),EpisodeId:pgc.Long("epid"));
        if(major?["courses"] is {} course)video=new("",0,course.Str("title"),Json.ImageUrl(course.Str("cover")),course.Str("sub_title"),0,"","",CourseId:course.Long("id"));
        if(major?["live"] is {} live)video=new("",0,live.Str("title"),Json.ImageUrl(live.Str("cover")),modules?["module_author"].Str("name")??"",0,"","",RoomId:live.Long("id"));
        if(major?["live_rcmd"].Str("content") is {Length:>0} liveJson)try{var liveInfo=JsonNode.Parse(liveJson)?["live_play_info"];if(liveInfo is not null)video=new("",0,liveInfo.Str("title"),Json.ImageUrl(liveInfo.Str("cover")),modules?["module_author"].Str("name")??"",0,"",liveInfo["watched_show"].Str("text_large"),RoomId:liveInfo.Long("room_id"));}catch(System.Text.Json.JsonException){}
        return new(item.Str("id_str"),modules?["module_author"].Str("name")??"",content?["desc"].Str("text",opus?["summary"].Str("text")??"")??"",Json.ImageUrl(video?.Cover??opus?["pics"].Items().FirstOrDefault().Str("url")??major?["draw"]?["items"].Items().FirstOrDefault().Str("src")??""),video,modules?["module_author"].Str("pub_time")??"",$"{Json.Count(stat?["forward"].Long("count")??0)} 转发  ·  {Json.Count(stat?["comment"].Long("count")??0)} 评论  ·  {Json.Count(stat?["like"].Long("count")??0)} 赞",Raw:item);
    }
}
public sealed record DynamicPage(List<DynamicEntry> Items,string Offset,bool HasMore);
public sealed record DynamicUp(long Mid,string Name,string Face,bool Updated=false,long RoomId=0,string Title="")
{public Uri? FaceUri=>Uri.TryCreate(Face,UriKind.Absolute,out var uri)?uri:null;public override string ToString()=>Name;}
public sealed record DynamicPortal(List<DynamicUp> Ups,List<DynamicUp> LiveUps,int LiveCount,string Offset,bool HasMore);

public sealed partial class BiliClient
{
    public async Task<DynamicPage> DynamicFeedAsync(string type,string offset,long hostMid=-1,IReadOnlySet<long>? temporarilyBlocked=null,CancellationToken ct=default)
    {
        if(!new[]{"all","video","pgc","article","up"}.Contains(type))throw new ArgumentOutOfRangeException(nameof(type));
        Regex? filter=null;var pattern=_backup.Text("banWordForDyn");if(pattern.Length>0)try{filter=new(pattern,RegexOptions.IgnoreCase,TimeSpan.FromMilliseconds(100));}catch(ArgumentException){throw new FormatException("动态屏蔽词的正则表达式无效。");}
        for(var skip=0;skip<32;skip++)
        {
            var query=new Dictionary<string,string>{[type=="up"?"host_mid":"type"]=type=="up"?hostMid.ToString():type,["features"]=TopicFeatures};if(offset.Length>0)query["offset"]=offset;
            var data=await GetAsync("/x/polymer/web-dynamic/v1/feed/all",query,ct:ct);var raw=data["items"].Items().ToList();var items=new List<DynamicEntry>();
            static string Text(JsonNode node){var dynamic=node["modules"]?["module_dynamic"];var major=dynamic?["major"];return major?["opus"].Str("title")+major?["opus"]?["summary"].Str("text")+dynamic?["desc"].Str("text")+new[]{"archive","ugc_season","pgc","courses"}.Select(key=>major?[key].Str("title")).FirstOrDefault(x=>!string.IsNullOrEmpty(x));}
            foreach(var node in raw)
            {
                var original=node["orig"];bool Goods(JsonNode? value)=>value?["modules"]?["module_dynamic"]?["additional"].Str("type")=="ADDITIONAL_TYPE_GOODS";
                if(_backup.Bool("antiGoodsDyn")&&(Goods(node)||Goods(original)))continue;
                if(filter is not null&&(filter.IsMatch(Text(node))||original is not null&&filter.IsMatch(Text(original))))continue;
                var entry=DynamicEntry.From(node);if(type!="up"&&temporarilyBlocked?.Contains(entry.AuthorId)==true)continue;items.Add(entry);
            }
            var next=data.Str("offset");var more=data.Bool("has_more")&&raw.Count>0&&next.Length>0&&next!=offset;if(items.Count>0||!more)return new(items,next,more);offset=next;ct.ThrowIfCancellationRequested();
        }
        throw new InvalidOperationException("连续筛选了过多空页，请调整动态屏蔽设置后重试。");
    }
    public async Task<DynamicPortal> DynamicPortalAsync(string? offset=null,bool allFollowed=false,int page=1,CancellationToken ct=default)
    {
        JsonNode data;var initial=offset is null;
        if(initial)data=await GetAsync("/x/polymer/web-dynamic/v1/portal",new(){["up_list_more"]="1",["web_location"]="333.1365"},ct:ct);
        else if(allFollowed)data=await GetAsync("/x/relation/followings",new(){["vmid"]=_backup.Mid(),["pn"]=page.ToString(),["ps"]="50",["order"]="desc",["order_type"]="attention"},ct:ct);
        else data=await GetAsync("/x/polymer/web-dynamic/v1/uplist",new(){["offset"]=offset!,["platform"]="web",["web_location"]="333.1365"},ct:ct);
        var list=initial?data["up_list"]:data;var raw=!initial&&allFollowed?data["list"].Items():list?["items"].Items()??[];
        static DynamicUp Up(JsonNode node)=>new(node.Long("mid"),node.Str("uname"),Json.ImageUrl(node.Str("face")),node.Bool("has_update"),node.Long("room_id"),node.Str("title"));
        var ups=raw.Select(Up).ToList();var live=data["live_users"];return new(ups,live?["items"].Items().Select(Up).ToList()??[],(int)live.Long("count"),list.Str("offset"),allFollowed?ups.Count>0:list.Bool("has_more"));
    }
    public async Task<DynamicEntry> DynamicDetailAsync(string id,CancellationToken ct=default,bool resourceId=false)
    {
        const string features="itemOpusStyle,opusBigCover,onlyfansVote,endFooterHidden,decorationCard,onlyfansAssetsV2,ugcDelete,onlyfansQaCard,editable,opusPrivateVisible,avatarAutoTheme,sunflowerStyle,cardsEnhance,eva3CardOpus,eva3CardVideo,eva3CardComment,eva3CardVote,eva3CardUser";
        var query=new Dictionary<string,string>{[resourceId?"rid":"id"]=id,["timezone_offset"]="-480",["features"]=features,["gaia_source"]="Athena",["web_location"]="333.1330",["x-bili-device-req-json"]="{\"platform\":\"web\",\"device\":\"pc\",\"spmid\":\"333.1330\"}"};if(resourceId)query["type"]="2";if(HasMainAccount)query["csrf"]=_backup.Csrf();
        var data=await GetAsync("/x/polymer/web-dynamic/v1/detail",query,role:1,ct:ct);return DynamicEntry.From(data["item"]??throw new FormatException("没有动态内容。"));
    }
}
public sealed class DynamicFeedController(BiliClient api,string type,long hostMid=-1):IDisposable
{
    public string Type=>type;
    public long HostMid=>hostMid;
    public ObservableCollection<DynamicEntry> Items{get;}=[];
    public bool Loading{get;private set;}
    public bool HasMore{get;private set;}=true;
    public bool Ready{get;private set;}
    public string Offset{get;private set;}="";
    public HashSet<long> TemporarilyBlocked{get;}=[];
    private CancellationTokenSource? _load;
    private long _generation;
    public void Cancel(){_generation++;_load?.Cancel();Loading=false;}
    public void Dispose(){Cancel();_load?.Dispose();}
    public async Task LoadAsync(CancellationToken ct,bool refresh=false)
    {
        if(refresh){Cancel();Items.Clear();Offset="";HasMore=true;Ready=false;}if(Loading||!HasMore)return;_load?.Dispose();_load=CancellationTokenSource.CreateLinkedTokenSource(ct);var token=_load.Token;var generation=_generation;Loading=true;
        try{var page=await api.DynamicFeedAsync(type,Offset,hostMid,TemporarilyBlocked,token);token.ThrowIfCancellationRequested();if(generation!=_generation)return;var added=0;foreach(var item in page.Items)if(!Items.Any(x=>x.Id==item.Id)){Items.Add(item);added++;}Offset=page.Offset;HasMore=page.HasMore&&added>0;Ready=true;}
        finally{if(generation==_generation)Loading=false;}
    }
}
