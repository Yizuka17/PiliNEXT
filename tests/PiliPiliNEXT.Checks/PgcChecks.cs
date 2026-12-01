using System.Net;
using System.Text;
using PiliPiliNEXT.Core;

internal static class PgcChecks
{
    private sealed class Handler(Func<HttpRequestMessage,CancellationToken,Task<HttpResponseMessage>> send):HttpMessageHandler
    {protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,CancellationToken ct)=>send(request,ct);}
    private static HttpResponseMessage Response(string data,bool result=false,int code=0)=>new(HttpStatusCode.OK){Content=new StringContent("{\"code\":"+code+",\"message\":\"fixture\",\""+(result?"result":"data")+"\":"+data+"}",Encoding.UTF8,"application/json")};
    public static async Task<int> RunAsync()
    {
        var failures=0;void Check(bool condition,string label){Console.WriteLine((condition?"PASS ":"FAIL ")+label);if(!condition)failures++;}
        var backup=new BackupDocument();backup.ImportAccounts("""{"123":{"cookies":{"DedeUserID":"123","bili_jct":"main-fixture"},"type":[0]},"456":{"cookies":{"DedeUserID":"456"},"type":[2]}}""");
        var requests=new List<(string Path,string Cookie,string Body)>();var failUpdate=true;
        using var api=new BiliClient(backup,new Handler(async(req,ct)=>
        {
            requests.Add((req.RequestUri!.PathAndQuery,string.Join("",req.Headers.GetValues("Cookie")),req.Content is null?"":await req.Content.ReadAsStringAsync(ct)));
            if(req.Method==HttpMethod.Post)return Response("{\"toast\":\"fixture\"}",true,failUpdate?-400:0);
            if(req.RequestUri.AbsolutePath.EndsWith("/condition"))return Response("""{"order":[{"name":"追番人数","field":"3"}],"filter":[{"field":"year","values":[{"name":"全部","keyword":"-1"},{"name":"2026","keyword":"2026"}]}]}""");
            if(req.RequestUri.AbsolutePath.EndsWith("/timeline")){var id=req.RequestUri.Query.Contains("types=4")?21:11;return Response("[{\"date\":\"11-27\",\"date_ts\":100,\"day_of_week\":5,\"is_today\":1,\"episodes\":[{\"season_id\":1,\"episode_id\":"+id+",\"pub_index\":\"第2话\",\"pub_time\":\"12:00\"}]}]",true);}
            if(req.RequestUri.AbsolutePath.EndsWith("/follow/list"))return Response(req.RequestUri.Query.Contains("pn=2")?"{\"list\":[],\"total\":2}":"""{"total":2,"list":[{"season_id":9,"title":"follow","badge":"fixture","progress":"看到第2话","new_ep":{"index_show":"更新至3话"},"is_finish":0,"renewal_time":"周五更新"}]}""");
            return Response("""{"total":1,"has_next":0,"list":[{"season_id":7,"title":"index","badge":"fixture","index_show":"全3话","order":"9.8分"}]}""");
        }));
        using var home=new PgcHomeController(api,true);home.Attach(default);await home.EnsureAsync(true);
        Check(requests.Any(x=>x.Path.Contains("index_type=102")&&x.Path.Contains("st=1")&&x.Path.Contains("season_type=1")&&x.Cookie.Contains("DedeUserID=456")),"cinema home uses source aggregate index 102 and recommendation account");
        Check(home.Follows.Single() is {Subtitle:"看到第2话",UpdateText:"更新至3话，周五更新"}&&requests.Any(x=>x.Path.Contains("type=2")&&x.Path.Contains("follow/list")&&x.Cookie.Contains("DedeUserID=123")),"PGC follow shelf uses main account and preserves progress/update labels");
        Check(home.Timeline.Single().Episodes.Select(x=>x.EpisodeId).SequenceEqual(new long[]{11,21})&&home.TimelineIndex==0&&home.Timeline[0].Label=="11-27 今天","timeline merges anime and national episodes on matching source date and selects today");
        await home.LoadFollowsAsync();Check(!home.HasMoreFollows&&home.Follows.Count==1,"follow paging stops on empty source page while retaining prior rows");
        var conditions=await api.PgcConditionsAsync(102);Check(conditions.Select(x=>x.Key).SequenceEqual(new[]{"order","year"})&&conditions[1].Options[1].Value=="2026","PGC condition rows retain server order and filter values");
        await api.PgcIndexAsync(102,2,new Dictionary<string,string>{{"order","3"},{"year","2026"}});Check(requests[^1].Path.Contains("year=2026")&&requests[^1].Path.Contains("page=2")&&requests[^1].Path.Contains("type=0")&&!requests[^1].Path.Contains("season_type="),"PGC index submits selected filters with source cinema identity and pagination");
        using var follow=new PgcFollowController(api,1,2);await follow.LoadAsync(default);follow.Selected.Add(9);try{await follow.MoveSelectedAsync(3,default);}catch(BiliApiException){}
        Check(follow.Cards.Count==1&&follow.Selected.Count==1,"failed follow-status update retains rows and selection");
        failUpdate=false;var moved=await follow.MoveSelectedAsync(3,default);Check(moved.Count==1&&follow.Cards.Count==0&&follow.Selected.Count==0&&requests[^1].Body.Contains("season_id=9")&&requests[^1].Body.Contains("status=3")&&requests[^1].Body.Contains("csrf=main-fixture"),"follow-status update uses source form and mutates only after success");
        using var target=new PgcFollowController(api,1,3);target.Accept(moved);Check(target.Cards.Count==1&&target.Total==1,"status move updates an existing destination controller");
        await target.RemoveAsync(target.Cards[0],default);Check(target.Cards.Count==0&&requests[^1].Path.Contains("/pgc/web/follow/del"),"cancel-follow uses source endpoint and removes successful row");
        var started=new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);var release=new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);var call=0;
        using var delayedApi=new BiliClient(new(),new Handler(async(_,_)=>{var number=Interlocked.Increment(ref call);if(number==1){started.SetResult();await release.Task;}return Response("{\"list\":[{\"season_id\":"+number+"}]}");}));
        using var delayed=new PgcHomeController(delayedApi,false);delayed.Attach(default);var pending=delayed.EnsureAsync(false);await started.Task;delayed.Attach(default);await delayed.EnsureAsync(false);release.SetResult();await pending;
        Check(delayed.Recommendations.Single().SeasonId==2&&!delayed.RecommendationLoading,"canceled PGC response cannot overwrite a newer page generation");
        return failures;
    }
}
