using System.Collections.ObjectModel;
using System.Threading.Channels;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media.Imaging;
using PiliPiliNEXT.Core;
namespace PiliPiliNEXT;
public sealed partial class MainWindow
{
    private long _liveRoom,_liveOwner;
    private LiveRoomStreams? _liveStreams;
    private LiveLine? _liveLine;
    private CancellationTokenSource? _liveChatLoad,_liveSwitchLoad;
    private DispatcherQueueTimer? _liveTimer;
    private Channel<LiveEvent>? _liveEvents;
    private readonly ObservableCollection<string> _liveMessages=[];
    private readonly System.Diagnostics.Stopwatch _liveClock=new();
    private bool _liveSending,_liveLiking;
    private DispatcherQueueTimer? _liveLikeTimer;
    private int _liveLikeCount;
    private string _liveLikeAccount="";
    private void ResetLive()
    {
        _liveChatLoad?.Cancel();_liveChatLoad=null;_liveSwitchLoad?.Cancel();_liveSwitchLoad=null;
        _liveTimer?.Stop();_liveLikeTimer?.Stop();_liveLikeCount=0;_liveLikeAccount="";_liveEvents=null;_liveClock.Reset();_liveRoom=_liveOwner=0;_liveStreams=null;_liveLine=null;_liveMessages.Clear();
        LiveChatTab.Visibility=LiveChatPanel.Visibility=LiveLineButton.Visibility=Visibility.Collapsed;
        SpeedMenuButton.Visibility=SubtitleMenuButton.Visibility=Visibility.Visible;
        LiveInput.Text="";LiveStatus.Text="";LiveSend.IsEnabled=true;_liveSending=_liveLiking=false;
    }
    private async Task OpenLiveRoomAsync(VideoCard card,CancellationToken ct)
    {
        _liveRoom=card.RoomId;_liveOwner=card.Mid;_liveClock.Restart();_playerTab="live";_details=null;_cid=0;
        VideoActions.Visibility=FollowButton.Visibility=Visibility.Collapsed;PartBox.Visibility=Visibility.Collapsed;
        SpeedMenuButton.Visibility=SubtitleMenuButton.Visibility=Visibility.Collapsed;LiveLineButton.Visibility=Visibility.Visible;
        OwnerNameText.Text=card.Owner;OwnerMetaText.Text="";OwnerFace.ProfilePicture=null;VideoDescription.Text="";VideoBvid.Text="直播间 "+card.RoomId;VideoStats.Text=card.Stats;
        _liveMessages.Clear();LiveMessages.ItemsSource=_liveMessages;LiveChatTab.Visibility=Visibility.Visible;ConfigurePlayerTabs(true);
        _playback.Player.PlaybackSession.PlaybackRate=1;
        await ChangeLiveStreamAsync((int)_store.Backup.Number("liveQuality",10000),null,ct);
        ct.ThrowIfCancellationRequested();_=LoadLiveInfoAsync(_liveRoom,ct);StartLiveChat();
    }
    private async Task LoadLiveInfoAsync(long room,CancellationToken ct)
    {
        try
        {
            var data=await _api.LiveInfoAsync(room,ct);ct.ThrowIfCancellationRequested();if(room!=_liveRoom||_closed)return;
            var info=data["room_info"];var anchor=data["anchor_info"]?["base_info"];_liveOwner=info.Long("uid",_liveOwner);
            PlayingTitle.Text=info.Str("title",PlayingTitle.Text);OwnerNameText.Text=anchor.Str("uname",OwnerNameText.Text);VideoStats.Text=data["watched_show"].Str("text_large");
            if(Uri.TryCreate(Json.ImageUrl(anchor.Str("face")),UriKind.Absolute,out var face))OwnerFace.ProfilePicture=new BitmapImage(face);
        }
        catch(OperationCanceledException){}catch(Exception){}
    }
    private async Task ChangeLiveStreamAsync(int quality,LiveLine? selected,CancellationToken ct)
    {
        var room=_liveRoom;if(room<=0)return;
        _liveSwitchLoad?.Cancel();using var request=CancellationTokenSource.CreateLinkedTokenSource(ct);_liveSwitchLoad=request;var token=request.Token;
        var version=++_sourceVersion;PlayerBusy.IsActive=true;_playerPhase="Resolving";
        try
        {
            var streams=selected is null?await _api.LiveStreamsAsync(room,quality,token):_liveStreams??throw new InvalidOperationException("直播线路未加载。");
            token.ThrowIfCancellationRequested();if(version!=_sourceVersion)return;
            if(streams.Status!=1)throw new InvalidOperationException("当前直播间未开播。");
            var preference=_liveLine is {} current?new[]{current.Protocol,current.Format,current.Codec}:_store.Backup.Settings["liveStream"].Items().Select(x=>x.ToString()).ToArray();
            var line=selected??LiveRoomPolicy.Choose(streams,preference,_liveLine?.Index??0)??throw new InvalidOperationException("没有 Windows 原生播放器支持的 HLS 线路。");
            _liveStreams=streams;_liveLine=line;if(streams.RoomId>0)_liveRoom=streams.RoomId;if(streams.Owner>0)_liveOwner=streams.Owner;
            _changingSource=true;try{QualityBox.Items.Clear();foreach(var q in line.Qualities.Append(line.Quality).Distinct().OrderDescending())QualityBox.Items.Add(new ComboBoxItem{Tag=q,Content=LiveQualityLabel(q)});QualityBox.SelectedItem=QualityBox.Items.OfType<ComboBoxItem>().FirstOrDefault(x=>Equals(x.Tag,line.Quality));QualityMenuButton.Content=LiveQualityLabel(line.Quality);}finally{_changingSource=false;}
            _resolvedSource=new(line.Url,null,PlayingTitle.Text,line.Quality,line.Codec,[],false);_playerPhase="Opening";
            await _playback.OpenAsync(_resolvedSource,"",token);token.ThrowIfCancellationRequested();
            if(version==_sourceVersion)SetPlayerControlsVisible(false);
        }
        catch(OperationCanceledException){}
        catch(Exception ex){if(!token.IsCancellationRequested&&version==_sourceVersion){_playerPhase="Failed:live";PlayerBusy.IsActive=false;Report(ex);}}
        finally{if(ReferenceEquals(_liveSwitchLoad,request))_liveSwitchLoad=null;}
    }
    private static string LiveQualityLabel(int quality)=>SourceSettings.LiveQualities.FirstOrDefault(x=>x.Id==quality).Label??quality.ToString();
    private void LiveLine_Click(object sender,RoutedEventArgs e)
    {
        if(_liveStreams is null||_playerLoad is null)return;var menu=new MenuFlyout();var ct=_playerLoad.Token;
        foreach(var line in LiveRoomPolicy.NativeLines(_liveStreams))
        {
            var item=new RadioMenuFlyoutItem{Text=line.Label,IsChecked=ReferenceEquals(line,_liveLine),GroupName="liveLine"};
            item.Click+=async(_,_)=>{if(ct.IsCancellationRequested)return;await ChangeLiveStreamAsync(line.Quality,line,ct);};menu.Items.Add(item);
        }
        var reload=new MenuFlyoutItem{Text="刷新线路"};reload.Click+=async(_,_)=>await ChangeLiveStreamAsync(_liveLine?.Quality??10000,null,ct);menu.Items.Add(reload);
        _transportMenuOpen=true;menu.Closed+=(_,_)=>{_transportMenuOpen=false;ShowPlayerControls();};menu.ShowAt(LiveLineButton);
    }
    private void StartLiveChat()
    {
        if(_liveRoom<=0||_playerLoad is null||_closed)return;
        _liveChatLoad?.Cancel();var request=CancellationTokenSource.CreateLinkedTokenSource(_playerLoad.Token);_liveChatLoad=request;var ct=request.Token;
        var room=_liveRoom;var events=Channel.CreateBounded<LiveEvent>(new BoundedChannelOptions(512){FullMode=BoundedChannelFullMode.DropOldest,SingleReader=true,SingleWriter=false});_liveEvents=events;
        LiveStatus.Text="正在连接弹幕…";
        _liveTimer??=DispatcherQueue.CreateTimer();
        _liveTimer.Stop();_liveTimer.Interval=TimeSpan.FromMilliseconds(200);_liveTimer.Tick-=LiveTick;_liveTimer.Tick+=LiveTick;_liveTimer.Start();
        _=Receive();
        async Task Receive()
        {
            try
            {
                if(_liveMessages.Count==0)
                {
                    using var timeout=CancellationTokenSource.CreateLinkedTokenSource(ct);timeout.CancelAfter(TimeSpan.FromSeconds(3));
                    try{var history=await _api.LivePrefetchAsync(room,timeout.Token);ct.ThrowIfCancellationRequested();foreach(var item in history)events.Writer.TryWrite(item);}catch(OperationCanceledException)when(ct.IsCancellationRequested){throw;}catch(Exception){}
                }
                var token=await _api.LiveTokenAsync(room,ct);ct.ThrowIfCancellationRequested();
                await Task.Run(()=>LiveSocket.RunAsync(room,token,value=>events.Writer.TryWrite(value),state=>events.Writer.TryWrite(new("status",state)),ct),ct);
            }
            catch(OperationCanceledException){}
            catch(Exception){events.Writer.TryWrite(new("status","弹幕连接断开，点击重连"));}
            finally{events.Writer.TryComplete();if(ReferenceEquals(_liveChatLoad,request))_liveChatLoad=null;request.Dispose();}
        }
    }
    private void LiveTick(DispatcherQueueTimer timer,object args)
    {
        if(_closed||_liveRoom<=0||_liveEvents is null){timer.Stop();return;}
        var position=_liveClock.Elapsed.TotalSeconds;var overlay=new List<Danmaku>();var blocked=LocalBlacklist.Read(_store.Backup);var count=0;
        while(count++<128&&_liveEvents.Reader.TryRead(out var value))
        {
            if(value.Kind=="status"){LiveStatus.Text=value.Text;continue;}
            if(value.Kind=="watched"||value.Kind=="online"){VideoStats.Text=value.Text;continue;}
            if(value.Kind=="title"){PlayingTitle.Text=value.Text;continue;}
            if(blocked.Contains(value.Mid))continue;
            var dm=new Danmaku(position,1,value.Color,value.Text,UserHash:DanmakuSegments.UserHash(value.Mid.ToString()),Weight:11);
            if(_danmakuRules.Removes(dm))continue;
            if(_liveMessages.Count>=550)while(_liveMessages.Count>500)_liveMessages.RemoveAt(0);
            _liveMessages.Add(value.Kind=="superchat"?"[醒目留言] "+value.Display:value.Display);
            if(value.Kind=="chat"&&overlay.Count<64)overlay.Add(dm);
        }
        if(count>1&&LiveAutoScroll.IsOn&&_liveMessages.Count>0&&LiveChatPanel.Visibility==Visibility.Visible)LiveMessages.ScrollIntoView(_liveMessages[^1]);
        if(!_isHidden&&PlayerPanel.Visibility==Visibility.Visible&&DanmakuSwitch.IsOn&&_store.Backup.Bool("enableShowLiveDanmaku",true)&&_playback.Player.PlaybackSession.PlaybackState==Windows.Media.Playback.MediaPlaybackState.Playing)
            DanmakuView.PushLive(overlay,position);
    }
    private void LiveReconnect_Click(object sender,RoutedEventArgs e)=>StartLiveChat();
    private async void LiveSend_Click(object sender,RoutedEventArgs e)
    {
        if(_liveSending||_liveRoom<=0||_playerLoad is null||string.IsNullOrWhiteSpace(LiveInput.Text))return;
        var room=_liveRoom;var text=LiveInput.Text;var ct=_playerLoad.Token;_liveSending=true;LiveSend.IsEnabled=false;
        try{await _api.SendLiveChatAsync(room,text,ct);ct.ThrowIfCancellationRequested();if(room==_liveRoom&&LiveInput.Text==text)LiveInput.Text="";Tip("发送成功");}
        catch(OperationCanceledException){}catch(Exception ex){if(!ct.IsCancellationRequested)Report(ex);}
        finally{if(!ct.IsCancellationRequested){_liveSending=false;LiveSend.IsEnabled=true;}}
    }
    private void LiveLike_Click(object sender,RoutedEventArgs e)
    {
        if(_liveRoom<=0||_playerLoad is null||_api.Incognito||_store.Backup.Mid(1)=="0"){Tip("记录观看账号未登录");return;}
        var account=_store.Backup.Mid(1);if(_liveLikeAccount!=account){_liveLikeCount=0;_liveLikeAccount=account;}
        _liveLikeCount=Math.Min(100,_liveLikeCount+1);
        if(_liveLikeTimer is null){_liveLikeTimer=DispatcherQueue.CreateTimer();_liveLikeTimer.Interval=TimeSpan.FromMilliseconds(800);_liveLikeTimer.Tick+=SubmitLiveLikes;}
        _liveLikeTimer.Stop();_liveLikeTimer.Start();
    }
    private async void SubmitLiveLikes(DispatcherQueueTimer timer,object args)
    {
        timer.Stop();
        if(_closed||_liveRoom<=0||_playerLoad is null||_liveLikeAccount!=_store.Backup.Mid(1)||_api.Incognito){_liveLikeCount=0;return;}
        if(_liveLiking){timer.Start();return;}
        var count=_liveLikeCount;_liveLikeCount=0;if(count<=0)return;
        var ct=_playerLoad.Token;_liveLiking=true;
        try{await _api.LikeLiveRoomAsync(_liveRoom,_liveOwner,count,ct);if(!ct.IsCancellationRequested)Tip("点赞成功");}
        catch(OperationCanceledException){}catch(Exception ex){if(!ct.IsCancellationRequested)Report(ex);}
        finally{if(!ct.IsCancellationRequested){_liveLiking=false;if(_liveLikeCount>0)timer.Start();}}
    }
    // Native fixture: no websocket, no account request and no real message.
    private async Task VerifyLiveInteractionAsync(System.Text.Json.Nodes.JsonObject results)
    {
        var previousTab=_playerTab;var previousNav=Navigation.Visibility;var previousPanel=PlayerPanel.Visibility;
        var previousScroll=LiveAutoScroll.IsOn;
        try
        {
            ResetLive();ResetTimeline(true);_liveRoom=1;_playerTab="live";_liveClock.Restart();
            PlayerPanel.Visibility=Visibility.Visible;Navigation.Visibility=Visibility.Collapsed;
            LiveMessages.ItemsSource=_liveMessages;ConfigurePlayerTabs();
            _liveEvents=Channel.CreateBounded<LiveEvent>(512);var queue=_liveEvents;
            queue.Writer.TryWrite(new("history","prefetch fixture","tester"));queue.Writer.TryWrite(new("chat","live fixture","tester"));
            queue.Writer.TryWrite(new("watched","123人看过"));
            LiveTick(DispatcherQueue.CreateTimer(),new object());
            results["native-live-chat-fixture"]=LiveChatPanel.Visibility==Visibility.Visible&&LiveChatTab.IsChecked==true&&_liveMessages.Count==2&&VideoStats.Text=="123人看过"&&SeekBar.Visibility==Visibility.Collapsed;
            LiveAutoScroll.IsOn=true;await Task.Delay(100);
            var peer=new Microsoft.UI.Xaml.Automation.Peers.ToggleSwitchAutomationPeer(LiveAutoScroll);
            var toggle=peer.GetPattern(Microsoft.UI.Xaml.Automation.Peers.PatternInterface.Toggle) as Microsoft.UI.Xaml.Automation.Provider.IToggleProvider;
            toggle?.Toggle();await Task.Delay(100);
            results["native-live-auto-scroll-toggle"]=toggle is not null&&!LiveAutoScroll.IsOn;
            ResetLive();results["native-live-close-clears-chat"]=LiveChatPanel.Visibility==Visibility.Collapsed&&_liveRoom==0&&_liveEvents is null&&_liveMessages.Count==0&&_liveTimer?.IsRunning!=true;
        }
        finally{ResetLive();ResetTimeline();LiveAutoScroll.IsOn=previousScroll;PlayerPanel.Visibility=previousPanel;Navigation.Visibility=previousNav;_playerTab=previousTab;ConfigurePlayerTabs();}
    }
}
