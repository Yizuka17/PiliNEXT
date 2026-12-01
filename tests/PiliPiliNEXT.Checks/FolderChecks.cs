using System.Net;
using System.Text;
using PiliPiliNEXT.Core;

internal static class FolderChecks
{
    private sealed class Handler(Func<HttpRequestMessage,CancellationToken,Task<HttpResponseMessage>> send):HttpMessageHandler
    {protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,CancellationToken ct)=>send(request,ct);}
    public static async Task<int> RunAsync()
    {
        var failures=0;void Check(bool condition,string label){Console.WriteLine((condition?"PASS ":"FAIL ")+label);if(!condition)failures++;}
        var backup=new BackupDocument();backup.ImportAccounts("""{"123":{"cookies":{"DedeUserID":"123","bili_jct":"main-fixture"},"type":[0]}}""");
        var requests=new List<(string Path,string Body)>();using var api=new BiliClient(backup,new Handler(async(req,ct)=>
        {
            requests.Add((req.RequestUri!.PathAndQuery,req.Content is null?"":await req.Content.ReadAsStringAsync(ct)));
            var data=req.RequestUri.AbsolutePath.EndsWith("/info")?"""{"id":9,"title":"fixture","intro":"description","cover":"https://fixture/cover.jpg","attr":3}""":"{}";
            return new(HttpStatusCode.OK){Content=new StringContent("{\"code\":0,\"data\":"+data+"}",Encoding.UTF8,"application/json")};
        }));
        var folder=await api.FavoriteFolderAsync(9);Check(folder is {Id:9,IsDefault:false,IsPublic:false,Intro:"description"},"folder editor reads source attribute bits and preserved fields");
        await api.SaveFavoriteFolderAsync(folder,false);Check(requests[^1].Path.Contains("/edit")&&requests[^1].Body.Contains("media_id=9")&&requests[^1].Body.Contains("privacy=1")&&requests[^1].Body.Contains("intro=description"),"folder edit writes source fields and private state");
        await api.SaveFavoriteFolderAsync(folder with{Id=0,Attr=2},true);Check(requests[^1].Path.Contains("/add")&&!requests[^1].Body.Contains("media_id")&&requests[^1].Body.Contains("privacy=0"),"folder creation omits edit id and preserves public state");
        var count=requests.Count;try{await api.SaveFavoriteFolderAsync(folder with{Title=""},true);}catch(ArgumentException){}Check(requests.Count==count,"empty folder name is rejected before network write");
        await api.SortFavoriteFoldersAsync(new long[]{1,3,2});
        Check(requests[^1].Path.Contains("/folder/sort")&&requests[^1].Body.Contains("sort=1%2C3%2C2")&&requests[^1].Body.Contains("sign=")&&requests[^1].Body.Contains("csrf=main-fixture")&&!requests[^1].Body.Contains("csrf_token"),"folder sort signs source form including matching CSRF");
        LibraryEntry Entry(string key,long folderId=0)=>new(key,key,"","","",null,folderId);
        var folders=new FavoriteOrderDraft(new[]{Entry("1",1),Entry("2",2),Entry("3",3)},true);var rejected=0;folders.DefaultMoveRejected+=()=>rejected++;
        folders.Items.Move(1,0);Check(rejected==1&&!folders.Dirty&&folders.Items.Select(x=>x.Key).SequenceEqual(new[]{"1","2","3"}),"default favorite folder stays first when drag targets its slot");
        folders.Items.Move(2,1);Check(folders.Dirty&&folders.Items.Select(x=>x.Key).SequenceEqual(new[]{"1","3","2"}),"folder draft retains valid reorder without writing before completion");
        var resources=new FavoriteOrderDraft(new[]{Entry("11:2"),Entry("22:24"),Entry("33:2")},false);resources.Items.Move(2,0);resources.Items.Move(0,2);
        Check(resources.Moves.SequenceEqual(new[]{"0:0:33:2","22:24:33:2"}),"resource reorder retains source predecessor and resource type semantics");
        await api.SortFavoriteResourcesAsync(9,resources.Moves);Check(requests[^1].Path.Contains("/resource/sort")&&requests[^1].Body.Contains("media_id=9")&&requests[^1].Body.Contains("sort=0%3A0%3A33%3A2%2C22%3A24%3A33%3A2"),"resource sort sends move operations rather than replacement ids");
        await api.DeleteFavoriteFolderAsync(9);Check(requests[^1].Body.Contains("media_ids=9")&&requests[^1].Body.Contains("platform=web"),"folder deletion uses source plural field");
        return failures;
    }
}
