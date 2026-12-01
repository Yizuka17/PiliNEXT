using System.Text.Json.Nodes;
using PiliPiliNEXT.Core;
internal static class VideoTimelineChecks
{
    public static int Run()
    {
        var failures=0;void Check(bool value,string label){Console.WriteLine((value?"PASS ":"FAIL ")+label);if(!value)failures++;}
        var data=JsonNode.Parse("""{"view_points":[{"type":2,"from":0,"to":30,"content":"intro","imgUrl":"//fixture/a"},{"type":2,"from":30,"to":60,"content":"end"}]}""")!;
        var chapters=VideoTimeline.DecodeChapters(data);Check(chapters.Length==2&&chapters[0].From==0&&chapters[0].Image=="https://fixture/a"&&chapters[1].To==60,"source type-2 viewpoint decode");
        Check(VideoTimeline.DecodeChapters(JsonNode.Parse("""{"view_points":[{"type":1,"from":0,"to":30}]}""")!).Length==0,"source nonchapter points excluded");
        var trend=VideoTimeline.DecodeTrend(JsonNode.Parse("""{"modules":[{"params":{"data":{"step_sec":5,"events":{"default":[1,3,6]}}}}]}""")!);
        Check(trend.SequenceEqual(new double[]{1,3,6})&&VideoTimeline.NormalizeTrend(trend).SequenceEqual(new[]{1d/6,.5,1d}),"source wrapped PBP trend and relative normalization");
        Check(VideoTimeline.DecodeTrend(JsonNode.Parse("""{"step_sec":0,"events":{"default":[1]}}""")!).Length==0,"source invalid trend step rejected");
        for(var mode=0;mode<4;mode++)foreach(var fullscreen in new[]{false,true})foreach(var seeking in new[]{false,true})
        {
            var expected=seeking||mode==0||mode==2&&fullscreen||mode==3&&!fullscreen;
            Check(VideoTimeline.BottomVisible(mode,false,fullscreen,seeking,false)==expected&&!VideoTimeline.BottomVisible(mode,true,fullscreen,seeking,false)&&!VideoTimeline.BottomVisible(mode,false,fullscreen,seeking,true),$"source bottom progress {mode}/{fullscreen}/{seeking}");
        }
        return failures;
    }
}
