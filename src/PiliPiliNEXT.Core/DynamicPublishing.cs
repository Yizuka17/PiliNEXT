using System.Text.Json.Nodes;
namespace PiliPiliNEXT.Core;
public sealed record DynamicDraft(string Text,string Title,bool Private,int ReplyOption,long? PublishTime,IReadOnlyDictionary<string,long> Mentions,IReadOnlySet<string> Emotes,long? VoteId=null,string VoteTitle="");
public static class DynamicPublishing
{
    public static JsonArray Contents(DynamicDraft draft)
    {
        var nodes=new JsonArray();var buffer=new System.Text.StringBuilder();
        var voteTokens=draft.VoteId is >0&&draft.VoteTitle.Length>0?new[]{(Token:" "+draft.VoteTitle+" ",Type:4,Id:draft.VoteId.Value.ToString(System.Globalization.CultureInfo.InvariantCulture))}:Array.Empty<(string Token,int Type,string Id)>();
        var voteEmitted=false;
        var tokens=ComposerDraft.ActiveMentions(draft.Text,draft.Mentions).Select(x=>(Token:"@"+x.Key,Type:2,Id:x.Value.ToString(System.Globalization.CultureInfo.InvariantCulture)))
            .Concat(draft.Emotes.Where(x=>x.Length>0).Select(x=>(Token:x,Type:9,Id:""))).Concat(voteTokens).OrderByDescending(x=>x.Token.Length).ToArray();
        void Add(string value,int type,string id)=>nodes.Add(new JsonObject{["raw_text"]=value,["type"]=type,["biz_id"]=id});
        void Flush(){if(buffer.Length>0){Add(buffer.ToString(),1,"");buffer.Clear();}}
        for(var i=0;i<draft.Text.Length;)
        {
            var matched=false;
            foreach(var token in tokens)
            {
                if(token.Type==4&&voteEmitted||!draft.Text.AsSpan(i).StartsWith(token.Token,StringComparison.Ordinal))continue;
                var end=i+token.Token.Length;
                if(token.Type==2&&end<draft.Text.Length&&!char.IsWhiteSpace(draft.Text[end])&&!char.IsPunctuation(draft.Text[end]))continue;
                Flush();Add(token.Type==4?draft.VoteTitle:token.Token,token.Type,token.Id);if(token.Type==4){voteEmitted=true;Add(" ",1,"");}i=end;matched=true;break;
            }
            if(!matched)buffer.Append(draft.Text[i++]);
        }
        Flush();return nodes;
    }
    public static JsonObject Payload(DynamicDraft draft,string account,long timestamp,int nonce)
    {
        if(string.IsNullOrWhiteSpace(draft.Text))throw new ArgumentException("请输入动态内容。");
        if(draft.Private&&draft.PublishTime.HasValue)throw new ArgumentException("仅自己可见的动态不能定时发布。");
        if(draft.ReplyOption is <0 or >2)throw new ArgumentOutOfRangeException(nameof(draft));
        var content=new JsonObject{["contents"]=Contents(draft)};if(draft.Title.Length>0)content["title"]=draft.Title;
        var option=new JsonObject();if(draft.Private)option["private_pub"]=1;
        if(draft.PublishTime is {} time){if(time<timestamp+360||time>timestamp+7*86400+86400)throw new ArgumentException("定时发布至少选择6分钟之后，最多7天内。");option["timer_pub_time"]=time;}
        if(draft.ReplyOption==1)option["close_comment"]=1;else if(draft.ReplyOption==2)option["up_choose_comment"]=1;
        return new(){["dyn_req"]=new JsonObject{["content"]=content,["option"]=option,["scene"]=1,["attach_card"]=null,["upload_id"]=$"{account}_{timestamp}_{nonce}",["meta"]=new JsonObject{["app_meta"]=new JsonObject{["from"]="create.dynamic.web",["mobi_app"]="web"}}}};
    }
}
public sealed partial class BiliClient
{
    public Task<JsonNode> PublishDynamicAsync(DynamicDraft draft,CancellationToken ct=default)
    {
        if(Incognito||!HasMainAccount)throw new InvalidOperationException("请先登录并退出无痕模式。");
        return PostJsonAsync("/x/dynamic/feed/create/dyn",DynamicPublishing.Payload(draft,_backup.Mid(),DateTimeOffset.UtcNow.ToUnixTimeSeconds(),Random.Shared.Next(1000,10000)),ct,query:new(){["platform"]="web",["x-bili-device-req-json"]="{\"platform\": \"web\", \"device\": \"pc\"}",["x-bili-web-req-json"]="{\"spm_id\": \"333.999\"}"});
    }
}
