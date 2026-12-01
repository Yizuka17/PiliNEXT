using System.Globalization;
using System.Text.Json.Nodes;
namespace PiliPiliNEXT.Core;
public sealed record PlaybackHistoryEntry(long Aid,string Bvid,long Cid,long SeasonId,long EpisodeId,long CourseId,int SubType)
{
    public static PlaybackHistoryEntry From(VideoDetails details,long cid)
    {
        var card=details.Card;var part=details.Parts.FirstOrDefault(x=>x.Cid==cid);
        return new(part is {Aid:>0}?part.Aid:card.Aid,part is {Bvid.Length:>0}?part.Bvid:card.Bvid,cid,card.SeasonId,part is {EpisodeId:>0}?part.EpisodeId:card.EpisodeId,card.CourseId,(int)details.Raw.Long("season_type",1));
    }
    public Dictionary<string,string> Form(int seconds)
    {
        var form=new Dictionary<string,string>{["cid"]=Cid.ToString(CultureInfo.InvariantCulture),["played_time"]=seconds.ToString(CultureInfo.InvariantCulture),["type"]=CourseId>0?"10":SeasonId>0||EpisodeId>0?"4":"3"};
        if(CourseId>0||Bvid.Length==0)form["aid"]=Aid.ToString(CultureInfo.InvariantCulture);else form["bvid"]=Bvid;
        if(EpisodeId>0)form["epid"]=EpisodeId.ToString(CultureInfo.InvariantCulture);
        if(SeasonId>0)form["sid"]=SeasonId.ToString(CultureInfo.InvariantCulture);
        if(SeasonId>0||EpisodeId>0)form["sub_type"]=SubType.ToString(CultureInfo.InvariantCulture);
        return form;
    }
}
public sealed partial class BiliClient
{
    public Task<JsonNode> ReportPlaybackAsync(PlaybackHistoryEntry entry,int seconds,CancellationToken ct=default)
        =>PostAsync("/x/click-interface/web/heartbeat",entry.Form(seconds),role:HistoryRole,ct:ct);
}
