using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace PiliPiliNEXT.Core;

// Source: utils/storage_pref.dart, utils/video_utils.dart, utils/recommend_filter.dart.
public static class SourceSettings
{
    public static readonly (int Id,string Label)[] VideoQualities=[(129,"HDR Vivid"),(127,"8K 超高清"),(126,"杜比视界"),(125,"HDR 真彩"),(120,"4K 超高清"),(116,"1080P 60帧"),(112,"1080P 高码率"),(100,"智能修复"),(80,"1080P 高清"),(74,"720P 60帧"),(64,"720P 准高清"),(32,"480P 标清"),(16,"360P 流畅"),(6,"240P 极速")];
    public static readonly (int Id,string Label)[] AudioQualities=[(30251,"Hi-Res 无损"),(30255,"杜比全景声 30255"),(30250,"杜比全景声 30250"),(30280,"192K"),(30232,"132K"),(30216,"64K")];
    public static readonly (int Id,string Label)[] LiveQualities=[(30000,"杜比"),(25000,"4K 原画"),(20000,"4K"),(15000,"2K"),(10000,"原画"),(400,"蓝光"),(250,"超清"),(150,"高清"),(80,"流畅")];
    public static readonly string[] RepeatLabels=["播完暂停","顺序播放","单个循环","列表循环","自动连播"];
    public static readonly string[] CodecNames=["DVH1","AV1","HEVC","AVC"];
    public static string[] Codecs(BackupDocument settings)
    {
        var list=settings.Settings["preferCodecs"].Items().Select(x=>x.ToString()).Where(x=>CodecNames.Contains(x)).Distinct().ToArray();
        return list.Length>0?list:["AVC","AV1"];
    }
    public static string Codec(string codec)=>codec.StartsWith("avc1",StringComparison.OrdinalIgnoreCase)?"AVC":codec.StartsWith("av01",StringComparison.OrdinalIgnoreCase)?"AV1":codec.StartsWith("hev1",StringComparison.OrdinalIgnoreCase)||codec.StartsWith("hvc1",StringComparison.OrdinalIgnoreCase)?"HEVC":codec.StartsWith("dvh1",StringComparison.OrdinalIgnoreCase)?"DVH1":"";
    public static int AudioRank(long id)=>id switch{30251=>60,30255 or 30250=>50,30280=>40,30232=>30,30216=>20,_=>0};
    public static JsonNode? SelectAudio(IEnumerable<JsonNode> audio,int desired)
    {
        var rank=AudioRank(desired);return audio.OrderBy(x=>AudioRank(x.Long("id"))<=rank?0:1).ThenBy(x=>Math.Abs(AudioRank(x.Long("id"))-rank)).ThenByDescending(x=>x.Long("id")==desired).ThenByDescending(x=>x.Long("bandwidth")).FirstOrDefault();
    }
    public static JsonNode? SelectVideo(IEnumerable<JsonNode> videos,int desired,BackupDocument settings)
    {
        var codecs=Codecs(settings);
        return videos.OrderBy(x=>x.Long("id")<=desired?0:1).ThenBy(x=>Math.Abs(x.Long("id")-desired)).ThenBy(x=>{var index=Array.IndexOf(codecs,Codec(x.Str("codecs")));return index<0?codecs.Length:index;}).FirstOrDefault();
    }
    public static bool ShowReplies(BackupDocument settings,bool bangumi)=>settings.Bool(bangumi?"showBangumiReply":"showVideoReply",true);
    public static double Speed(BackupDocument settings,string key,double fallback)=>Math.Clamp(settings.Video.Double(key,fallback),.25,5);
    public static double[] Speeds(BackupDocument settings)
    {
        var values=settings.Video["speedsList"].Items().Select(x=>double.TryParse(x.ToString(),System.Globalization.NumberStyles.Float,System.Globalization.CultureInfo.InvariantCulture,out var speed)?speed:0).Where(x=>double.IsFinite(x)&&x>=.25&&x<=5).Distinct().Order().ToArray();
        return values.Length>0?values:[.5,.75,1,1.25,1.5,2,3];
    }
}
public sealed class RecommendationFilter
{
    private readonly Regex? _title;
    private readonly double _duration,_views,_ratio;
    private readonly bool _exempt;
    public RecommendationFilter(BackupDocument settings)
    {
        _duration=settings.Number("minDurationForRcmd");_views=settings.Number("minPlayForRcmd");_ratio=settings.Number("minLikeRatioForRecommend");_exempt=settings.Bool("exemptFilterForFollowed",true);
        var pattern=settings.Text("banWordForRecommend");if(pattern.Length>0)try{_title=new(pattern,RegexOptions.IgnoreCase,TimeSpan.FromMilliseconds(100));}catch(ArgumentException){throw new FormatException("推荐标题过滤正则表达式无效。");}
    }
    public bool Remove(JsonNode item,bool related=false)
    {
        if(!related&&_exempt&&(item.Bool("is_followed")||item["owner"].Bool("is_followed")))return false;
        var stat=item["stat"];var view=stat.Long("view",-1);var like=stat.Long("like",-1);var duration=item.Long("duration");
        return duration>0&&duration<_duration||view>=0&&view<_views||view>=0&&like>=0&&like*100d<_ratio*view||_title?.IsMatch(item.Str("title"))==true;
    }
}
