using System.IO.Compression;
using System.Text;
using System.Text.Json.Nodes;
using PiliPiliNEXT.Core;
internal static class LiveChecks
{
    public static int Run()
    {
        var failures=0;void Check(bool value,string label){Console.WriteLine((value?"PASS ":"FAIL ")+label);if(!value)failures++;}
        var auth=LiveWire.Auth(12,34,"fixture");Check(auth[3]==auth.Length&&auth[5]==16&&auth[11]==7&&Encoding.UTF8.GetString(auth[16..]).Contains("\"protover\":3"),"source live authentication header and protocol");
        var heart=LiveWire.Encode(2,[],7);Check(heart.Length==16&&heart[11]==2&&heart[15]==7,"source heartbeat sequence");
        var a=LiveWire.Encode(5,Encoding.UTF8.GetBytes("""{"cmd":"DANMU_MSG:4:0","info":[[0,1,25,16777215],"hello",[42,"fixture"]]}"""),version:0);
        var b=LiveWire.Encode(5,Encoding.UTF8.GetBytes("""{"cmd":"WATCHED_CHANGE","data":{"text_large":"100人看过"}}"""),version:0);
        var payload=a.Concat(b).ToArray();
        foreach(var version in new[]{2,3})
        {
            using var compressed=new MemoryStream();
            using(Stream encoder=version==2?new ZLibStream(compressed,CompressionMode.Compress,true):new BrotliStream(compressed,CompressionMode.Compress,true))encoder.Write(payload);
            var decoded=LiveWire.Decode(LiveWire.Encode(5,compressed.ToArray(),version:version));
            Check(decoded.Length==2&&LiveRoomPolicy.DecodeEvent(decoded[0].Data!) is {Kind:"chat",Mid:42,Name:"fixture",Text:"hello"}&&LiveRoomPolicy.DecodeEvent(decoded[1].Data!)?.Text=="100人看过","source compressed live messages "+version);
        }
        try{LiveWire.Decode(a[..10]);Check(false,"reject truncated live header");}catch(FormatException){Check(true,"reject truncated live header");}
        var room=LiveRoomPolicy.DecodeStreams(JsonNode.Parse("""{"room_id":12,"uid":34,"live_status":1,"playurl_info":{"playurl":{"stream":[{"protocol_name":"http_hls","format":[{"format_name":"fmp4","codec":[{"codec_name":"avc","current_qn":400,"accept_qn":[400,80],"base_url":"/a.m3u8","url_info":[{"host":"https://fixture.invalid","extra":"?x=1"},{"host":"https://fixture2.invalid","extra":"?x=2"}]}]}]}]}}}""")!);
        Check(room.RoomId==12&&LiveRoomPolicy.Choose(room,["http_hls","fmp4","avc"],1) is {Index:1,Quality:400}&&room.Lines[0].Qualities.SequenceEqual(new[]{400,80}),"source live stream hierarchy and CDN selection");
        Check(LiveRoomPolicy.Servers(JsonNode.Parse("""{"host_list":[{"host":"broadcastlv.chat.bilibili.com","wss_port":443},{"host":"evil.invalid","wss_port":443}]}""")!).Length==1,"live authentication token only sent to allowed websocket servers");
        var history=LiveRoomPolicy.DecodePrefetch(JsonNode.Parse("""{"room":[{"user":{"uid":42,"base":{"name":"fixture"}},"text":"previous"}]}""")!);
        Check(history.Length==1&&history[0] is {Kind:"history",Mid:42,Name:"fixture",Text:"previous"},"source live prefetch decode without replay as scrolling overlay");
        var rich=LiveRoomPolicy.DecodeEvent(JsonNode.Parse("""{"cmd":"DANMU_MSG","info":[[0,1,25,16777215,0,0,0,0,0,0,0,0,0,null,0,{"user":{"uid":42,"base":{"name":"tester"},"medal":{"name":"牌子","level":12,"is_light":1,"v2_medal_color_start":"#123456"}},"extra":{"id_str":"abc","reply_mid":8,"reply_uname":"other","emots":{"[笑]":{"url":"https://i0.hdslb.com/a.png","width":24,"height":24}}}}],"hi[笑]",[42,"tester"]]}""")!);
        Check(rich is {Id:"abc",Medal:{Name:"牌子",Level:12,Background:0xFF123456},Reply:{Mid:8,Name:"other"}}&&LiveRich.Parts(rich).Length==2&&LiveRich.Parts(rich)[1].Emote is not null,"source rich live medal reply and inline emote");
        Check(LiveRich.Medal(JsonNode.Parse("""{"name":"off","is_light":0}""")) is null&&LiveRich.Image("https://evil.invalid/x.png")=="" ,"unlit medal and untrusted image excluded");
        var paid=LiveRoomPolicy.DecodeEvent(JsonNode.Parse("""{"cmd":"SUPER_CHAT_MESSAGE","data":{"id":"7","uid":42,"price":30,"start_time":100,"end_time":160,"message":"paid","user_info":{"uname":"tester"},"background_color":"#123456"}}""")!);
        Check(paid is {Id:"sc:7",Paid:{Price:30,End:160,Background:0xFF123456}}&&LiveRich.ShowPaid(paid,0,159)&&!LiveRich.ShowPaid(paid,0,160)&&LiveRich.ShowPaid(paid,1,160)&&!LiveRich.ShowPaid(paid,2,100),"source paid message fields and expiry modes");
        var shield=LiveShield.Decode(JsonNode.Parse("""{"shield_info":{"keyword_list":["blocked"],"shield_user_list":[{"uid":42}]}}"""));
        Check(shield.Blocks(new("chat","fine",Mid:42))&&shield.Blocks(new("chat","blocked text",Mid:10))&&!shield.Blocks(new("chat","fine",Mid:10)),"source live shield keywords and user IDs");
        var target=LiveInteraction.Target(new("chat","hello","fixture",42,Id:"abc"));var send=LiveInteraction.SendFields(1,"reply",123,"fixture",target);
        Check(target is {Mid:42,Id:"abc"}&&send["msg"]=="reply"&&send["reply_mid"]=="42"&&send["replay_dmid"]=="abc"&&!send.ContainsKey("dm_type"),"source reply sends metadata without textual mention");
        var standalone=LiveInteraction.SendFields(1,"room_1_2",123,"fixture",standalone:true);Check(standalone["dm_type"]=="1"&&standalone["emoticonOptions"]=="[object Object]"&&!standalone.ContainsKey("reply_mid"),"source standalone emote multipart fields");
        var packs=LiveInteraction.EmotePacks(JsonNode.Parse("""{"data":[{"pkg_type":3,"emoticons":[{"emoji":"[笑]","url":"https://i0.hdslb.com/a.png","width":24}]},{"pkg_type":1,"emoticons":[{"emoji":"表情","emoticon_unique":"room_1_2","url":"https://i0.hdslb.com/b.png"}]}]}""")!);
        Check(packs.Length==2&&packs[0].Items[0].Inline&&packs[0].Items[0].Text=="[笑]"&&!packs[1].Items[0].Inline&&packs[1].Items[0].Unique=="room_1_2","source emote package actions");
        Check(LiveInteraction.RankTypes.Select(x=>x.Switch).SequenceEqual(new[]{"contribution_rank","today_rank","current_week_rank","current_month_rank"})&&LiveInteraction.Rank(JsonNode.Parse("""{"item":[{"uid":42,"name":"fixture","score":100}]}""")!) is [{Mid:42,Score:100}],"source rank query modes and response");
        var reportItem=new LiveEvent("chat","fixture","tester",42,Id:"dm1",Report:new(123,"fixture-sign",1,""));
        var reportFields=LiveReports.Fields(1,reportItem,3,LiveReports.Reasons[3]);Check(reportFields["tuid"]=="42"&&reportFields["id_str"]=="dm1"&&reportFields["reason_id"]=="3"&&reportFields["sign"]=="fixture-sign"&&!System.Text.Json.JsonSerializer.Serialize(reportItem).Contains("fixture-sign"),"source report form and secret excluded from clipboard serialization");
        Check(LiveInteraction.ReconnectDelay(1)==TimeSpan.FromSeconds(1)&&LiveInteraction.ReconnectDelay(6)==TimeSpan.FromSeconds(30),"bounded live reconnect backoff");
        var trending=SourceSearch.Trending(JsonNode.Parse("""{"top_list":[{"keyword":"p","show_name":"置顶"}],"list":[{"keyword":"a","show_live_icon":true},{"keyword":"b","recommend_reason":"热点·事件"}]}""")!);
        Check(trending.Length==3&&trending[0] is {Pinned:true,Name:"置顶"}&&trending[1] is {Pinned:false,Live:true}&&trending[2].Reason=="热点 事件","source trending pinned ordering and metadata");
        var memberPage=SourceSearch.Videos(JsonNode.Parse("""{"list":{"vlist":[{"bvid":"BVfixture","title":"测试"}]},"page":{"count":21}}""")!,1);
        Check(memberPage.Items.Length==1&&memberPage.Total==21&&memberPage.HasMore,"member search pagination total");
        var guards=MemberExtras.Guards(JsonNode.Parse("""{"guard_top_list":[{"uid":42,"username":"fixture","face":"https://i0.hdslb.com/a.png","guard_level":1}],"has_more":1}""")!);
        Check(guards is {HasMore:true,Items:[{Mid:42,Level:1}]}&&guards.Items[0].Pendant.EndsWith("a454275dea465ac15a03f121f0d7edaf96e30bcf.png"),"source guard list and pendant level");
        var collection=MemberExtras.Collection(JsonNode.Parse("""{"list":{"id":9,"name":"文集","articles_count":2},"author":{"mid":42,"name":"作者"},"articles":[{"id":1,"title":"旧专栏","stats":{"view":10}},{"id":2,"dyn_id_str":"123456789012345","title":"新专栏"}]}""")!,9);
        Check(collection is {Id:9,Mid:42,Articles:[{Id:1,Views:10},{DynamicId:"123456789012345"}]},"source article collection preserves read/opus targets");
        Check(ContentRoute.Parse("https://www.bilibili.com/read/mobile-readlist/rl9") is {Kind:ContentRouteKind.ArticleCollection,Id:"9"},"native collection URL dispatch");
        Check(MemberExtras.ValidProfileField("uname","fixture")&&!MemberExtras.ValidProfileField("uname",new string('a',17))&&MemberExtras.ValidProfileField("sign","")&&MemberExtras.ValidProfileField("sex","2")&&!MemberExtras.ValidProfileField("sex","3")&&MemberExtras.ValidProfileField("birthday","2000-02-29")&&!MemberExtras.ValidProfileField("birthday","2001-02-29"),"source profile length, enum and date constraints");
        Check(MemberExtras.AvatarType(new byte[]{137,80,78,71,13,10,26,10,0,0,0,0})=="image/png"&&MemberExtras.AvatarType("GIF89a........"u8)==""&&MemberExtras.AvatarType("RIFF....WEBP"u8)=="image/webp","source avatar format guard");
        Check(AppearancePort.Colors.Length==19&&AppearancePort.Seed(0)==0xFF5CB67B&&AppearancePort.Seed(0xFF123456)==0xFF123456&&AppearancePort.Seed(-1)==0xFF5CB67B,"source color preset and custom ARGB compatibility");
        Check(AppearancePort.Navigation(new JsonArray(2,1,2,9,-1)).SequenceEqual(new[]{2,1})&&AppearancePort.Navigation(new JsonArray()).SequenceEqual(new[]{0,1,2}),"source navigation index order and empty fallback");
        var privacy=AppearancePort.Privacy(JsonNode.Parse("""{"privacy":{"disable_following":0,"fav_video":1,"disable_show_fans":1}}""")!);
        Check(privacy.Length==15&&privacy.First(x=>x.Key=="disable_following") is {Enabled:true,Reverse:true}&&privacy.First(x=>x.Key=="disable_following").Encode(false)==1&&privacy.First(x=>x.Key=="fav_video").Encode(false)==0&&privacy.First(x=>x.Key=="comic").Value is null,"source space privacy reverse switches and unknown fields");
        var topics=RecommendedTopicPolicy.Decode(JsonNode.Parse("""{"topic_items":[{"id":3,"name":"fixture","view":123,"discuss":4},{"id":0,"name":"invalid"}]}""")!);
        Check(topics is [{Id:3,Name:"fixture",Views:123,Discussions:4}],"source recommended topic model and invalid IDs");
        var music=MusicPort.Detail(JsonNode.Parse("""{"music_title":"fixture","mv_bvid":"BVfixture","mv_cid":42,"origin_artist":"artist","wish_listen":true,"music_comment":{"oid":9},"hot_song_heat":{"song_heat":[{"date":2,"heat":20},{"date":1,"heat":10}]}}""")!,"3");
        Check(music is {Title:"fixture",Wished:true,CommentType:47,CommentId:9,MusicVideo:{Cid:42}}&&music.Heat[0].Date==1,"source BGM detail and chronological heat");
        Check(ContentRoute.Parse("https://music.bilibili.com/h5/music-detail?music_id=123") is {Kind:ContentRouteKind.MusicDetail,Id:"123"},"native music detail routing");
        var ranking=MusicPort.Power(JsonNode.Parse("""{"level_info":[{"privilege_type":1,"name":"全部","member_total":3}],"rank_info":[{"mid":42,"nickname":"fixture","day":30}]}""")!);
        Check(ranking.Levels is [{Id:1,Count:3}]&&ranking.Members is [{Mid:42,Day:30}],"source charging rank tiers and members");
        var audioSource=new StreamSource("https://example.com/v.m4s","https://example.com/a.m4s","fixture",80,"avc",[],true, """<MPD xmlns="urn:mpeg:dash:schema:mpd:2011"><Period><AdaptationSet contentType="video"><Representation><BaseURL>https://example.com/v.m4s</BaseURL></Representation></AdaptationSet><AdaptationSet contentType="audio"><Representation><BaseURL>https://example.com/a.m4s</BaseURL><SegmentBase indexRange="10-20"/></Representation></AdaptationSet></Period></MPD>""");
        var audioOnly=MusicPort.AudioOnly(audioSource);Check(audioOnly is {Video:"https://example.com/a.m4s",Audio:null}&&audioOnly.Manifest!.Contains("10-20")&&!audioOnly.Manifest.Contains("v.m4s")&&MusicPort.AudioOnly(audioSource with{Audio=null}) is null,"audio-only DASH retains segment index and removes video");
        Check(MusicPort.NextPart(2,3,3,false)==0&&MusicPort.NextPart(0,3,3,true)==2&&MusicPort.NextPart(1,3,2,false)==1&&MusicPort.NextPart(2,3,1,false)==-1,"audio repeat and part boundaries");
        var webArchive=WebArchivePort.Decode(JsonNode.Parse("""{"page":{"count":42},"list":{"vlist":[{"aid":3,"title":"fixture"}],"slist":[{"special_type":"charging","name":"充电专属","count":3}],"tlist":{"196":{"tid":196,"name":"课程","count":2}}}}""")!,false);
        Check(webArchive is {Total:42,Items:[{Aid:3}]}&&webArchive.Tags is [{Special:"charging"},{Tid:196}],"source web archive tag and page decode");
        var collections=WebArchivePort.Collections(JsonNode.Parse("""{"items_lists":{"page":{"total":2},"seasons_list":[{"meta":{"season_id":3,"name":"合集","total":9}}],"series_list":[{"meta":{"series_id":4,"name":"系列","total":6}}]}}""")!);
        Check(collections is {Total:2,Items:[{Id:3,Season:true},{Id:4,Season:false}]},"source season and series directory decoding");
        Check(WebArchivePort.Decode(JsonNode.Parse("""{"archives":[{"aid":4,"title":"fixture"}],"page":{"total":9}}""")!,true) is {Total:9,Items:[{Aid:4}]},"source collection archive page");
        var likedUsers=RemainingRoutes.Likes(JsonNode.Parse("""{"card":{"business":"评论","title":"fixture"},"page":{"is_end":false},"items":[{"user":{"mid":42,"nickname":"test"},"like_time":100}]}""")!);
        Check(likedUsers is {Business:"评论",HasMore:true,Users:[{Mid:42,Time:100}]},"source like detail cursor data");
        var bubble=RemainingRoutes.Bubble(JsonNode.Parse("""{"base_info":{"tribe_info":{"title":"fixture"}},"category":{"category_list":[{"id":"1","name":"全部"}]},"sort_info":{"show_sort":true,"cur_sort_type":2,"sort_items":[{"sort_type":2,"text":"最新"}]},"content":{"dyn_list":[{"dyn_id":"123","title":"帖子","meta":{"author":"test","reply_count":"2"}}]}}""")!);
        Check(bubble is {Title:"fixture",CurrentSort:2,Categories:[{Id:"1"}],Posts:[{Id:"123",Replies:"2"}]},"source bubble categories, sort and posts");
        var matchFixture=RemainingRoutes.Match(JsonNode.Parse("""{"contest":{"contest_status":3,"home_score":2,"away_score":1,"season":{"title":"fixture"},"home_team":{"title":"A"},"away_team":{"title":"B"}}}""")!,9);
        Check(matchFixture is {Id:9,Status:3,HomeScore:2,AwayScore:1,Home:{Name:"A"},Away:{Name:"B"}},"source match score and teams");
        Check(ContentRoute.Parse("https://www.bilibili.com/bubble/home/1") is {Kind:ContentRouteKind.Bubble,Id:"1"}&&ContentRoute.Parse("https://www.bilibili.com/match/data/detail/42") is {Kind:ContentRouteKind.Match,Id:"42"},"native match and bubble deep links");
        var voteNow=DateTimeOffset.FromUnixTimeSeconds(1700000000);
        var voteDraft=new VoteDraft("fixture","",0,1,voteNow.AddDays(1),[new("A"),new("B")]);var votePayload=RemainingRoutes.VotePayload(voteDraft,42,voteNow);
        Check(votePayload["vote_info"].Long("duration")==86400&&votePayload["vote_info"].Long("vote_publisher")==42&&votePayload["vote_info"]?["options"].Items().Count()==2,"source vote creation payload");
        var voteContent=DynamicPublishing.Contents(new DynamicDraft("我发起了一个投票 fixture ","",false,0,null,new Dictionary<string,long>(),new HashSet<string>(),99,"fixture"));
        Check(voteContent.Items().Any(x=>x.Long("type")==4&&x.Str("raw_text")=="fixture"&&x.Str("biz_id")=="99"),"source dynamic rich text vote type 4");
        var fontSettings=new BackupDocument();fontSettings.Set("appFont","Segoe UI");fontSettings.Set("appFontWeightV2",8);fontSettings.Set("defaultTextScale",1.6);var fontPreference=FontPreference.From(fontSettings);
        Check(fontPreference is {Family:"Segoe UI",Weight:8,Scale:1.6,NativeWeight:900},"source font preference keys and native weight");
        fontSettings.Set("appFont","C:/private/font.ttf");fontSettings.Set("appFontWeightV2",99);fontSettings.Set("defaultTextScale",.5);Check(FontPreference.From(fontSettings) is {Family:"",Weight:8,Scale:.85},"font backup invalid paths and range clamp");
        new FontPreference("",3,1).Save(fontSettings);Check(FontPreference.From(fontSettings)==new FontPreference("",3,1),"font reset and backup persistence");
        var imageVote=voteDraft with{Type=1,Options=[new("A","https://i0.hdslb.com/a.png"),new("B","https://i0.hdslb.com/b.png")]};
        Check(RemainingRoutes.VotePayload(imageVote,42,voteNow)["vote_info"]?["options"]?.AsArray()[0].Str("img_url")=="https://i0.hdslb.com/a.png","source image vote option URL");
        var duplicateVote=DynamicPublishing.Contents(new DynamicDraft(" fixture  fixture ","",false,0,null,new Dictionary<string,long>(),new HashSet<string>(),99,"fixture"));
        Check(duplicateVote.Items().Count(x=>x.Long("type")==4)==1,"single dynamic vote entity");
        return failures;
    }
}
