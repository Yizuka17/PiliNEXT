using System.Globalization;
using System.Text.RegularExpressions;

namespace PiliPiliNEXT.Core;

public enum ContentRouteKind {Unknown,Web,Root,Video,Season,Episode,Member,Live,Dynamic,Article,Topic,Vote,Search,Favorites,FavoriteFolder,Course,History,Ranking,LiveArea,Downloads,Login,ArticleCollection,MusicDetail,Match,Bubble}
public sealed record ContentRoute(ContentRouteKind Kind,string Id="",string Url="",string Bvid="",long Cid=0,long? ProgressMilliseconds=null,int? Part=null,int FavoriteTab=0,bool ResourceId=false,long? CommentRoot=null,long? CommentSecondary=null)
{
    // utils/app_scheme.dart::routePushFromUrl,routePush,_fullPathPush,_videoProgress;
    // reply_scheme_helper.dart::parseCommentId. Pure parsing keeps IDs and seek units
    // intact before any native page/controller or authenticated request is touched.
    public static ContentRoute Parse(string value,int depth=0)
    {
        if(depth>8||string.IsNullOrWhiteSpace(value)||value.Length>8192)return new(ContentRouteKind.Unknown);
        value=value.Trim();if(value.StartsWith("//"))value="https:"+value;else if(!Regex.IsMatch(value,@"^\S+://",RegexOptions.CultureInvariant,TimeSpan.FromMilliseconds(50)))value="https://"+value;
        if(!Uri.TryCreate(value,UriKind.Absolute,out var uri)||!string.IsNullOrEmpty(uri.UserInfo))return new(ContentRouteKind.Unknown);
        var host=uri.IdnHost.ToLowerInvariant();var path=Uri.UnescapeDataString(uri.AbsolutePath);var query=new Dictionary<string,string>();
        foreach(var field in uri.Query.TrimStart('?').Split('&',StringSplitOptions.RemoveEmptyEntries)){var parts=field.Split('=',2);query[Uri.UnescapeDataString(parts[0].Replace('+',' '))]=parts.Length>1?Uri.UnescapeDataString(parts[1].Replace('+',' ')):"";}
        string Q(string key)=>query.GetValueOrDefault(key,"");
        long? N(string key)=>long.TryParse(Q(key),NumberStyles.Integer,CultureInfo.InvariantCulture,out var n)&&n>=0?n:null;
        var numeric=Regex.Match(path,@"/(\d+)",RegexOptions.CultureInvariant,TimeSpan.FromMilliseconds(50)).Groups[1].Value;
        var cv=Regex.Match(path,@"cv(\d+)",RegexOptions.IgnoreCase|RegexOptions.CultureInvariant,TimeSpan.FromMilliseconds(50)).Groups[1].Value;
        var bv=Regex.Match(path,@"BV[0-9A-Za-z]{10}",RegexOptions.CultureInvariant,TimeSpan.FromMilliseconds(50)).Value;
        var av=Regex.Match(path,@"av(\d+)",RegexOptions.IgnoreCase|RegexOptions.CultureInvariant,TimeSpan.FromMilliseconds(50)).Groups[1].Value;
        long? progress=null;if(query.ContainsKey("start_progress")||query.ContainsKey("dm_progress"))progress=N(query.ContainsKey("start_progress")?"start_progress":"dm_progress");
        else if(double.TryParse(Q("t"),NumberStyles.Float,CultureInfo.InvariantCulture,out var seconds)&&double.IsFinite(seconds)&&seconds>=0&&seconds<long.MaxValue/1000d)progress=(long)(seconds*1000);
        ContentRoute Route(ContentRouteKind kind,string id="",bool resource=false)=>new(kind,id,value,bv,N("cid")??0,progress,N("p") is >0 and <=int.MaxValue?(int)N("p")!.Value:null,ResourceId:resource,CommentRoot:N("comment_root_id"),CommentSecondary:N("comment_secondary_id"));
        ContentRoute Numeric(ContentRouteKind kind)=>numeric.Length>0?Route(kind,numeric):Route(ContentRouteKind.Unknown);
        ContentRoute Dynamic()=>numeric.Length>0?Route(ContentRouteKind.Dynamic,numeric,Q("type")=="2"):Route(ContentRouteKind.Unknown);
        if(uri.Scheme=="bilibili")
        {
            return host switch
            {
                "root"=>Route(ContentRouteKind.Root),
                "video" when numeric.Length>0||bv.Length>0=>Route(ContentRouteKind.Video,numeric),
                "pgc"=>Numeric(path.Contains("/ep/")?ContentRouteKind.Episode:ContentRouteKind.Season),
                "bangumi" when path.StartsWith("/season")=>Numeric(ContentRouteKind.Season),
                "space" when !path.StartsWith("/realname")=>Numeric(ContentRouteKind.Member),
                "live"=>Numeric(ContentRouteKind.Live),
                "opus"=>Dynamic(),
                "following" when cv.Length>0=>Route(ContentRouteKind.Article,cv),
                "following"=>Dynamic(),
                "album" when numeric.Length>0=>Route(ContentRouteKind.Dynamic,numeric,true),
                "article"=>Numeric(ContentRouteKind.Article),
                "search"=>Route(ContentRouteKind.Search,Q("keyword")),
                "medialist"=>Numeric(ContentRouteKind.FavoriteFolder),
                "music" when path.StartsWith("/playlist/")=>Numeric(ContentRouteKind.FavoriteFolder),
                "music" when Q("music_id").Length>0=>Route(ContentRouteKind.MusicDetail,Q("music_id")),
                "cheese"=>Numeric(ContentRouteKind.Course),
                "m.bilibili.com" when N("topic_id") is >0=>Route(ContentRouteKind.Topic,Q("topic_id")),
                "main" when path.StartsWith("/favorite")=>Route(ContentRouteKind.Favorites) with{FavoriteTab=Math.Max(0,Array.IndexOf(new[]{"video","bangumi","cinema","article","note","topic","cheese"},Q("tab")))},
                "history"=>Route(ContentRouteKind.History),"rank"=>Route(ContentRouteKind.Ranking),"livearea"=>Route(ContentRouteKind.LiveArea),"download"=>Route(ContentRouteKind.Downloads),"login"=>Route(ContentRouteKind.Login),
                "browser" when Uri.TryCreate(Q("url"),UriKind.Absolute,out var browser)&&browser.Scheme is "http" or "https"=>Route(ContentRouteKind.Web) with{Url=browser.AbsoluteUri},
                _=>Route(ContentRouteKind.Unknown)
            };
        }
        if(uri.Scheme is not("http" or "https"))return Route(ContentRouteKind.Unknown);
        if(host!="bilibili.com"&&!host.EndsWith(".bilibili.com",StringComparison.Ordinal))return Route(ContentRouteKind.Web);
        if(host=="t.bilibili.com"){if(path.StartsWith("/vote")&&N("vote_id") is >0)return Route(ContentRouteKind.Vote,Q("vote_id"));return numeric.Length>0?Dynamic():Route(ContentRouteKind.Web);}
        if(host=="music.bilibili.com"&&path.Contains("music-detail",StringComparison.Ordinal)&&Q("music_id").Length>0)return Route(ContentRouteKind.MusicDetail,Q("music_id"));
        if(host=="live.bilibili.com")return numeric.Length>0?Numeric(ContentRouteKind.Live):Route(ContentRouteKind.Web);
        if(host=="space.bilibili.com")return numeric.Length>0&&!path.Contains("/lists")&&!path.Contains("/relation/")&&!path.Contains("/channel/")?Numeric(ContentRouteKind.Member):Route(ContentRouteKind.Web);
        if(host=="search.bilibili.com"&&Q("keyword").Length>0)return Route(ContentRouteKind.Search,Q("keyword"));
        var segments=path.Split('/',StringSplitOptions.RemoveEmptyEntries);var area=segments.FirstOrDefault()??"";if(area is "h5" or "v" or "mobile")area=segments.ElementAtOrDefault(1)??"";
        switch(area)
        {
            case "video" when av.Length>0||bv.Length>0:return Route(ContentRouteKind.Video,av);
            case "bangumi":var pgc=Regex.Match(path,@"/(ep|ss)(\d+)",RegexOptions.CultureInvariant,TimeSpan.FromMilliseconds(50));if(pgc.Success)return Route(pgc.Groups[1].Value=="ep"?ContentRouteKind.Episode:ContentRouteKind.Season,pgc.Groups[2].Value);break;
            case "opus":case "dynamic":return numeric.Length>0?Dynamic():Route(ContentRouteKind.Web);
            case "read" when cv.Length>0:return Route(ContentRouteKind.Article,cv);
            case "read":var collection=Regex.Match(path,@"/(?:mobile-)?readlist/rl(\d+)(?:/|$)",RegexOptions.CultureInvariant,TimeSpan.FromMilliseconds(50));if(collection.Success)return Route(ContentRouteKind.ArticleCollection,collection.Groups[1].Value);break;
            case "note":case "note-app":if(N("cvid") is >0)return Route(ContentRouteKind.Article,Q("cvid"));break;
            case "space":if(numeric.Length>0)return Numeric(ContentRouteKind.Member);break;
            case "cheese":if(numeric.Length>0)return Numeric(ContentRouteKind.Course);break;
            case "match":case "game":if(path.Contains("match/data/detail")||path.Contains("match/singledata"))return Numeric(ContentRouteKind.Match);break;
            case "bubble":return Numeric(ContentRouteKind.Bubble);
            case "topic":case "topic-detail":if(N("topic_id") is >0)return Route(ContentRouteKind.Topic,Q("topic_id"));break;
            case "medialist":var ml=Regex.Match(path,@"/ml(\d+)",RegexOptions.CultureInvariant,TimeSpan.FromMilliseconds(50));if(ml.Success)return Route(ContentRouteKind.FavoriteFolder,ml.Groups[1].Value);break;
        }
        return Route(ContentRouteKind.Web);
    }
}
