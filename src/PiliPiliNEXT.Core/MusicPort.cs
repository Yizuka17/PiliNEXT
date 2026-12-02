using System.Text.Json.Nodes;
using System.Xml;
using System.Xml.Linq;
namespace PiliPiliNEXT.Core;
public sealed record MusicArtist(long Mid,string Name,string Identity);
public sealed record MusicHeat(long Date,long Heat);
public sealed record MusicDetail(string Id,string Title,string Artist,string Cover,string Album,string Source,string Publish,long Listens,bool Wished,long Wishes,long CommentId,int CommentType,long Comments,VideoCard? MusicVideo,MusicArtist[] Artists,string[] Achievements,MusicHeat[] Heat);
public sealed record PowerLevel(int Id,string Name,long Count);
public sealed record PowerMember(long Mid,string Name,string Avatar,long Day);
public sealed record PowerRanking(PowerLevel[] Levels,PowerMember[] Members);
public static class MusicPort
{
    public static MusicDetail Detail(JsonNode data,string id)
    {
        var bvid=data.Str("mv_bvid");var aid=data.Long("mv_aid");var title=data.Str("music_title");var cover=Json.ImageUrl(data.Str("mv_cover"));
        var artist=data.Str("origin_artist_list",data.Str("origin_artist"));var comment=data["music_comment"];
        var artists=data["artists_list"].Items().OfType<JsonObject>().Take(64).Select(x=>new MusicArtist(x.Long("mid"),x.Str("name"),x.Str("identity"))).ToArray();
        var achievements=data["achievement"].Items().Select(x=>x.ToString()).Concat(new[]{data.Str("music_rank"),data.Str("recreation_rank")}).Where(x=>x.Length>0).Take(32).ToArray();
        var heat=data["hot_song_heat"]?["song_heat"].Items().OfType<JsonObject>().Take(366).Select(x=>new MusicHeat(x.Long("date"),Math.Max(0,x.Long("heat")))).Where(x=>x.Date>0).Reverse().ToArray()??[];
        VideoCard? video=bvid.Length>0||aid>0?new(bvid,aid,title,cover,artist,0,"","",Cid:data.Long("mv_cid")):null;
        return new(id,title,artist,cover,data.Str("album"),data.Str("music_source"),data.Str("music_publish"),data.Long("listen_pv"),data.Bool("wish_listen"),data.Long("wish_count"),comment.Long("oid"),(int)comment.Long("page_type",47),comment.Long("nums"),video,artists,achievements,heat);
    }
    public static VideoCard[] Recommendations(JsonNode data)=>data["list"].Items().OfType<JsonObject>().Take(100).Select(x=>VideoCard.From(x) with{Owner=x.Str("up_nick_name"),Stats=Json.Count(x.Long("play")),DanmakuCount=Json.Count(x.Long("danmu")),Reason=string.Join(" · ",x["label_list"].Items().Select(y=>y.Str("name")).Where(y=>y.Length>0))}).Where(x=>x.Bvid.Length>0).ToArray();
    public static PowerRanking Power(JsonNode data)=>new(data["level_info"].Items().OfType<JsonObject>().Take(32).Select(x=>new PowerLevel((int)x.Long("privilege_type"),x.Str("name"),x.Long("member_total"))).ToArray(),data["rank_info"].Items().OfType<JsonObject>().Take(100).Select(x=>new PowerMember(x.Long("mid"),x.Str("nickname"),Json.ImageUrl(x.Str("avatar")),x.Long("day"))).Where(x=>x.Mid>0).ToArray());
    // Preserve the original segment index and initialization ranges; omit video adaptation entirely.
    public static StreamSource? AudioOnly(StreamSource source)
    {
        if(source.Manifest is not {Length:>0} manifest||source.Audio is not {Length:>0} audio||manifest.Length>256*1024||!Uri.TryCreate(audio,UriKind.Absolute,out var uri)||uri.Scheme!="https"||uri.UserInfo.Length>0)return null;
        using var reader=XmlReader.Create(new StringReader(manifest),new XmlReaderSettings{DtdProcessing=DtdProcessing.Prohibit,XmlResolver=null,MaxCharactersInDocument=256*1024});
        var doc=XDocument.Load(reader);var tracks=doc.Descendants().Where(x=>x.Name.LocalName=="AdaptationSet").ToArray();
        var retained=tracks.Where(x=>(string?)x.Attribute("contentType")=="audio"||(string?)x.Attribute("mimeType")=="audio/mp4").ToArray();
        if(retained.Length!=1||!retained[0].Descendants().Any(x=>x.Name.LocalName=="BaseURL"&&x.Value==audio))return null;
        foreach(var track in tracks.Except(retained))track.Remove();
        return source with{Video=audio,Audio=null,Codec="audio",Manifest=doc.ToString(SaveOptions.DisableFormatting)};
    }
    public static int NextPart(int index,int count,int repeat,bool previous)
    {
        if(index<0||index>=count)return -1;if(!previous&&repeat==2)return index;
        var next=index+(previous?-1:1);return next>=0&&next<count?next:repeat==3?(previous?count-1:0):-1;
    }
}
public sealed partial class BiliClient
{
    public async Task<MusicDetail> MusicDetailAsync(string id,CancellationToken ct)=>MusicPort.Detail(await GetAsync("/x/copyright-music-publicity/bgm/detail",new(){["music_id"]=id,["relation_from"]="bgm_page"},wbi:true,ct:ct),id);
    public async Task<VideoCard[]> MusicRecommendationsAsync(string id,CancellationToken ct)=>MusicPort.Recommendations(await GetAsync("/x/copyright-music-publicity/bgm/recommend_list",new(){["music_id"]=id},ct:ct));
    public async Task WishMusicAsync(string id,bool remove,CancellationToken ct)
    {if(Incognito||!HasMainAccount)throw new InvalidOperationException("请先登录");await PostAsync("/x/copyright-music-publicity/bgm/wish/update",new(){["music_id"]=id,["state"]=remove?"2":"1"},ct:ct);}
    public async Task<PowerRanking> PowerRankingAsync(long mid,int? privilege,CancellationToken ct)
    {
        var query=new Dictionary<string,string>{{"up_mid",mid.ToString()},{"pn","1"},{"ps","100"},{"mobi_app","web"},{"web_location","333.1196"}};
        if(privilege.HasValue)query["privilege_type"]=privilege.Value.ToString();
        if(!Incognito&&HasMainAccount)query["csrf"]=_backup.Csrf();
        return MusicPort.Power(await GetAsync("/x/upower/up/member/rank/v2",query,ct:ct));
    }
}
