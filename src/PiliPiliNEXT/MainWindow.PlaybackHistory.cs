using PiliPiliNEXT.Core;
using Windows.Media.Playback;
namespace PiliPiliNEXT;
public sealed partial class MainWindow
{
    private PlaybackHistoryEntry? _historyEntry;
    private int _historyPosition=-1;
    private DateTimeOffset _historyLastReport;
    private Task _historyWrite=Task.CompletedTask;
    private string _historyStatus="idle";
    private bool CanReportHistory=>!_store.Bool("incognito")&&!_api.Incognito&&!_historyPaused&&_store.Backup.Bool("enableHeart",true)&&_store.Backup.Mid(_api.HistoryRole)!="0"&&!Environment.GetCommandLineArgs().Any(x=>x.StartsWith("--verify-",StringComparison.Ordinal));
    private void CaptureHistory(bool final=false,bool completed=false)
    {
        if(!CanReportHistory||_details is not {} details||details.Card.RoomId>0||_playerPhase!="Opened"||_playback.Player.Source is null)return;
        var session=_playback.Player.PlaybackSession;
        if(!final&&session.PlaybackState!=MediaPlaybackState.Playing)return;
        var position=(int)Math.Clamp(session.Position.TotalSeconds,0,int.MaxValue);
        if(position<=0&&!completed)return;
        var entry=PlaybackHistoryEntry.From(details,_cid);
        if(entry.Cid<=0||(entry.Aid<=0&&entry.Bvid.Length==0))return;
        if(entry!=_historyEntry){_historyEntry=entry;_historyPosition=-1;_historyLastReport=default;}
        if(completed)position=-1;
        if(position==_historyPosition&&!completed)return;
        if(!final&&(position<5||DateTimeOffset.UtcNow-_historyLastReport<TimeSpan.FromSeconds(5)))return;
        // Keep one in-flight write. A final sample is serialized after it.
        if(!_historyWrite.IsCompleted&&!final)return;
        var account=_store.Backup.Mid(_api.HistoryRole);var previous=_historyWrite;_historyPosition=position;_historyLastReport=DateTimeOffset.UtcNow;_historyWrite=Send();
        async Task Send()
        {
            try
            {
                await previous;if(!CanReportHistory||account!=_store.Backup.Mid(_api.HistoryRole))return;
                using var timeout=new CancellationTokenSource(TimeSpan.FromSeconds(3));await _api.ReportPlaybackAsync(entry,position,timeout.Token);_historyStatus="ok";
            }
            catch(OperationCanceledException){_historyStatus="timeout";}
            catch(Exception ex){_historyStatus=ex is BiliApiException api?"api:"+api.Code:ex.GetType().Name;}
        }
    }
}
