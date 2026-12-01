using System.Net;
using System.Text;
using PiliPiliNEXT.Core;

internal static class PopularChecks
{
    private sealed class Handler(Func<HttpRequestMessage,HttpResponseMessage> send):HttpMessageHandler
    {protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,CancellationToken ct)=>Task.FromResult(send(request));}
    private static HttpResponseMessage Response(string data)=>new(HttpStatusCode.OK){Content=new StringContent("{\"code\":0,\"data\":"+data+"}",Encoding.UTF8,"application/json")};
    public static async Task<int> RunAsync()
    {
        var failures=0;void Check(bool condition,string label){Console.WriteLine((condition?"PASS ":"FAIL ")+label);if(!condition)failures++;}
        var backup=new BackupDocument();backup.ImportAccounts("""{"123":{"cookies":{"DedeUserID":"123"},"type":[0]},"456":{"cookies":{"DedeUserID":"456"},"type":[2]}}""");
        var requests=new List<(string Path,string Cookie,string Referrer,string Origin)>();using var api=new BiliClient(backup,new Handler(req=>
        {
            requests.Add((req.RequestUri!.PathAndQuery,string.Join("",req.Headers.GetValues("Cookie")),req.Headers.Referrer?.AbsoluteUri??"",req.Headers.TryGetValues("origin",out var origin)?origin.Single():""));
            if(req.RequestUri.AbsolutePath.EndsWith("/nav"))return Response("""{"wbi_img":{"img_url":"https://fixture/abcdefghijklmnopqrstuvwxyz012345.png","sub_url":"https://fixture/abcdefghijklmnopqrstuvwxyz012345.png"}}""");
            if(req.RequestUri.AbsolutePath.EndsWith("/series/list"))return Response("""{"list":[{"number":7,"name":"第7期"},{"number":6,"name":"第6期"}]}""");
            if(req.RequestUri.AbsolutePath.Contains("/medialist/"))return Response("{\"media_list\":[]}");
            return Response("""{"media_id":88,"config":{"media_id":77,"label":"第7期"},"reminder":"fixture","list":[{"aid":9,"cid":19,"bvid":"BVfixture001","title":"fixture","rcmd_reason":"string reason"}]}""");
        }));
        var issues=await api.PopularIssuesAsync();Check(issues.Select(x=>x.Number).SequenceEqual(new[]{7,6})&&requests[^1].Cookie.Contains("DedeUserID=456")&&requests[^1].Path.Contains("w_rid="),"weekly issues preserve server ordering and use signed recommendation account");
        var weekly=await api.PopularAsync(false,7);Check(weekly is {MediaId:77,Label:"第7期",Reminder:"fixture"}&&weekly.Videos[0].Reason=="string reason","weekly config and string recommendation reason parse without changing card state");
        Check(requests[^1].Referrer.EndsWith("weekly?num=7")&&requests[^1].Origin=="https://www.bilibili.com"&&requests[^1].Path.Contains("number=7"),"weekly request preserves source browser origin, issue and referer");
        var precious=await api.PopularAsync(true,page:2);Check(precious.MediaId==88&&requests[^1].Path.Contains("page_size=100")&&requests[^1].Path.Contains("page=2")&&requests[^1].Referrer.EndsWith("/history"),"precious page uses source page size and playlist identity");
        await api.MediaQueueAsync(new(LibraryKind.Playlist,77,"fixture"));Check(requests[^1].Path.Contains("type=3")&&requests[^1].Path.Contains("biz_id=77"),"popular playlist resolves source type-3 media queue");
        var count=requests.Count;try{await api.RemoveLibraryAsync(new(LibraryKind.Playlist,77),new[]{"9:2"});}catch(InvalidOperationException){}Check(count==requests.Count,"public playlist is not treated as a writable favorite folder");
        return failures;
    }
}
