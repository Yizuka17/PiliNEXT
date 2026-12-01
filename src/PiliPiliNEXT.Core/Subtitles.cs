using System.Text.Json.Nodes;
namespace PiliPiliNEXT.Core;

public sealed record SubtitleTrack(string Language,string Name,string Url,bool IsAi)
{
    public override string ToString()=>Name;
}
public sealed record SubtitleCue(double Start,double End,string Content);
public static class SubtitlePreferences
{
    public static SubtitleTrack[] DecodeTracks(JsonNode data)=>data["subtitle"]?["subtitles"].Items().OfType<JsonObject>().Select(x=>new SubtitleTrack(x.Str("lan"),x.Str("lan_doc"),Json.ImageUrl(x.Str("subtitle_url")),x.Long("type")==1||x.Str("lan").StartsWith("ai",StringComparison.OrdinalIgnoreCase))).Where(x=>x.Url.Length>0).OrderByDescending(x=>x.Language.Contains("zh",StringComparison.OrdinalIgnoreCase)).ThenBy(x=>x.IsAi).ToArray()??[];
    public static SubtitleTrack? Select(IEnumerable<SubtitleTrack> tracks,int mode,bool muted)
    {
        var first=tracks.FirstOrDefault();return mode switch{1=>first,2=>first?.IsAi==false?first:null,3=>first?.IsAi==false||muted?first:null,_=>null};
    }
    public static SubtitleCue[] DecodeCues(JsonNode data)=>data["body"].Items().OfType<JsonObject>().Select(x=>new SubtitleCue(x.Double("from",-1),x.Double("to",-1),x.Str("content").Trim())).Where(x=>double.IsFinite(x.Start)&&double.IsFinite(x.End)&&x.Start>=0&&x.End>x.Start&&x.Content.Length>0).OrderBy(x=>x.Start).Take(20000).ToArray();
    public static string TextAt(IReadOnlyList<SubtitleCue> cues,double seconds)
    {
        var lo=0;var hi=cues.Count;while(lo<hi){var middle=(lo+hi)/2;if(cues[middle].Start<=seconds)lo=middle+1;else hi=middle;}
        for(var i=lo-1;i>=0&&i>=lo-32;i--)if(cues[i].End>seconds)return cues[i].Content;
        return "";
    }
    public static bool AllowedSubtitleUri(Uri uri)=>uri.Scheme=="https"&&uri.UserInfo.Length==0&&new[]{"bilibili.com","hdslb.com","bilivideo.com","bilivideo.cn","biliapi.net"}.Any(x=>uri.Host.Equals(x,StringComparison.OrdinalIgnoreCase)||uri.Host.EndsWith("."+x,StringComparison.OrdinalIgnoreCase));
}
public sealed partial class BiliClient
{
    public async Task<SubtitleTrack[]> SubtitleTracksAsync(long aid,long cid,CancellationToken ct=default)
    {
        var data=await GetAsync("/x/player/wbi/v2",new(){["aid"]=aid.ToString(),["cid"]=cid.ToString()},role:3,wbi:true,ct:ct);
        return SubtitlePreferences.DecodeTracks(data);
    }
    public async Task<SubtitleCue[]> SubtitleCuesAsync(SubtitleTrack track,CancellationToken ct=default)
    {
        if(!Uri.TryCreate(track.Url,UriKind.Absolute,out var uri)||!SubtitlePreferences.AllowedSubtitleUri(uri))throw new FormatException("无效的字幕地址。");
        // CDN subtitle requests are independent of account cookies.
        using var response=await _http.GetAsync(uri,HttpCompletionOption.ResponseHeadersRead,ct);response.EnsureSuccessStatusCode();
        const int limit=8*1024*1024;if(response.Content.Headers.ContentLength>limit)throw new FormatException("字幕文件过大。");
        using var stream=await response.Content.ReadAsStreamAsync(ct);using var output=new MemoryStream();var buffer=new byte[8192];
        while(true){var size=await stream.ReadAsync(buffer.AsMemory(),ct);if(size==0)break;if(output.Length+size>limit)throw new FormatException("字幕文件过大。");output.Write(buffer,0,size);}
        return SubtitlePreferences.DecodeCues(JsonNode.Parse(output.ToArray())??new JsonObject());
    }
}
