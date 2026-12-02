using System.Globalization;
using System.Net;
using System.Text.Json.Nodes;
namespace PiliPiliNEXT.Core;

public enum SponsorSkip { Always, Once, Manual, ShowOnly, Disabled }
public sealed record SponsorCategory(string Key,string Title,string ShortTitle,uint Color);
public sealed record SponsorSegment(string Uuid,int Category,double Start,double End,SponsorSkip Mode,uint Color);
public static partial class SponsorBlock
{
    public const string DefaultServer="https://www.bsbsb.top";
    public static readonly string[] Modes=["总是跳过","跳过一次","手动跳过","仅显示","禁用"];
    public static readonly SponsorCategory[] Categories=[
        new("sponsor","赞助/恰饭","赞助",0xFF00D400),new("selfpromo","无偿/自我推广","推广",0xFFFFFF00),
        new("exclusive_access","独家访问/抢先体验","品牌合作",0xFF008A5C),new("interaction","三连/互动提醒","三连提醒",0xFFCC00FF),
        new("poi_highlight","精彩时刻/重点","精彩时刻",0xFFFF1684),new("intro","过场/开场动画","开场动画",0xFF00FFFF),
        new("outro","鸣谢/结束画面","片尾",0xFF0202ED),new("preview","回顾/概要","预览",0xFF008FD6),
        new("padding","填充内容/前黑/后黑","填充内容",0xFF222222),new("filler","离题闲聊/玩笑","离题",0xFF7300FF),
        new("music_offtopic","音乐:非音乐部分","非音乐",0xFFFF9900),new("jumpscare","惊吓片段","惊吓",0xFFE53935)];
    public static SponsorSkip Mode(BackupDocument backup,int category)
    {
        if(backup.Settings["blockSettings"] is not JsonArray a||a.Count>Categories.Length||category<0||category>=a.Count)return SponsorSkip.Once;
        return int.TryParse(a[category]?.ToString(),out var v)&&v>=0&&v<Modes.Length?(SponsorSkip)v:SponsorSkip.Once;
    }
    public static SponsorSkip PgcMode(BackupDocument backup)
    {var value=backup.Number("pgcSkipType",1);return value>=0&&value<5&&value==Math.Truncate(value)?(SponsorSkip)(int)value:SponsorSkip.Once;}
    public static uint Color(BackupDocument backup,int category)
    {
        if(backup.Settings["blockColor"] is JsonArray a&&a.Count==Categories.Length&&a[category]?.ToString() is {Length:6} hex&&uint.TryParse(hex,NumberStyles.HexNumber,CultureInfo.InvariantCulture,out var color))return 0xFF000000|color;
        return Categories[category].Color;
    }
    private static double Value(JsonNode? node)=>double.TryParse(node?.ToString(),NumberStyles.Float,CultureInfo.InvariantCulture,out var v)?v:double.NaN;
    public static SponsorSegment[] Decode(JsonNode? data,BackupDocument backup,bool pgc=false)
    {
        var results=new List<SponsorSegment>();var limit=Math.Max(0,backup.Number("blockLimit",0));
        foreach(var row in data.Items().OfType<JsonObject>().Take(512))
        {
            var category=pgc?row.Str("clipType",row.Str("clip_type")) switch{"CLIP_TYPE_OP"=>5,"CLIP_TYPE_ED"=>6,_=>-1}:Array.FindIndex(Categories,x=>x.Key==row.Str("category"));
            if(category<0||Mode(backup,category)==SponsorSkip.Disabled)continue;
            var times=row["segment"] as JsonArray;
            var start=pgc?row.Double("start",double.NaN):times is {Count:>=2}?Value(times[0]):double.NaN;
            var end=pgc?row.Double("end",double.NaN):times is {Count:>=2}?Value(times[1]):double.NaN;
            if(!double.IsFinite(start)||!double.IsFinite(end)||start<0||end<start||end>365*24*3600)continue;
            start=Math.Round(start*1000,MidpointRounding.AwayFromZero)/1000;end=Math.Round(end*1000,MidpointRounding.AwayFromZero)/1000;
            var mode=pgc?PgcMode(backup):Mode(backup,category);
            if(mode==SponsorSkip.Disabled)continue;
            if(start==end||!pgc&&end-start<limit)mode=SponsorSkip.ShowOnly;
            results.Add(new(row.Str("UUID"),category,start,end,mode,Color(backup,category)));
        }
        return results.ToArray();
    }
    public static Uri QueryUri(string server,string bvid,long cid)
    {
        if(!Uri.TryCreate(server,UriKind.Absolute,out var uri)||uri.Scheme!=Uri.UriSchemeHttps||uri.UserInfo.Length>0||uri.Query.Length>0||uri.Fragment.Length>0)throw new FormatException("跳过片段服务器必须使用 HTTPS。");
        if(string.IsNullOrWhiteSpace(bvid)||cid<=0)throw new ArgumentException("视频标识无效。");
        return new Uri(uri.AbsoluteUri.TrimEnd('/')+"/api/skipSegments?videoID="+Uri.EscapeDataString(bvid)+"&cid="+cid.ToString(CultureInfo.InvariantCulture));
    }
    private static readonly HttpClient Client=new(new HttpClientHandler{UseCookies=false,AllowAutoRedirect=false}){Timeout=TimeSpan.FromSeconds(12)};
    public static async Task<SponsorSegment[]> FetchAsync(BackupDocument backup,string bvid,long cid,CancellationToken ct)
    {
        using var request=new HttpRequestMessage(HttpMethod.Get,QueryUri(backup.Text("blockServer",DefaultServer),bvid,cid));
        // This is a separate third-party request. Never attach Bilibili cookies, credentials, or a tracking ID.
        request.Headers.TryAddWithoutValidation("origin","PiliPiliNEXT");
        request.Headers.TryAddWithoutValidation("x-ext-version",typeof(SponsorBlock).Assembly.GetName().Version?.ToString()??"0.1.29.0");
        using var response=await Client.SendAsync(request,HttpCompletionOption.ResponseHeadersRead,ct);
        if(response.StatusCode==HttpStatusCode.NotFound)return [];
        response.EnsureSuccessStatusCode();
        const int cap=1024*1024;if(response.Content.Headers.ContentLength>cap)throw new FormatException("片段数据过大。");
        await using var stream=await response.Content.ReadAsStreamAsync(ct);using var output=new MemoryStream();var buffer=new byte[8192];
        while(true){var count=await stream.ReadAsync(buffer,ct);if(count==0)break;if(output.Length+count>cap)throw new FormatException("片段数据过大。");output.Write(buffer,0,count);}
        return Decode(JsonNode.Parse(output.ToArray()),backup);
    }
}
public sealed class SponsorPlayback
{
    public IReadOnlyList<SponsorSegment> Segments{get;}
    private readonly HashSet<int> _skipped=[];
    private long? _lastSecond;
    public SponsorPlayback(IReadOnlyList<SponsorSegment> segments)=>Segments=segments;
    // Source polls at whole-second boundaries and checks the next second of
    // start positions. Initial playback already inside a segment is also handled.
    public SponsorSegment? Poll(double position)
    {
        if(!double.IsFinite(position)||position<0||position>365*24*3600)return null;
        var second=(long)Math.Floor(position);if(_lastSecond==second)return null;var first=_lastSecond is null;_lastSecond=second;
        for(var i=0;i<Segments.Count;i++)
        {
            var item=Segments[i];
            if(item.Mode is SponsorSkip.ShowOnly or SponsorSkip.Disabled||item.End<=position||item.End<=item.Start)continue;
            if(!(item.Start>=second&&item.Start<=second+1||first&&item.Start<=position&&position<item.End))continue;
            if(item.Mode==SponsorSkip.Once&&!_skipped.Add(i))continue;
            return item;
        }
        return null;
    }
}
