using System.Globalization;
using System.Text.Json.Nodes;
namespace PiliPiliNEXT.Core;
public sealed record SponsorDraft(int Category,double Start,double End,string Action);
public sealed record SponsorUserStats(long Views,double Minutes,long Count);
public static partial class SponsorBlock
{
    public static readonly string[][] Actions=[["skip","mute","full"],["skip","mute","full"],["full"],["skip","mute"],["poi"],["skip","mute"],["skip","mute"],["skip","mute"],["skip"],["skip","mute"],["skip"],["mute"]];
    public static bool ValidUserId(string id)=>id.Length is >=30 and <=128&&id.All(char.IsAsciiLetterOrDigit);
    public static string NewUserId()=>Convert.ToHexStringLower(System.Security.Cryptography.RandomNumberGenerator.GetBytes(16));
    public static bool ValidDraft(SponsorDraft draft,double duration)=>double.IsFinite(duration)&&duration>0&&draft.Category>=0&&draft.Category<Actions.Length&&Actions[draft.Category].Contains(draft.Action)&&double.IsFinite(draft.Start)&&double.IsFinite(draft.End)&&draft.Start>=0&&draft.End>=draft.Start&&draft.End<=duration&&(draft.Action switch{"full"=>draft.Start==0&&draft.End==0,"poi"=>draft.Start==draft.End,_=>draft.End>draft.Start});
    public static JsonObject PostPayload(string bvid,long cid,double duration,string userId,IReadOnlyList<SponsorDraft> drafts)
    {
        if(string.IsNullOrWhiteSpace(bvid)||cid<=0||!ValidUserId(userId)||drafts.Count is <1 or >32||drafts.Any(x=>!ValidDraft(x,duration)))throw new ArgumentException("片段参数无效。");
        return new(){["videoID"]=bvid,["cid"]=cid.ToString(CultureInfo.InvariantCulture),["videoDuration"]=duration,["userID"]=userId,["userAgent"]="PiliPiliNEXT/"+(typeof(SponsorBlock).Assembly.GetName().Version?.ToString()??"0.1.29.0"),["segments"]=new JsonArray(drafts.Select(x=>(JsonNode?)new JsonObject{["segment"]=new JsonArray(x.Start,x.End),["category"]=Categories[x.Category].Key,["actionType"]=x.Action}).ToArray())};
    }
    private static Uri Endpoint(BackupDocument backup,string endpoint,params (string Key,string Value)[] query)
    {
        var server=QueryUri(backup.Text("blockServer",DefaultServer),"fixture",1);
        var root=server.GetLeftPart(UriPartial.Path);root=root[..root.LastIndexOf("skipSegments",StringComparison.Ordinal)];
        return new Uri(root+endpoint+(query.Length==0?"":"?"+string.Join("&",query.Select(x=>Uri.EscapeDataString(x.Key)+"="+Uri.EscapeDataString(x.Value)))));
    }
    private static async Task<string> RequestAsync(BackupDocument backup,HttpMethod method,string endpoint,JsonObject? body,CancellationToken ct,params (string Key,string Value)[] query)
    {
        using var request=new HttpRequestMessage(method,Endpoint(backup,endpoint,query));
        request.Headers.TryAddWithoutValidation("origin","PiliPiliNEXT");
        request.Headers.TryAddWithoutValidation("x-ext-version",typeof(SponsorBlock).Assembly.GetName().Version?.ToString()??"0.1.29.0");
        if(body is not null)request.Content=new StringContent(body.ToJsonString(),System.Text.Encoding.UTF8,"application/json");
        using var response=await Client.SendAsync(request,HttpCompletionOption.ResponseHeadersRead,ct);response.EnsureSuccessStatusCode();
        const int cap=1024*1024;if(response.Content.Headers.ContentLength>cap)throw new FormatException("响应过大。");
        await using var stream=await response.Content.ReadAsStreamAsync(ct);using var output=new MemoryStream();var buffer=new byte[8192];
        while(true){var n=await stream.ReadAsync(buffer,ct);if(n==0)break;if(output.Length+n>cap)throw new FormatException("响应过大。");output.Write(buffer,0,n);}
        return System.Text.Encoding.UTF8.GetString(output.ToArray());
    }
    public static async Task VoteAsync(BackupDocument backup,string uuid,string userId,int? vote,int? category,CancellationToken ct)
    {
        if(uuid.Length is <1 or >128||!ValidUserId(userId)||(vote is null)==(category is null)||(vote.HasValue&&vote.Value!=0&&vote.Value!=1)||category is not null&&(category<0||category>=Categories.Length))throw new ArgumentException("投票参数无效。");
        var choice=vote is {} v?("type",v.ToString(CultureInfo.InvariantCulture)):("category",Categories[category!.Value].Key);
        await RequestAsync(backup,HttpMethod.Post,"voteOnSponsorTime",null,ct,("UUID",uuid),("userID",userId),choice);
    }
    public static async Task TrackAsync(BackupDocument backup,string uuid,CancellationToken ct)
    {if(uuid.Length is >0 and <=128)await RequestAsync(backup,HttpMethod.Post,"viewedVideoSponsorTime",new(){["UUID"]=uuid},ct);}
    public static async Task<SponsorSegment[]> SubmitAsync(BackupDocument backup,string bvid,long cid,double duration,string userId,IReadOnlyList<SponsorDraft> drafts,CancellationToken ct)
        =>Decode(JsonNode.Parse(await RequestAsync(backup,HttpMethod.Post,"skipSegments",PostPayload(bvid,cid,duration,userId,drafts),ct)),backup);
    public static async Task<bool> StatusAsync(BackupDocument backup,CancellationToken ct)
        =>double.TryParse(await RequestAsync(backup,HttpMethod.Get,"status/uptime",null,ct),NumberStyles.Float,CultureInfo.InvariantCulture,out _);
    public static async Task<SponsorUserStats> UserAsync(BackupDocument backup,string id,CancellationToken ct)
    {
        if(!ValidUserId(id))throw new ArgumentException("用户 ID 无效。");
        var value=JsonNode.Parse(await RequestAsync(backup,HttpMethod.Get,"userInfo",null,ct,("userID",id),("values","[\"viewCount\",\"minutesSaved\",\"segmentCount\"]")));
        return new(value.Long("viewCount"),value.Double("minutesSaved"),value.Long("segmentCount"));
    }
}
