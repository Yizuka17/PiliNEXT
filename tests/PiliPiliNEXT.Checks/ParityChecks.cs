using System.Text.Json.Nodes;
using PiliPiliNEXT.Core;
internal static class ParityChecks
{
    public static int Run()
    {
        var failures=0;void Check(bool value,string label){Console.WriteLine((value?"PASS ":"FAIL ")+label);if(!value)failures++;}
        Check(BiliClient.EncodeMessagePage(7,1,9).SequenceEqual(new byte[]{8,7,16,1,24,9,40,20,58,1,49}),"IM source pagination wire tags");
        var send=BiliClient.EncodePrivateMessage(1,2,"x",1,3,"d");
        Check(send.SequenceEqual(new byte[]{10,16,8,1,16,1,24,2,40,1,50,1,120,64,3,128,1,1,42,1,100}),"IM source send wire tags");
        var page=BiliClient.DecodeMessagePage(new byte[]{10,12,8,1,24,2,40,1,56,5,88,9,96,1,16,1,24,5});
        Check(page.HasMore&&page.MinSequence==5&&page.Messages.Single() is {Sender:1,Receiver:2,Sequence:5,Key:9,Status:1},"IM source response decode and recall state");
        var backup=new BackupDocument();backup.ImportSettings("""{"setting":{"blackMids":[3],"future":true},"video":{}}""");
        using var stream=new MemoryStream();ConfigArchive.Export(stream,backup,new JsonArray(JsonValue.Create("fixture")),"0.1.17.0");stream.Position=0;
        var archive=ConfigArchive.Read(stream);Check(archive.Blacklist?.Count==1&&archive.Search?[0]?.ToString()=="fixture"&&archive.Unsupported.Length==0&&archive.Settings is not null&&JsonNode.DeepEquals(JsonNode.Parse(archive.Settings),JsonNode.Parse(backup.ExportSettings())),"source ZIP metadata, settings, blacklist and search roundtrip");
        var draft=new DynamicDraft("hi @fixture [emoji]","title",false,2,1500,new Dictionary<string,long>{{"fixture",7}},new HashSet<string>{"[emoji]"});
        var payload=DynamicPublishing.Payload(draft,"123",1000,1234)["dyn_req"]!;
        Check(payload["option"].Long("up_choose_comment")==1&&payload["option"].Long("timer_pub_time")==1500&&payload["content"].Str("title")=="title"&&payload["content"]?["contents"].Items().Any(x=>x.Long("type")==2&&x.Str("biz_id")=="7")==true&&payload["content"]?["contents"].Items().Any(x=>x.Long("type")==9)==true,"source dynamic content nodes, timer and reply permissions");
        try{DynamicPublishing.Payload(draft with{Private=true},"123",1000,1234);Check(false,"reject private scheduled dynamic");}catch(ArgumentException){Check(true,"reject private scheduled dynamic");}
        return failures;
    }
}
