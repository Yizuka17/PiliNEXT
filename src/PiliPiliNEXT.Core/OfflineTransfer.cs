using System.Net;
using System.Net.Http.Headers;
using System.Xml.Linq;
namespace PiliPiliNEXT.Core;

// Source DownloadManager: resume from existing byte count. Verify server range
// before appending, and do not treat a failed/truncated response as complete.
public static class OfflineTransfer
{
    public static async Task DownloadAsync(HttpClient http,Uri url,string path,Action<long,long>? progress,CancellationToken ct)
    {
        if(url.Scheme!="https"||!string.IsNullOrEmpty(url.UserInfo))throw new FormatException("缓存地址无效。");
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path))!);
        var offset=File.Exists(path)?new FileInfo(path).Length:0;
        using var request=new HttpRequestMessage(HttpMethod.Get,url);request.Headers.Range=new RangeHeaderValue(offset,null);
        request.Headers.Referrer=new Uri("https://www.bilibili.com/");request.Headers.UserAgent.ParseAdd("Bilibili Freedoooooom/MarkII");
        using var response=await http.SendAsync(request,HttpCompletionOption.ResponseHeadersRead,ct);
        var range=response.Content.Headers.ContentRange;
        if(response.StatusCode==HttpStatusCode.RequestedRangeNotSatisfiable)
        {
            if(offset>0&&range?.Length==offset){progress?.Invoke(offset,offset);return;}
            throw new IOException("缓存断点与服务器不一致。");
        }
        response.EnsureSuccessStatusCode();
        if(response.StatusCode==HttpStatusCode.PartialContent)
        {
            if(range?.From!=offset||range.To is null||range.Length is null||range.To!=range.Length-1)throw new IOException("服务器返回了不完整的续传范围。");
        }
        else if(response.StatusCode==HttpStatusCode.OK)offset=0;
        else throw new IOException("服务器未返回可下载的媒体。");
        var total=range?.Length??(response.Content.Headers.ContentLength is long length?offset+length:0);
        await using var output=new FileStream(path,offset>0?FileMode.Append:FileMode.Create,FileAccess.Write,FileShare.Read,128*1024,true);
        await using var input=await response.Content.ReadAsStreamAsync(ct);
        var buffer=new byte[128*1024];var received=offset;var last=System.Diagnostics.Stopwatch.StartNew();progress?.Invoke(received,total);
        while(true)
        {
            using var timeout=CancellationTokenSource.CreateLinkedTokenSource(ct);timeout.CancelAfter(TimeSpan.FromSeconds(30));
            var size=await input.ReadAsync(buffer,timeout.Token);if(size==0)break;
            if(total>0&&received+size>total)throw new IOException("下载长度超过预期。");
            await output.WriteAsync(buffer.AsMemory(0,size),ct);received+=size;
            if(last.ElapsedMilliseconds>=500){progress?.Invoke(received,total);last.Restart();}
        }
        await output.FlushAsync(ct);
        if(received<=0||total>0&&received!=total)throw new IOException("缓存尚未下载完整。");
        progress?.Invoke(received,received);
    }
    // Stable local track names, no remote signed URLs persisted. A change of
    // representation metadata invalidates partial bytes before resuming.
    public static string? LocalManifest(StreamSource source)
    {
        if(!source.IsDash)return null;
        var doc=XDocument.Parse(source.Manifest??throw new FormatException("缺少 DASH 清单。"));
        XNamespace ns="urn:mpeg:dash:schema:mpd:2011";
        var tracks=doc.Descendants(ns+"Representation").ToArray();
        if(tracks.Length!=(string.IsNullOrEmpty(source.Audio)?1:2))throw new FormatException("DASH 轨道数无效。");
        foreach(var track in tracks)
        {
            var id=(string?)track.Attribute("id");if(id is not ("v" or "a"))throw new FormatException("未知媒体轨道。");
            var url=track.Element(ns+"BaseURL")??throw new FormatException("缺少媒体地址。");
            url.Value=id=="v"?"video.m4s":"audio.m4s";
        }
        return doc.ToString(SaveOptions.DisableFormatting);
    }
}
