using System.Globalization;
using System.Text.Json.Nodes;
namespace PiliPiliNEXT.Core;

public sealed record VideoChapter(double From,double To,string Title,string Image)
{
    public override string ToString()=>Title;
}
public static class VideoTimeline
{
    public static bool BottomVisible(int mode,bool controls,bool fullscreen,bool seeking,bool live)
        =>!live&&!controls&&(seeking||(mode switch{1=>false,2=>fullscreen,3=>!fullscreen,_=>true}));
    public static VideoChapter[] DecodeChapters(JsonNode data)
    {
        var rows=data["view_points"].Items().OfType<JsonObject>().ToArray();
        if(rows.FirstOrDefault().Long("type")!=2)return [];
        return rows.Select(x=>new VideoChapter(x.Double("from",-1),x.Double("to",-1),x.Str("content"),Json.ImageUrl(x.Str("imgUrl"))))
            .Where(x=>double.IsFinite(x.From)&&double.IsFinite(x.To)&&x.From>=0&&x.To>x.From).OrderBy(x=>x.To).Take(512).ToArray();
    }
    public static double[] DecodeTrend(JsonNode data)
    {
        var wrapped=data["modules"].Items().FirstOrDefault();
        if(wrapped is JsonObject module&&module["params"]?["data"] is JsonObject content)data=content;
        if(data.Long("step_sec")<=0)return [];
        return data["events"]?["default"].Items().Take(20000).Select(x=>double.TryParse(x.ToString(),NumberStyles.Float,CultureInfo.InvariantCulture,out var v)&&double.IsFinite(v)?Math.Max(0,v):0).ToArray()??[];
    }
    // Source chart places samples at consecutive indices; normalize by observed
    // maximum, preserving relative intensities instead of inventing a heatmap.
    public static double[] NormalizeTrend(IReadOnlyList<double> values)
    {
        var max=values.Count==0?0:values.Max();
        return values.Select(x=>max>0?Math.Clamp(x/max,0,1):0).ToArray();
    }
}
public sealed partial class BiliClient
{
    public async Task<VideoChapter[]> VideoChaptersAsync(VideoDetails details,long cid,CancellationToken ct)
    {
        var part=details.Parts.FirstOrDefault(x=>x.Cid==cid);var aid=part?.Aid is >0?part.Aid:details.Card.Aid;var bvid=part?.Bvid is {Length:>0} bv?bv:details.Card.Bvid;
        var query=new Dictionary<string,string>{["cid"]=cid.ToString(CultureInfo.InvariantCulture)};
        if(bvid.Length>0)query["bvid"]=bvid;else query["aid"]=aid.ToString(CultureInfo.InvariantCulture);
        if(details.Card.SeasonId>0)query["season_id"]=details.Card.SeasonId.ToString(CultureInfo.InvariantCulture);
        if(part?.EpisodeId is >0)query["ep_id"]=part.EpisodeId.ToString(CultureInfo.InvariantCulture);
        return VideoTimeline.DecodeChapters(await GetAsync("/x/player/wbi/v2",query,role:3,wbi:true,ct:ct));
    }
    public async Task<double[]> VideoTrendAsync(VideoDetails details,long cid,CancellationToken ct)
    {
        var part=details.Parts.FirstOrDefault(x=>x.Cid==cid);var aid=part?.Aid is >0?part.Aid:details.Card.Aid;var bvid=part?.Bvid is {Length:>0} bv?bv:details.Card.Bvid;
        var query=new Dictionary<string,string>{["aid"]=aid.ToString(CultureInfo.InvariantCulture),["bvid"]=bvid,["cid"]=cid.ToString(CultureInfo.InvariantCulture),["r"]="loader"};
        using var request=new HttpRequestMessage(HttpMethod.Get,"https://bvc.bilivideo.com/pbp/data?"+Query(query));
        request.Headers.TryAddWithoutValidation("origin","https://www.bilibili.com");request.Headers.Referrer=new Uri("https://www.bilibili.com/video/"+Uri.EscapeDataString(bvid));
        // This public CDN endpoint must never receive account cookies.
        using var response=await _http.SendAsync(request,HttpCompletionOption.ResponseHeadersRead,ct);response.EnsureSuccessStatusCode();
        const int limit=2*1024*1024;if(response.Content.Headers.ContentLength>limit)throw new FormatException("高能数据过大。");
        await using var stream=await response.Content.ReadAsStreamAsync(ct);using var output=new MemoryStream();var bytes=new byte[8192];
        while(true){var count=await stream.ReadAsync(bytes,ct);if(count==0)break;if(output.Length+count>limit)throw new FormatException("高能数据过大。");output.Write(bytes,0,count);}
        var data=JsonNode.Parse(output.ToArray())??new JsonObject();
        return VideoTimeline.DecodeTrend(data["data"]??data);
    }
}
