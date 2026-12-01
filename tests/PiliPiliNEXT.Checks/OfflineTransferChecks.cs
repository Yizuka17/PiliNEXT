using System.Net;
using System.Net.Http.Headers;
using PiliPiliNEXT.Core;
internal static class OfflineTransferChecks
{
    private sealed class Handler(Func<HttpRequestMessage,HttpResponseMessage> respond):HttpMessageHandler
    {protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,CancellationToken ct)=>Task.FromResult(respond(request));}
    public static async Task<int> RunAsync()
    {
        var failures=0;void Check(bool value,string label){Console.WriteLine((value?"PASS ":"FAIL ")+label);if(!value)failures++;}
        var dir=Path.Combine(Path.GetTempPath(),"pili-cache-check-"+Guid.NewGuid().ToString("N"));Directory.CreateDirectory(dir);
        try
        {
            var file=Path.Combine(dir,"video.m4s");await File.WriteAllBytesAsync(file,[1,2]);var range="";
            HttpResponseMessage Response(HttpStatusCode code,byte[] bytes,ContentRangeHeaderValue? header=null){var res=new HttpResponseMessage(code){Content=new ByteArrayContent(bytes)};res.Content.Headers.ContentRange=header;return res;}
            using(var http=new HttpClient(new Handler(req=>{range=req.Headers.Range?.ToString()??"";return Response(HttpStatusCode.PartialContent,[3,4],new(2,3,4));})))
                await OfflineTransfer.DownloadAsync(http,new("https://fixture.invalid/video"),file,null,default);
            Check(range=="bytes=2-"&&(await File.ReadAllBytesAsync(file)).SequenceEqual(new byte[]{1,2,3,4}),"cache resumes only validated range");
            using(var http=new HttpClient(new Handler(_=>Response(HttpStatusCode.OK,[5,6]))))
                await OfflineTransfer.DownloadAsync(http,new("https://fixture.invalid/video"),file,null,default);
            Check((await File.ReadAllBytesAsync(file)).SequenceEqual(new byte[]{5,6}),"range ignored restarts instead of corrupt append");
            using(var http=new HttpClient(new Handler(_=>Response(HttpStatusCode.RequestedRangeNotSatisfiable,[],new(2)))))
                await OfflineTransfer.DownloadAsync(http,new("https://fixture.invalid/video"),file,null,default);
            Check(new FileInfo(file).Length==2,"416 accepted only at exact completed length");
            using(var http=new HttpClient(new Handler(_=>Response(HttpStatusCode.PartialContent,[7],new(1,1,2)))))
            {try{await OfflineTransfer.DownloadAsync(http,new("https://fixture.invalid/video"),file,null,default);Check(false,"mismatched range rejected");}catch(IOException){Check(new FileInfo(file).Length==2,"mismatched range preserves existing bytes");}}
            var media=new StreamSource("https://fixture.invalid/v?secret=a","https://fixture.invalid/a?secret=b","fixture",80,"avc",[],true,"<MPD xmlns='urn:mpeg:dash:schema:mpd:2011'><Period><Representation id='v'><BaseURL>https://fixture.invalid/v?secret=a</BaseURL></Representation><Representation id='a'><BaseURL>https://fixture.invalid/a?secret=b</BaseURL></Representation></Period></MPD>");
            var local=OfflineTransfer.LocalManifest(media);Check(local is not null&&local.Contains(">video.m4s<")&&local.Contains(">audio.m4s<")&&!local.Contains("secret"),"local DASH manifest removes signed URLs");
        }
        finally{Directory.Delete(dir,true);}
        return failures;
    }
}
