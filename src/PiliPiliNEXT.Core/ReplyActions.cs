using System.Text.Json.Nodes;

namespace PiliPiliNEXT.Core;

public sealed partial class BiliClient
{
    public IReadOnlySet<long>? ReplyBlockedMids{get;set;}
    // http/video.dart::replyAdd; reply_new/view.dart::onCustomPublish.
    // A successful write without a decodable reply must never be retried automatically.
    public async Task<ReplyEntry?> PublishReplyAsync(long oid,int type,string message,ReplyEntry? replyTo=null,CancellationToken ct=default,IReadOnlyDictionary<string,long>? mentions=null,bool syncToDynamic=false)
    {
        if(string.IsNullOrWhiteSpace(message))throw new ArgumentException("评论内容不能为空。",nameof(message));
        var form=new Dictionary<string,string>{["oid"]=oid.ToString(),["type"]=type.ToString(),["message"]=replyTo is {Root:>0}?" 回复 @"+replyTo.Author.Name+" : "+message:message};
        if(replyTo is not null){form["root"]=replyTo.Id.ToString();form["parent"]=replyTo.Id.ToString();}
        var activeMentions=ComposerDraft.ActiveMentions(message,mentions);
        if(activeMentions.Count>0)form["at_name_to_mid"]=System.Text.Json.JsonSerializer.Serialize(activeMentions);
        if(syncToDynamic)form["sync_to_dynamic"]="1";
        var data=await PostAsync("/x/v2/reply/add",form,ct:ct);
        try
        {
            var published=DecodePublishedReply(data["reply"],oid,type,replyTo);
            if(published is not null)foreach(var pair in activeMentions)published.Content.Mentions.TryAdd(pair.Key,pair.Value);
            return published;
        }
        catch(InvalidOperationException){return null;}
        catch(FormatException){return null;}
    }
    // RequestUtils.replyCast: the web response uses rpid, uname, avatar, level_info and nested vip fields.
    public static ReplyEntry? DecodePublishedReply(JsonNode? node,long oid,int type,ReplyEntry? replyTo=null)
    {
        if(node is not JsonObject||node.Long("rpid")<=0||node["member"] is not JsonObject member||node["content"] is not JsonObject content||content["message"] is null)return null;
        var id=node.Long("rpid");var mid=node.Long("mid",member.Long("mid"));var root=node.Long("root",replyTo is null?0:replyTo.Root>0?replyTo.Root:replyTo.Id);
        var author=new ReplyAuthor(mid,member.Str("uname"),Json.ImageUrl(member.Str("avatar")),(int)member["level_info"].Long("current_level"),(int)member["vip"].Long("vipType"),(int)member["vip"].Long("vipStatus"),(int)member["official_verify"].Long("type",-1),Json.ImageUrl(member["pendant"].Str("image")),"","","","",0,0,false);
        var emotes=new Dictionary<string,ReplyEmote>();
        if(content["emote"] is JsonObject map)foreach(var pair in map)if(pair.Value is JsonObject e)emotes[pair.Key]=new(Json.ImageUrl(e.Str("url")),e["meta"].Long("size",1),e.Str("jump_url"),e.Str("text"));
        var mentions=new Dictionary<string,long>();
        if(replyTo is {Root:>0}&&replyTo.Author.Name.Length>0)mentions[replyTo.Author.Name]=replyTo.Mid;
        var text=new ReplyText(content.Str("message"),emotes,mentions,[],[],[],[]);
        var control=node["reply_control"];
        var flags=new ReplyFlags(node.Long("action"),node["up_action"].Bool("like"),node["up_action"].Bool("reply"),false,false,false,false,control.Str("location"),control.Str("sub_reply_entry_text"),control.Str("sub_reply_title_text"),control.Str("time_desc"),[]);
        return new(id,node.Long("oid",oid),(int)node.Long("type",type),mid,root,node.Long("parent",replyTo?.Id??0),node.Long("dialog"),node.Long("like"),node.Long("ctime"),node.Long("rcount",node.Long("count")),text,author,flags,[],null,[]);
    }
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
