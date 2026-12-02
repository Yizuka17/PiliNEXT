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
    private readonly ObservableCollection<LiveEvent> _liveMessages=[];
    private readonly ObservableCollection<LiveEvent> _livePaid=[];
    private readonly HashSet<string> _liveSeen=new(StringComparer.Ordinal);
    private readonly Queue<string> _liveSeenOrder=new();
    private LiveShield _liveShield=LiveShield.Empty;
    private bool _livePaidOpen;
    private long _livePaidLastSecond=-1;
    private LiveEvent? _liveFullscreenPaid;
    private long _liveFullscreenPaidUntil;
    private int _liveAccountGeneration;
    private int LivePaidMode=>(int)Math.Clamp(_store.Backup.Number("superChatType",0),0,2);
    private bool AcceptLiveId(string id)
    {if(id.Length==0)return true;if(!_liveSeen.Add(id))return false;_liveSeenOrder.Enqueue(id);while(_liveSeenOrder.Count>2048)_liveSeen.Remove(_liveSeenOrder.Dequeue());return true;}
    private void RefreshLivePaid()
    {
        var now=DateTimeOffset.UtcNow.ToUnixTimeSeconds();
        if(now!=_livePaidLastSecond){_livePaidLastSecond=now;for(var i=_livePaid.Count-1;i>=0;i--)if(!LiveRich.ShowPaid(_livePaid[i],LivePaidMode,now))_livePaid.RemoveAt(i);LivePaidToggle.Content="SC("+_livePaid.Count+")";}
        LivePaidToggle.Visibility=LivePaidMode==2?Visibility.Collapsed:Visibility.Visible;
        var show=_liveFullscreenPaid is not null&&now<_liveFullscreenPaidUntil&&_store.Backup.Bool("enableFullScreenSC",true)&&LivePaidMode!=2&&DanmakuSwitch.IsOn&&(_fullScreen||AppWindow.Presenter.Kind==Microsoft.UI.Windowing.AppWindowPresenterKind.CompactOverlay)&&!_isHidden;
        if(show){if(!ReferenceEquals(LiveFullscreenPaid.DataContext,_liveFullscreenPaid))LiveFullscreenPaid.DataContext=_liveFullscreenPaid;LiveFullscreenPaid.Opacity=Math.Clamp(_store.Backup.Number("fullScreenSCOpacity",1),.1,1);LiveFullscreenPaid.MaxWidth=260*Math.Clamp(_store.Backup.Number("fullScreenSCScale",1),.5,2);}
        else{if(LiveFullscreenPaid.DataContext is not null)LiveFullscreenPaid.DataContext=null;if(now>=_liveFullscreenPaidUntil)_liveFullscreenPaid=null;}
        LiveFullscreenPaid.Visibility=show?Visibility.Visible:Visibility.Collapsed;
    }
    private void LivePaid_Click(object sender,RoutedEventArgs e)
    {
        if(LivePaidMode==2)return;_livePaidOpen=!_livePaidOpen;LiveMessages.ItemsSource=_livePaidOpen?_livePaid:_liveMessages;LivePaidToggle.Content=_livePaidOpen?"返回弹幕":"SC("+_livePaid.Count+")";
        if(!_livePaidOpen&&LiveAutoScroll.IsOn&&_liveMessages.Count>0)LiveMessages.ScrollIntoView(_liveMessages[^1]);
    }
    private readonly System.Diagnostics.Stopwatch _liveClock=new();
    private bool _liveSending,_liveLiking;
    private DispatcherQueueTimer? _liveLikeTimer;
    private int _liveLikeCount;
    private string _liveLikeAccount="";
    private void ResetLive()
    {
        ResetLiveInteraction();LiveEmoteButton.IsEnabled=true;_liveChatLoad?.Cancel();_liveChatLoad=null;_liveSwitchLoad?.Cancel();_liveSwitchLoad=null;
        _liveTimer?.Stop();_liveLikeTimer?.Stop();_liveLikeCount=0;_liveLikeAccount="";_liveEvents=null;_liveClock.Reset();_liveRoom=_liveOwner=0;_liveStreams=null;_liveLine=null;_liveMessages.Clear();_livePaid.Clear();_liveSeen.Clear();_liveSeenOrder.Clear();_liveShield=LiveShield.Empty;_livePaidOpen=false;_livePaidLastSecond=-1;_liveFullscreenPaid=null;_liveFullscreenPaidUntil=0;_liveAccountGeneration++;LiveFullscreenPaid.DataContext=null;LiveFullscreenPaid.Visibility=Visibility.Collapsed;LivePaidToggle.Content="SC(0)";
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
        ct.ThrowIfCancellationRequested();_=LoadLiveInfoAsync(_liveRoom,ct);_=ReportLiveEntryAsync(_liveRoom,ct);StartLiveChat();
    }
    private async Task ReportLiveEntryAsync(long room,CancellationToken ct)
    {try{await _api.LiveEntryAsync(room,ct);}catch(OperationCanceledException){}catch(Exception){}}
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
        var room=_liveRoom;var account=_store.Backup.Mid();_liveShield=LiveShield.Empty;var accountGeneration=++_liveAccountGeneration;var events=Channel.CreateBounded<LiveEvent>(new BoundedChannelOptions(512){FullMode=BoundedChannelFullMode.DropOldest,SingleReader=true,SingleWriter=false});_liveEvents=events;
        LiveStatus.Text="正在连接弹幕…";
        _liveTimer??=DispatcherQueue.CreateTimer();
        _liveTimer.Stop();_liveTimer.Interval=TimeSpan.FromMilliseconds(200);_liveTimer.Tick-=LiveTick;_liveTimer.Tick+=LiveTick;if(!_isHidden)_liveTimer.Start();
        _=Receive();
        async Task Receive()
        {
            try
            {
                using(var shieldTimeout=CancellationTokenSource.CreateLinkedTokenSource(ct))
                {
                    shieldTimeout.CancelAfter(TimeSpan.FromSeconds(3));
                    try{var rules=await _api.LiveShieldAsync(room,shieldTimeout.Token);if(!ct.IsCancellationRequested&&room==_liveRoom&&accountGeneration==_liveAccountGeneration&&account==_store.Backup.Mid())_liveShield=rules;}catch(OperationCanceledException)when(ct.IsCancellationRequested){throw;}catch(Exception){}
                }
                if(_liveMessages.Count==0)
                {
                    using var timeout=CancellationTokenSource.CreateLinkedTokenSource(ct);timeout.CancelAfter(TimeSpan.FromSeconds(3));
                    try{var history=await _api.LivePrefetchAsync(room,timeout.Token);ct.ThrowIfCancellationRequested();foreach(var item in history)events.Writer.TryWrite(item);}catch(OperationCanceledException)when(ct.IsCancellationRequested){throw;}catch(Exception){}
                }
                if(LivePaidMode!=2&&_livePaid.Count==0)
                {
                    using var paidTimeout=CancellationTokenSource.CreateLinkedTokenSource(ct);paidTimeout.CancelAfter(TimeSpan.FromSeconds(3));
                    try{foreach(var item in await _api.LivePaidHistoryAsync(room,paidTimeout.Token))events.Writer.TryWrite(item);}catch(OperationCanceledException)when(ct.IsCancellationRequested){throw;}catch(Exception){}
                }
                for(var attempt=0;attempt<6;attempt++)
                {
                    ct.ThrowIfCancellationRequested();if(room!=_liveRoom||accountGeneration!=_liveAccountGeneration)break;
                    if(attempt>0){events.Writer.TryWrite(new("status","弹幕重连中…"));await Task.Delay(LiveInteraction.ReconnectDelay(attempt),ct);}
                    try
                    {
                        var token=await _api.LiveTokenAsync(room,ct);ct.ThrowIfCancellationRequested();
                        await Task.Run(()=>LiveSocket.RunAsync(room,token,value=>events.Writer.TryWrite(value),state=>events.Writer.TryWrite(new("status",state)),ct),ct);
                    }
                    catch(OperationCanceledException)when(ct.IsCancellationRequested){throw;}
                    catch(Exception){if(attempt==5)throw;}
                }
            }
            catch(OperationCanceledException){}
            catch(Exception){events.Writer.TryWrite(new("status","弹幕连接断开，点击重连"));}
            finally{events.Writer.TryComplete();if(ReferenceEquals(_liveChatLoad,request))_liveChatLoad=null;request.Dispose();}
        }
    }
    private void LiveTick(DispatcherQueueTimer timer,object args)
    {
        if(_closed||_liveRoom<=0||_liveEvents is null){timer.Stop();return;}
        if(_isHidden)return;
        var position=_liveClock.Elapsed.TotalSeconds;var overlay=new List<Danmaku>();var blocked=LocalBlacklist.Read(_store.Backup);var count=0;
        while(count++<128&&_liveEvents.Reader.TryRead(out var value))
        {
            if(value.Kind=="status"){LiveStatus.Text=value.Text;continue;}
            if(value.Kind=="watched"||value.Kind=="online"){VideoStats.Text=value.Text;continue;}
            if(value.Kind=="title"){PlayingTitle.Text=value.Text;continue;}
            if(blocked.Contains(value.Mid)||_liveShield.Blocks(value))continue;
            if(!AcceptLiveId(value.Id))continue;
            if(!_store.Backup.Bool("showMedal",true)&&value.Medal is not null)value=value with {Medal=null};
            if(value.Paid is not null)
            {
                if(LivePaidMode==2)continue;
                if(LiveRich.ShowPaid(value,LivePaidMode,DateTimeOffset.UtcNow.ToUnixTimeSeconds()))
                {while(_livePaid.Count>=100)_livePaid.RemoveAt(_livePaid.Count-1);_livePaid.Insert(0,value);_livePaidLastSecond=-1;}
                if(value.Kind=="superchat-history")continue;
                if(_store.Backup.Bool("enableFullScreenSC",true)&&(_fullScreen||AppWindow.Presenter.Kind==Microsoft.UI.Windowing.AppWindowPresenterKind.CompactOverlay)&&DanmakuSwitch.IsOn)
                {_liveFullscreenPaid=value;_liveFullscreenPaidUntil=Math.Min(value.Paid.End,DateTimeOffset.UtcNow.ToUnixTimeSeconds()+10);}
            }
            var dm=new Danmaku(position,1,value.Color,value.Text,UserHash:DanmakuSegments.UserHash(value.Mid.ToString()),Weight:11);
            if(_danmakuRules.Removes(dm))continue;
            if(_liveMessages.Count>=550)while(_liveMessages.Count>500)_liveMessages.RemoveAt(0);
            _liveMessages.Add(value);
            if(value.Kind=="chat"&&overlay.Count<64)overlay.Add(dm);
        }
        RefreshLivePaid();if(_livePaidOpen)LivePaidToggle.Content="返回弹幕";
        if(!_livePaidOpen&&count>1&&LiveAutoScroll.IsOn&&_liveMessages.Count>0&&LiveChatPanel.Visibility==Visibility.Visible)LiveMessages.ScrollIntoView(_liveMessages[^1]);
        if(!_isHidden&&PlayerPanel.Visibility==Visibility.Visible&&DanmakuSwitch.IsOn&&_store.Backup.Bool("enableShowLiveDanmaku",true)&&_playback.Player.PlaybackSession.PlaybackState==Windows.Media.Playback.MediaPlaybackState.Playing)
            DanmakuView.PushLive(overlay,position);
    }
    private void LiveReconnect_Click(object sender,RoutedEventArgs e)=>StartLiveChat();
    private async void LiveSend_Click(object sender,RoutedEventArgs e)=>await SendLiveInputAsync();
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
            var paid=new LiveEvent("superchat","paid fixture","tester",Paid:new(7,30,DateTimeOffset.UtcNow.ToUnixTimeSeconds(),DateTimeOffset.UtcNow.ToUnixTimeSeconds()+60,0xFFEDF5FF,0xFF2A60B2,0xFF7497CD,0xFFFFFFFF,""),Id:"sc:7");
            queue.Writer.TryWrite(paid);queue.Writer.TryWrite(paid);LiveTick(DispatcherQueue.CreateTimer(),new object());
            results["native-live-paid-dedup"]=LivePaidMode==2?_livePaid.Count==0:_livePaid.Count==1&&_liveMessages.Count==3;
            if(LivePaidMode!=2){LivePaid_Click(this,new());results["native-live-paid-list-navigation"]=_livePaidOpen&&ReferenceEquals(LiveMessages.ItemsSource,_livePaid);LivePaid_Click(this,new());}else results["native-live-paid-list-navigation"]=true;
            SetLiveReply(new(42,"fixture","abc"));results["native-live-reply-compose"]=LiveReplyBar.Visibility==Visibility.Visible&&LiveReplyLabel.Text=="@fixture"&&_liveReplyTarget?.Id=="abc";
            ClearLiveReply();results["native-live-reply-cancel"]=LiveReplyBar.Visibility==Visibility.Collapsed&&_liveReplyTarget is null;
            LiveAutoScroll.IsOn=true;await Task.Delay(100);
            var peer=new Microsoft.UI.Xaml.Automation.Peers.ToggleSwitchAutomationPeer(LiveAutoScroll);
            var toggle=peer.GetPattern(Microsoft.UI.Xaml.Automation.Peers.PatternInterface.Toggle) as Microsoft.UI.Xaml.Automation.Provider.IToggleProvider;
            toggle?.Toggle();await Task.Delay(100);
            results["native-live-auto-scroll-toggle"]=toggle is not null&&!LiveAutoScroll.IsOn;
            ResetLive();results["native-live-close-clears-chat"]=LiveChatPanel.Visibility==Visibility.Collapsed&&_liveRoom==0&&_liveEvents is null&&_liveMessages.Count==0&&_livePaid.Count==0&&_liveSeen.Count==0&&_liveTimer?.IsRunning!=true;
        }
        finally{ResetLive();ResetTimeline();LiveAutoScroll.IsOn=previousScroll;PlayerPanel.Visibility=previousPanel;Navigation.Visibility=previousNav;_playerTab=previousTab;ConfigurePlayerTabs();}
    }
}
