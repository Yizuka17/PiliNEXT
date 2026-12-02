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
        var backup=new BackupDocument();backup.Set("blockLimit",2d);backup.Settings["blockSettings"]=new JsonArray(0,1,4,2);
        var segments=SponsorBlock.Decode(JsonNode.Parse("""[{"category":"sponsor","segment":[10.125,20],"UUID":"a"},{"category":"selfpromo","segment":[30,31],"UUID":"b"},{"category":"exclusive_access","segment":[0,0],"UUID":"c"},{"category":"interaction","segment":[40,45],"UUID":"d"},{"category":"intro","segment":[50,60],"UUID":"e"},{"category":"unknown","segment":[0,1]},{"category":"sponsor","segment":[20,10]}]"""),backup);
        Check(segments.Length==4&&segments[0].Start==10.125&&segments[0].Mode==SponsorSkip.Always&&segments[1].Mode==SponsorSkip.ShowOnly&&segments[2].Mode==SponsorSkip.Manual&&segments[3].Mode==SponsorSkip.Once,"source sponsor categories, skip modes, minimum length and invalid filtering");
        var playback=new SponsorPlayback(segments);Check(playback.Poll(10)?.Uuid=="a"&&playback.Poll(10.5) is null&&playback.Poll(21) is null&&playback.Poll(10)?.Uuid=="a","source always skip and same-second suppression");
        Check(playback.Poll(40)?.Uuid=="d"&&playback.Poll(50)?.Uuid=="e"&&playback.Poll(61) is null&&playback.Poll(50) is null,"source manual prompt and once-only skip");
        Check(new SponsorPlayback(segments).Poll(15)?.Uuid=="a","source initial position inside sponsor");
        Check(SponsorBlock.Decode(JsonNode.Parse("""[{"clipType":"CLIP_TYPE_OP","start":0,"end":90},{"clip_type":"CLIP_TYPE_ED","start":1200,"end":1290}]"""),backup,true).Length==2,"PGC clip decoding");
        Check(SponsorBlock.QueryUri("https://example.com/","BVfixture",42).AbsoluteUri=="https://example.com/api/skipSegments?videoID=BVfixture&cid=42","source sponsor endpoint");
        var sponsorDraft=SponsorBlock.PostPayload("BVfixture",42,120,"01234567890123456789012345678901",[new SponsorDraft(0,10,20,"skip")]);
        Check(sponsorDraft.Str("videoID")=="BVfixture"&&sponsorDraft.Str("cid")=="42"&&sponsorDraft["segments"]?.AsArray()[0].Str("category")=="sponsor","source sponsor submission payload");
        Check(SponsorBlock.ValidDraft(new(4,5,5,"poi"),120)&&!SponsorBlock.ValidDraft(new(4,5,6,"skip"),120)&&!SponsorBlock.ValidDraft(new(0,20,10,"skip"),120),"source sponsor category action constraints");
        Check(SponsorBlock.ValidUserId("01234567890123456789012345678901")&&!SponsorBlock.ValidUserId("not-an-id"),"source sponsor independent user ID validation");
        var peer=System.Net.IPAddress.Parse("192.168.1.23");
        var location=DlnaProtocol.Location("HTTP/1.1 200 OK\r\nLOCATION: http://192.168.1.23:8080/description.xml\r\n\r\n",peer);
        Check(location is not null&&DlnaProtocol.Location("HTTP/1.1 200 OK\r\nLOCATION: http://192.168.1.24/description.xml\r\n",peer) is null&&DlnaProtocol.Location("HTTP/1.1 200 OK\r\nLOCATION: http://127.0.0.1/\r\n",peer) is null,"DLNA SSDP location peer validation");
        var renderer=DlnaProtocol.ParseDevice("""<root xmlns="urn:schemas-upnp-org:device-1-0"><device><deviceType>urn:schemas-upnp-org:device:MediaRenderer:1</deviceType><friendlyName>Fixture TV</friendlyName><UDN>uuid:fixture</UDN><serviceList><service><serviceType>urn:schemas-upnp-org:service:AVTransport:1</serviceType><controlURL>/av/control</controlURL></service></serviceList></device></root>""",location!,peer);
        Check(renderer is {Name:"Fixture TV",Key:"uuid:fixture"}&&renderer.Control.AbsoluteUri=="http://192.168.1.23:8080/av/control","DLNA renderer description and relative AVTransport control URL");
        var media=DlnaProtocol.DecodeMedia(JsonNode.Parse("""{"durl":[{"url":"https://example.com/video.mp4?a=1&b=2"}]}""")!,"A & B");
        var envelope=DlnaProtocol.Envelope(renderer!.Service,"SetAVTransportURI",("CurrentURI",media.Url),("CurrentURIMetaData",DlnaProtocol.Metadata(media)));
        var soap=System.Xml.Linq.XDocument.Parse(envelope);
        Check(soap.Descendants().First(x=>x.Name.LocalName=="CurrentURI").Value==media.Url&&System.Xml.Linq.XDocument.Parse(soap.Descendants().First(x=>x.Name.LocalName=="CurrentURIMetaData").Value).Descendants().Any(x=>x.Name.LocalName=="title"&&x.Value=="A & B"),"DLNA SOAP and nested metadata escaping");
        Check(!DlnaProtocol.MediaUrl("file:///private/movie.mp4")&&!DlnaProtocol.IsLocal(System.Net.IPAddress.Loopback),"DLNA local endpoint and media validation");
        return failures;
    }
}
