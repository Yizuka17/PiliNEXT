using System.Text.Json.Nodes;
namespace PiliPiliNEXT.Core;

public sealed record PrivateMessage(long Sender,long Receiver,long Sequence,long Key,int Type,int Status,long Timestamp,string Content)
{
    public string DisplayText
    {
        get
        {
            if(Status==1||Type==5)return "[消息已撤回]";
            if(Type==2)return "[图片]";
            try{return JsonNode.Parse(Content).Str("content",Type==1?Content:"[非文本消息]");}
            catch(System.Text.Json.JsonException){return Type==1?Content:"[非文本消息]";}
        }
    }
}
public sealed record PrivateMessagePage(PrivateMessage[] Messages,bool HasMore,long MinSequence,long MaxSequence);
public sealed partial class BiliClient
{
    private const string ImService="/bilibili.im.interface.v1.ImInterface";
    public static byte[] EncodeMessagePage(long talker,int type,long before=0)=>new ProtoWriter().Number(1,talker).Number(2,type).Number(3,before).Number(5,20).String(7,"1").Build();
    public static byte[] EncodePrivateMessage(long sender,long receiver,string content,int type,long timestamp,string device)
        =>new ProtoWriter().Bytes(1,new ProtoWriter().Number(1,sender).Number(2,1).Number(3,receiver).Number(5,type).String(6,content).Number(8,timestamp).Number(16,1).Build()).String(5,device).Build();
    public static PrivateMessagePage DecodeMessagePage(ReadOnlySpan<byte> bytes)
    {
        var data=ProtoFields.Read(bytes);
        return new(data.Children(1).Select(x=>new PrivateMessage(x.Number(1),x.Number(3),x.Number(7),x.Number(11),(int)x.Number(5),(int)x.Number(12),x.Number(8),x.Text(6))).OrderBy(x=>x.Sequence).ToArray(),data.Number(2)!=0,data.Number(3),data.Number(4));
    }
    public async Task<PrivateMessagePage> PrivateMessagesAsync(long talker,int type=1,long before=0,CancellationToken ct=default)
        =>DecodeMessagePage(await GrpcUnaryAsync(ImService+"/SyncFetchSessionMsgs",EncodeMessagePage(talker,type,before),ct));
    private long RequireMessageAccount()
    {
        if(Incognito||!long.TryParse(_backup.Mid(),out var sender)||sender<=0||string.IsNullOrEmpty(_backup.AccountFor(0).Str("accessKey")))throw new InvalidOperationException("请先登录主账号并退出无痕模式。");
        return sender;
    }
    public async Task<PrivateMessage> SendPrivateMessageAsync(long receiver,string text,CancellationToken ct=default)
    {
        var sender=RequireMessageAccount();if(receiver<=0||string.IsNullOrWhiteSpace(text))throw new ArgumentException("请输入消息内容。");
        var content=new JsonObject{["content"]=text}.ToJsonString();var timestamp=DateTimeOffset.UtcNow.ToUnixTimeSeconds();
        var data=ProtoFields.Read(await GrpcUnaryAsync(ImService+"/SendMsg",EncodePrivateMessage(sender,receiver,content,1,timestamp,Guid.NewGuid().ToString()),ct));
        return new(sender,receiver,data.Number(6),data.Number(1),1,0,timestamp,content);
    }
    public async Task RecallPrivateMessageAsync(long receiver,PrivateMessage message,CancellationToken ct=default)
    {
        var sender=RequireMessageAccount();if(message.Sender!=sender||message.Key<=0||message.Status!=0)throw new InvalidOperationException("不能撤回该消息。");
        await GrpcUnaryAsync(ImService+"/SendMsg",EncodePrivateMessage(sender,receiver,message.Key.ToString(System.Globalization.CultureInfo.InvariantCulture),5,DateTimeOffset.UtcNow.ToUnixTimeSeconds(),Guid.NewGuid().ToString()),ct);
    }
    public async Task<long> TotalMessageUnreadAsync(CancellationToken ct=default)
        =>ProtoFields.Read(await GrpcUnaryAsync(ImService+"/GetTotalUnread",new ProtoWriter().Number(2,1).Build(),ct)).Number(4);
}
