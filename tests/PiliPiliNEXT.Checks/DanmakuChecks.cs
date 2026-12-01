using System.Buffers.Binary;
using System.IO.Compression;
using System.Net;
using System.Text;
using PiliPiliNEXT.Core;

internal static class DanmakuChecks
{
    private sealed class Handler(Func<HttpRequestMessage,CancellationToken,Task<HttpResponseMessage>> send):HttpMessageHandler
    {protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,CancellationToken ct)=>send(request,ct);}
    private sealed class Clock:TimeProvider{internal DateTimeOffset Current=DateTimeOffset.UtcNow;public override DateTimeOffset GetUtcNow()=>Current;}
    private static byte[] Varint(ulong value){var bytes=new List<byte>();while(value>=128){bytes.Add((byte)(value|128));value>>=7;}bytes.Add((byte)value);return bytes.ToArray();}
    private static byte[] Number(int field,ulong value)=>Varint((ulong)(field<<3)).Concat(Varint(value)).ToArray();
    private static byte[] Bytes(int field,byte[] value)=>Varint((ulong)((field<<3)|2)).Concat(Varint((ulong)value.Length)).Concat(value).ToArray();
    private static byte[] Text(int field,string value)=>Bytes(field,Encoding.UTF8.GetBytes(value));
    private static byte[] Payload()=>Bytes(1,Number(1,77).Concat(Number(2,1234)).Concat(Number(3,5)).Concat(Number(5,0x123456)).Concat(Text(6,"fixture-hash")).Concat(Text(7,"弹幕fixture")).Concat(Number(9,8)).Concat(Number(24,1)).Concat(Text(23,"unknown-extra")).ToArray());
    private static HttpResponseMessage Response(bool compressed=false)
    {
        var proto=Payload();if(compressed){using var output=new MemoryStream();using(var gzip=new GZipStream(output,CompressionLevel.Fastest,true))gzip.Write(proto);proto=output.ToArray();}
        var frame=new byte[proto.Length+5];frame[0]=compressed?(byte)1:(byte)0;BinaryPrimitives.WriteInt32BigEndian(frame.AsSpan(1,4),proto.Length);proto.CopyTo(frame,5);var response=new HttpResponseMessage(HttpStatusCode.OK){Content=new ByteArrayContent(frame)};response.Headers.TryAddWithoutValidation("grpc-status","0");return response;
    }
    public static async Task<int> RunAsync()
    {
        var failures=0;void Check(bool condition,string label){Console.WriteLine((condition?"PASS ":"FAIL ")+label);if(!condition)failures++;}
        var item=BiliClient.DecodeDanmakuSegment(Payload()).Single();Check(item is {Time:1.234,Id:77,Mode:5,Color:0x123456,Weight:8,UserHash:"fixture-hash",Colorful:1},"source protobuf decoder retains timing, type, identity, weight and premium metadata");
        try{BiliClient.DecodeDanmakuSegment(new byte[]{10,10,8});Check(false,"reject truncated protobuf");}catch(FormatException){Check(true,"truncated protobuf fails without partial state");}
        var backup=new BackupDocument();backup.ImportAccounts("""{"123":{"cookies":{"DedeUserID":"123"},"accessKey":"fixture-token","buvid":"fixture-buvid","type":[0]}}""");
        var sent=false;using var api=new BiliClient(backup,new Handler(async(req,ct)=>
        {
            var bytes=await req.Content!.ReadAsByteArrayAsync(ct);sent=req.Method==HttpMethod.Post&&req.RequestUri!.AbsolutePath.EndsWith(".DM/DmSegMobile")&&bytes[0]==0&&bytes.AsSpan(5).SequenceEqual(new byte[]{16,99,24,1,32,2})&&req.Headers.GetValues("authorization").Single()=="identify_v1 fixture-token"&&req.Headers.Contains("x-bili-metadata-bin");return Response(true);
        }));
        var segment=await api.DanmakuSegmentAsync(99,2);Check(sent&&segment.Single().Id==77,"gRPC frame, source request tags, main-account metadata and gzip response are translated");
        var calls=0;using var cacheApi=new BiliClient(new(),new Handler((_,_)=>{calls++;return Task.FromResult(Response());}));using var cache=new DanmakuSegments(cacheApi);cache.Reset(99);
        await cache.EnsureAsync(0);await cache.EnsureAsync(1);Check(calls==1&&cache.CachedSegments==1,"danmaku segment cache avoids requests on every playback tick");
        await cache.EnsureAsync(351);Check(calls==2&&cache.CachedSegments==2,"danmaku prefetches the next six-minute segment near its boundary");
        await cache.EnsureAsync(360);Check(calls==2,"segment transition reuses prefetched response");
        for(var i=2;i<10;i++)await cache.EnsureAsync(i*360);Check(cache.CachedSegments<=3,"danmaku segment cache remains bounded when seeking through a long video");
        var merged=DanmakuSegments.Prepare(new[]{new Danmaku(1,1,0,"same"),new Danmaku(2,5,0,"same"),new Danmaku(361,1,0,"same"),new Danmaku(3,1,0,"same",UserHash:"self")},true,"self");
        Check(merged.Count==3&&merged[0].Count==2&&merged.Any(x=>x.UserHash=="self"&&x.Count==1),"source segment-local merge retains first item, count and self-sent exemption");
        Check(DanmakuSegments.UserHash("123456789")=="cbf43926","danmaku self identity matches source CRC32");
        var started=new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);var release=new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        using var delayedApi=new BiliClient(new(),new Handler(async(_,_)=>{started.SetResult();await release.Task;return Response();}));using var delayed=new DanmakuSegments(delayedApi);delayed.Reset(1);var pending=delayed.EnsureAsync(0);await started.Task;delayed.Reset(2);release.SetResult();try{await pending;}catch(OperationCanceledException){}
        Check(delayed.CachedSegments==0,"stale danmaku response cannot populate the next video's cache");
        var retryClock=new Clock();var attempts=0;using var failedApi=new BiliClient(new(),new Handler((_,_)=>{attempts++;return Task.FromResult(new HttpResponseMessage(HttpStatusCode.ServiceUnavailable));}));using var failed=new DanmakuSegments(failedApi,retryClock);failed.Reset(99);
        try{await failed.EnsureAsync(0);}catch(HttpRequestException){}await failed.EnsureAsync(1);Check(attempts==1,"failed danmaku request backs off instead of retrying every playback tick");
        retryClock.Current=retryClock.Current.AddSeconds(6);try{await failed.EnsureAsync(2);}catch(HttpRequestException){}Check(attempts==2,"failed danmaku segment becomes retryable after backoff");
        var filters=new DanmakuRuleSet(new[]{new DanmakuRule(1,0,"Case"),new DanmakuRule(2,1,"/HEL+O/"),new DanmakuRule(3,2,"blocked-user")});
        Check(filters.Removes(new(0,1,0,"Case text"))&&!filters.Removes(new(0,1,0,"case text"))&&filters.Removes(new(0,1,0,"hello")),"danmaku keyword/regex matching preserves source case and slash semantics");
        var own=new Danmaku(0,1,0,"hello",UserHash:"self");Check(DanmakuSegments.Prepare(new[]{own,own with{UserHash="blocked-user"}},false,"self",filters).SequenceEqual(new[]{own}),"danmaku filtering preserves source self-sent exemption");
        var ruleRequests=new List<(string Path,string Body)>();var failRuleDelete=true;using var ruleApi=new BiliClient(backup,new Handler(async(req,ct)=>
        {
            ruleRequests.Add((req.RequestUri!.AbsolutePath,req.Content is null?"":await req.Content.ReadAsStringAsync(ct)));
            var code=req.Method==HttpMethod.Post&&req.RequestUri.AbsolutePath.EndsWith("/del")&&failRuleDelete?-400:0;
            return new(HttpStatusCode.OK){Content=new StringContent("{\"code\":"+code+",\"message\":\"fixture\",\"data\":{\"rule\":[{\"id\":1,\"type\":0,\"filter\":\"fixture\"}]}}",Encoding.UTF8,"application/json")};
        }));
        var rules=new DanmakuRuleController(ruleApi);await rules.LoadAsync(default);try{await rules.DeleteAsync(rules.Rules[0],default);}catch(BiliApiException){}
        Check(rules.Rules.Count==1,"failed rule deletion retains source list state");
        failRuleDelete=false;await rules.DeleteAsync(rules.Rules[0],default);Check(rules.Rules.Count==0&&ruleRequests[^1].Body.Contains("ids=1"),"rule deletion uses source plural field and updates after success");
        await rules.AddAsync(2,"123456789",null,default);Check(ruleRequests[^1].Body.Contains("filter=cbf43926")&&ruleRequests[^1].Body.Contains("type=2"),"UID blocking sends source CRC32 hash instead of raw UID");
        Check(DanmakuTrackPolicy.TrackCount(480,.5,30)==8&&DanmakuTrackPolicy.TrackCount(480,1,30)==15&&DanmakuTrackPolicy.TrackCount(20,.5,30)==0,"canvas source track count uses measured line height and full-area subtitle safe lane");
        Check(DanmakuTrackPolicy.FindTrack(8,true,i=>i!=7)==6&&DanmakuTrackPolicy.FindTrack(8,false,i=>i!=0)==1,"static bottom starts at last effective track, top starts at first");
        Check(!DanmakuTrackPolicy.CanScroll(500,450,100,50,false)&&DanmakuTrackPolicy.CanScroll(500,300,100,50,false),"scroll entrance collision uses previous right edge");
        Check(!DanmakuTrackPolicy.CanScroll(500,300,100,400,false)&&DanmakuTrackPolicy.CanScroll(500,300,100,400,true),"source catch-up collision test disabled only at fixed velocity");
        Check(DanmakuTrackPolicy.ScrollDuration(500,250,6,true)==9&&DanmakuTrackPolicy.ScrollX(500,250,3,6)==125&&DanmakuTrackPolicy.StaticX(500,100)==200,"fixed velocity, media time position and centered static geometry");
        return failures;
    }
}
