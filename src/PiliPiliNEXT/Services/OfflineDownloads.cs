using System.Text.Json;
using PiliPiliNEXT.Core;
namespace PiliPiliNEXT.Services;

internal sealed record CachedEntry(long Cid,VideoCard Card,VideoPart Part,int Quality,int AudioQuality)
{
    public string State{get;set;}="wait";
    public string? Manifest{get;set;}
    public string Identity{get;set;}="";
    public long VideoBytes{get;set;}
    public long AudioBytes{get;set;}
    public long Received{get;set;}
    public long Total{get;set;}
    public string Error{get;set;}="";
}
internal sealed class OfflineDownloads
{
    private readonly string _root;
    private readonly BiliClient _api;
    private readonly HttpClient _http=new(new SocketsHttpHandler{UseCookies=false,AllowAutoRedirect=false}){Timeout=TimeSpan.FromSeconds(45)};
    private readonly List<CachedEntry> _items=[];
    private CancellationTokenSource? _active;
    private Task _worker=Task.CompletedTask;
    private CachedEntry? _current;
    private TaskCompletionSource? _currentDone;
    private bool _closing;
    public IReadOnlyList<CachedEntry> Items=>_items;
    public OfflineDownloads(string root,BiliClient api)
    {
        _root=root;_api=api;
        if(!Directory.Exists(root))return;
        foreach(var dir in Directory.EnumerateDirectories(root))
        {
            if(!long.TryParse(Path.GetFileName(dir),out var cid)||cid<=0)continue;
            try
            {
                var path=Path.Combine(dir,"entry.json");if(!File.Exists(path)||new FileInfo(path).Length>1024*1024)continue;
                var entry=JsonSerializer.Deserialize<CachedEntry>(File.ReadAllText(path));if(entry is null||entry.Cid!=cid||entry.Part.Cid!=cid)continue;
                if(entry.State!="complete"||!CompleteFiles(entry)){entry.State="pause";entry.Error="";} _items.Add(entry);
            }
            catch(Exception){/* one corrupt cache must not block the remaining list */}
        }
    }
    public string DirectoryFor(CachedEntry entry)=>Path.Combine(_root,entry.Cid.ToString(System.Globalization.CultureInfo.InvariantCulture));
    private string FileFor(CachedEntry entry,string name)=>Path.Combine(DirectoryFor(entry),name);
    private bool CompleteFiles(CachedEntry e)=>e.VideoBytes>0&&File.Exists(FileFor(e,"video.m4s"))&&new FileInfo(FileFor(e,"video.m4s")).Length==e.VideoBytes&&(e.AudioBytes==0||File.Exists(FileFor(e,"audio.m4s"))&&new FileInfo(FileFor(e,"audio.m4s")).Length==e.AudioBytes);
    private void Save(CachedEntry entry)
    {
        var dir=DirectoryFor(entry);Directory.CreateDirectory(dir);var path=Path.Combine(dir,"entry.json");File.WriteAllText(path+".tmp",JsonSerializer.Serialize(entry));File.Move(path+".tmp",path,true);
    }
    public bool Add(VideoCard card,VideoPart part,int quality,int audio)
    {
        if(_closing||part.Cid<=0||_items.Any(e=>e.Cid==part.Cid))return false;
        var entry=new CachedEntry(part.Cid,card,part,quality,audio);Save(entry);_items.Add(entry);Start();return true;
    }
    public void Resume(CachedEntry entry)
    {if(_closing||entry.State is "complete" or "downloading")return;entry.State="wait";entry.Error="";Save(entry);Start();}
    public async Task PauseAsync(CachedEntry entry)
    {
        if(entry.State=="complete")return;entry.State="pause";
        if(ReferenceEquals(_current,entry)){var done=_currentDone?.Task??Task.CompletedTask;_active?.Cancel();await done;}else Save(entry);
    }
    public async Task DeleteAsync(CachedEntry entry)
    {
        await PauseAsync(entry);
        var dir=DirectoryFor(entry);if(Directory.Exists(dir))Directory.Delete(dir,true);_items.Remove(entry);
    }
    private void Start(){if(!_closing&&_worker.IsCompleted)_worker=RunAsync();}
    private async Task RunAsync()
    {
        // Ensure _worker is assigned before synchronous completion/cancellation.
        await Task.Yield();
        while(!_closing&&_items.FirstOrDefault(x=>x.State=="wait") is {} entry)
        {
            using var active=new CancellationTokenSource();_active=active;_current=entry;var done=new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);_currentDone=done;entry.State="downloading";entry.Error="";
            try
            {
                Save(entry);var details=await _api.DetailsAsync(entry.Card,active.Token);
                if(!details.Parts.Any(x=>x.Cid==entry.Cid))throw new IOException("找不到原缓存分集。");
                var media=await _api.PlayAsync(details,entry.Cid,entry.Quality,active.Token,entry.AudioQuality);
                var local=OfflineTransfer.LocalManifest(media);
                // Hash the representation and stable URL path; never store the query.
                var identity=Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes((local??"direct")+"|"+media.Quality+"|"+new Uri(media.Video).AbsolutePath+"|"+(media.Audio is {Length:>0} audio?new Uri(audio).AbsolutePath:""))));
                if(entry.Identity!=identity)
                {
                    File.Delete(FileFor(entry,"video.m4s"));File.Delete(FileFor(entry,"audio.m4s"));entry.VideoBytes=entry.AudioBytes=0;entry.Received=entry.Total=0;
                }
                entry.Identity=identity;entry.Manifest=local;Save(entry);
                async Task Track(string name,string url,bool audio)
                {
                    var file=FileFor(entry,name);var done=audio?entry.AudioBytes:entry.VideoBytes;
                    if(done>0&&File.Exists(file)&&new FileInfo(file).Length==done)return;
                    await OfflineTransfer.DownloadAsync(_http,new Uri(url),file,(received,total)=>{var other=audio?entry.VideoBytes:0;entry.Received=other+received;entry.Total=total>0?other+total:0;},active.Token);
                    if(audio)entry.AudioBytes=new FileInfo(file).Length;else entry.VideoBytes=new FileInfo(file).Length;Save(entry);
                }
                await Track("video.m4s",media.Video,false);
                if(media.Audio is {Length:>0} audioUrl)await Track("audio.m4s",audioUrl,true);
                active.Token.ThrowIfCancellationRequested();entry.Received=entry.Total=entry.VideoBytes+entry.AudioBytes;
                if(!CompleteFiles(entry))throw new IOException("媒体轨道不完整。");
                entry.State="complete";
            }
            catch(OperationCanceledException){entry.State=active.IsCancellationRequested?"pause":"fail";entry.Error=active.IsCancellationRequested?"":"网络超时";}
            catch(Exception ex){entry.State="fail";entry.Error=ex is BiliApiException error?"接口错误 "+error.Code:ex.GetType().Name;}
            finally
            {
                _current=null;_active=null;_currentDone=null;
                try{Save(entry);}catch(IOException){entry.State="fail";entry.Error="无法保存缓存索引";}catch(UnauthorizedAccessException){entry.State="fail";entry.Error="无法写入缓存索引";}
                finally{done.TrySetResult();}
            }
        }
    }
    public async Task ShutdownAsync()
    {
        _closing=true;_active?.Cancel();
        try{await _worker.WaitAsync(TimeSpan.FromSeconds(5));}finally{_http.Dispose();}
    }
    public StreamSource LocalSource(CachedEntry entry)
    {
        if(entry.State!="complete"||!CompleteFiles(entry))throw new IOException("缓存未完成。");
        var video=new Uri(Path.GetFullPath(FileFor(entry,"video.m4s"))).AbsoluteUri;
        var audio=entry.AudioBytes>0?new Uri(Path.GetFullPath(FileFor(entry,"audio.m4s"))).AbsoluteUri:null;
        return new(video,audio,entry.Card.Title,entry.Quality,"",[],entry.Manifest is not null,entry.Manifest);
    }
}
