using System.Buffers.Binary;
using System.Net;
using System.Text;
using System.Text.Json.Nodes;
using PiliPiliNEXT.Core;

internal static class DynamicChecks
{
    private sealed class Handler(Func<HttpRequestMessage,CancellationToken,Task<HttpResponseMessage>> send):HttpMessageHandler
    {protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,CancellationToken ct)=>send(request,ct);}
    private static HttpResponseMessage Response(string data)=>new(HttpStatusCode.OK){Content=new StringContent("{\"code\":0,\"data\":"+data+"}",Encoding.UTF8,"application/json")};
    private sealed class Wire
    {
        private readonly MemoryStream _data=new();private void V(ulong value){while(value>=128){_data.WriteByte((byte)(value|128));value>>=7;}_data.WriteByte((byte)value);}
        internal Wire N(int field,long value){V((ulong)(field<<3));V((ulong)value);return this;}
        internal Wire B(int field,byte[] value){V((ulong)((field<<3)|2));V((ulong)value.Length);_data.Write(value);return this;}
        internal Wire T(int field,string value)=>B(field,Encoding.UTF8.GetBytes(value));
        internal byte[] Build()=>_data.ToArray();
    }
    public static async Task<int> RunAsync()
    {
        var failures=0;void Check(bool condition,string label){Console.WriteLine((condition?"PASS ":"FAIL ")+label);if(!condition)failures++;}
        var backup=new BackupDocument();backup.ImportAccounts("""{"100":{"cookies":{"DedeUserID":"100","bili_jct":"fixture"},"accessKey":"fixture-access","type":[0]},"200":{"cookies":{"DedeUserID":"200"},"type":[1]}}""");backup.Set("banWordForDyn","blocked");backup.Set("antiGoodsDyn",true);
        static string Item(string id,string text,long mid=11,bool goods=false)=>new JsonObject{["id_str"]=id,["type"]="DYNAMIC_TYPE_WORD",["modules"]=new JsonObject{["module_author"]=new JsonObject{["mid"]=mid,["name"]="fixture"},["module_dynamic"]=new JsonObject{["desc"]=new JsonObject{["text"]=text},["additional"]=goods?new JsonObject{["type"]="ADDITIONAL_TYPE_GOODS"}:null}}}.ToJsonString();
        var paths=new List<string>();var cookies=new List<string>();
        using var api=new BiliClient(backup,new Handler((req,_)=>
        {
            var path=req.RequestUri!.PathAndQuery;paths.Add(path);cookies.Add(string.Join("",req.Headers.GetValues("Cookie")));
            if(path.Contains("/portal"))return Task.FromResult(Response("""{"up_list":{"items":[{"mid":1,"uname":"up","has_update":true}],"offset":"up-next","has_more":true},"live_users":{"count":1,"items":[{"mid":2,"room_id":3,"uname":"live","title":"room"}]}}"""));
            if(path.Contains("/uplist"))return Task.FromResult(Response("""{"items":[{"mid":4,"uname":"next"}],"offset":"end","has_more":false}"""));
            if(path.Contains("/followings"))return Task.FromResult(Response("""{"list":[{"mid":5,"uname":"following"}]}"""));
            if(path.Contains("/detail"))return Task.FromResult(Response("{\"item\":"+Item("9","detail")+"}"));
            if(!path.Contains("offset="))return Task.FromResult(Response("{\"has_more\":true,\"offset\":\"second\",\"items\":["+Item("1","BLOCKED")+","+Item("2","goods",goods:true)+"]}"));
            return Task.FromResult(Response("{\"has_more\":false,\"offset\":\"end\",\"items\":["+Item("3","accepted")+","+Item("4","temporary",22)+"]}"));
        }));
        var page=await api.DynamicFeedAsync("all","",temporarilyBlocked:new HashSet<long>{22});Check(page.Items.Single().Id=="3"&&paths.Count==2&&paths[1].Contains("offset=second"),"dynamic filters advance past fully blocked/goods pages and retain temporary block semantics");
        Check(paths.All(x=>x.Contains("features=itemOpusStyle"))&&cookies.All(x=>x.Contains("DedeUserID=100")),"dynamic source feature list and main-account role are preserved");
        var upPage=await api.DynamicFeedAsync("up","second",22,new HashSet<long>{22});Check(upPage.Items.Any(x=>x.AuthorId==22)&&paths[^1].Contains("host_mid=22")&&!paths[^1].Contains("type="),"UP dynamic tab uses host_mid and bypasses temporary author hiding");
        var portal=await api.DynamicPortalAsync();Check(portal is {HasMore:true,LiveCount:1,Offset:"up-next"}&&portal.Ups.Single().Updated&&portal.LiveUps.Single().RoomId==3&&paths[^1].Contains("up_list_more=1"),"dynamic portal preserves updated authors, live rooms and source pagination");
        var next=await api.DynamicPortalAsync(portal.Offset);Check(next.Ups.Single().Mid==4&&!next.HasMore&&paths[^1].Contains("platform=web"),"dynamic author continuation uses source uplist offset");
        await api.DynamicPortalAsync("",true,2);Check(paths[^1].Contains("order_type=attention")&&paths[^1].Contains("pn=2")&&paths[^1].Contains("ps=50"),"all-followed author mode uses source attention order and page size");
        var detail=await api.DynamicDetailAsync("9");Check(detail.Content=="detail"&&cookies[^1].Contains("DedeUserID=200"),"native dynamic detail uses source record-account role");
        var media=DynamicEntry.From(JsonNode.Parse("""{"id_str":"av","modules":{"module_dynamic":{"major":{"archive":{"aid":8,"bvid":"BVfixture","cover":"https://fixture/cover","duration_text":"1:20","stat":{"play":500,"danmu":9}}}}}}""")!);Check(media.Video is {Aid:8,Duration:"1:20",Stats:"500",DanmakuCount:"9"},"dynamic video card retains source duration_text and play/danmu statistics");
        var user=new Wire().N(1,41).T(2,"fixture author").T(3,"https://fixture/face").N(10,6).T(11,"fixture sign").Build();var author=new Wire().N(1,41).T(2,"刚刚").B(3,user).Build();var likes=new Wire().B(1,author).N(2,1).N(3,7).Build();
        var decodedLikes=BiliClient.DecodeDynamicReactions(likes,true);Check(decodedLikes is {HasMore:true,Total:7,Offset:"41"}&&decodedLikes.Items.Single() is {Mid:41,Name:"fixture author",Level:6,Sign:"fixture sign"},"source gRPC like rows retain author identity, level, signature, total and UID cursor");
        var desc=new Wire().B(1,new Wire().T(1,"repost text").N(2,1).Build()).Build();var dynamic=new Wire().B(3,new Wire().B(2,author).Build()).B(3,new Wire().B(4,desc).Build()).B(4,new Wire().T(1,"post9").Build()).Build();var reposts=new Wire().B(1,dynamic).T(2,"next").N(3,1).N(4,10).Build();
        var decodedReposts=BiliClient.DecodeDynamicReactions(reposts,false);Check(decodedReposts is {HasMore:true,Total:10,Offset:"next"}&&decodedReposts.Items.Single() is {Id:"post9",Date:"刚刚"}&&decodedReposts.Items[0].Content["text"]?["nodes"]?[0]?["word"].Str("words")=="repost text","source gRPC repost rows retain nested module author, description and dynamic route");
        var sentPaths=new List<string>();var sentFrames=new List<byte[]>();var authorized=true;
        using var grpc=new BiliClient(backup,new Handler(async(req,ct)=>{sentPaths.Add(req.RequestUri!.AbsolutePath);sentFrames.Add(await req.Content!.ReadAsByteArrayAsync(ct));authorized&=req.Headers.TryGetValues("authorization",out var values)&&values.Single()=="identify_v1 fixture-access";var data=req.RequestUri.AbsolutePath.EndsWith("LikeList")?likes:reposts;var frame=new byte[data.Length+5];BinaryPrimitives.WriteInt32BigEndian(frame.AsSpan(1,4),data.Length);data.CopyTo(frame,5);return new(HttpStatusCode.OK){Content=new ByteArrayContent(frame)};}));
        await grpc.DynamicReactionsAsync("dyn-fixture",true,"41",2);await grpc.DynamicReactionsAsync("dyn-fixture",false,"next");Check(authorized&&sentPaths.SequenceEqual(new[]{"/bilibili.app.dynamic.v2.Dynamic/LikeList","/bilibili.app.dynamic.v2.Dynamic/RepostList"})&&sentFrames.All(x=>x[0]==0&&BinaryPrimitives.ReadInt32BigEndian(x.AsSpan(1,4))==x.Length-5),"dynamic reaction requests retain source gRPC service paths, metadata account and frame lengths");
        Check(sentFrames[0].AsSpan(5).SequenceEqual(new Wire().T(1,"dyn-fixture").N(4,41).N(5,2).Build())&&sentFrames[1].AsSpan(5).SequenceEqual(new Wire().T(1,"dyn-fixture").T(4,"next").N(6,1).Build()),"source reaction cursors/page and repost_general enum are encoded exactly");
        foreach(var errorCode in new[]{4101128,-400})
        {
            var nestedError=new Wire().N(1,errorCode).T(2,"fixture denied").Build();var status=new Wire().N(1,2).T(2,"UNKNOWN").B(3,new Wire().T(1,"type.googleapis.com/bilibili.rpc.Status").B(2,nestedError).Build()).Build();
            using var denied=new BiliClient(backup,new Handler((_,_)=>{var response=new HttpResponseMessage(HttpStatusCode.OK){Content=new ByteArrayContent([])};response.Headers.Add("grpc-status","2");response.Headers.Add("grpc-status-details-bin",Convert.ToBase64String(status).TrimEnd('='));return Task.FromResult(response);}));
            try{await denied.DynamicReactionsAsync("fixture",true);Check(false,"gRPC error must throw");}catch(BiliGrpcException ex){Check(ex.Status==2&&ex.Code==errorCode&&ex.Message=="fixture denied","source nested gRPC status preserves numeric business code and visible server error "+errorCode);}
        }
        var started=new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);var release=new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);var call=0;
        using var staleApi=new BiliClient(new(),new Handler(async(_,_)=>{var current=Interlocked.Increment(ref call);if(current==1){started.SetResult();await release.Task;}return Response("{\"offset\":\"end\",\"has_more\":false,\"items\":["+Item(current.ToString(),"fixture")+"]}");}));using var controller=new DynamicFeedController(staleApi,"all");var old=controller.LoadAsync(default);await started.Task;await controller.LoadAsync(default,true);release.SetResult();try{await old;}catch(OperationCanceledException){}
        Check(controller.Items.Single().Id=="2"&&controller.Ready&&!controller.Loading,"stale dynamic response cannot replace a refreshed controller generation");
        return failures;
    }
}
