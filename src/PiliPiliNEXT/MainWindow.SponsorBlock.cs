using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Shapes;
using PiliPiliNEXT.Core;
using Windows.Media.Playback;
namespace PiliPiliNEXT;
public sealed partial class MainWindow
{
    private SponsorPlayback? _sponsor;
    private SponsorSegment? _sponsorPrompt;
    private Microsoft.UI.Dispatching.DispatcherQueueTimer? _sponsorTimer;
    private double _sponsorWidth=-1,_sponsorDuration=-1;
    private void ClearSponsorPrompt()
    {
        _sponsorTimer?.Stop();_sponsorPrompt=null;SponsorSkipButton.Visibility=Visibility.Collapsed;
    }
    private void ResetSponsor(bool preserve=false)
    {
        ClearSponsorPrompt();if(!preserve)_sponsor=null;
        _sponsorWidth=_sponsorDuration=-1;SponsorTrack.Children.Clear();
    }
    private async Task LoadSponsorAsync(VideoDetails details,StreamSource source,long cid,int version,CancellationToken ct)
    {
        if(_sponsor is not null){RenderSponsorTrack();return;}
        var pgc=details.Card.SeasonId>0||details.Parts.Any(x=>x.Cid==cid&&x.EpisodeId>0);
        var backup=_store.Backup;
        try
        {
            SponsorSegment[] items;
            if(pgc&&SponsorBlock.PgcMode(backup)!=SponsorSkip.Disabled)items=source.SponsorClips??[];
            else
            {
                if(!backup.Bool("enableSponsorBlock"))return;
                var part=details.Parts.FirstOrDefault(x=>x.Cid==cid);var bvid=part?.Bvid is {Length:>0} bv?bv:details.Card.Bvid;
                if(bvid.Length==0)return;
                items=await SponsorBlock.FetchAsync(backup,bvid,cid,ct);
            }
            if(_closed||ct.IsCancellationRequested||version!=_sourceVersion||cid!=_cid||!ReferenceEquals(details,_details))return;
            _sponsor=new(items);_sponsorWidth=-1;RenderSponsorTrack();
        }
        catch(OperationCanceledException){}catch(Exception){/* Optional third-party segment metadata cannot break playback. */}
    }
    private void RenderSponsorTrack()
    {
        if(_timelineLive||_sponsor is null||SponsorTrack is null)return;
        var width=SponsorTrack.ActualWidth;
        var duration=_playback.Player.PlaybackSession.NaturalDuration.TotalSeconds;
        if(width<=0||duration<=0)return;
        if(Math.Abs(_sponsorWidth-width)<.5&&Math.Abs(_sponsorDuration-duration)<.01)return;
        _sponsorWidth=width;_sponsorDuration=duration;SponsorTrack.Children.Clear();
        foreach(var item in _sponsor.Segments)
        {
            var start=Math.Clamp(item.Start/duration,0,1)*width;var end=Math.Clamp(item.End/duration,0,1)*width;
            if(end<=start&&start<=0)continue;
            var color=item.Color;var rect=new Rectangle{Width=Math.Min(width-start,end>start?end-start:2),Height=3.5,Fill=new SolidColorBrush(Windows.UI.Color.FromArgb((byte)(color>>24),(byte)(color>>16),(byte)(color>>8),(byte)color))};
            Canvas.SetLeft(rect,start);SponsorTrack.Children.Add(rect);
        }
    }
    private void SponsorTrack_SizeChanged(object sender,SizeChangedEventArgs e)=>RenderSponsorTrack();
    private void TickSponsor()
    {
        if(_sponsor is null||_closed||_isHidden||_timelineLive||_playerPhase!="Opened"||_seeking||_pan!=PlayerPan.Pending)return;
        var session=_playback.Player.PlaybackSession;
        if(session.PlaybackState!=MediaPlaybackState.Playing)return;
        if(_sponsor.Poll(session.Position.TotalSeconds) is not {} item)return;
        if(item.Mode==SponsorSkip.Manual)
        {
            _sponsorPrompt=item;SponsorSkipButton.Content="跳过"+SponsorBlock.Categories[item.Category].ShortTitle;SponsorSkipButton.Visibility=Visibility.Visible;
            _sponsorTimer??=DispatcherQueue.CreateTimer();_sponsorTimer.IsRepeating=false;_sponsorTimer.Interval=TimeSpan.FromSeconds(4);
            _sponsorTimer.Tick-=ExpireSponsorPrompt;_sponsorTimer.Tick+=ExpireSponsorPrompt;_sponsorTimer.Stop();_sponsorTimer.Start();
        }
        else SkipSponsor(item);
    }
    private void ExpireSponsorPrompt(Microsoft.UI.Dispatching.DispatcherQueueTimer sender,object args)=>ClearSponsorPrompt();
    private void SkipSponsor(SponsorSegment item,bool skip=true)
    {
        if(_closed||_timelineLive||_playback.Player.Source is null)return;
        Seek(item.End);
        if(skip&&item.Uuid.Length>0&&_store.Backup.Bool("blockTrack",false)&&_playerLoad is not null)_=TrackSponsorAsync(item.Uuid,_playerLoad.Token);
        if(skip&&_store.Backup.Bool("blockToast",true))Tip("已跳过"+SponsorBlock.Categories[item.Category].ShortTitle+"片段");
        else if(!skip)Tip("已跳至"+SponsorBlock.Categories[item.Category].ShortTitle);
    }
    private async Task TrackSponsorAsync(string uuid,CancellationToken ct)
    {try{await SponsorBlock.TrackAsync(_store.Backup,uuid,ct);}catch(OperationCanceledException){}catch(Exception){}}
    private void SponsorSkip_Click(object sender,RoutedEventArgs e)
    {if(_controlsLocked)return;if(_sponsorPrompt is {} item)SkipSponsor(item);ClearSponsorPrompt();}
    private async void SponsorDetails_Click(object sender,RoutedEventArgs e)
    {
        if(_controlsLocked||_sponsor is not {} state||state.Segments.Count==0){Tip("暂无跳过片段");return;}
        var version=_sourceVersion;
        var list=new ListView{IsItemClickEnabled=true,SelectionMode=ListViewSelectionMode.None,MaxHeight=420};SponsorSegment? selected=null;
        foreach(var item in state.Segments)
        {
            var row=new StackPanel{Spacing=4,Padding=new(4)};row.Children.Add(Text(SponsorBlock.Categories[item.Category].Title+" · "+SponsorBlock.Modes[(int)item.Mode],15));
            row.Children.Add(Text(FormatTime(item.Start)+" 至 "+FormatTime(item.End),12));list.Items.Add(row);
        }
        var dialog=new ContentDialog{Title="跳过片段",Content=list,CloseButtonText="关闭",XamlRoot=Root.XamlRoot};
        list.ItemClick+=(_,args)=>{var index=list.Items.IndexOf(args.ClickedItem);if(index>=0&&index<state.Segments.Count&&version==_sourceVersion){selected=state.Segments[index];dialog.Hide();}};
        _transportMenuOpen=true;try{await dialog.ShowAsync();}finally{_transportMenuOpen=false;if(version==_sourceVersion)ShowPlayerControls();}
        if(selected is null||version!=_sourceVersion)return;await SponsorSegmentActionsAsync(selected,version);
    }
}
