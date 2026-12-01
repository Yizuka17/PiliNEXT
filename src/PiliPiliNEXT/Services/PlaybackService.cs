using System.Text;
using PiliPiliNEXT.Core;
using Windows.Media.Core;
using Windows.Media.Playback;
using Windows.Media.Streaming.Adaptive;
using Windows.Storage.Streams;

namespace PiliPiliNEXT.Services;

internal sealed class PlaybackService : IDisposable
{
    internal MediaPlayer Player { get; } = new() { AutoPlay = false, RealTimePlayback = false };
    private MediaSource? _source;
    private AdaptiveMediaSource? _adaptive;
    private Windows.Web.Http.HttpClient? _http;
    private readonly SemaphoreSlim _gate = new(1,1);
    private bool _closing,_disposed;
    internal async Task OpenAsync(StreamSource source, string cookies, CancellationToken ct,bool autoPlay=true)
    {
        if(_closing||_disposed)throw new OperationCanceledException(ct);
        await _gate.WaitAsync(ct);
        try
        {
            ct.ThrowIfCancellationRequested();
            if(_closing||_disposed)throw new OperationCanceledException(ct);
            Player.Pause(); Player.Source = null;
            _source?.Dispose(); _source = null; _adaptive?.Dispose(); _adaptive = null; _http?.Dispose(); _http = null;
            if (source.Manifest is { } manifest)
            {
                _http = new Windows.Web.Http.HttpClient();
                _http.DefaultRequestHeaders.TryAppendWithoutValidation("Referer", "https://www.bilibili.com/");
                _http.DefaultRequestHeaders.TryAppendWithoutValidation("User-Agent", "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 Chrome/131.0.0.0 Safari/537.36");
                // CDN authorization lives in signed media URLs. Never send account cookies to CDN hosts.
                var local=Uri.TryCreate(source.Video,UriKind.Absolute,out var localVideo)&&localVideo.IsFile;
                if(local)manifest=manifest.Replace(">video.m4s<",">https://offline.invalid/video.m4s<").Replace(">audio.m4s<",">https://offline.invalid/audio.m4s<");
                using var stream = new InMemoryRandomAccessStream();
                using (var writer = new DataWriter(stream.GetOutputStreamAt(0)))
                { writer.WriteBytes(Encoding.UTF8.GetBytes(manifest)); await writer.StoreAsync().AsTask(ct); await writer.FlushAsync().AsTask(ct); }
                var result = await AdaptiveMediaSource.CreateFromStreamAsync(stream.GetInputStreamAt(0), new Uri("https://www.bilibili.com/manifest.mpd"), "application/dash+xml", _http).AsTask(ct);
                if (result.Status != AdaptiveMediaSourceCreationStatus.Success) throw new InvalidOperationException($"无法打开视频：{result.Status}");
                _adaptive = result.MediaSource;
                if(local)_adaptive.DownloadRequested+=async(_,args)=>
                {
                    var deferral=args.GetDeferral();
                    try
                    {
                        var path=args.ResourceUri.Host=="offline.invalid"?args.ResourceUri.AbsolutePath switch{"/video.m4s"=>source.Video,"/audio.m4s"=>source.Audio,_=>null}:null;
                        if(path is null)return;
                        var file=await Windows.Storage.StorageFile.GetFileFromPathAsync(new Uri(path).LocalPath);
                        using var input=await file.OpenReadAsync();
                        var offset=args.ResourceByteRangeOffset??0;if(offset>input.Size)throw new IOException("离线媒体偏移无效。");var length=args.ResourceByteRangeLength??(input.Size-offset);
                        if(length>input.Size-offset||length>32*1024*1024)throw new IOException("离线媒体范围无效或过大。");
                        using var reader=new DataReader(input.GetInputStreamAt(offset));
                        var count=await reader.LoadAsync((uint)length);if(count!=length)throw new EndOfStreamException();
                        args.Result.Buffer=reader.ReadBuffer(count);
                    }
                    catch(Exception){/* native player reports failed range; no account credentials are involved */}
                    finally{deferral.Complete();}
                };
                _source = MediaSource.CreateFromAdaptiveMediaSource(_adaptive);
            }
            else if(new Uri(source.Video).IsFile)_source=MediaSource.CreateFromStorageFile(await Windows.Storage.StorageFile.GetFileFromPathAsync(new Uri(source.Video).LocalPath));
            else _source = MediaSource.CreateFromUri(new Uri(source.Video));
            ct.ThrowIfCancellationRequested();
            if(_closing)throw new OperationCanceledException(ct);
            Player.AutoPlay=autoPlay;
            Player.Source = _source;
            if(autoPlay)Player.Play();
        }
        finally { _gate.Release(); }
    }
    internal void Stop() { if(_disposed)return;Player.Pause(); Player.Source = null; _source?.Dispose(); _source=null; _adaptive?.Dispose(); _adaptive=null; _http?.Dispose(); _http=null; }
    internal async Task ShutdownAsync()
    {
        if(_disposed)return;_closing=true;
        // Cancellation is requested by the owner before entering shutdown.
        // Never dispose the WinRT player while an adaptive source open holds the gate.
        if(!await _gate.WaitAsync(TimeSpan.FromSeconds(5)))throw new TimeoutException("Media source open did not quiesce.");
        try{Dispose();}
        finally{_gate.Release();}
    }
    public void Dispose()
    {
        if(_disposed)return;_closing=true;
        try{Stop();}finally{_disposed=true;Player.Dispose();}
        // The gate is managed-only; disposing it would race canceled waiters.
    }
}
