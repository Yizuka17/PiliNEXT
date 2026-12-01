using System.IO.Compression;
using System.Text;
using System.Text.Json.Nodes;
using PiliPiliNEXT.Core;
internal static class LiveChecks
{
    public static int Run()
    {
        var failures=0;void Check(bool value,string label){Console.WriteLine((value?"PASS ":"FAIL ")+label);if(!value)failures++;}
        var auth=LiveWire.Auth(12,34,"fixture");Check(auth[3]==auth.Length&&auth[5]==16&&auth[11]==7&&Encoding.UTF8.GetString(auth[16..]).Contains("\"protover\":3"),"source live authentication header and protocol");
        var heart=LiveWire.Encode(2,[],7);Check(heart.Length==16&&heart[11]==2&&heart[15]==7,"source heartbeat sequence");
        var a=LiveWire.Encode(5,Encoding.UTF8.GetBytes("""{"cmd":"DANMU_MSG:4:0","info":[[0,1,25,16777215],"hello",[42,"fixture"]]}"""),version:0);
        var b=LiveWire.Encode(5,Encoding.UTF8.GetBytes("""{"cmd":"WATCHED_CHANGE","data":{"text_large":"100人看过"}}"""),version:0);
        var payload=a.Concat(b).ToArray();
        foreach(var version in new[]{2,3})
        {
            using var compressed=new MemoryStream();
            using(Stream encoder=version==2?new ZLibStream(compressed,CompressionMode.Compress,true):new BrotliStream(compressed,CompressionMode.Compress,true))encoder.Write(payload);
            var decoded=LiveWire.Decode(LiveWire.Encode(5,compressed.ToArray(),version:version));
            Check(decoded.Length==2&&LiveRoomPolicy.DecodeEvent(decoded[0].Data!) is {Kind:"chat",Mid:42,Name:"fixture",Text:"hello"}&&LiveRoomPolicy.DecodeEvent(decoded[1].Data!)?.Text=="100人看过","source compressed live messages "+version);
        }
        try{LiveWire.Decode(a[..10]);Check(false,"reject truncated live header");}catch(FormatException){Check(true,"reject truncated live header");}
        var room=LiveRoomPolicy.DecodeStreams(JsonNode.Parse("""{"room_id":12,"uid":34,"live_status":1,"playurl_info":{"playurl":{"stream":[{"protocol_name":"http_hls","format":[{"format_name":"fmp4","codec":[{"codec_name":"avc","current_qn":400,"accept_qn":[400,80],"base_url":"/a.m3u8","url_info":[{"host":"https://fixture.invalid","extra":"?x=1"},{"host":"https://fixture2.invalid","extra":"?x=2"}]}]}]}]}}}""")!);
        Check(room.RoomId==12&&LiveRoomPolicy.Choose(room,["http_hls","fmp4","avc"],1) is {Index:1,Quality:400}&&room.Lines[0].Qualities.SequenceEqual(new[]{400,80}),"source live stream hierarchy and CDN selection");
        Check(LiveRoomPolicy.Servers(JsonNode.Parse("""{"host_list":[{"host":"broadcastlv.chat.bilibili.com","wss_port":443},{"host":"evil.invalid","wss_port":443}]}""")!).Length==1,"live authentication token only sent to allowed websocket servers");
        var history=LiveRoomPolicy.DecodePrefetch(JsonNode.Parse("""{"room":[{"user":{"uid":42,"base":{"name":"fixture"}},"text":"previous"}]}""")!);
        Check(history.Length==1&&history[0] is {Kind:"history",Mid:42,Name:"fixture",Text:"previous"},"source live prefetch decode without replay as scrolling overlay");
        return failures;
    }
}
