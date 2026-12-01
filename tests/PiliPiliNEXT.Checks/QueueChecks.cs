using System.Net;
using System.Text;
using System.Text.Json.Nodes;
using PiliPiliNEXT.Core;

internal static class QueueChecks
{
    private sealed class Handler(Func<HttpRequestMessage,CancellationToken,Task<HttpResponseMessage>> send):HttpMessageHandler
    {protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,CancellationToken ct)=>send(request,ct);}
    private static HttpResponseMessage Response(string media)=>new(HttpStatusCode.OK){Content=new StringContent("{\"code\":0,\"data\":{\"media_list\":"+media+"}}",Encoding.UTF8,"application/json")};
    public static async Task<int> RunAsync()
    {
        var failures=0;void Check(bool condition,string label){Console.WriteLine((condition?"PASS ":"FAIL ")+label);if(!condition)failures++;}
        var queries=new List<string>();
        using var api=new BiliClient(new(),new Handler((req,ct)=>
        {
            queries.Add(req.RequestUri!.Query);
            var page=req.RequestUri.Query.Contains("oid=2")?"""[{"id":3,"bv_id":"BVfixture003","type":2,"title":"third","pages":[{"id":103}]}]""":req.RequestUri.Query.Contains("oid=3")?"[]":"""[{"id":1,"type":24,"title":"unavailable"},{"id":2,"bv_id":"BVfixture002","type":2,"title":"second","upper":{"mid":7,"name":"fixture"},"pages":[{"id":102}]}]""";
            return Task.FromResult(Response(page));
        }));
        using var queue=new PlaybackQueueController(api);await queue.StartAsync(new(LibraryKind.Later,123,"稍后再看",false));
        Check(queue.Current?.Video is {Aid:2,Cid:102,Mid:7,Bvid:"BVfixture002"},"queue parses source pages/owner/BV and skips invalid first resource");
        Check(queries[0].Contains("type=2")&&queries[0].Contains("biz_id=123")&&queries[0].Contains("desc=false")&&queries[0].Contains("with_current=false"),"watch-later queue preserves source type, owner, ordering and initial anchor");
        var next=await queue.MoveAsync(false,false);
        Check(next?.Video.Aid==3&&queries[^1].Contains("oid=2")&&queries[^1].Contains("otype=2"),"queue advances across source cursor page");
        Check(await queue.MoveAsync(false,false) is null&&!queue.HasNextPage,"queue stops at exhausted source");
        Check((await queue.MoveAsync(true,false))?.Video.Aid==2,"queue previous follows valid source order");
        queue.Select(queue.Items.Single(x=>x.Video.Aid==3));Check((await queue.MoveAsync(false,true))?.Video.Aid==2,"queue list repeat returns to source boundary and skips invalid entries");
        await queue.StartAsync(new(LibraryKind.Favorite,9,"收藏夹"),new(new("BVfixture002",2,"","","",0,"","",102),2));
        Check(queries[^1].Contains("type=3")&&queries[^1].Contains("biz_id=9")&&queries[^1].Contains("oid=2")&&queries[^1].Contains("with_current=true")&&queue.Current?.Video.Aid==2,"favorite continuation uses current resource anchor without losing current playback");
        var started=new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);var release=new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        using var delayedApi=new BiliClient(new(),new Handler(async(_,_)=>{started.SetResult();await release.Task;return Response("""[{"id":8,"pages":[{"id":108}]}]""");}));
        using var delayed=new PlaybackQueueController(delayedApi);var pending=delayed.StartAsync(new(LibraryKind.Later,1,"fixture"));await started.Task;delayed.Clear();release.SetResult();try{await pending;}catch(OperationCanceledException){}
        Check(delayed.Source is null&&delayed.Current is null&&delayed.Items.Count==0,"closed queue ignores canceled late source response");
        var number=0;using var manyApi=new BiliClient(new(),new Handler((_,_)=>{var rows=new JsonArray();for(var i=0;i<20;i++){number++;rows.Add(new JsonObject{["id"]=number,["type"]=2,["pages"]=new JsonArray(new JsonObject{["id"]=number+1000})});}return Task.FromResult(Response(rows.ToJsonString()));}));
        using var bounded=new PlaybackQueueController(manyApi);await bounded.StartAsync(new(LibraryKind.Later,1,"fixture"));for(var i=0;i<12;i++)await bounded.LoadAsync(false);
        Check(bounded.Items.Count<=200&&bounded.Current?.Video.Aid==1,"queue metadata stays bounded while browsing ahead of playback");
        return failures;
    }
}
