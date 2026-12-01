using System.Globalization;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace PiliPiliNEXT.Core;

public sealed partial class BiliClient
{
    // http/video.dart::rcmdVideoListApp and models/home/rcmd/result.dart.
    public async Task<List<VideoCard>> AppRecommendationsAsync(int page,CancellationToken ct)
    {
        var index=Math.Max(0,page-1);
        var query=new Dictionary<string,string>{["build"]="8430300",["c_locale"]="zh_CN",["channel"]="master",["column"]="2",["device"]="phone",["device_name"]="android",["device_type"]="0",["disable_rcmd"]="0",["flush"]="8",["fnval"]="976",["fnver"]="0",["force_host"]="2",["fourk"]="1",["guidance"]="1",["https_url_req"]="1",["idx"]=index.ToString(),["mobi_app"]="android_i",["network"]="wifi",["platform"]="android",["player_net"]="1",["pull"]=index==0?"true":"false",["qn"]="32",["recsys_mode"]="0",["s_locale"]="zh_CN",["splash_id"]="",["statistics"]="{\"appId\":1,\"platform\":3,\"version\":\"8.43.0\",\"abtest\":\"\"}",["voice_balance"]="0"};
        var headers=new Dictionary<string,string>{["buvid"]=_backup.AccountFor(2).Str("buvid"),["fp_local"]=new string('1',64),["fp_remote"]=new string('1',64),["session_id"]="11111111",["env"]="prod",["app-key"]="android_hd",["User-Agent"]="Mozilla/5.0 BiliDroid/2.0.1 (bbcallen@gmail.com) os/android model/android_hd mobi_app/android_hd build/2001100 channel/master innerVer/2001100 osVer/15 network/2",["x-bili-trace-id"]="11111111111111111111111111111111:1111111111111111:0:0",["x-bili-aurora-eid"]="",["x-bili-aurora-zone"]="",["bili-http-engine"]="cronet"};
        var data=await GetAsync("https://app.bilibili.com/x/v2/feed/index",query,role:2,ct:ct,headers:headers);
        return DecodeAppRecommendations(data,_backup,ReplyBlockedMids);
    }
    public static List<VideoCard> DecodeAppRecommendations(JsonNode data,BackupDocument backup,IReadOnlySet<long>? blocked=null)
    {
        var filter=new RecommendationFilter(backup);var pattern=backup.Text("banWordForZone");
        Regex? zones=pattern.Length>0?new Regex(pattern,RegexOptions.IgnoreCase,TimeSpan.FromMilliseconds(100)):null;
        var cards=new List<VideoCard>();
        foreach(var item in data["items"].Items())
        {
            // Native video detail currently handles UGC; unsupported card destinations are skipped.
            if(item.Str("card_goto")!="av"||item["ad_info"] is not null||item.Long("can_play")!=1)continue;
            var args=item["args"];var player=item["player_args"];var aid=player.Long("aid",item.Long("param"));var bvid=item.Str("bvid");var mid=args.Long("up_id");
            if(aid<=0&&bvid.Length==0||blocked?.Contains(mid)==true||zones?.IsMatch(args.Str("tname"))==true)continue;
            var reason=item["rcmd_reason"] is JsonValue?item.Str("rcmd_reason"):"";var followed=reason is "已关注" or "新关注";
            var duration=player.Long("duration");var view=ParseAppCount(item.Str("cover_left_text_1"));var danmaku=ParseAppCount(item.Str("cover_left_text_2"));
            var like=reason.Contains('赞')?ParseAppCount(reason):-1;
            var normalized=new JsonObject{["title"]=item.Str("title"),["duration"]=duration,["is_followed"]=followed,["stat"]=new JsonObject{["view"]=view,["like"]=like}};
            if(filter.Remove(normalized))continue;
            cards.Add(new(bvid,aid,Json.Clean(item.Str("title")),Json.ImageUrl(item.Str("cover")),args.Str("up_name"),mid,duration>0?$"{duration/60}:{duration%60:00}":item.Str("cover_right_text"),view>=0?Json.Count(view):"",player.Long("cid"),DanmakuCount:danmaku>=0?Json.Count(danmaku):"",Reason:followed||reason=="竖屏"?"":reason));
        }
        return cards;
    }
    public static long ParseAppCount(string value)
    {
        var match=Regex.Match(value,@"([0-9]+(?:\.[0-9]+)?)\s*([万亿]?)");
        if(!match.Success||!double.TryParse(match.Groups[1].Value,NumberStyles.Float,CultureInfo.InvariantCulture,out var number))return -1;
        var factor=match.Groups[2].Value switch{"万"=>10000d,"亿"=>100000000d,_=>1d};
        return number*factor<long.MaxValue?(long)(number*factor):-1;
    }
}
