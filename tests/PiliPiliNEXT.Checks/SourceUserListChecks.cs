using System.Net;
using System.Text;
using System.Text.Json.Nodes;
using PiliPiliNEXT.Core;
internal static class SourceUserListChecks
{
    private sealed class Handler(Func<HttpRequestMessage,CancellationToken,Task<HttpResponseMessage>> send):HttpMessageHandler
    {protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,CancellationToken ct)=>send(request,ct);}
    public static async Task<int> RunAsync()
    {
        var failures=0;void Check(bool value,string label){Console.WriteLine((value?"PASS ":"FAIL ")+label);if(!value)failures++;}
        var backup=new BackupDocument();backup.ImportAccounts("""{"123":{"cookies":{"DedeUserID":"123","bili_jct":"fixture"},"type":[0]}}""");
        var calls=new List<(string Path,string Query,string Form)>();
        using var api=new BiliClient(backup,new Handler(async(req,ct)=>
        {
            var body=req.Content is null?"":await req.Content.ReadAsStringAsync(ct);var path=req.RequestUri!.AbsolutePath;var query=req.RequestUri.Query;calls.Add((path,query,body));
            var data=path switch
            {
                "/x/relation/tags"=>"""[{"tagid":7,"name":"fixture","count":3}]""",
                "/x/relation/tag"=>"""[{"mid":88,"uname":"group fixture"}]""",
                "/x/relation/blacks"=>"""{"total":51,"list":[{"mid":1234,"uname":"blocked"}]}""",
                "/x/relation/fans"=>"""{"total":1,"list":[{"mid":99,"uname":"fan"}]}""",
                "/x/v3/fav/folder/collected/list"=>"""{"has_more":false,"list":[{"id":3,"type":11,"title":"folder","state":0},{"id":4,"type":21,"title":"season","state":1}]}""",
                "/x/space/fav/season/list"=>"""{"info":{"media_count":1},"medias":[{"id":8,"bvid":"BVfixture001","title":"video","duration":90}]}""",
                _=>"{}"
            };
            return new HttpResponseMessage(HttpStatusCode.OK){Content=new StringContent("{\"code\":0,\"data\":"+data+"}",Encoding.UTF8,"application/json")};
        }));
        var tags=await api.FollowTagsAsync();Check(tags.Length==2&&tags[0].Id is null&&tags[1].Id==7,"source default and custom follow groups");
        var group=await api.RelationPageAsync(new(123,Tag:7,Attention:true),2);Check(group.Items.Single().Id==88&&calls[^1].Path=="/x/relation/tag"&&calls[^1].Query.Contains("tagid=7")&&calls[^1].Query.Contains("order_type=attention"),"source grouped following query");
        var fan=await api.RelationPageAsync(new(123,Fans:true),1);Check(fan.Items.Single().Id==99&&calls[^1].Path=="/x/relation/fans"&&!fan.HasMore,"source fan endpoint and paging");
        await api.ChangeFollowTagAsync("update",7,"renamed");Check(calls[^1].Path=="/x/relation/tag/update"&&calls[^1].Form.Contains("tagid=7")&&calls[^1].Form.Contains("name=renamed"),"source follow tag update form");
        var subs=await api.SubscriptionPageAsync(123,1,true);Check(subs.Items.Length==2&&subs.Items[0].Kind==11&&!subs.Items[1].Available&&!subs.HasMore,"source subscription types and invalid state");
        var videos=await api.SubscriptionVideosAsync(subs.Items[1],1);Check(videos.Items.Single().Bvid=="BVfixture001"&&calls[^1].Path=="/x/space/fav/season/list"&&!videos.HasMore,"source subscription season video route");
        await api.CancelSubscriptionAsync(subs.Items[0]);Check(calls[^1].Path=="/x/v3/fav/folder/unfav"&&calls[^1].Form.Contains("media_id=3"),"source folder cancellation");
        await api.CancelSubscriptionAsync(subs.Items[1]);Check(calls[^1].Path=="/x/v3/fav/season/unfav"&&calls[^1].Form.Contains("season_id=4"),"source season cancellation");
        var requested=new List<int>();using var pager=new SourceUserPager((p,ct)=>{requested.Add(p);return Task.FromResult(new SourceUserPage([new(1,"fixture","","")],true));});
        await pager.LoadAsync();await pager.LoadAsync();Check(requested.SequenceEqual(new[]{1,2})&&pager.Items.Count==1&&!pager.HasMore,"source pager deduplicates and stops on repeated page");
        await pager.LoadAsync(reset:true);Check(pager.NextPage==2&&pager.HasMore&&pager.Items.Count==1,"source pager refresh resets cursor");
        var blocked=await api.OnlineBlacklistAsync(1);Check(blocked.Items.Single().Id==1234&&blocked.HasMore&&calls[^1].Path=="/x/relation/blacks"&&calls[^1].Query.Contains("ps=50"),"source online blacklist endpoint and cursor");
        await api.UnblockUserAsync(1234);Check(calls[^1].Path=="/x/relation/modify"&&calls[^1].Form.Contains("act=6")&&calls[^1].Form.Contains("fid=1234"),"source online unblock acknowledgement");
        var local=LocalBlacklist.Parse("[1,2,2]");LocalBlacklist.Write(backup,local);Check(LocalBlacklist.Read(backup).SetEquals(new long[]{1,2}),"local blacklist JSON round trip and deduplication");
        try{LocalBlacklist.Parse("[3,\"invalid\"]");Check(false,"invalid blacklist import rejected");}catch(FormatException){Check(LocalBlacklist.Read(backup).SetEquals(new long[]{1,2}),"invalid blacklist import leaves state unchanged");}
        return failures;
    }
}
