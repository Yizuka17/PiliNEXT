using System.Text.Json.Nodes;
using PiliPiliNEXT.Core;

internal static class SettingsChecks
{
    public static int Run()
    {
        var failures=0;void Check(bool value,string name){Console.WriteLine((value?"PASS ":"FAIL ")+name);if(!value)failures++;}
        var settings=new BackupDocument();
        settings.ImportSettings("""{"setting":{"preferCodecs":["HEVC","AV1","AVC"],"minDurationForRcmd":30,"minPlayForRcmd":100,"minLikeRatioForRecommend":2,"banWordForRecommend":"blocked","showVideoReply":false},"video":{"speedsList":[0.5,1,1.5,2],"playSpeedDefault":1.5,"future":true}}""");
        var videos=JsonNode.Parse("""[{"id":120,"codecs":"av01"},{"id":80,"codecs":"avc1"},{"id":80,"codecs":"hev1"},{"id":64,"codecs":"hvc1"}]""")!.Items();
        Check(SourceSettings.SelectVideo(videos,112,settings).Str("codecs")=="hev1","video quality falls back below preference before choosing preferred codec");
        Check(SourceSettings.SelectVideo(videos,6,settings).Long("id")==64,"video quality falls back upward only if no lower stream exists");
        var audio=JsonNode.Parse("""[{"id":30250},{"id":30280},{"id":30216}]""")!.Items();
        Check(SourceSettings.SelectAudio(audio,30251).Long("id")==30250&&SourceSettings.SelectAudio(audio,30232).Long("id")==30216,"audio fallback uses source rank not numeric ID or bandwidth");
        Check(SourceSettings.Speeds(settings).SequenceEqual(new[]{.5,1,1.5,2})&&SourceSettings.Speed(settings,"playSpeedDefault",1)==1.5,"video backup custom speed list and default preserved");
        Check(!SourceSettings.ShowReplies(settings,false)&&SourceSettings.ShowReplies(settings,true),"video and bangumi comment visibility independent");
        var filter=new RecommendationFilter(settings);
        Check(filter.Remove(JsonNode.Parse("""{"title":"blocked","duration":60,"stat":{"view":1000,"like":100}}""")!),"recommend title pattern");
        Check(filter.Remove(JsonNode.Parse("""{"title":"normal","duration":20,"stat":{"view":1000,"like":100}}""")!),"recommend minimum duration");
        Check(filter.Remove(JsonNode.Parse("""{"title":"normal","duration":60,"stat":{"view":1000,"like":10}}""")!),"recommend minimum like ratio");
        Check(!filter.Remove(JsonNode.Parse("""{"title":"blocked","is_followed":true}""")!)&&filter.Remove(JsonNode.Parse("""{"title":"blocked","is_followed":true}""")!,true),"related filtering has no followed exemption");
        Check(settings.Video.Bool("future"),"unknown video setting survives reads");
        return failures;
    }
}
