using System.Net;
using System.Text;
using System.Text.Json.Nodes;
using PiliPiliNEXT.Core;

internal static class LibraryChecks
{
    private sealed class Handler(Func<HttpRequestMessage,CancellationToken,Task<HttpResponseMessage>> send):HttpMessageHandler
    {protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,CancellationToken ct)=>send(request,ct);}
    private static HttpResponseMessage Response(string data,int code=0)=>new(HttpStatusCode.OK){Content=new StringContent("{\"code\":"+code+",\"message\":\"fixture\",\"data\":"+data+"}",Encoding.UTF8,"application/json")};
    private static BackupDocument Accounts()
    {
        var backup=new BackupDocument();backup.ImportAccounts("""{"123":{"cookies":{"DedeUserID":"123","bili_jct":"main-fixture"},"type":[0,2,3]},"456":{"cookies":{"DedeUserID":"456","bili_jct":"history-fixture"},"type":[1]}}""");return backup;
    }
    public static async Task<int> RunAsync()
    {
        var failures=0;void Check(bool condition,string label){Console.WriteLine((condition?"PASS ":"FAIL ")+label);if(!condition)failures++;}
        var requests=new List<(string Uri,string Cookie,string Body)>();var failDelete=true;
        using var api=new BiliClient(Accounts(),new Handler(async(req,ct)=>
        {
            var body=req.Content is null?"":await req.Content.ReadAsStringAsync(ct);requests.Add((req.RequestUri!.PathAndQuery,string.Join("",req.Headers.GetValues("Cookie")),body));
            if(req.Method==HttpMethod.Post)return Response("{}",failDelete?-400:0);
            if(req.RequestUri.AbsolutePath.EndsWith("/nav"))return Response("""{"wbi_img":{"img_url":"https://fixture/abcdefghijklmnopqrstuvwxyz012345.png","sub_url":"https://fixture/abcdefghijklmnopqrstuvwxyz012345.png"}}""");
            if(req.RequestUri.AbsolutePath.EndsWith("/shadow"))return Response("true");
            if(req.RequestUri.AbsolutePath.Contains("history/cursor"))return Response(req.RequestUri.Query.Contains("max=77")?"{\"list\":[]}":"""{"tab":[{"name":"视频","type":"archive"}],"list":[{"kid":42,"title":"fixture","view_at":10,"history":{"business":"archive","oid":77,"bvid":"BVfixture001"}}]}""");
            return Response("""{"count":21,"list":[{"aid":99,"bvid":"BVfixture002","title":"fixture"}]}""");
        }));
        var controller=new LibraryController(api);await controller.ResetAsync(new(LibraryKind.History),default);
        Check(requests[0].Cookie.Contains("DedeUserID=456"),"history reads use heartbeat account");
        Check(controller.Cursor is {Max:77,ViewAt:10},"history cursor follows last raw item");
        Check(controller.Categories is [{Name:"视频",Type:"archive"}],"history category tabs retain source names and types");
        await controller.LoadMoreAsync(default);
        Check(requests[^1].Uri.Contains("max=77")&&requests[^1].Uri.Contains("view_at=10")&&!controller.HasMore,"history next request uses cursor and ends on empty page");
        controller.Selected.Add("archive_42");
        try{await controller.RemoveSelectedAsync(default);Check(false,"failed deletion throws");}catch(BiliApiException){Check(controller.Entries.Count==1&&controller.Selected.Count==1,"failed deletion preserves rows and selection");}
        Check(requests[^1].Cookie.Contains("DedeUserID=456")&&requests[^1].Body.Contains("csrf=history-fixture")&&requests[^1].Body.Contains("kid=archive_42"),"history deletion uses matching account CSRF and business key");
        failDelete=false;await controller.RemoveSelectedAsync(default);Check(controller.Entries.Count==0&&controller.Selected.Count==0,"successful deletion updates local state after response");
        await controller.ResetAsync(new(LibraryKind.Later,Viewed:2,Ascending:true),default);
        Check(requests[^1].Uri.Contains("viewed=2")&&requests[^1].Uri.Contains("asc=true")&&requests[^1].Uri.Contains("need_split=true"),"watch-later query preserves source filter and sort parameters");
        await controller.LoadMoreAsync(default);Check(requests[^1].Uri.Contains("pn=2")&&controller.Entries.Count==1&&!controller.HasMore,"watch-later paging deduplicates rows and respects total");
        controller.Selected.Add("99");await controller.RemoveSelectedAsync(default);Check(requests[^1].Body.Contains("resources=99")&&requests[^1].Cookie.Contains("DedeUserID=123"),"watch-later deletion uses resources and main account");
        await api.RemoveLibraryAsync(new(LibraryKind.Favorite,Folder:7),new[]{"99:2","100:24"});
        Check(requests[^1].Uri.Contains("/batch-deal")&&requests[^1].Body.Contains("resources=99%3A2%2C100%3A24")&&requests[^1].Body.Contains("del_media_ids=7"),"favorite batch removal preserves resource types and source endpoint");
        Check(await api.HistoryPausedAsync()&&requests[^1].Cookie.Contains("DedeUserID=456"),"history pause status uses record account");
        await api.SetHistoryPausedAsync(false);Check(requests[^1].Body.Contains("switch=false")&&requests[^1].Body.Contains("csrf=history-fixture"),"history resume writes switch with matching record CSRF");
        await api.TransferLibraryAsync(new(LibraryKind.Favorite,Folder:7),new[]{"99:2","100:24"},8,true);
        Check(requests[^1].Uri.Contains("/resource/copy")&&requests[^1].Body.Contains("resources=99%3A2%2C100%3A24")&&requests[^1].Body.Contains("src_media_id=7")&&requests[^1].Body.Contains("tar_media_id=8")&&requests[^1].Body.Contains("mid=123"),"favorite copy preserves resource types, source, target and owner");
        await controller.ResetAsync(new(LibraryKind.Later),default);controller.Selected.Add("99");failDelete=true;
        try{await controller.TransferSelectedAsync(8,false,default);Check(false,"failed move throws");}catch(BiliApiException){Check(controller.Entries.Count==1&&controller.Selected.Count==1,"failed move retains rows and selection");}
        failDelete=false;await controller.TransferSelectedAsync(8,true,default);
        Check(controller.Entries.Count==1&&controller.Selected.Count==0&&requests[^1].Uri.Contains("/toview/copy")&&!requests[^1].Body.Contains("src_media_id"),"watch-later copy retains source rows without favorite source id");
        controller.Selected.Add("99");await controller.TransferSelectedAsync(8,false,default);
        Check(controller.Entries.Count==0&&controller.Selected.Count==0&&requests[^1].Uri.Contains("/toview/move")&&!requests[^1].Body.Contains("mid="),"watch-later move removes rows only after success and omits copy-only owner");
        await api.ClearLibraryAsync(LibraryKind.Later,2);Check(requests[^1].Body.Contains("clean_type=2"),"watch-later viewed clear uses source clean type");
        await api.DetailsAsync(new("BVfixture001",77,"","","",0,"",""),default);Check(requests[^1].Cookie.Contains("DedeUserID=456"),"video introduction uses source record account rather than stream account");
        await api.CommentsAsync(77,1,default);Check(requests[^1].Cookie.Contains("DedeUserID=456"),"video replies use source record account");
        await api.RelatedAsync("BVfixture001",default);Check(requests[^1].Cookie.Contains("DedeUserID=123"),"related videos use source recommendation account");
        var firstStarted=new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);var releaseFirst=new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);var call=0;
        using var racing=new BiliClient(Accounts(),new Handler(async(req,ct)=>
        {
            var number=Interlocked.Increment(ref call);if(number==1){firstStarted.SetResult();await releaseFirst.Task;}
            return Response("{\"list\":[{\"id\":"+number+",\"title\":\"fixture\"}],\"count\":1,\"has_more\":false}");
        }));
        var state=new LibraryController(racing);var stale=state.ResetAsync(new(LibraryKind.Folders),default);await firstStarted.Task;
        await state.ResetAsync(new(LibraryKind.Folders,Keyword:"new-generation"),default);releaseFirst.SetResult();try{await stale;}catch(OperationCanceledException){}
        Check(state.Entries.Count==1&&state.Entries[0].Key=="2"&&!state.Loading,"canceled stale response cannot overwrite a newer page");
        return failures;
    }
}
