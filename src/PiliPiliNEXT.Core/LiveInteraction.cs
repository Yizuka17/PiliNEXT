using System.Globalization;
using System.Text.Json.Nodes;
namespace PiliPiliNEXT.Core;
public sealed record LiveSendTarget(long Mid,string Name,string Id);
public sealed record LiveEmoteChoice(string Text,string Unique,string Url,double Width,double Height,bool Inline);
public sealed record LiveEmotePack(string Cover,LiveEmoteChoice[] Items);
public sealed record LiveRankEntry(long Mid,string Name,string Face,long Score);
public static class LiveInteraction
{
    public static Dictionary<string,string> SendFields(long room,string text,long timestamp,string csrf,LiveSendTarget? target=null,bool standalone=false)
    {
        if(room<=0||string.IsNullOrWhiteSpace(text)||text.Length>4000||string.IsNullOrEmpty(csrf))throw new ArgumentException("弹幕参数无效。");
        var fields=new Dictionary<string,string>{{"bubble","0"},{"msg",text},{"color","16777215"},{"mode","1"},{"fontsize","25"},{"rnd",timestamp.ToString(CultureInfo.InvariantCulture)},{"roomid",room.ToString(CultureInfo.InvariantCulture)},{"csrf",csrf},{"csrf_token",csrf}};
        if(standalone){fields["dm_type"]="1";fields["emoticonOptions"]="[object Object]";}
        else
        {
            fields["room_type"]="0";fields["jumpfrom"]="0";fields["reply_mid"]=(target?.Mid??0).ToString(CultureInfo.InvariantCulture);fields["reply_attr"]="0";fields["replay_dmid"]=target?.Id??"";fields["statistics"]="{\"appId\":100,\"platform\":5}";fields["reply_type"]="0";fields["reply_uname"]="";
        }
        return fields;
    }
    private static double EmoteSize(double size)=>double.IsFinite(size)?Math.Clamp(size,8,256):40;
    public static LiveEmotePack[] EmotePacks(JsonNode data)=>data["data"].Items().OfType<JsonObject>().Take(24).Select(pack=>new LiveEmotePack(LiveRich.Image(pack.Str("current_cover")),pack["emoticons"].Items().OfType<JsonObject>().Take(256).Select(item=>new LiveEmoteChoice(item.Str("emoji"),item.Str("emoticon_unique"),LiveRich.Image(item.Str("url")),EmoteSize(item.Double("width",40)),EmoteSize(item.Double("height",40)),pack.Long("pkg_type")==3)).Where(x=>x.Url.Length>0&&(x.Inline?x.Text.Length>0:x.Unique.Length>0)).ToArray())).Where(x=>x.Items.Length>0).ToArray();
    public static readonly (string Key,string Label,string Switch)[] RankTypes=[("online_rank","在线榜","contribution_rank"),("daily_rank","日榜","today_rank"),("weekly_rank","周榜","current_week_rank"),("monthly_rank","月榜","current_month_rank")];
    public static LiveRankEntry[] Rank(JsonNode data)=>data["item"].Items().OfType<JsonObject>().Take(100).Select(x=>new LiveRankEntry(x.Long("uid"),x.Str("name"),LiveRich.Image(x.Str("face")),x.Long("score"))).ToArray();
    public static LiveSendTarget? Target(LiveEvent item)=>item.Mid>0&&item.Paid is null&&item.Id.Length>0?new(item.Mid,item.Name,item.Id):null;
}
public sealed partial class BiliClient
{
    public async Task<LiveEmotePack[]> LiveEmotesAsync(long room,CancellationToken ct)=>LiveInteraction.EmotePacks(await GetAsync(LiveBase+"/xlive/web-ucenter/v2/emoticon/GetEmoticons",new(){["platform"]="pc",["room_id"]=room.ToString()},ct:ct));
    public async Task<LiveRankEntry[]> LiveRankAsync(long room,long owner,int type,int page,CancellationToken ct)
    {
        var item=LiveInteraction.RankTypes[Math.Clamp(type,0,3)];
        return LiveInteraction.Rank(await GetAsync(LiveBase+"/xlive/general-interface/v1/rank/queryContributionRank",new(){["ruid"]=owner.ToString(),["room_id"]=room.ToString(),["page"]=Math.Max(1,page).ToString(),["page_size"]="100",["type"]=item.Key,["switch"]=item.Switch,["platform"]="web",["web_location"]="444.8"},wbi:true,ct:ct));
    }
    public async Task LiveShieldKeywordAsync(string keyword,bool add,CancellationToken ct)
    {
        if(Incognito||!HasMainAccount||string.IsNullOrWhiteSpace(keyword)||keyword.Length>256)throw new InvalidOperationException("请登录并输入屏蔽词。");
        ct.ThrowIfCancellationRequested();await PostAsync(LiveBase+"/xlive/web-ucenter/v1/banned/"+(add?"AddShieldKeyword":"DelShieldKeyword"),new(){["keyword"]=keyword},ct:ct);
    }
    public async Task LiveShieldUserAsync(long room,long uid,bool add,CancellationToken ct)
    {
        if(Incognito||!HasMainAccount||room<=0||uid<=0)throw new InvalidOperationException("请登录。");
        ct.ThrowIfCancellationRequested();await PostAsync(LiveBase+"/liveact/shield_user",new(){["uid"]=uid.ToString(),["roomid"]=room.ToString(),["type"]=add?"1":"2"},ct:ct);
    }
}
