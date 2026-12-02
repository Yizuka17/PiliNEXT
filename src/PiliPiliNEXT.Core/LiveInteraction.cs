using System.Globalization;
using System.Text.Json.Nodes;
namespace PiliPiliNEXT.Core;
public sealed record LiveReportInfo(long Timestamp,string Signature,int DmType,string Token);
public static class LiveReports
{
    public static readonly IReadOnlyDictionary<int,string> Reasons=new Dictionary<int,string>{{1,"违法违规"},{2,"低俗色情"},{3,"垃圾广告"},{4,"辱骂引战"},{5,"政治敏感"},{6,"青少年不良信息"},{0,"其他"}};
    public static bool CanReport(LiveEvent item)=>item.Mid>0&&item.Report is {} r&&r.Timestamp>0&&(item.Paid is null?item.Id.Length>0&&r.Signature.Length>0:item.Paid.Id>0&&r.Token.Length>0);
    public static Dictionary<string,string> Fields(long room,LiveEvent item,int reason,string label)
    {
        if(!CanReport(item)||item.Report is not {} r)throw new ArgumentException("举报信息不完整。");
        var fields=new Dictionary<string,string>{{"roomid",room.ToString()},{"msg",item.Text},{"reason",label},{"ts",r.Timestamp.ToString()},{"visit_id",""}};
        if(item.Paid is {} paid){fields["id"]=paid.Id.ToString();fields["uid"]=item.Mid.ToString();fields["sign"]="";fields["reason_id"]=label;fields["token"]=r.Token;fields["id_str"]=paid.Id.ToString();}
        else{fields["id"]="0";fields["tuid"]=item.Mid.ToString();fields["sign"]=r.Signature;fields["reason_id"]=reason.ToString();fields["token"]="";fields["dm_type"]=r.DmType.ToString();fields["id_str"]=item.Id;}
        return fields;
    }
}
public sealed record LiveSendTarget(long Mid,string Name,string Id);
public sealed record LiveEmoteChoice(string Text,string Unique,string Url,double Width,double Height,bool Inline);
public sealed record LiveEmotePack(string Cover,LiveEmoteChoice[] Items);
public sealed record LiveRankEntry(long Mid,string Name,string Face,long Score);
public static class LiveInteraction
{
    public static TimeSpan ReconnectDelay(int attempt)=>TimeSpan.FromSeconds(Math.Min(30,Math.Pow(2,Math.Clamp(attempt-1,0,5))));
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
    public async Task LiveEntryAsync(long room,CancellationToken ct)
    {
        if(room<=0||Incognito||_backup.Mid(1)=="0"||_backup.Bool("historyPause"))return;
        ct.ThrowIfCancellationRequested();
        var path=LiveBase+"/xlive/web-room/v1/index/roomEntryAction?csrf="+Uri.EscapeDataString(_backup.Csrf(1));
        await PostAsync(path,new(){["room_id"]=room.ToString(),["platform"]="pc"},role:1,ct:ct);
    }
    public async Task LiveReportAsync(long room,LiveEvent item,int reason,CancellationToken ct)
    {
        if(Incognito||!HasMainAccount||room<=0||item.Mid<=0||item.Report is not {} report||!LiveReports.Reasons.TryGetValue(reason,out var label))throw new InvalidOperationException("举报信息不完整或未登录。");
        ct.ThrowIfCancellationRequested();
        var form=LiveReports.Fields(room,item,reason,label);
        await PostAsync(LiveBase+(item.Paid is null?"/xlive/web-ucenter/v1/dMReport/Report":"/av/v1/SuperChat/report"),form,ct:ct);
    }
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
