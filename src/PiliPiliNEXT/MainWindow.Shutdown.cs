using System.Diagnostics;
using System.Text.Json.Nodes;
using Microsoft.UI.Windowing;
using PiliPiliNEXT.Core;
using PiliPiliNEXT.Services;

namespace PiliPiliNEXT;

public sealed partial class MainWindow
{
    private bool _shutdownStarted,_shutdownReady;
    private readonly Stopwatch _shutdownWatch=new();
    private readonly JsonArray _shutdownErrors=[];
    private readonly JsonObject _shutdownTimings=new();
    private string ShutdownTracePath()
    {
        var args=Environment.GetCommandLineArgs();
        foreach(var mode in new[]{"--verify-ui","--verify-content-ui","--verify-detail-ui","--verify-idle-ui"})
        {
            var index=Array.IndexOf(args,mode);
            if(index>=0&&index+1<args.Length)return Path.GetFullPath(args[index+1])+".shutdown.json";
        }
        return Path.Combine(AppStore.Root,"shutdown-diagnostic.json");
    }
    private void WriteShutdownTrace(string stage)
    {
        // Only timing, exception type and HRESULT; never account data or URLs.
        try
        {
            var trace=new JsonObject{["stage"]=stage,["prepared"]=_shutdownReady,["errors"]=_shutdownErrors.DeepClone(),["timingsMs"]=_shutdownTimings.DeepClone(),["elapsedMs"]=_shutdownWatch.Elapsed.TotalMilliseconds,["unhandledCount"]=App.UiUnhandledCount};
            AppStore.AtomicWrite(ShutdownTracePath(),System.Text.Encoding.UTF8.GetBytes(trace.ToJsonString(BackupDocument.JsonOptions)));
        }
        catch(IOException){}catch(UnauthorizedAccessException){}
    }
    private void RecordShutdownError(string stage,Exception ex)
    {
        _shutdownErrors.Add(new JsonObject{["stage"]=stage,["type"]=ex.GetType().FullName,["hresult"]=ex.HResult});
    }
    private void ShutdownStep(string stage,Action action)
    {
        WriteShutdownTrace(stage);var started=_shutdownWatch.Elapsed.TotalMilliseconds;
        try{action();}
        catch(Exception ex){RecordShutdownError(stage,ex);}
        finally{_shutdownTimings[stage]=_shutdownWatch.Elapsed.TotalMilliseconds-started;}
    }
    private async void MainWindow_Closing(AppWindow sender,AppWindowClosingEventArgs args)
    {
        if(_shutdownReady)return;
        args.Cancel=true;
        await RequestShutdownAsync();
    }
    private async Task RequestShutdownAsync()
    {
        if(_shutdownStarted)return;
        _shutdownStarted=true;CaptureHistory(true);_closed=true;_sourceVersion++;_shutdownWatch.Start();
        // Return from the native Closing callback before touching window visibility.
        await Task.Yield();
        ShutdownStep("hide",()=>AppWindow.Hide());
        _shutdownTimings["windowHiddenAfterMs"]=_shutdownWatch.Elapsed.TotalMilliseconds;
        ShutdownStep("stop-timers",()=>
        {
            _playerTimer.Stop();_controlsTimer?.Stop();_tripleTimer?.Stop();_quickSeekTimer?.Stop();_mouseTapTimer?.Stop();_appearanceSave?.Stop();
            _store.Changed-=ApplyAppearance;AppWindow.Changed-=AppWindow_Changed;
        });
        ShutdownStep("cancel-requests",()=>
        {
            ResetLive();_pageLoad.Cancel();_playerLoad?.Cancel();_qrLoad?.Cancel();_suggestionLoad?.Cancel();_subtitleLoad?.Cancel();
            _playerPageLoad?.Cancel();_danmakuPrepare?.Cancel();_rankLoad?.Cancel();_favoriteChildLoad?.Cancel();
        });
        ShutdownStep("detach-media",()=>
        {
            // The MediaPlayerElement must release its native association before
            // PlaybackService disposes the player (Microsoft media playback guidance).
            Media.SetMediaPlayer(null);
        });
        ShutdownStep("clear-visuals",()=>
        {
            DanmakuView.Clear();PlayerCover.Source=null;
            VideoGrid.LayoutUpdated-=ReflowSourceFeed;VideoGrid.ItemsSource=null;
            CommentsList.ItemsSource=null;RelatedList.ItemsSource=null;
            PageContent.Content=null;PlayerSubPage.Content=null;
            SystemBackdrop=null;_backdrop=null;
        });
        ShutdownStep("close-web",()=>{_activeNoteWeb?.Close();_activeNoteWeb=null;});
        ShutdownStep("save-settings",_store.Save);
        ShutdownStep("dispose-controllers",()=>
        {
            foreach(var view in _libraryViews.Values)view.Controller.Dispose();
            foreach(var state in _pgcViews.Values)state.Controller.Dispose();
            foreach(var state in _pgcFollowViews.Values)state.Controller.Dispose();
            foreach(var state in _otherFavoriteViews.Values)state.Controller.Dispose();
            foreach(var state in _dynamicViews.Values)state.Controller.Dispose();
            _videoReplies?.Dispose();_queue.Dispose();_danmakuSegments.Dispose();_brightness.Dispose();
        });
        // The history sample is already captured before media teardown. Give it a bounded grace period after hiding.
        WriteShutdownTrace("flush-history");var historyStarted=_shutdownWatch.Elapsed.TotalMilliseconds;
        try{await _historyWrite.WaitAsync(TimeSpan.FromMilliseconds(800));}catch(TimeoutException){}catch(Exception ex){RecordShutdownError("flush-history",ex);}
        _shutdownTimings["flush-history"]=_shutdownWatch.Elapsed.TotalMilliseconds-historyStarted;
        if(_downloads is not null){try{await _downloads.ShutdownAsync();}catch(Exception ex){RecordShutdownError("downloads",ex);}}
        ShutdownStep("dispose-http",()=>{_api.Dispose();_contentFixtureApi?.Dispose();});
        WriteShutdownTrace("dispose-player");
        var mediaStarted=_shutdownWatch.Elapsed.TotalMilliseconds;
        try{await _playback.ShutdownAsync();}
        catch(Exception ex){RecordShutdownError("dispose-player",ex);}
        finally{_shutdownTimings["dispose-player"]=_shutdownWatch.Elapsed.TotalMilliseconds-mediaStarted;}
        // Let queued cancellation continuations finish while the dispatcher is alive.
        // No synchronous wait on the UI thread and no forced process termination.
        await Task.Yield();
        _shutdownReady=true;
        WriteShutdownTrace("closing-window");
        Close();
    }
}
