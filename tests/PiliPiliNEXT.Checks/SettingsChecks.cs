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
        settings.Settings["defaultVideoQa"]=120;settings.Settings["danmakuFontScale"]=1.25;settings.Settings["invalidNumeric"]="120";
        Check(settings.Number("defaultVideoQa",80)==120&&settings.Number("danmakuFontScale")==1.25&&settings.Number("invalidNumeric",80)==80,"new integer and decimal settings are read immediately without JSON roundtrip; string types are not coerced");
        var app=JsonNode.Parse("""{"items":[{"card_goto":"av","can_play":1,"param":"123","title":"test","cover_left_text_1":"1.2万","cover_left_text_2":"50","player_args":{"duration":60,"cid":456},"args":{"up_name":"fixture","up_id":7,"tname":"科技"},"rcmd_reason":"1000赞"},{"card_goto":"ad_av","can_play":1,"param":"456"}]}""")!;
        Check(BiliClient.DecodeAppRecommendations(app,new()).Single() is {Aid:123,Cid:456,Duration:"1:00",Stats:"1.2万"},"App recommendation card decoding and ad exclusion");
        settings.Set("banWordForZone","科技");Check(BiliClient.DecodeAppRecommendations(app,settings).Count==0,"App recommendation zone regex");
        var dav=WebDavConfig.Create("https://example.com/dav/","fixture","not-real","/我的备份/");
        Check(dav.File.AbsoluteUri=="https://example.com/dav/%E6%88%91%E7%9A%84%E5%A4%87%E4%BB%BD/Pilipili/piliplus_settings_desktop.json","WebDAV source desktop filename and escaped directory");
        try{WebDavConfig.Create("http://example.com/","","","/");Check(false,"reject unencrypted remote WebDAV");}catch(FormatException){Check(true,"reject unencrypted remote WebDAV");}
        var related=JsonNode.Parse("""{"Related":[null,42,{"aid":1,"title":"ordinary","duration":60,"stat":{"view":1000,"like":100}},{"aid":1,"title":"duplicate","duration":60},{"aid":2,"title":"blocked"},{"aid":3,"title":"hidden author","owner":{"mid":99}},{"title":"no id"}]}""")!;
        var normalized=BiliClient.NormalizeRelated(related,settings,new HashSet<long>{99});
        Check(BiliClient.DecodeRelatedCards(normalized).Single().Aid==1,"related list tolerates null and non-object rows, deduplicates, applies filters and blacklist");
        Check(BiliClient.NormalizeRelated(null,settings).Count==0,"missing related payload is an empty list");
        Check(BiliClient.DecodeRelatedCards(JsonNode.Parse("""[{"aid":5,"title":"bad date","pubdate":9999999999999999},{"aid":6,"title":"next"}]""")).Single().Aid==6,"one malformed related row does not hide remaining cards");
        var trackData=JsonNode.Parse("""{"subtitle":{"subtitles":[{"lan":"ai-zh","lan_doc":"自动","subtitle_url":"//aisubtitle.hdslb.com/test","type":1},{"lan":"en","lan_doc":"英文","subtitle_url":"//aisubtitle.hdslb.com/test2","type":0}]}}""")!;
        var tracks=SubtitlePreferences.DecodeTracks(trackData);
        Check(tracks.Length==2&&SubtitlePreferences.Select(tracks,0,false) is null&&SubtitlePreferences.Select(tracks,2,false) is null&&SubtitlePreferences.Select(tracks,3,true)?.IsAi==true,"source subtitle preference modes");
        var cues=SubtitlePreferences.DecodeCues(JsonNode.Parse("""{"body":[{"from":1,"to":2.5,"content":"hello"},{"from":3,"to":4,"content":"world"},{"from":5,"to":4,"content":"invalid"}]}""")!);
        Check(cues.Length==2&&SubtitlePreferences.TextAt(cues,2)=="hello"&&SubtitlePreferences.TextAt(cues,2.5)==""&&SubtitlePreferences.TextAt(cues,3)=="world","subtitle cues and seek boundaries");
        Check(SubtitlePreferences.AllowedSubtitleUri(new Uri("https://aisubtitle.hdslb.com/test"))&&!SubtitlePreferences.AllowedSubtitleUri(new Uri("https://hdslb.com.example.com/test")),"subtitle CDN validation");
        var query=BiliClient.BuildUwpRecommendationQuery("123","fixture",1000);
        Check(query["idx"]=="123"&&query["pull"]=="false"&&query["flush"]=="0"&&query["build"]=="75900200"&&query["sign"].Length==32,"BiliUWP-Lite signed recommendation request");
        var history=new PlaybackHistoryEntry(1,"BVfixture",2,0,0,0,0).Form(17);
        Check(history["bvid"]=="BVfixture"&&history["cid"]=="2"&&history["played_time"]=="17"&&history["type"]=="3","source UGC playback history form");
        var inbox=InboxDecoder.Decode("reply",JsonNode.Parse("""{"items":[{"id":7,"user":{"mid":3,"nickname":"fixture"},"item":{"source_content":"reply","target_reply_content":"original"},"reply_time":1000}],"cursor":{"id":7,"time":1000,"is_end":false}}""")!);
        Check(inbox.Items.Single() is {Mid:3,Name:"fixture",Content:"reply"}&&inbox.Cursor==7&&inbox.HasMore,"notification reply and cursor decoding");
        return failures;
    }
}
