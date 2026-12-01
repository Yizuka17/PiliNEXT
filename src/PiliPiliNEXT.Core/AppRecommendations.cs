using System.Globalization;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace PiliPiliNEXT.Core;

public sealed partial class BiliClient
{
    // BiliUWP-Lite dev: RecommendAPI.Recommend / RecommendPageViewModel.GetRecommend.
    private readonly SemaphoreSlim _recommendGate=new(1,1);
    private string _recommendIdx="0",_recommendAccount="";
    private int _recommendPage;
    public static Dictionary<string,string> BuildUwpRecommendationQuery(string idx,string access,long timestamp)
    {
        // Public client parameters from upstream ApiHelper.AndroidKey and DEFAULT_REQUEST_BUILD.
        var values=new Dictionary<string,string>{["appkey"]="1d8b6e7d45233436",["build"]="75900200",["mobi_app"]="android",["platform"]="android",["ts"]=timestamp.ToString(CultureInfo.InvariantCulture),["flush"]="0",["idx"]=idx,["login_event"]="2",["network"]="wifi",["open_event"]="",["pull"]=idx=="0"?"true":"false",["qn"]="32",["style"]="2"};
        if(access.Length>0)values["access_key"]=access;
        values["sign"]=Convert.ToHexStringLower(System.Security.Cryptography.MD5.HashData(System.Text.Encoding.UTF8.GetBytes(Query(values.OrderBy(x=>x.Key,StringComparer.Ordinal))+"560c52ccd288fed045859ed18bffd973")));
        return values;
    }
    public async Task<List<VideoCard>> AppRecommendationsAsync(int page,CancellationToken ct)
    {
        await _recommendGate.WaitAsync(ct);
        try
        {
            var account=_backup.Mid(2);var access=_backup.AccountFor(2).Str("accessKey");
            if(page<=1||account!=_recommendAccount||page<=_recommendPage){_recommendIdx="0";_recommendAccount=account;_recommendPage=0;}
            var idx=_recommendIdx;var result=new List<VideoCard>();var seen=new HashSet<long>();
            for(var i=0;i<3;i++)
            {
                var data=await GetAsync("https://app.bilibili.com/x/v2/feed/index",BuildUwpRecommendationQuery(idx,access,DateTimeOffset.UtcNow.ToUnixTimeSeconds()),role:2,ct:ct,headers:new(){["x-bili-aurora-zone"]="sh001",["x-bili-aurora-eid"]="UlMFQVcABlAH"});
                ct.ThrowIfCancellationRequested();
                foreach(var card in DecodeAppRecommendations(data,_backup,ReplyBlockedMids))if(card.Aid<=0||seen.Add(card.Aid))result.Add(card);
                var next=data["items"].Items().LastOrDefault().Str("idx");
                if(next.Length==0||next==idx)break;
                idx=next;
            }
            _recommendIdx=idx;_recommendPage=page;return result;
        }
        finally{_recommendGate.Release();}
    }
    public static List<VideoCard> DecodeAppRecommendations(JsonNode data,BackupDocument backup,IReadOnlySet<long>? blocked=null)
    {
        var filter=new RecommendationFilter(backup);var pattern=backup.Text("banWordForZone");
        Regex? zones=pattern.Length>0?new Regex(pattern,RegexOptions.IgnoreCase,TimeSpan.FromMilliseconds(100)):null;
        var cards=new List<VideoCard>();
        foreach(var item in data["items"].Items())
        {
            // Native video detail currently handles UGC; unsupported card destinations are skipped.
            if(item.Str("card_goto")!="av"||item["ad_info"] is not null||item["args"] is not JsonObject)continue;
            var args=item["args"];var player=item["player_args"];var aid=player.Long("aid",item.Long("param"));var bvid=item.Str("bvid");var mid=args.Long("up_id");
            if(aid<=0&&bvid.Length==0||blocked?.Contains(mid)==true||zones?.IsMatch(args.Str("tname"))==true)continue;
            var reason=(item["left_bottom_rcmd_reason_style"]??item["rcmd_reason_style"]).Str("text",item["rcmd_reason"] is JsonValue?item.Str("rcmd_reason"):"");var followed=reason is "已关注" or "新关注";
            var duration=player.Long("duration");if(duration<=0){var time=item.Str("cover_right_text").Split(':');if(time.Length is 2 or 3&&time.All(x=>int.TryParse(x,out _)))foreach(var part in time)duration=duration*60+int.Parse(part,CultureInfo.InvariantCulture);}var view=ParseAppCount(item.Str("cover_left_text_1"));var danmaku=ParseAppCount(item.Str("cover_left_text_2"));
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
