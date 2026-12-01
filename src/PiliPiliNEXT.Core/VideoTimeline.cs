using System.Globalization;
using System.Text.Json.Nodes;
namespace PiliPiliNEXT.Core;

public sealed record VideoChapter(double From,double To,string Title,string Image)
{
    public override string ToString()=>Title;
}
public sealed record VideoShotFrame(string Url,int Column,int Row,int Columns,int Rows,double Aspect);
public sealed record VideoShot(int Columns,int Rows,double Width,double Height,string[] Images,int[] Index)
{
    // Flutter updatePreviewIndex counts timestamps <= target and subtracts two.
    public VideoShotFrame? At(double seconds)
    {
        if(!double.IsFinite(seconds)||Index.Length==0||Images.Length==0||Columns<=0||Rows<=0)return null;
        var lo=0;var hi=Index.Length;
        while(lo<hi){var mid=lo+(hi-lo)/2;if(Index[mid]<=seconds)lo=mid+1;else hi=mid;}
        var capacity=Columns*Rows;var index=Math.Clamp(lo-2,0,capacity*Images.Length-1);
        var local=index%capacity;
        return new(Images[index/capacity],local%Columns,local/Columns,Columns,Rows,Width/Height);
    }
    public static VideoShot? Decode(JsonNode data)
    {
        if(data is not JsonObject)return null;
        var cols=data.Long("img_x_len");var rows=data.Long("img_y_len");
        var width=data.Double("img_x_size");var height=data.Double("img_y_size");
        if(cols is <1 or >32||rows is <1 or >32||!double.IsFinite(width)||!double.IsFinite(height)||width<1||height<1||cols*width>4096||rows*height>4096)return null;
        var images=data["image"].Items().Take(257).Select(x=>Json.ImageUrl(x.ToString())).ToArray();
        if(images.Length is <1 or >256||images.Any(x=>!Uri.TryCreate(x,UriKind.Absolute,out var u)||u.Scheme!=Uri.UriSchemeHttps))return null;
        var index=new List<int>();
        foreach(var node in data["index"].Items().Take(20001))
        {if(!int.TryParse(node.ToString(),NumberStyles.Integer,CultureInfo.InvariantCulture,out var value)||value<0||index.Count>0&&value<index[^1])return null;index.Add(value);}
        if(index.Count is <1 or >20000)return null;
        return new((int)cols,(int)rows,width,height,images,index.ToArray());
    }
}
public static class VideoTimeline
{
    public static bool ScreenshotButtonVisible(bool enabled,bool fullscreenOrPip,bool controls,bool locked)=>enabled&&fullscreenOrPip&&controls&&!locked;
    public static (int Width,int Height)? ScreenshotSize(uint width,uint height)
        =>width>0&&height>0&&width<=8192&&height<=8192&&(ulong)width*height<=36_000_000?((int)width,(int)height):null;
    public static string ScreenshotName(long cid,double seconds)
    {
        seconds=double.IsFinite(seconds)?Math.Clamp(seconds,0,365*24*3600):0;
        var ms=(long)Math.Round(seconds*1000,MidpointRounding.AwayFromZero);
        var time=TimeSpan.FromMilliseconds(ms);
        // Original formatDuration receives positionInMilliseconds / 1000 (Dart double).
        var label=ms==0?"00-00":time.TotalHours>=1?FormattableString.Invariant($"{(long)time.TotalHours:00}-{time.Minutes:00}-{time.Seconds:00}.{time.Milliseconds:000}"):FormattableString.Invariant($"{time.Minutes:00}-{time.Seconds:00}.{time.Milliseconds:000}");
        return FormattableString.Invariant($"screenshot_{cid}_{label}");
    }
    public static double HoverSeconds(double x,double width,double duration,double barHeight=3.5)
        =>double.IsFinite(x)&&double.IsFinite(width)&&double.IsFinite(duration)&&duration>0&&width>barHeight
        ?Math.Round(Math.Clamp((x-barHeight/2)/(width-barHeight),0,1)*duration,MidpointRounding.AwayFromZero):0;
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
    public async Task<VideoShot?> VideoShotAsync(VideoDetails details,long cid,CancellationToken ct)
    {
        var part=details.Parts.FirstOrDefault(x=>x.Cid==cid);var bvid=part?.Bvid is {Length:>0} bv?bv:details.Card.Bvid;
        if(bvid.Length==0||cid<=0)return null;
        return VideoShot.Decode(await GetAsync("/x/player/videoshot",new(){["bvid"]=bvid,["cid"]=cid.ToString(CultureInfo.InvariantCulture),["index"]="1"},ct:ct,headers:new(){["Referer"]="https://www.bilibili.com/video/"+Uri.EscapeDataString(bvid)}));
    }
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
