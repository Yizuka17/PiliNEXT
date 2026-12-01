using System.Buffers.Binary;
using System.IO.Compression;
using System.Net.WebSockets;
using System.Text.Json.Nodes;
namespace PiliPiliNEXT.Core;

// Translation of lib/tcp/live.dart. Explicit packet size/decompression budget
// also handles concatenated packets and fragmented WebSocket messages.
public sealed record LivePacket(int Operation,JsonNode? Data);
public static class LiveWire
{
    public const int Limit=4*1024*1024;
    public static byte[] Encode(int operation,ReadOnlySpan<byte> payload,int sequence=1,int version=1)
    {
        if(payload.Length>Limit-16)throw new FormatException("直播包过大。");
        var bytes=new byte[16+payload.Length];BinaryPrimitives.WriteInt32BigEndian(bytes,bytes.Length);BinaryPrimitives.WriteUInt16BigEndian(bytes.AsSpan(4),16);BinaryPrimitives.WriteUInt16BigEndian(bytes.AsSpan(6),(ushort)version);BinaryPrimitives.WriteInt32BigEndian(bytes.AsSpan(8),operation);BinaryPrimitives.WriteInt32BigEndian(bytes.AsSpan(12),sequence);payload.CopyTo(bytes.AsSpan(16));return bytes;
    }
    public static byte[] Auth(long room,long uid,string token)=>Encode(7,System.Text.Encoding.UTF8.GetBytes(new JsonObject{["roomid"]=room,["uid"]=uid,["protover"]=3,["platform"]="web",["type"]=2,["key"]=token}.ToJsonString()));
    public static LivePacket[] Decode(ReadOnlySpan<byte> input)
    {
        var packets=new List<LivePacket>();var budget=Limit;
        Parse(input,0,packets,ref budget);return packets.ToArray();
    }
    private static void Parse(ReadOnlySpan<byte> input,int depth,List<LivePacket> output,ref int budget)
    {
        if(depth>4||input.Length>budget)throw new FormatException("直播包嵌套或体积超限。");budget-=input.Length;
        while(input.Length>0)
        {
            if(input.Length<16)throw new FormatException("直播包头不完整。");
            var size=BinaryPrimitives.ReadInt32BigEndian(input);var header=BinaryPrimitives.ReadUInt16BigEndian(input[4..]);var version=BinaryPrimitives.ReadUInt16BigEndian(input[6..]);var operation=BinaryPrimitives.ReadInt32BigEndian(input[8..]);
            if(header<16||size<header||size>input.Length)throw new FormatException("直播包长度无效。");
            var body=input.Slice(header,size-header);input=input[size..];
            if(version is 2 or 3)
            {
                using var source=new MemoryStream(body.ToArray(),false);using Stream decoder=version==2?new ZLibStream(source,CompressionMode.Decompress):new BrotliStream(source,CompressionMode.Decompress);
                using var expanded=new MemoryStream();var buffer=new byte[8192];int count;
                while((count=decoder.Read(buffer))>0){if(expanded.Length+count>budget)throw new FormatException("直播解压超限。");expanded.Write(buffer,0,count);}
                Parse(expanded.ToArray(),depth+1,output,ref budget);
            }
            else if((version is 0 or 1)&&(operation is 5 or 8))
            {
                try{if(JsonNode.Parse(body) is {} node)output.Add(new(operation,node));}catch(System.Text.Json.JsonException){}
                if(output.Count>4096)throw new FormatException("直播消息数超限。");
            }
        }
    }
}
public static class LiveSocket
{
    public static async Task RunAsync(long room,LiveRoomToken token,Action<LiveEvent> receive,Action<string> state,CancellationToken ct)
    {
        if(token.Token.Length==0||token.Servers.Length==0)throw new InvalidOperationException("没有可用的弹幕服务器。");
        foreach(var server in token.Servers)
        {
            ct.ThrowIfCancellationRequested();using var socket=new ClientWebSocket();socket.Options.SetRequestHeader("Origin","https://live.bilibili.com");
            using var stop=CancellationTokenSource.CreateLinkedTokenSource(ct);var cancel=stop.Token;Task heartbeat=Task.CompletedTask;var authenticated=false;
            try
            {
                using(var timeout=CancellationTokenSource.CreateLinkedTokenSource(cancel)){timeout.CancelAfter(TimeSpan.FromSeconds(10));await socket.ConnectAsync(server,timeout.Token);}
                await socket.SendAsync(new ArraySegment<byte>(LiveWire.Auth(room,token.User,token.Token)),WebSocketMessageType.Binary,true,cancel);
                var buffer=new byte[16384];using var message=new MemoryStream();
                while(socket.State==WebSocketState.Open)
                {
                    using var timeout=CancellationTokenSource.CreateLinkedTokenSource(cancel);timeout.CancelAfter(authenticated?TimeSpan.FromSeconds(90):TimeSpan.FromSeconds(15));
                    var part=await socket.ReceiveAsync(new ArraySegment<byte>(buffer),timeout.Token);
                    if(part.MessageType==WebSocketMessageType.Close)break;
                    if(message.Length+part.Count>LiveWire.Limit)throw new FormatException("直播消息过大。");
                    message.Write(buffer,0,part.Count);if(!part.EndOfMessage)continue;
                    if(part.MessageType==WebSocketMessageType.Binary)
                    {
                        foreach(var packet in LiveWire.Decode(message.ToArray()))
                        {
                            if(packet.Operation==8&&!authenticated)
                            {
                                if(packet.Data.Long("code",-1)!=0)throw new InvalidOperationException("弹幕认证失败。");
                                authenticated=true;state("已连接");heartbeat=Heartbeats(socket,cancel,stop);
                            }
                            else if(authenticated&&packet.Operation==5&&packet.Data is {} node)
                            {var value=LiveRoomPolicy.DecodeEvent(node);if(value is not null)receive(value);}
                        }
                    }
                    message.SetLength(0);
                }
            }
            catch(OperationCanceledException)when(ct.IsCancellationRequested){throw;}
            catch(Exception){/* try the next source-provided server */}
            finally{stop.Cancel();try{await heartbeat;}catch(OperationCanceledException){}catch(WebSocketException){}socket.Abort();}
            if(authenticated)state("连接断开");
        }
        throw new IOException("直播弹幕连接已断开。");
    }
    private static async Task Heartbeats(ClientWebSocket socket,CancellationToken ct,CancellationTokenSource stop)
    {
        try
        {
            using var timer=new PeriodicTimer(TimeSpan.FromSeconds(30));var sequence=1;
            while(await timer.WaitForNextTickAsync(ct))await socket.SendAsync(new ArraySegment<byte>(LiveWire.Encode(2,[],sequence++)),WebSocketMessageType.Binary,true,ct);
        }
        catch(OperationCanceledException)when(ct.IsCancellationRequested){}
        catch{stop.Cancel();}
    }
}
