using System.Net;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace PiliPiliNEXT.Core;

public static partial class Json
{
    public static string Str(this JsonNode? node, string name, string fallback = "") => node is JsonObject obj ? obj[name]?.ToString() ?? fallback : fallback;
    public static long Long(this JsonNode? node, string name, long fallback = 0) => long.TryParse(node.Str(name), out var v) ? v : fallback;
    public static double Double(this JsonNode? node, string name, double fallback = 0) => double.TryParse(node.Str(name), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var v) ? v : fallback;
    public static bool Bool(this JsonNode? node,string name,bool fallback=false)=>node.Str(name).ToLowerInvariant() switch{"true" or "1" or "state_like"=>true,"false" or "0" or "state_none"=>false,_=>fallback};
    public static IEnumerable<JsonNode> Items(this JsonNode? node) => node is JsonArray a ? a.OfType<JsonNode>() : [];
    public static string Clean(string value) => WebUtility.HtmlDecode(Tags().Replace(value, ""));
    [GeneratedRegex("<[^>]*>")] private static partial Regex Tags();
    public static string ImageUrl(string value) => value.StartsWith("//") ? "https:" + value : value.Replace("http://", "https://");
    public static string Count(long value) => value >= 100_000_000 ? $"{value / 100_000_000d:0.#}亿" : value >= 10000 ? $"{value / 10000d:0.#}万" : value.ToString();
}

public sealed record VideoCard(string Bvid, long Aid, string Title, string Cover, string Owner, long Mid, string Duration, string Stats, long Cid = 0, long RoomId = 0, string DanmakuCount="",string PublishDate="",string Reason="",long SeasonId=0,long EpisodeId=0,long CourseId=0)
{
    public Uri? CoverUri=>Uri.TryCreate(Cover,UriKind.Absolute,out var uri)?uri:null;
    public string OwnerLine=>(PublishDate.Length>0?PublishDate+"  ":"")+Owner;
    public static VideoCard From(JsonNode n)
    {
        var archive = n["archive"] ?? n;
        var history = n["history"];
        var duration = archive.Str("duration");
        if (int.TryParse(duration, out var seconds)) duration = $"{seconds / 60}:{seconds % 60:00}";
        return new(archive.Str("bvid", history.Str("bvid")), archive.Long("aid", archive.Long("id", history.Long("oid"))),
            Json.Clean(archive.Str("title")), Json.ImageUrl(archive.Str("pic", archive.Str("cover"))),
            archive["owner"].Str("name", archive.Str("author", n.Str("author_name"))),
            archive["owner"].Long("mid", archive.Long("mid", n.Long("author_mid"))), duration,
            Json.Count(archive["stat"].Long("view", archive.Long("play", n.Long("view")))), archive.Long("cid"),0,
            Json.Count(archive["stat"].Long("danmaku",archive.Long("video_review"))),
            archive.Long("pubdate",archive.Long("created")) is var timestamp && timestamp>0?DateTimeOffset.FromUnixTimeSeconds(timestamp).ToLocalTime().ToString("M-d"):"",
            archive["rcmd_reason"] is JsonObject reason?reason.Str("content"):archive.Str("rcmd_reason"));
    }
}
public sealed record VideoPart(long Cid, string Title, int Page,long Aid=0,string Bvid="",long EpisodeId=0);
public sealed record VideoDetails(VideoCard Card, string Description, List<VideoPart> Parts, JsonNode Raw);
public sealed record StreamSource(string Video, string? Audio, string Title, int Quality, string Codec, List<(int Id, string Name)> Qualities, bool IsDash, string? Manifest = null,SponsorSegment[]? SponsorClips=null);
public sealed record Comment(long Id, string User, string Message, string Meta);
public sealed record Danmaku(double Time, int Mode, uint Color, string Text,long Id=0,int Weight=0,string UserHash="",int Count=1,int Colorful=0);
public sealed record QrSession(string Key, string Url);
public sealed record DynamicCard(string User,string Content,string Cover,VideoCard? Video)
{ public double ImageHeight => string.IsNullOrEmpty(Cover)?0:260; public Uri? CoverUri=>Uri.TryCreate(Cover,UriKind.Absolute,out var uri)?uri:null; }
public sealed class BiliApiException(int code, string message) : Exception($"{message}（{code}）") { public int Code { get; } = code; }
public sealed class BiliGrpcException(int status,int? code=null,string? serverMessage=null):Exception(string.IsNullOrWhiteSpace(serverMessage)?"请求失败（gRPC "+status+(code is {} value?"，接口 "+value:"")+"）。":serverMessage){public int Status{get;}=status;public int? Code{get;}=code;}
