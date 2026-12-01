namespace PiliPiliNEXT.Core;

public sealed partial class BiliClient
{
    public IReadOnlySet<long>? ReplyBlockedMids{get;set;}
    // video/reply/widgets/zan_grpc.dart::onLikeReply,onHateReply: opposing reactions
    // are exclusive and only an acknowledged write changes the local immutable row.
    public async Task<ReplyEntry> ReactToReplyAsync(ReplyEntry item,bool dislike,CancellationToken ct=default)
    {
        var previous=item.Flags.Action;var selected=previous==(dislike?2:1);
        await PostAsync(dislike?"/x/v2/reply/hate":"/x/v2/reply/action",new(){["type"]=item.Type.ToString(),["oid"]=item.Oid.ToString(),["rpid"]=item.Id.ToString(),["action"]=selected?"0":"1"},ct:ct);ct.ThrowIfCancellationRequested();
        var delta=dislike?previous==1?-1:0:previous==1?-1:1;return item with{Likes=Math.Max(0,item.Likes+delta),Flags=item.Flags with{Action=selected?0:dislike?2:1}};
    }
    public Task<System.Text.Json.Nodes.JsonNode> DeleteReplyAsync(ReplyEntry item,CancellationToken ct=default)=>PostAsync("/x/v2/reply/del",new(){["type"]=item.Type.ToString(),["oid"]=item.Oid.ToString(),["rpid"]=item.Id.ToString()},ct:ct);
    public Task<System.Text.Json.Nodes.JsonNode> PinReplyAsync(ReplyEntry item,CancellationToken ct=default)=>PostAsync("/x/v2/reply/top",new(){["type"]=item.Type.ToString(),["oid"]=item.Oid.ToString(),["rpid"]=item.Id.ToString(),["action"]=item.Flags.IsUpTop?"0":"1"},ct:ct);
    public async Task<ReplyEntry> TranslateReplyAsync(ReplyEntry item,CancellationToken ct=default)
    {
        if(item.Flags.ShowTranslation)return item with{Flags=item.Flags with{ShowTranslation=false}};
        if(item.Translation is not null)return item with{Flags=item.Flags with{ShowTranslation=true}};
        var request=new ProtoWriter().Number(1,item.Type).Number(2,item.Oid).PackedNumbers(3,[item.Id]);
        var data=ProtoFields.Read(await GrpcUnaryAsync("/bilibili.main.community.reply.v1.Reply/TranslateReply",request.Build(),ct));
        var match=data.Children(1).FirstOrDefault(x=>x.Number(1)==item.Id);if(match is not null){var budget=0;var translated=ReadReply(match.Bytes(2),0,ref budget);if(translated.Translation is {} text)return item with{Translation=text,Flags=item.Flags with{ShowTranslation=true}};}
        throw new InvalidOperationException("翻译失败。");
    }
}
