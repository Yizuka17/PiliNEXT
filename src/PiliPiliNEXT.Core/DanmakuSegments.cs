using System.Text;

namespace PiliPiliNEXT.Core;

// pages/danmaku/controller.dart::queryDanmaku,handleDanmaku,getCurrentDanmaku.
public sealed class DanmakuSegments(BiliClient api,TimeProvider? clock=null):IDisposable
{
    private readonly TimeProvider _clock=clock??TimeProvider.System;
    private readonly Dictionary<int,List<Danmaku>> _cache=[];
    private readonly Dictionary<int,DateTimeOffset> _retryAfter=[];
    private readonly Dictionary<int,Task<bool>> _requests=[];
    private CancellationTokenSource _lifetime=new(),_seek=new();
    private long _cid,_generation;
    private int _segment;
    public int CachedSegments=>_cache.Count;
    public long Revision{get;private set;}
    public IEnumerable<Danmaku> Items=>_cache.OrderBy(x=>x.Key).SelectMany(x=>x.Value);
    public void Reset(long cid,CancellationToken ct=default)
    {_generation++;Revision++;_seek.Cancel();_seek.Dispose();_lifetime.Cancel();_lifetime.Dispose();_lifetime=CancellationTokenSource.CreateLinkedTokenSource(ct);_seek=CancellationTokenSource.CreateLinkedTokenSource(_lifetime.Token);_cid=cid;_segment=0;_cache.Clear();_requests.Clear();_retryAfter.Clear();}
    public async Task<bool> EnsureAsync(double position)
    {
        var segment=Math.Max(1,(int)(Math.Max(0,position)/360)+1);
        if(segment!=_segment)
        {
            _generation++;_seek.Cancel();_seek.Dispose();_seek=CancellationTokenSource.CreateLinkedTokenSource(_lifetime.Token);_requests.Clear();_segment=segment;
            foreach(var key in _cache.Keys.Where(x=>Math.Abs(x-segment)>1).ToArray())_cache.Remove(key);
            foreach(var key in _retryAfter.Keys.Where(x=>Math.Abs(x-segment)>1).ToArray())_retryAfter.Remove(key);
        }
        var changed=await LoadAsync(segment);
        if(position%360>=350)changed=await LoadAsync(segment+1)||changed;
        return changed;
    }
    private Task<bool> LoadAsync(int segment)
    {
        if(_cache.ContainsKey(segment)||_cid<=0)return Task.FromResult(false);
        if(_retryAfter.TryGetValue(segment,out var retry)&&retry>_clock.GetUtcNow())return Task.FromResult(false);
        if(_requests.TryGetValue(segment,out var request))return request;
        var generation=_generation;var cid=_cid;var token=_seek.Token;
        async Task<bool> Load()
        {
            try{var items=await api.DanmakuSegmentAsync(cid,segment,token);token.ThrowIfCancellationRequested();if(generation!=_generation)return false;_cache[segment]=items;Revision++;_retryAfter.Remove(segment);return true;}
            catch(OperationCanceledException){throw;}
            catch{if(generation==_generation)_retryAfter[segment]=_clock.GetUtcNow().AddSeconds(5);throw;}
            finally{if(generation==_generation)_requests.Remove(segment);}
        }
        var task=Load();if(!task.IsCompleted)_requests[segment]=task;return task;
    }
    public void Dispose(){Reset(0);_seek.Dispose();_lifetime.Dispose();}
    public static List<Danmaku> Prepare(IEnumerable<Danmaku> items,bool merge,string selfHash,DanmakuRuleSet? filters=null,CancellationToken ct=default)
    {
        bool Keep(Danmaku item){ct.ThrowIfCancellationRequested();return selfHash.Length>0&&item.UserHash==selfHash||filters?.Removes(item)!=true;}
        if(!merge)return items.Where(Keep).OrderBy(x=>x.Time).ToList();
        var result=new List<Danmaku>();var indices=new Dictionary<(int Segment,string Text),int>();
        foreach(var item in items.OrderBy(x=>x.Time))
        {
            ct.ThrowIfCancellationRequested();
            if(selfHash.Length>0&&item.UserHash==selfHash){result.Add(item);continue;}
            var key=((int)(item.Time/360),item.Text);if(indices.TryGetValue(key,out var index))result[index]=result[index] with{Count=result[index].Count+1};else{indices[key]=result.Count;result.Add(item);}
        }
        return result.Where(Keep).ToList();
    }
    public static string UserHash(string uid)
    {uint crc=0xffffffff;foreach(var value in Encoding.UTF8.GetBytes(uid)){crc^=value;for(var i=0;i<8;i++)crc=(crc>>1)^((crc&1)==0?0:0xedb88320);}return(crc^0xffffffff).ToString("x");}
}
