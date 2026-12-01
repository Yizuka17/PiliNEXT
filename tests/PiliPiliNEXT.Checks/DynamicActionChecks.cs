using System.Net;
using System.Text;
using System.Text.Json.Nodes;
using PiliPiliNEXT.Core;

internal static class DynamicActionChecks
{
    private sealed class Handler(Func<HttpRequestMessage,CancellationToken,Task<HttpResponseMessage>> send):HttpMessageHandler
    {protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,CancellationToken ct)=>send(request,ct);}
    private static HttpResponseMessage Response(string data,bool success=true)=>new(HttpStatusCode.OK){Content=new StringContent(success?"{\"code\":0,\"data\":"+data+"}":"{\"code\":-400,\"message\":\"fixture failure\"}",Encoding.UTF8,"application/json")};
    public static async Task<int> RunAsync()
    {
        var failures=0;void Check(bool condition,string label){Console.WriteLine((condition?"PASS ":"FAIL ")+label);if(!condition)failures++;}
        var backup=new BackupDocument();backup.ImportAccounts("""{"100":{"cookies":{"DedeUserID":"100","bili_jct":"fixture"},"type":[0]},"200":{"cookies":{"DedeUserID":"200"},"type":[1]}}""");
        var voteJson=new JsonObject{["vote_id"]=99,["title"]="fixture vote",["end_time"]=DateTimeOffset.UtcNow.AddHours(1).ToUnixTimeSeconds(),["choice_cnt"]=2,["type"]=1,["join_num"]=7,["vote_publisher"]=9,["options"]=new JsonArray(Enumerable.Range(1,3).Select(i=>(JsonNode)new JsonObject{["opt_idx"]=i,["opt_desc"]="choice "+i,["cnt"]=i,["img_url"]="//fixture/"+i}).ToArray())};
        var fail=true;var requests=new List<(string Path,JsonNode? Body,string Cookies)>();
        using var api=new BiliClient(backup,new Handler(async(req,ct)=>
        {
            var body=req.Content is null?null:JsonNode.Parse(await req.Content.ReadAsStringAsync(ct));requests.Add((req.RequestUri!.AbsoluteUri,body,string.Join("",req.Headers.GetValues("Cookie"))));
            if(req.RequestUri.AbsolutePath.EndsWith("followee_votes"))return Response("""{"votes":[{"uid":5,"name":"fixture author","face":"//fixture/face","votes":[2,3]}]}""");
            if(req.RequestUri.AbsolutePath.EndsWith("vote_info"))return Response(new JsonObject{["vote_info"]=voteJson.DeepClone(),["my_votes"]=new JsonArray()}.ToJsonString());
            if(req.RequestUri.AbsolutePath.EndsWith("do_vote")){var result=(JsonObject)voteJson.DeepClone();result["my_votes"]=body!["votes"]!.DeepClone();result["join_num"]=8;return Response(new JsonObject{["vote_info"]=result}.ToJsonString(),!fail);}
            return Response("""{"desc_update":"8人预约","reserve_update":8,"final_btn_status":1}""",!fail);
        }));
        var vote=await api.VoteInfoAsync(99);Check(vote is {Id:99,Mid:9,Type:1,MaximumChoices:2,Participants:7}&&vote.Choices[0].Image=="https://fixture/1"&&vote.MyVotes.Count==0,"vote separated model preserves source choices, picture type, publisher and my_votes");
        var controller=new VoteController(api,vote,123);controller.Select(1,true);controller.Select(2,true);controller.Select(3,true);Check(controller.Selected.SequenceEqual(new[]{2,3}),"source vote reaching maximum replaces the oldest choice");controller.Select(2,false);controller.Select(1,true);Check(controller.Selected.SequenceEqual(new[]{3,1}),"source vote deselection and reselection retain order");
        try{await controller.SubmitAsync(true);Check(false,"failed vote must throw");}catch(BiliApiException){Check(controller.Enabled&&!controller.Busy&&!controller.Submitted&&controller.Selected.SequenceEqual(new[]{3,1}),"failed vote keeps draft, ordering and enabled state");}
        var sent=requests[^1];var sentBody=sent.Body!;Check(sent.Path.Contains("/x/vote/do_vote?csrf=fixture")&&sent.Cookies.Contains("DedeUserID=100")&&sentBody.Long("voter_uid")==100&&sentBody["voter_uid"]!.ToJsonString()=="100"&&sentBody.Long("status")==1&&sentBody.Long("dynamic_id")==123&&sentBody.Str("csrf_token")=="fixture"&&sentBody["votes"]!.ToJsonString()=="[3,1]","vote submit preserves JSON numeric UID, selected order, anonymous status, csrf and main-account role");
        fail=false;await controller.SubmitAsync(false);var before=requests.Count;await controller.SubmitAsync(false);Check(controller.Submitted&&!controller.Enabled&&controller.Vote.Participants==8&&requests.Count==before,"successful vote shows result and does not submit again");
        var ended=new VoteController(api,vote with{EndsAt=DateTimeOffset.UtcNow.ToUnixTimeSeconds()-1});ended.Select(1,true);Check(!ended.Enabled&&ended.Selected.Count==0,"ended vote rejects selection");
        var existing=new VoteController(api,vote with{MyVotes=[2]});existing.Select(1,true);Check(!existing.Enabled&&existing.Selected.SequenceEqual(new[]{2}),"already voted choices remain read-only");
        var single=new VoteController(api,vote with{MaximumChoices=1});single.Select(1,true);single.Select(3,true);Check(single.Selected.SequenceEqual(new[]{3}),"single-choice source vote replaces the existing selection");
        var followees=await api.FolloweeVotesAsync(99);Check(followees.Single() is {Mid:5}&&followees[0].Votes.SequenceEqual(new[]{2,3})&&requests[^1].Path.StartsWith("https://api.vc.bilibili.com/vote_svr/v1/vote_svr/followee_votes?vote_id=99"),"source followed voters use vc host, selected options and member identity");
        var reserve=JsonNode.Parse("""{"rid":7,"reserve_total":6,"desc2":{"text":"6人预约"},"button":{"status":0,"type":1}}""")!;var original=reserve.DeepClone();var reservation=new DynamicReserveController(api,reserve,"dynamic-fixture");fail=true;
        try{await reservation.ClickAsync();Check(false,"failed reservation must throw");}catch(BiliApiException){Check(!reservation.Busy&&JsonNode.DeepEquals(reserve,original),"failed reservation leaves source card unchanged");}
        var reserveBody=requests[^1].Body;Check(reserveBody is not null&&reserveBody.Long("reserve_id")==7&&reserveBody.Long("cur_btn_status")==0&&reserveBody.Long("reserve_total")==6&&reserveBody.Str("dynamic_id_str")=="dynamic-fixture","reservation request preserves original source state fields");
        fail=false;await reservation.ClickAsync();Check(reserve.Long("reserve_total")==8&&reserve["desc2"].Str("text")=="8人预约"&&reserve["button"].Long("status")==1,"successful reservation replaces only acknowledged count, description and button status");
        var started=new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);var release=new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);var calls=0;
        using var pendingApi=new BiliClient(backup,new Handler(async(_,_)=>{calls++;started.TrySetResult();await release.Task;return Response(new JsonObject{["vote_info"]=voteJson.DeepClone()}.ToJsonString());}));
        using var cancel=new CancellationTokenSource();var pending=new VoteController(pendingApi,vote);pending.Select(1,true);var submit=pending.SubmitAsync(false,cancel.Token);await started.Task;await pending.SubmitAsync(false);pending.Select(2,true);Check(calls==1&&pending.Selected.SequenceEqual(new[]{1})&&pending.Busy,"in-flight vote suppresses duplicate requests and changes to the selection");cancel.Cancel();release.SetResult();try{await submit;}catch(OperationCanceledException){}Check(!pending.Submitted&&!pending.Busy&&pending.Vote.Participants==7,"canceled stale vote cannot replace cached result");
        var now=new DateTimeOffset(2026,11,27,12,0,0,TimeZoneInfo.Local.GetUtcOffset(new DateTime(2026,11,27)));Check(SourceDate.Format(now.AddSeconds(-20).ToUnixTimeSeconds(),now)=="刚刚"&&SourceDate.Format(now.AddMinutes(-8).ToUnixTimeSeconds(),now)=="8分钟前"&&SourceDate.Format(now.AddHours(-5).ToUnixTimeSeconds(),now)=="5小时前"&&SourceDate.Format(now.AddDays(-1).AddHours(-1).ToUnixTimeSeconds(),now)=="昨天 11:00"&&SourceDate.Format(now.AddDays(-2).ToUnixTimeSeconds(),now)=="2天前"&&SourceDate.Format(now.AddDays(-5).ToUnixTimeSeconds(),now)=="11-22","source relative dates preserve minute, hour, yesterday and date boundaries without timers");
        return failures;
    }
}
