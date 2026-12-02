using System.Globalization;
using System.Text.Json.Nodes;
namespace PiliPiliNEXT.Core;

public sealed record LiveLine(string Protocol,string Format,string Codec,int Quality,int[] Qualities,string Url,int Index)
{
    public string Label=>$"{Format.ToUpperInvariant()} · {Codec.ToUpperInvariant()} · 线路 {Index+1}";
}
public sealed record LiveRoomStreams(long RoomId,long Owner,int Status,LiveLine[] Lines);
public sealed record LiveRoomToken(string Token,long User,Uri[] Servers);
public sealed record LiveEvent(string Kind,string Text,string Name="",long Mid=0,uint Color=0xffffff,LiveMedal? Medal=null,LiveEmote? UniqueEmote=null,LiveEmote[]? Emotes=null,LiveReply? Reply=null,string Id="",LivePaidMessage? Paid=null,[property:System.Text.Json.Serialization.JsonIgnore] LiveReportInfo? Report=null)
{
    public string Display=>Name.Length==0?Text:Name+"： "+Text;
}
public static class LiveRoomPolicy
{
    public static LiveRoomStreams DecodeStreams(JsonNode data)
    {
        var result=new List<LiveLine>();
        var streams=data["playurl_info"]?["playurl"]?["stream"].Items()??[];
        foreach(var stream in streams.OfType<JsonObject>())
        foreach(var format in stream["format"].Items().OfType<JsonObject>())
        foreach(var codec in format["codec"].Items().OfType<JsonObject>())
        {
            var qualities=codec["accept_qn"].Items().Select(x=>int.TryParse(x.ToString(),out var q)?q:0).Where(x=>x>0).Distinct().ToArray();
            var index=0;
            foreach(var host in codec["url_info"].Items().OfType<JsonObject>())
            {
                var url=host.Str("host")+codec.Str("base_url")+host.Str("extra");
                if(Uri.TryCreate(url,UriKind.Absolute,out var uri)&&uri.Scheme=="https"&&uri.UserInfo.Length==0)
                    result.Add(new(stream.Str("protocol_name"),format.Str("format_name"),codec.Str("codec_name"),(int)codec.Long("current_qn"),qualities,url,index));
                index++;
            }
        }
        return new(data.Long("room_id"),data.Long("uid"),(int)data.Long("live_status"),result.ToArray());
    }
    // Native engine can open HLS, not source's HTTP-FLV variants.
    public static LiveLine[] NativeLines(LiveRoomStreams room)=>room.Lines.Where(x=>x.Protocol=="http_hls"&&x.Codec is "avc" or "hevc").ToArray();
    public static LiveLine? Choose(LiveRoomStreams room,IReadOnlyList<string> preference,int line=0)
    {
        var lines=NativeLines(room);
        var matched=preference.Count>=3?lines.Where(x=>x.Protocol==preference[0]&&x.Format==preference[1]&&x.Codec==preference[2]).ToArray():[];
        var candidates=matched.Length>0?matched:lines.Where(x=>x.Codec=="avc").ToArray();
        if(candidates.Length==0)candidates=lines;
        if(candidates.Length==0)return null;
        return candidates.FirstOrDefault(x=>x.Index==line)??candidates[0];
    }
    private static JsonNode? At(JsonNode? node,int i)=>node is JsonArray array&&i>=0&&i<array.Count?array[i]:null;
    public static LiveEvent? DecodeEvent(JsonNode node)
    {
        if(node is not JsonObject)return null;
        var cmd=node.Str("cmd").Split(':')[0];var data=node["data"];
        if(cmd=="DANMU_MSG")
        {
            var info=node["info"];var first=At(info,0);var user=(At(first,15) as JsonObject)?["user"];var legacy=At(info,2);
            var mid=user.Long("uid");if(mid<=0)long.TryParse(At(legacy,0)?.ToString(),out mid);
            var name=user is JsonObject obj?obj["base"].Str("name",At(legacy,1)?.ToString()??""):At(legacy,1)?.ToString()??"";
            var text=At(info,1)?.ToString()??"";uint.TryParse(At(first,3)?.ToString(),out var color);
            var extra=LiveRich.Extra((At(first,15) as JsonObject)?["extra"]);
            var check=At(info,9);return text.Length==0?null:LiveRich.Chat("chat",text,name,mid,(uint)Math.Clamp(extra.Long("color",color==0?0xffffff:color),0,0xffffff),user,extra,At(first,13)) with {Report=new(check.Long("ts"),check.Str("ct"),(int)extra.Long("dm_type"),"")};
        }
        return cmd switch
        {
            "WATCHED_CHANGE"=>new("watched",data.Str("text_large")),
            "ONLINE_RANK_COUNT"=>new("online",Json.Count(data.Long("count"))),
            "ROOM_CHANGE"=>new("title",data.Str("title")),
            "SUPER_CHAT_MESSAGE" when data is JsonObject sc=>LiveRich.Paid(sc),
            _=>null
        };
    }
    public static LiveEvent[] DecodePrefetch(JsonNode data)=>data["room"].Items().OfType<JsonObject>()
        .Select(x=>{var extra=new JsonObject{["emots"]=x["emots"]?.DeepClone(),["reply_mid"]=x["reply"].Long("reply_mid"),["reply_uname"]=x["reply"].Str("reply_uname")};return LiveRich.Chat("history",x.Str("text"),x["user"]?["base"].Str("name",x.Str("nickname"))??x.Str("nickname"),x["user"].Long("uid",x.Long("uid")),0xffffff,x["user"],extra,x["emoticon"],x.Str("id_str")) with {Report=new(x["check_info"].Long("ts"),x["check_info"].Str("ct"),(int)x.Long("dm_type"),"")};})
        .Where(x=>x.Text.Length>0).TakeLast(100).ToArray();
    public static Uri[] Servers(JsonNode data)
    {
        var result=new List<Uri>();
        foreach(var host in data["host_list"].Items().OfType<JsonObject>())
        {
            var name=host.Str("host");var port=host.Long("wss_port");
            if(port is <=0 or >65535||!name.EndsWith(".bilibili.com",StringComparison.OrdinalIgnoreCase)||Uri.CheckHostName(name)!=UriHostNameType.Dns)continue;
            result.Add(new UriBuilder("wss",name,(int)port,"/sub").Uri);
        }
        return result.Distinct().Take(8).ToArray();
    }
}
public sealed partial class BiliClient
{
    private const string LiveBase="https://api.live.bilibili.com";
    public Task<JsonNode> LiveInfoAsync(long room,CancellationToken ct)=>GetAsync(LiveBase+"/xlive/web-room/v1/index/getH5InfoByRoom",new(){["room_id"]=room.ToString()},ct:ct);
    public async Task<LiveRoomStreams> LiveStreamsAsync(long room,int quality,CancellationToken ct)
    {
        var data=await GetAsync(LiveBase+"/xlive/web-room/v2/index/getRoomPlayInfo",new(){["room_id"]=room.ToString(),["protocol"]="0,1",["format"]="0,1,2",["codec"]="0,1,2",["qn"]=quality.ToString(),["platform"]="web",["ptype"]="8",["dolby"]="5",["panorama"]="1",["web_location"]="444.8"},wbi:true,ct:ct);
        return LiveRoomPolicy.DecodeStreams(data);
    }
    public async Task<LiveEvent[]> LivePrefetchAsync(long room,CancellationToken ct)
        =>LiveRoomPolicy.DecodePrefetch(await GetAsync(LiveBase+"/xlive/web-room/v1/dM/gethistory",new(){["roomid"]=room.ToString()},ct:ct,headers:new(){["referer"]="https://live.bilibili.com/"+room}));
    public async Task<LiveRoomToken> LiveTokenAsync(long room,CancellationToken ct)
    {
        var data=await GetAsync(LiveBase+"/xlive/web-room/v1/index/getDanmuInfo",new(){["id"]=room.ToString(),["web_location"]="444.8"},role:1,wbi:true,ct:ct);
        long.TryParse(_backup.Mid(1),out var mid);return new(data.Str("token"),mid,LiveRoomPolicy.Servers(data));
    }
    public async Task SendLiveChatAsync(long room,string text,CancellationToken ct,LiveSendTarget? target=null,bool standalone=false)
    {
        if(Incognito||!HasMainAccount||room<=0||string.IsNullOrWhiteSpace(text))throw new InvalidOperationException("请登录并输入弹幕内容。");
        var account=_backup.Mid();var query=Sign(new(){["web_location"]="444.8"},await GetWbiKeyAsync(ct),DateTimeOffset.UtcNow.ToUnixTimeSeconds());
        ct.ThrowIfCancellationRequested();if(account!=_backup.Mid()||Incognito)throw new OperationCanceledException();
        var form=LiveInteraction.SendFields(room,text,DateTimeOffset.UtcNow.ToUnixTimeSeconds(),_backup.Csrf(),target,standalone);
        using var body=new MultipartFormDataContent();foreach(var (key,value) in form)body.Add(new StringContent(value),key);
        using var request=new HttpRequestMessage(HttpMethod.Post,LiveBase+"/msg/send?"+Query(query)){Content=body};AddCookie(request,0);
        request.Headers.Referrer=new Uri("https://live.bilibili.com/"+room);request.Headers.TryAddWithoutValidation("origin","https://live.bilibili.com");
        using var response=await _http.SendAsync(request,ct);response.EnsureSuccessStatusCode();
        var result=JsonNode.Parse(await response.Content.ReadAsStringAsync(ct));if(result.Long("code",-1)!=0)throw new BiliApiException((int)result.Long("code",-1),result.Str("message","发送失败"));
    }
    public async Task LikeLiveRoomAsync(long room,long owner,int count,CancellationToken ct)
    {
        if(Incognito||_backup.Mid(1)=="0"||room<=0||count<=0)throw new InvalidOperationException("记录观看账号未登录。");
        var account=_backup.Mid(1);var form=new Dictionary<string,string>{{"room_id",room.ToString()},{"uid",account},{"click_time",count.ToString()},{"web_location","444.8"},{"csrf",_backup.Csrf(1)}};
        if(owner>0)form["anchor_id"]=owner.ToString();var signed=Sign(form,await GetWbiKeyAsync(ct),DateTimeOffset.UtcNow.ToUnixTimeSeconds());
        ct.ThrowIfCancellationRequested();if(account!=_backup.Mid(1)||Incognito)throw new OperationCanceledException();
        using var request=new HttpRequestMessage(HttpMethod.Post,LiveBase+"/xlive/app-ucenter/v1/like_info_v3/like/likeReportV3"){Content=new FormUrlEncodedContent(signed)};AddCookie(request,1);
        using var response=await _http.SendAsync(request,ct);response.EnsureSuccessStatusCode();
        var result=JsonNode.Parse(await response.Content.ReadAsStringAsync(ct));if(result.Long("code",-1)!=0)throw new BiliApiException((int)result.Long("code",-1),result.Str("message","点赞失败"));
    }
}
