using System.Net;
using System.Text;
using PiliPiliNEXT.Core;

internal static class RankingChecks
{
    private sealed class Handler(Func<HttpRequestMessage,HttpResponseMessage> send):HttpMessageHandler
    {protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,CancellationToken ct)=>Task.FromResult(send(request));}
    private static HttpResponseMessage Response(string data,bool result=false)=>new(HttpStatusCode.OK){Content=new StringContent("{\"code\":0,\""+(result?"result":"data")+"\":"+data+"}",Encoding.UTF8,"application/json")};
    public static async Task<int> RunAsync()
    {
        var failures=0;void Check(bool condition,string label){Console.WriteLine((condition?"PASS ":"FAIL ")+label);if(!condition)failures++;}
        Check(RankCategory.All.Select(x=>x.Name).SequenceEqual(new[]{"全站","番剧","国创","动画","音乐","舞蹈","游戏","知识","科技","运动","汽车","美食","动物","鬼畜","时尚","娱乐","影视","记录","电影","剧集","综艺"}),"rank sidebar retains every source category and ordering");
        var requests=new List<string>();using var api=new BiliClient(new(),new Handler(req=>
        {
            requests.Add(req.RequestUri!.PathAndQuery);
            if(req.RequestUri.AbsolutePath.EndsWith("/nav"))return Response("""{"wbi_img":{"img_url":"https://fixture/abcdefghijklmnopqrstuvwxyz012345.png","sub_url":"https://fixture/abcdefghijklmnopqrstuvwxyz012345.png"}}""");
            if(req.RequestUri.AbsolutePath.Contains("/pgc/view/"))return Response("""{"episodes":[{"id":54,"aid":11,"cid":101,"bvid":"BVfixture001"},{"id":55,"aid":12,"cid":102,"bvid":"BVfixture002"}]}""");
            if(req.RequestUri.AbsolutePath.Contains("/ranking/v2"))return Response("""{"list":[{"aid":9,"cid":19,"bvid":"BVfixture001","title":"fixture"}]}""");
            return Response("""{"list":[{"title":"fixture","url":"https://www.bilibili.com/bangumi/play/ep55","new_ep":{"index_show":"更新至2话"},"stat":{"view":100,"follow":20}}]}""",req.RequestUri.AbsolutePath.Contains("/pgc/web/"));
        }));
        var ugc=await api.RankingAsync(RankCategory.All[3]);Check(ugc.Single().Aid==9&&requests[^1].Contains("rid=1005")&&requests[^1].Contains("w_rid="),"UGC rank uses source rid and WBI signature");
        var anime=await api.RankingAsync(RankCategory.All[1]);Check(anime.Single() is {EpisodeId:55,Owner:"更新至2话"}&&requests[^1].StartsWith("/pgc/web/rank/list")&&requests[^1].Contains("season_type=1")&&requests[^1].Contains("day=3"),"anime rank parses result list and preserves episode route");
        await api.RankingAsync(RankCategory.All[2]);Check(requests[^1].StartsWith("/pgc/season/rank/web/list")&&requests[^1].Contains("season_type=4"),"other PGC rankings use source season-rank endpoint");
        var details=await api.DetailsAsync(anime[0],default);Check(requests[^1].Contains("ep_id=55")&&details.Card is {Cid:102,Aid:12},"rank episode resolver retains requested episode instead of restarting at first");
        return failures;
    }
}
