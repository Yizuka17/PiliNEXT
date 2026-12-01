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
        var shot=VideoShot.Decode(JsonNode.Parse("""{"img_x_len":3,"img_y_len":2,"img_x_size":160,"img_y_size":90,"image":["//i0.hdslb.com/a.jpg","https://i0.hdslb.com/b.jpg"],"index":[0,5,10,15,20,25,30,35,40]}""")!);
        Check(shot?.At(0) is {Column:0,Row:0}&&shot.At(20) is {Column:0,Row:1}&&shot.At(35) is {Column:0,Row:0,Url:"https://i0.hdslb.com/b.jpg"},"source preview timestamp offset, rectangular tile and page mapping");
        Check(VideoShot.Decode(JsonNode.Parse("""{"img_x_len":1000,"img_y_len":2,"img_x_size":160,"img_y_size":90,"image":["//i0.hdslb.com/a"],"index":[0]}""")!) is null,"oversized preview rejected");
        Check(VideoShot.Decode(JsonNode.Parse("""{"img_x_len":3,"img_y_len":2,"img_x_size":160,"img_y_size":90,"image":["//i0.hdslb.com/a"],"index":[10,0]}""")!) is null,"unsorted preview rejected");
        Check(VideoTimeline.HoverSeconds(-5,100,100)==0&&VideoTimeline.HoverSeconds(50,100,100)==50&&VideoTimeline.HoverSeconds(110,100,100)==100&&VideoTimeline.HoverSeconds(1,1,100)==0,"source hover geometry and clamping");
        Check(VideoTimeline.ScreenshotName(123,65.9)=="screenshot_123_01-05.900"&&VideoTimeline.ScreenshotName(123,3661)=="screenshot_123_01-01-01.000"&&VideoTimeline.ScreenshotName(123,0)=="screenshot_123_00-00","source screenshot filename");
        Check(VideoTimeline.ScreenshotSize(1920,1080)==(1920,1080)&&VideoTimeline.ScreenshotSize(0,1080) is null&&VideoTimeline.ScreenshotSize(16384,8640) is null,"bounded native screenshot dimensions");
        Check(VideoTimeline.ScreenshotButtonVisible(true,true,true,false)&&!VideoTimeline.ScreenshotButtonVisible(false,true,true,false)&&!VideoTimeline.ScreenshotButtonVisible(true,false,true,false)&&!VideoTimeline.ScreenshotButtonVisible(true,true,false,false)&&!VideoTimeline.ScreenshotButtonVisible(true,true,true,true),"source screenshot fullscreen and control visibility");
        return failures;
    }
}
