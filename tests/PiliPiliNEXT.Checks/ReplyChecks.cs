using System.Buffers.Binary;
using System.Net;
using System.Text;
using PiliPiliNEXT.Core;

internal static class ReplyChecks
{
    private sealed class Wire
    {
        private readonly MemoryStream _bytes=new();private void V(ulong v){while(v>=128){_bytes.WriteByte((byte)(v|128));v>>=7;}_bytes.WriteByte((byte)v);}
        internal Wire N(int tag,long value){V((ulong)(tag<<3));V(unchecked((ulong)value));return this;}
        internal Wire B(int tag,byte[] value){V((ulong)(tag<<3|2));V((ulong)value.Length);_bytes.Write(value);return this;}
        internal Wire T(int tag,string value)=>B(tag,Encoding.UTF8.GetBytes(value));
        internal Wire D(int tag,double value){V((ulong)(tag<<3|1));var data=new byte[8];BinaryPrimitives.WriteInt64LittleEndian(data,BitConverter.DoubleToInt64Bits(value));_bytes.Write(data);return this;}
        internal byte[] Build()=>_bytes.ToArray();
    }
    private sealed class Handler(Func<HttpRequestMessage,CancellationToken,Task<HttpResponseMessage>> send):HttpMessageHandler
    {protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,CancellationToken ct)=>send(request,ct);}
    private static HttpResponseMessage Response(byte[] payload){var frame=new byte[payload.Length+5];BinaryPrimitives.WriteInt32BigEndian(frame.AsSpan(1,4),payload.Length);payload.CopyTo(frame,5);return new(HttpStatusCode.OK){Content=new ByteArrayContent(frame)};}
    private static byte[] Entry(long id,string text="fixture",bool child=false,byte[]? customContent=null)
    {
        var author=new Wire().N(1,5).T(2,"fixture author").T(4,"//fixture/face").N(5,6).N(7,2).N(8,1).N(6,-1).T(11,"//fixture/pendant").Build();
        var control=new Wire().N(1,1).N(2,1).T(20,"共3条回复").T(21,"楼中楼").T(25,"IP属地：测试").N(12,id==10?1:0).Build();
        var row=new Wire().N(2,id).N(3,170001).N(4,1).N(5,5).N(6,child?10:0).N(7,child?10:0).N(8,child?30:0).N(9,8).N(10,123).N(11,child?0:3).B(12,customContent??new Wire().T(1,text).Build()).B(13,author).B(14,control);
        if(!child)row.B(1,Entry(id+1,"child",true));return row.Build();
    }
    private static byte[] MainPage(long id=20,long next=2,bool end=false)
    {return new Wire().B(1,new Wire().N(1,next).N(4,end?1:0).N(5,3).Build()).B(2,Entry(id)).B(4,Entry(10,"pinned")).B(3,new Wire().N(1,5).N(16,42).N(13,1).T(14,"仅关注可发").T(17,"评论").Build()).Build();}
    public static async Task<int> RunAsync()
    {
        var failures=0;void Check(bool pass,string name){Console.WriteLine((pass?"PASS ":"FAIL ")+name);if(!pass)failures++;}
        var data=BiliClient.DecodeReplyPage(MainPage());var row=data.Items.Single();Check(data is {Next:2,End:false,Sort:ReplySort.Hot,Subject.Count:42,Subject.UpMid:5,Subject.InputDisabled:true}&&data.UpTop?.Id==10,"source gRPC main reply cursor, count, composer permissions and pinned entry are preserved");
        Check(row is {Id:20,Oid:170001,Type:1,Mid:5,Likes:8,ChildCount:3,Author.Level:6,Author.VipType:2,Author.VipStatus:1}&&row.Author.Face=="https://fixture/face"&&row.Flags is {Action:1,UpLiked:true,Location:"IP属地：测试",SubEntry:"共3条回复"}&&row.Replies.Single() is {Root:10,Parent:10,Dialog:30},"source reply author, like state, location, child text and nested reply identities survive wire decoding");
        var picture=new Wire().T(1,"//fixture/image").D(2,800).D(3,600).Build();var emote=new Wire().N(1,2).T(2,"//fixture/emote").T(3,"https://fixture/emote-info").Build();var urls=new Wire().T(1,"fixture link").T(4,"bilibili://video/1").T(13,"https://fixture/link").B(10,new Wire().N(5,1).Build()).Build();
        var content=new Wire().T(1,"@name [ok] fixture").B(7,new Wire().T(1,"name").N(2,8).Build()).B(3,new Wire().T(1,"[ok]").B(2,emote).Build()).B(5,new Wire().T(1,"https://fixture/link").B(2,urls).Build()).B(9,picture).Build();
        var rich=BiliClient.DecodeReplyPage(new Wire().B(2,Entry(20,customContent:content)).Build()).Items.Single().Content;Check(rich.Mentions["name"]==8&&rich.Emotes["[ok]"] is {Size:2,Url:"https://fixture/emote"}&&rich.Pictures.Single() is {Width:800,Height:600}&&rich.Urls.Values.Single().Goods,"reply emote/mention/link maps and double-precision picture sizes retain source data");
        var root=Entry(30);var children=BiliClient.DecodeReplyPage(new Wire().B(3,root).B(8,new Wire().T(1,"next-offset").Build()).B(1,new Wire().N(4,0).Build()).Build(),1);Check(children.Root?.Id==30&&children.Items.Single().Id==31&&children.NextOffset=="next-offset","source child reply page keeps root and pagination offset separate from child collection");
        var dialog=BiliClient.DecodeReplyPage(new Wire().B(3,Entry(40)).B(5,new Wire().T(1,"dialog-offset").Build()).B(1,new Wire().N(4,1).Build()).Build(),2);Check(dialog.Root is null&&dialog.Items.Single().Id==40&&dialog.NextOffset=="dialog-offset"&&dialog.End,"source conversation page preserves its independent rows and end cursor");
        var backup=new BackupDocument();backup.ImportAccounts("""{"1":{"cookies":{"DedeUserID":"1"},"accessKey":"fixture-main","type":[0]},"2":{"cookies":{"DedeUserID":"2"},"accessKey":"fixture-record","type":[1]}}""");var paths=new List<string>();var frames=new List<byte[]>();var mainRole=true;
        using var api=new BiliClient(backup,new Handler(async(request,ct)=>{paths.Add(request.RequestUri!.AbsolutePath);frames.Add((await request.Content!.ReadAsByteArrayAsync(ct))[5..]);mainRole&=request.Headers.GetValues("authorization").Single()=="identify_v1 fixture-main";return Response(request.RequestUri.AbsolutePath.EndsWith("MainList")?MainPage():new Wire().B(3,Entry(30)).B(8,new Wire().T(1,"next").Build()).Build());}));
        await api.MainRepliesAsync(170001,1,ReplySort.Time,3,99);await api.ChildRepliesAsync(170001,1,10,ReplySort.Hot,"offset",11);await api.ReplyConversationAsync(170001,1,10,30,"dialog");
        Check(mainRole&&paths.SequenceEqual(new[]{"/bilibili.main.community.reply.v1.Reply/MainList","/bilibili.main.community.reply.v1.Reply/DetailList","/bilibili.main.community.reply.v1.Reply/DialogList"}),"all source reply services retain the main-account gRPC metadata role");
        Check(frames[0].SequenceEqual(new Wire().N(1,170001).N(2,1).B(3,new Wire().N(1,3).N(4,2).Build()).N(6,99).Build()),"source main reply request uses nested cursor mode/next and root location without obsolete pagination");
        Check(frames[1].SequenceEqual(new Wire().N(1,170001).N(2,1).N(3,10).N(4,11).N(7,3).B(8,new Wire().T(2,"offset").Build()).Build())&&frames[2].SequenceEqual(new Wire().N(1,170001).N(2,1).N(3,10).N(4,30).B(6,new Wire().T(2,"dialog").Build()).Build()),"child and conversation requests preserve distinct pagination tags, root/dialog and reply location");
        var settings=new BackupDocument();settings.Set("blockAtOnlyReply",true);var mentionText=new ReplyText("@name\n @other",[],new(){["name"]=8,["other"]=9},[],[],[],[]);var mention=row with{Content=mentionText};var filter=new ReplyFilter(settings);Check(filter.Remove(mention)&&filter.Remove(mention with{Root=10,Parent=11,Content=mentionText with{Message="回复name: @name @other"}})&&!filter.Remove(mention with{Content=mentionText with{Message="@name hello"}}),"source mention-only reply filter preserves token boundaries and nested-reply prefix handling");
        Check(!filter.Remove(mention with{Content=mentionText with{Emotes=new(){["[ok]"]=new("",1,"","")}}})&&!filter.Remove(mention with{Content=mentionText with{Pictures=[new("",1,1)]}}),"source mention-only filter exempts emotes and pictures");
        settings.Set("antiGoodsReply",true);Check(new ReplyFilter(settings).Remove(row with{Content=rich}),"source goods filter reads link extra metadata rather than matching all ordinary URLs");
        settings.Set("blockReplyAtCount",2);Check(new ReplyFilter(settings).Remove(mention),"source reply mention-count threshold is inclusive");settings.Set("banWordForReply","BLOCKED");Check(new ReplyFilter(settings).Remove(row with{Content=row.Content with{Message="blocked"}})&&new ReplyFilter(new(),new HashSet<long>{5}).Remove(row),"source reply keyword filter is case-insensitive and blocked member IDs are retained");
        using var controller=new ReplyController(api,170001);await controller.LoadAsync(default);await controller.LoadAsync(default);Check(controller.Items.Select(x=>x.Id).SequenceEqual(new long[]{10,20})&&controller.Ready&&!controller.Loading&&!controller.HasMore,"reply controller prepends source pinned entry once, deduplicates and stops an unchanged cursor");
        await controller.ChangeSortAsync(ReplySort.Time);Check(controller.Sort==ReplySort.Time&&controller.Items[0].Id==10&&controller.Items.Count==2,"source reply sort refresh resets cursor and restores pinned ordering");
        var started=new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);var release=new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);var calls=0;
        using var staleApi=new BiliClient(backup,new Handler(async(_,_)=>{var call=Interlocked.Increment(ref calls);if(call==1){started.SetResult();await release.Task;}return Response(MainPage(call==1?21:22));}));using var stale=new ReplyController(staleApi,170001);var old=stale.LoadAsync(default);await started.Task;await stale.LoadAsync(default,true);release.SetResult();try{await old;}catch(OperationCanceledException){}Check(stale.Items.Any(x=>x.Id==22)&&stale.Items.All(x=>x.Id!=21)&&!stale.Loading,"stale reply page cannot replace a refreshed comment controller");
        var picked=BiliClient.DecodeComposerEmotes(System.Text.Json.Nodes.JsonNode.Parse("""{"packages":[{"text":"emoji","type":1,"emote":[{"text":"[ok]","url":"//fixture/emote"}]},{"text":"text","type":4,"emote":[{"text":"(=^.^=)","url":"//fixture/not-used"}]}]}""")!);
        Check(picked.Count==2&&picked[0].Emotes.Single().IsImage&&!picked[1].Emotes.Single().IsImage,"source emoji packages distinguish text from image tokens");
        var users=BiliClient.DecodeComposerMentions(System.Text.Json.Nodes.JsonNode.Parse("""{"groups":[{"group_name":"关注","items":[{"uid":"5","name":"fixture","face":"//fixture/avatar"},{"uid":"5","name":"fixture","face":"//fixture/avatar"}]}]}""")!);
        Check(users.Count==1&&users[0] is {Mid:5,Group:"关注"},"source mention search preserves user id and group while deduplicating");
        Check(ComposerDraft.ActiveMentions("@name2 @other ",new Dictionary<string,long>{{"name",1},{"other",2}}).Keys.SequenceEqual(new[]{"other"}),"deleted or partial mention tokens are not submitted");
        var forms=new List<string>();
        using var publishApi=new BiliClient(backup,new Handler(async(request,ct)=>
        {
            forms.Add(await request.Content!.ReadAsStringAsync(ct));
            return new HttpResponseMessage(HttpStatusCode.OK){Content=new StringContent("""{"code":0,"data":{"reply":{"rpid":77,"oid":170001,"type":1,"mid":1,"root":0,"parent":0,"ctime":123,"member":{"uname":"fixture","avatar":"//fixture/face","level_info":{"current_level":6},"vip":{"vipType":2,"vipStatus":1}},"content":{"message":"new comment"}}}}""")};
        }));
        var posted=await publishApi.PublishReplyAsync(170001,1,"new comment");
        Check(posted is {Id:77,Author.Name:"fixture",Author.Level:6,Content.Message:"new comment"}&&!forms[0].Contains("root=")&&!forms[0].Contains("parent=")&&!forms[0].Contains("plat="),"plain source reply request omits root/parent and decodes the acknowledged web reply");
        var child=row.Replies.Single();await publishApi.PublishReplyAsync(170001,1,"nested",child);
        Check(forms[1].Contains("root="+child.Id)&&forms[1].Contains("parent="+child.Id)&&System.Net.WebUtility.UrlDecode(forms[1]).Contains("message= 回复 @"+child.Author.Name+" : nested"),"nested reply preserves the upstream reply target and message prefix");
        await publishApi.PublishReplyAsync(170001,1,"@fixture hello",mentions:new Dictionary<string,long>{{"fixture",5},{"removed",6}},syncToDynamic:true);
        Check(System.Net.WebUtility.UrlDecode(forms[2]).Contains("at_name_to_mid={\"fixture\":5}")&&forms[2].Contains("sync_to_dynamic=1")&&!forms[2].Contains("removed"),"source publish form includes selected mention IDs and explicit dynamic sync only");
        if(posted is {} sent)
        {
            Check(controller.InsertPublished(sent)&&controller.Items[1].Id==77&&!controller.InsertPublished(sent),"new root reply is inserted after the pinned row and counted only once");
            var parent=controller.Items.First(x=>x.Id==20);var nested=sent with{Id=78,Root=parent.Id,Parent=parent.Id};
            Check(controller.InsertPublished(nested,parent)&&controller.Items.First(x=>x.Id==20).ChildCount==parent.ChildCount+1&&!controller.InsertPublished(nested,parent),"acknowledged child reply updates the parent preview and count without duplicates");
            var count=controller.LastPage!.Subject.Count;controller.Remove(nested.Id);controller.Remove(nested.Id);Check(controller.Items.First(x=>x.Id==20).ChildCount==parent.ChildCount&&controller.LastPage.Subject.Count==count-1,"confirmed delete adjusts reply preview and subject count exactly once");
        }
        return failures;
    }
}
