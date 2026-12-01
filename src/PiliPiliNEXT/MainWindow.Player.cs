using System.Globalization;
using System.Collections.ObjectModel;
using System.Text.Json.Nodes;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using Microsoft.UI.Xaml.Input;
using PiliPiliNEXT.Core;
using PiliPiliNEXT.Services;
using Windows.Media.Playback;
using VirtualKey = Windows.System.VirtualKey;

namespace PiliPiliNEXT;

public sealed partial class MainWindow
{
    private DispatcherQueueTimer _playerTimer=null!;
    private VideoDetails? _details;
    private long _cid;
    private int _commentPage;
    private bool _syncSeek,_seeking,_changingSource,_liked,_fullScreen;
    private double _gesturePosition,_gestureVolume,_gestureX,_gestureY;
    private double? _resumePosition;
    private double? _linkPosition;
    private double _holdRate=1;
    private string _playerPhase="Idle";
    private int _sourceVersion;
    private DateTimeOffset _controlsUntil=DateTimeOffset.UtcNow.AddSeconds(4);
    private bool _portraitPlayer;
    private string _playerTab="related";
    private readonly DisplayBrightness _brightness=new();
    private PlayerPan _pan;
    private double _gestureStartX,_gestureBrightness;
    private bool _panFullscreenChanged,_seekCanceled,_holding;
    private DispatcherQueueTimer? _quickSeekTimer,_mouseTapTimer;
    private double _quickSeekSeconds;
    private StreamSource? _resolvedSource;
    private int _openingSourceVersion=-1;
    private bool _danmakuNeedsDisplay;
    private CancellationTokenSource? _danmakuPrepare;
    private long _dmScheduledRevision=-1;
    private int _dmScheduledSource=-1;
    private List<Danmaku>? _pendingDanmaku;

    private void InitializePlayer()
    {
        _playerTimer=DispatcherQueue.CreateTimer();_playerTimer.Interval=TimeSpan.FromMilliseconds(_store.Bool("eco",true)?500:250);
        DanmakuView.Density=_store.Bool("eco",true)?.7:1;
        SeekBar.AddHandler(UIElement.PointerPressedEvent,new PointerEventHandler(SeekBar_PointerPressed),true);
        SeekBar.AddHandler(UIElement.PointerReleasedEvent,new PointerEventHandler(SeekBar_PointerReleased),true);
        SeekBar.PointerCaptureLost+=(_,_)=>{if(_seeking){_seeking=false;Seek(SeekBar.Value);}};
        _playerTimer.Tick+=(_,_)=>UpdatePlayer();
        _= _brightness.InitializeAsync();
        VideoSurface.PointerWheelChanged+=(_,e)=>{if(!_store.Backup.Bool("enableScrollVolume",true)||IsPlayerControl(e.OriginalSource))return;var point=e.GetCurrentPoint(VideoSurface);_playback.Player.Volume=Math.Clamp(_playback.Player.Volume+point.Properties.MouseWheelDelta/4000d,0,1);VolumeBar.Value=_playback.Player.Volume*100;ShowPlayerControls();e.Handled=true;};
        Canvas.SetZIndex(Notice,100);
        _playback.Player.Volume=Math.Clamp(_store.Backup.Number("playerVolume",70)/100,0,1);
        VolumeBar.Value=_playback.Player.Volume*100;SpeedBox.SelectedIndex=2;
        _playback.Player.MediaOpened+=(_,_)=>DispatcherQueue.TryEnqueue(()=>
        {
            _playerPhase="Opened";
            PlayerBusy.IsActive=false;
            PlayerCover.Visibility=Visibility.Collapsed;
            if((_resumePosition??_linkPosition) is double position){var duration=_playback.Player.PlaybackSession.NaturalDuration.TotalSeconds;_playback.Player.PlaybackSession.Position=TimeSpan.FromSeconds(Math.Clamp(position,0,Math.Max(0,duration)));_resumePosition=_linkPosition=null;}
            UpdatePlayerTimer();
        });
        _playback.Player.MediaFailed+=(_,e)=>DispatcherQueue.TryEnqueue(()=>
        { _playerPhase="Failed:"+e.ExtendedErrorCode.HResult.ToString("X8");PlayerBusy.IsActive=false;Tip("播放失败，可切换清晰度后重试。");WritePlaybackDiagnostic(); });
        _playback.Player.PlaybackSession.PlaybackStateChanged+=(_,_)=>DispatcherQueue.TryEnqueue(UpdatePlayerTimer);
        _playback.Player.PlaybackSession.PlaybackRateChanged+=(_,_)=>DispatcherQueue.TryEnqueue(()=>{if(_closed)return;DanmakuView.PlaybackRate=_playback.Player.PlaybackSession.PlaybackRate;DanmakuView.Seek(_playback.Player.PlaybackSession.Position.TotalSeconds);});
        _playback.Player.MediaEnded+=(_,_)=>DispatcherQueue.TryEnqueue(async()=>
        {
            _playerTimer.Stop();DanmakuView.Clear();
            if(_closed||PlayerPanel.Visibility!=Visibility.Visible||_playerPhase!="Opened")return;
            try{var repeat=(int)_store.Backup.Video.Long("playRepeat");var continued=false;if(repeat==2){Seek(0);_playback.Player.Play();continued=true;}else if(repeat is 1 or 3 or 4)continued=await AdvancePlaybackAsync(false,repeat==3,repeat==4);if(!continued&&_fullScreen&&_store.Backup.Bool("enableAutoExit",true))ToggleFullscreen();}catch(OperationCanceledException){}catch(Exception ex){Report(ex);}
        });
        var more=new MenuFlyout();var modes=new MenuFlyoutSubItem{Text="播放顺序"};var modeNames=new[]{"播完暂停","顺序播放","单个循环","列表循环","自动连播"};
        for(var i=0;i<modeNames.Length;i++){var mode=i;var item=new RadioMenuFlyoutItem{Text=modeNames[i],IsChecked=_store.Backup.Video.Long("playRepeat")==i,GroupName="PlaybackOrder"};item.Click+=(_,_)=>{_store.Backup.Video["playRepeat"]=mode;_store.Save();};modes.Items.Add(item);}more.Items.Add(modes);var danmaku=new MenuFlyoutItem{Text="弹幕设置"};danmaku.Click+=DanmakuSettings_Click;more.Items.Add(danmaku);PlaybackOrderButton.Flyout=more;
        VideoSurface.Holding+=(_,e)=>
        {
            if(IsPlayerControl(e.OriginalSource)||_details is null)return;
            if(e.HoldingState==Microsoft.UI.Input.HoldingState.Started&&_playback.Player.PlaybackSession.PlaybackState==MediaPlaybackState.Playing){_holding=true;_holdRate=_playback.Player.PlaybackSession.PlaybackRate;var speed=_store.Backup.Bool("enableAutoLongPressSpeed")?_holdRate*2:_store.Backup.Video.Double("longPressSpeedDefault",3);_playback.Player.PlaybackSession.PlaybackRate=Math.Clamp(speed,.25,5);GestureText.Text=$"{speed:0.##}x";GestureText.Visibility=Visibility.Visible;}
            else if(_holding){_holding=false;_playback.Player.PlaybackSession.PlaybackRate=_holdRate;GestureText.Visibility=Visibility.Collapsed;}
        };
    }
    private async Task OpenVideoAsync(VideoCard card,bool keepQueue=false,int? part=null,double? progressSeconds=null)
    {
        if(!keepQueue)_queue.Clear();
        _sourceVersion++;_details=null;_resolvedSource=null;_resumePosition=null;_linkPosition=progressSeconds;_playback.Stop();_playerTimer.Stop();_playerPhase="Resolving";
        _playerLoad?.Cancel();_playerLoad?.Dispose();_playerLoad=new();var ct=_playerLoad.Token;
        _danmakuSegments.Reset(0,ct);DanmakuView.Load([]);_danmakuNeedsDisplay=false;
        _danmakuPrepare?.Cancel();_pendingDanmaku=null;if(_holding){_playback.Player.PlaybackSession.PlaybackRate=_holdRate;_holding=false;}
        PlayerPanel.Visibility=Visibility.Visible;Navigation.Visibility=Visibility.Collapsed;
        PlayerCover.Source=string.IsNullOrEmpty(card.Cover)?null:new Microsoft.UI.Xaml.Media.Imaging.BitmapImage(new Uri(card.Cover));PlayerCover.Visibility=Visibility.Visible;
        if(Animate)DispatcherQueue.TryEnqueue(()=>Microsoft.UI.Xaml.Media.Animation.ConnectedAnimationService.GetForCurrentView().GetAnimation("VideoCover")?.TryStart(PlayerCover));
        PlayingTitle.Text=card.Title;PlayerBusy.IsActive=true;DanmakuView.Clear();CommentsList.ItemsSource=null;
        RelatedList.ItemsSource=null;_playerTab="related";SelectPlayerTab();ShowPlayerControls();
        _changingSource=true;QualityBox.Items.Clear();PartBox.ItemsSource=null;_changingSource=false;
        QueueButton.Visibility=PreviousVideoButton.Visibility=NextVideoButton.Visibility=Visibility.Collapsed;
        try
        {
            if(card.RoomId>0)
            {
                var live=await _api.LiveStreamAsync(card.RoomId,ct);await _playback.OpenAsync(live,"",ct);OwnerNameText.Text=card.Owner;VideoDescription.Text="";VideoBvid.Text="直播间 "+card.RoomId;VideoStats.Text=card.Stats;_details=null;PartBox.Visibility=Visibility.Collapsed;return;
            }
            _details=await _api.DetailsAsync(card,ct);ct.ThrowIfCancellationRequested();
            PlayingTitle.Text=_details.Card.Title;
            UpdateVideoIntroduction();
            var requestedCid=card.Cid>0?card.Cid:part is >0&&part<=_details.Parts.Count?_details.Parts[part.Value-1].Cid:_details.Card.Cid;_cid=_details.Parts.FirstOrDefault(x=>x.Cid==requestedCid)?.Cid??_details.Parts.FirstOrDefault()?.Cid??_details.Card.Cid;
            _changingSource=true;PartBox.ItemsSource=_details.Parts;PartBox.SelectedItem=_details.Parts.FirstOrDefault(x=>x.Cid==_cid);PartBox.Visibility=_details.Parts.Count>1?Visibility.Visible:Visibility.Collapsed;_changingSource=false;
            QueueButton.Visibility=_queue.Source is null?Visibility.Collapsed:Visibility.Visible;
            PreviousVideoButton.Visibility=NextVideoButton.Visibility=_queue.Source is not null||_details.Parts.Count>1?Visibility.Visible:Visibility.Collapsed;
            await Task.WhenAll(OpenPartAsync(ct),LoadCommentsAsync(true,ct),LoadRelatedAsync(ct));
            if(_details.Card.Bvid.Length>0){var relation=await _api.GetAsync("/x/web-interface/archive/relation",new(){["bvid"]=_details.Card.Bvid},ct:ct);ct.ThrowIfCancellationRequested();_liked=relation["like"]?.GetValue<bool>()??false;}
        }
        catch(OperationCanceledException){}
        catch(Exception ex){if(!ct.IsCancellationRequested){Report(ex);PlayerBusy.IsActive=false;}}
    }
    private async Task OpenPartAsync(CancellationToken ct,int? quality=null)
    {
        if(_details is null)return;
        var version=++_sourceVersion;
        _danmakuSegments.Reset(_cid,ct);
        _danmakuPrepare?.Cancel();_pendingDanmaku=null;
        _playerPhase="Resolving";_resolvedSource=null;_playback.Stop();_playerTimer.Stop();PlayerBusy.IsActive=true;DanmakuView.Clear();
        var source=await _api.PlayAsync(_details,_cid,quality??(int)_store.Backup.Number("defaultVideoQa",80),ct);
        ct.ThrowIfCancellationRequested();if(version!=_sourceVersion)return;
        _changingSource=true;QualityBox.Items.Clear();
        foreach(var (id,name) in source.Qualities)QualityBox.Items.Add(new ComboBoxItem{Content=name,Tag=id});
        QualityBox.SelectedItem=QualityBox.Items.OfType<ComboBoxItem>().FirstOrDefault(x=>(int)x.Tag==source.Quality);_changingSource=false;
        _resolvedSource=source;
        var autoPlay=_resumePosition is not null||_queueTransition||_store.Backup.Bool("autoPlayEnable",false);
        if(autoPlay||_store.Backup.Bool("preInitPlayer"))await StartResolvedPlaybackAsync(autoPlay,ct);
        else{_playback.Stop();_playerPhase="Ready";PlayerBusy.IsActive=false;PlayerCover.Visibility=Visibility.Visible;}
        UpdatePlayerTimer();
    }
    private async Task StartResolvedPlaybackAsync(bool autoPlay,CancellationToken ct)
    {
        if(_resolvedSource is null||_openingSourceVersion==_sourceVersion)return;var version=_sourceVersion;_openingSourceVersion=version;var cid=_cid;var source=_resolvedSource;
        try{_playerPhase="Opening";PlayerBusy.IsActive=true;await _playback.OpenAsync(source,_store.Backup.CookieHeader(3),ct,autoPlay);if(version==_sourceVersion&&DanmakuSwitch.IsOn)_=LoadDanmakuAsync(cid,version,ct);}
        finally{if(_openingSourceVersion==version)_openingSourceVersion=-1;}
    }
    private async Task LoadDanmakuAsync(long cid,int version,CancellationToken ct)
    {
        try
        {
            var position=_playback.Player.PlaybackSession.Position.TotalSeconds;
            var changed=await _danmakuSegments.EnsureAsync(position);ct.ThrowIfCancellationRequested();
            if(version!=_sourceVersion)return;
            if(changed){_danmakuNeedsDisplay=true;if(!_isHidden)ApplyCurrentDanmaku();}
        }
        catch(OperationCanceledException){}
        catch { if(!ct.IsCancellationRequested)Tip("弹幕暂时无法加载。"); }
    }
    private void ApplyCurrentDanmaku(bool force=false)
    {
        if(!force&&_pendingDanmaku is {} ready){DanmakuView.ReplaceUpcoming(ready,_playback.Player.PlaybackSession.Position.TotalSeconds);_pendingDanmaku=null;_danmakuNeedsDisplay=false;return;}
        _danmakuNeedsDisplay=false;if(!force&&_dmScheduledRevision==_danmakuSegments.Revision&&_dmScheduledSource==_sourceVersion)return;
        _danmakuPrepare?.Cancel();_danmakuPrepare?.Dispose();_danmakuPrepare=CancellationTokenSource.CreateLinkedTokenSource(_playerLoad?.Token??CancellationToken.None);var ct=_danmakuPrepare.Token;
        var version=_sourceVersion;var revision=_danmakuSegments.Revision;_dmScheduledSource=version;_dmScheduledRevision=revision;_pendingDanmaku=null;
        var items=_danmakuSegments.Items.ToArray();var merge=_store.Backup.Bool("mergeDanmaku");var selfHash=DanmakuSegments.UserHash(_store.Backup.Mid());var rules=_danmakuRules;
        _=Prepare();async Task Prepare()
        {
            try{var prepared=await Task.Run(()=>DanmakuSegments.Prepare(items,merge,selfHash,rules,ct),ct);if(ct.IsCancellationRequested||version!=_sourceVersion)return;if(_isHidden){_pendingDanmaku=prepared;_danmakuNeedsDisplay=true;}else DanmakuView.ReplaceUpcoming(prepared,_playback.Player.PlaybackSession.Position.TotalSeconds);}
            catch(OperationCanceledException){}catch(Exception ex){if(version==_sourceVersion)Report(ex);}
        }
    }
    private void UpdatePlayerTimer()
    {
        if(_closed)return;
        var playing=_playback.Player.PlaybackSession.PlaybackState==MediaPlaybackState.Playing;
        PlayPauseIcon.Glyph=playing?"\uE769":"\uE768";
        DanmakuView.SetPaused(!playing);
        if(playing && PlayerPanel.Visibility==Visibility.Visible && !_isHidden)_playerTimer.Start();else _playerTimer.Stop();
        UpdatePlayer();
    }
    private void UpdatePlayer()
    {
        if(PlayerPanel.Visibility!=Visibility.Visible || _isHidden)return;
        if(_danmakuNeedsDisplay)ApplyCurrentDanmaku();
        var session=_playback.Player.PlaybackSession;
        PlayPauseIcon.Glyph=session.PlaybackState==MediaPlaybackState.Playing?"\uE769":"\uE768";
        if(!_seeking){_syncSeek=true;SeekBar.Maximum=Math.Max(1,session.NaturalDuration.TotalSeconds);SeekBar.Value=session.Position.TotalSeconds;_syncSeek=false;}
        TimeText.Text=$"{FormatTime(session.Position.TotalSeconds)} / {FormatTime(session.NaturalDuration.TotalSeconds)}";
        if(DanmakuSwitch.IsOn && session.PlaybackState==MediaPlaybackState.Playing){DanmakuView.Tick(session.Position.TotalSeconds);if(_details is not null&&_playerLoad is not null)_=LoadDanmakuAsync(_cid,_sourceVersion,_playerLoad.Token);}
        if(session.PlaybackState==MediaPlaybackState.Playing && !_seeking && DateTimeOffset.UtcNow>_controlsUntil)PlayerControls.Visibility=Visibility.Collapsed;
    }
    private static string FormatTime(double seconds)
    {var t=TimeSpan.FromSeconds(Math.Max(0,seconds));return t.TotalHours>=1?$"{(int)t.TotalHours}:{t.Minutes:00}:{t.Seconds:00}":$"{(int)t.TotalMinutes}:{t.Seconds:00}";}
    private async void PlayPause_Click(object sender,RoutedEventArgs e)
    {
        if(_playback.Player.Source is null&&_resolvedSource is not null&&_playerLoad is not null){try{await StartResolvedPlaybackAsync(true,_playerLoad.Token);}catch(OperationCanceledException){}catch(Exception ex){PlayerBusy.IsActive=false;Report(ex);}return;}
        if(Animate)FluentMotion.Sink(PlayPauseIcon);
        if(_playback.Player.PlaybackSession.NaturalDuration.TotalSeconds>0&&_playback.Player.PlaybackSession.Position>=_playback.Player.PlaybackSession.NaturalDuration)Seek(0);
        if(_playback.Player.PlaybackSession.PlaybackState==MediaPlaybackState.Playing)_playback.Player.Pause();else _playback.Player.Play();
    }
    private void SeekBar_ValueChanged(object sender,RangeBaseValueChangedEventArgs e)
    {
        if(_syncSeek || _seeking || !_initialized)return;
        Seek(e.NewValue);
    }
    private void SeekBar_PointerPressed(object sender,PointerRoutedEventArgs e)=>_seeking=true;
    private void SeekBar_PointerReleased(object sender,PointerRoutedEventArgs e){_seeking=false;Seek(SeekBar.Value);}
    private void Seek(double seconds)
    {
        seconds=Math.Clamp(seconds,0,Math.Max(0,_playback.Player.PlaybackSession.NaturalDuration.TotalSeconds));
        _playback.Player.PlaybackSession.Position=TimeSpan.FromSeconds(seconds);DanmakuView.Seek(seconds);
    }
    private void Volume_ValueChanged(object sender,RangeBaseValueChangedEventArgs e)
    {if(_playback is not null)_playback.Player.Volume=Math.Clamp(e.NewValue/100,0,1);}
    private void Speed_SelectionChanged(object sender,SelectionChangedEventArgs e)
    {
        if(_playback is not null && SpeedBox.SelectedItem is string text && double.TryParse(text.TrimEnd('x'),CultureInfo.InvariantCulture,out var speed))_playback.Player.PlaybackSession.PlaybackRate=speed;
    }
    private async void Quality_SelectionChanged(object sender,SelectionChangedEventArgs e)
    {
        if(_changingSource || QualityBox.SelectedItem is not ComboBoxItem{Tag:int quality} || _playerLoad is null)return;
        try{_resumePosition=_playback.Player.PlaybackSession.Position.TotalSeconds;await OpenPartAsync(_playerLoad.Token,quality);}catch(Exception ex){Report(ex);}
    }
    private async void Part_SelectionChanged(object sender,SelectionChangedEventArgs e)
    {
        if(_changingSource || PartBox.SelectedItem is not VideoPart part || _playerLoad is null)return;
        _cid=part.Cid;_resumePosition=_linkPosition=null;
        try{await OpenPartAsync(_playerLoad.Token);}catch(Exception ex){Report(ex);}
    }
    private void Danmaku_Toggled(object sender,RoutedEventArgs e)
    {
        if(DanmakuView is null)return;
        DanmakuView.Visibility=DanmakuSwitch.IsOn?Visibility.Visible:Visibility.Collapsed;
        if(!DanmakuSwitch.IsOn)DanmakuView.Clear();else DanmakuView.Seek(_playback.Player.PlaybackSession.Position.TotalSeconds);
        if(_initialized&&_store.Backup.Bool("enableShowDanmaku",true)!=DanmakuSwitch.IsOn){_store.Backup.Set("enableShowDanmaku",DanmakuSwitch.IsOn);_store.Save();if(DanmakuSwitch.IsOn&&_playback.Player.Source is not null&&_playerLoad is not null)_=LoadDanmakuAsync(_cid,_sourceVersion,_playerLoad.Token);}
    }
    private async Task LoadCommentsAsync(bool reset,CancellationToken ct)
    {
        if(_details is null)return;
        if(reset){_commentPage=0;CommentsList.ItemsSource=new ObservableCollection<Comment>();}
        var part=_details.Parts.FirstOrDefault(x=>x.Cid==_cid);var comments=await _api.CommentsAsync(_details.Card.CourseId>0?part?.Aid??_details.Card.Aid:_details.Card.Aid,_commentPage+1,ct,_details.Card.CourseId>0?33:1);ct.ThrowIfCancellationRequested();
        if(CommentsList.ItemsSource is ObservableCollection<Comment> list)foreach(var item in comments)list.Add(item);
        _commentPage++;MoreCommentsButton.Visibility=comments.Count==0?Visibility.Collapsed:Visibility.Visible;
    }
    private async void MoreComments_Click(object sender,RoutedEventArgs e)
    {if(_playerLoad is null)return;MoreCommentsButton.IsEnabled=false;try{await LoadCommentsAsync(false,_playerLoad.Token);}catch(Exception ex){Report(ex);}finally{MoreCommentsButton.IsEnabled=true;}}
    private void ClosePlayer_Click(object sender,RoutedEventArgs e)=>ClosePlayer();
    private void ClosePlayer()
    {
        _sourceVersion++;_playerLoad?.Cancel();_playerTimer.Stop();_playback.Stop();DanmakuView.Load([]);CommentsList.ItemsSource=null;PlayerCover.Source=null;
        _playerPageLoad?.Cancel();PlayerSubPage.Visibility=Visibility.Collapsed;PlayerSubPage.Content=null;_closePlayerSubPage=null;_editDanmakuRule=null;_deleteDanmakuRule=null;PlayerBusy.IsActive=false;RelatedList.ItemsSource=null;_changingSource=true;PartBox.ItemsSource=null;QualityBox.Items.Clear();_changingSource=false;
        _quickSeekTimer?.Stop();_mouseTapTimer?.Stop();QuickSeekButton.Visibility=Visibility.Collapsed;if(_holding)_playback.Player.PlaybackSession.PlaybackRate=_holdRate;_holding=false;
        _queue.Clear();_resolvedSource=null;_resumePosition=_linkPosition=null;_resumeAfterMinimize=false;_playerPhase="Idle";
        _danmakuSegments.Reset(0);
        _danmakuPrepare?.Cancel();_pendingDanmaku=null;
        if(_fullScreen)ToggleFullscreen();
        if(AppWindow.Presenter.Kind==AppWindowPresenterKind.CompactOverlay)AppWindow.SetPresenter(AppWindowPresenterKind.Overlapped);
        PlayerPanel.Visibility=Visibility.Collapsed;Navigation.Visibility=Visibility.Visible;
        _store.Backup.Set("playerVolume",VolumeBar.Value);_store.Save();_details=null;
    }
    private void PlayerLayout_SizeChanged(object sender,SizeChangedEventArgs e)=>UpdatePlayerLayout(e.NewSize.Width,e.NewSize.Height);
    private void UpdatePlayerLayout(double width,double height)
    {
        if(width<1||height<1)return;
        var narrow=height>width || width<720;
        _portraitPlayer=narrow;
        if(_fullScreen)
        {CommentsColumn.Width=new(0);CommentsPanel.Visibility=Visibility.Collapsed;VideoSurface.Height=height;IntroScroll.Visibility=Visibility.Collapsed;return;}
        CommentsPanel.Visibility=Visibility.Visible;
        if(narrow)
        {
            CommentsColumn.Width=new(0);PlayerLayout.RowDefinitions[0].Height=GridLength.Auto;PlayerLayout.RowDefinitions[1].Height=new(1,GridUnitType.Star);
            Grid.SetRow(CommentsPanel,1);Grid.SetColumn(CommentsPanel,0);VideoSurface.Height=Math.Max(160,width*9/16);
            if(PlayerLeft.Children.Contains(IntroScroll)){PlayerLeft.Children.Remove(IntroScroll);SidePages.Children.Add(IntroScroll);Grid.SetRow(IntroScroll,0);}
            IntroTab.Visibility=Visibility.Visible;if(_playerTab=="related")_playerTab="intro";
            Grid.SetColumn(VideoActions,0);Grid.SetRow(VideoActions,1);Grid.SetColumnSpan(OwnerBlock,2);
        }
        else
        {
            // Exact sizing expression from _childWhenDisabledLandscapeInner.
            var left=Math.Clamp(height/width*1.08,.5,.7)*width;left=width-Math.Clamp(width-left,280,425);
            CommentsColumn.Width=new(width-left);PlayerLayout.RowDefinitions[0].Height=new(1,GridUnitType.Star);PlayerLayout.RowDefinitions[1].Height=new(0);Grid.SetRow(CommentsPanel,0);Grid.SetColumn(CommentsPanel,1);VideoSurface.Height=Math.Min(height,left*9/16);
            if(SidePages.Children.Contains(IntroScroll)){SidePages.Children.Remove(IntroScroll);PlayerLeft.Children.Add(IntroScroll);Grid.SetRow(IntroScroll,1);}
            IntroScroll.Visibility=Visibility.Visible;IntroTab.Visibility=Visibility.Collapsed;if(_playerTab=="intro")_playerTab="related";
            Grid.SetColumn(VideoActions,1);Grid.SetRow(VideoActions,0);Grid.SetColumnSpan(OwnerBlock,1);
        }
        SelectPlayerTab();
    }
    private void Fullscreen_Click(object sender,RoutedEventArgs e)=>ToggleFullscreen();
    private void ToggleFullscreen()
    {
        _fullScreen=!_fullScreen;AppWindow.SetPresenter(_fullScreen?AppWindowPresenterKind.FullScreen:AppWindowPresenterKind.Overlapped);
        DanmakuView.Configure(DanmakuPreferences.From(_store.Backup,_fullScreen));
        Root.RowDefinitions[0].Height=new(_fullScreen?0:32);TitleBar.Visibility=_fullScreen?Visibility.Collapsed:Visibility.Visible;
        UpdatePlayerLayout(PlayerLayout.ActualWidth,PlayerLayout.ActualHeight);
    }
    private void Compact_Click(object sender,RoutedEventArgs e)
    {AppWindow.SetPresenter(AppWindow.Presenter.Kind==AppWindowPresenterKind.CompactOverlay?AppWindowPresenterKind.Overlapped:AppWindowPresenterKind.CompactOverlay);}
    private void Player_KeyDown(object sender,KeyRoutedEventArgs e)
    {
        if(FocusManager.GetFocusedElement(Root.XamlRoot) is TextBox)return;
        if(!_store.Backup.Bool("keyboardControl",true))return;
        if(e.Key==VirtualKey.Space){PlayPause_Click(sender,new());e.Handled=true;}
        if(e.Key is VirtualKey.Left or VirtualKey.Right){Seek(_playback.Player.PlaybackSession.Position.TotalSeconds+(e.Key==VirtualKey.Left?-5:5));e.Handled=true;}
        if(e.Key==VirtualKey.F){ToggleFullscreen();e.Handled=true;}
        if(e.Key==VirtualKey.Escape){if(_fullScreen)ToggleFullscreen();else ClosePlayer();e.Handled=true;}
    }
    private void Surface_DoubleTapped(object sender,DoubleTappedRoutedEventArgs e)
    {
        if(IsPlayerControl(e.OriginalSource))return;_mouseTapTimer?.Stop();
        switch(PlayerGesturePolicy.DoubleTap(e.PointerDeviceType==Microsoft.UI.Input.PointerDeviceType.Mouse,e.GetPosition(VideoSurface).X,VideoSurface.ActualWidth,_store.Backup.Bool("enableQuickDouble",true),_details is null,false))
        {case PlayerDoubleTap.Fullscreen:ToggleFullscreen();break;case PlayerDoubleTap.TogglePlay:PlayPause_Click(sender,new());ShowPlayerControls();break;case PlayerDoubleTap.Backward:QueueQuickSeek(false);break;case PlayerDoubleTap.Forward:QueueQuickSeek(true);break;}e.Handled=true;
    }
    private bool IsPlayerControl(object? source)
    {for(var node=source as DependencyObject;node is not null&&!ReferenceEquals(node,VideoSurface);node=Microsoft.UI.Xaml.Media.VisualTreeHelper.GetParent(node))if(node is ButtonBase or Slider or ComboBox or ToggleSwitch)return true;return false;}
    private void Surface_Tapped(object sender,TappedRoutedEventArgs e)
    {
        if(IsPlayerControl(e.OriginalSource))return;
        if(e.PointerDeviceType==Microsoft.UI.Input.PointerDeviceType.Mouse)
        {_mouseTapTimer??=DispatcherQueue.CreateTimer();_mouseTapTimer.IsRepeating=false;_mouseTapTimer.Interval=TimeSpan.FromMilliseconds(250);_mouseTapTimer.Tick-=MouseTap;_mouseTapTimer.Tick+=MouseTap;_mouseTapTimer.Stop();_mouseTapTimer.Start();}
        else{PlayerControls.Visibility=PlayerControls.Visibility==Visibility.Visible?Visibility.Collapsed:Visibility.Visible;_controlsUntil=DateTimeOffset.UtcNow.AddSeconds(_store.Backup.Bool("enableLongShowControl")?30:4);}e.Handled=true;
    }
    private void MouseTap(DispatcherQueueTimer sender,object args){PlayPause_Click(VideoSurface,new());ShowPlayerControls();}
    private void QueueQuickSeek(bool forward)
    {
        var step=_store.Backup.Number("fastForBackwardDuration",10)*(forward?1:-1);if(Math.Sign(_quickSeekSeconds)!=Math.Sign(step))_quickSeekSeconds=0;_quickSeekSeconds+=step;
        QuickSeekButton.HorizontalAlignment=forward?HorizontalAlignment.Right:HorizontalAlignment.Left;QuickSeekButton.Width=VideoSurface.ActualWidth/4;QuickSeekButton.Content=$"{(forward?"⏩ 快进":"⏪ 快退")}{Math.Abs(_quickSeekSeconds):0}秒";QuickSeekButton.Visibility=Visibility.Visible;
        _quickSeekTimer??=DispatcherQueue.CreateTimer();_quickSeekTimer.IsRepeating=false;_quickSeekTimer.Interval=TimeSpan.FromMilliseconds(400);_quickSeekTimer.Tick-=SubmitQuickSeek;_quickSeekTimer.Tick+=SubmitQuickSeek;_quickSeekTimer.Stop();_quickSeekTimer.Start();
    }
    private void SubmitQuickSeek(DispatcherQueueTimer sender,object args){Seek(_playback.Player.PlaybackSession.Position.TotalSeconds+_quickSeekSeconds);_quickSeekSeconds=0;QuickSeekButton.Visibility=Visibility.Collapsed;_playback.Player.Play();}
    private void QuickSeek_Click(object sender,RoutedEventArgs e)=>QueueQuickSeek(_quickSeekSeconds>0);
    private void Surface_PointerMoved(object sender,PointerRoutedEventArgs e)=>ShowPlayerControls();
    private void ShowPlayerControls(){PlayerControls.Visibility=Visibility.Visible;_controlsUntil=DateTimeOffset.UtcNow.AddSeconds(_store.Backup.Bool("enableLongShowControl")?30:4);}
    private async void PlayerHome_Click(object sender,RoutedEventArgs e){ClosePlayer();await NavigateAsync("首页");}
    private void PlayerTab_Click(object sender,RoutedEventArgs e){_playerTab=((ToggleButton)sender).Tag.ToString()!;SelectPlayerTab();}
    private void SelectPlayerTab()
    {RelatedTab.IsChecked=_playerTab=="related";CommentsTab.IsChecked=_playerTab=="comments";IntroTab.IsChecked=_playerTab=="intro";RelatedList.Visibility=_playerTab=="related"?Visibility.Visible:Visibility.Collapsed;CommentsContainer.Visibility=_playerTab=="comments"?Visibility.Visible:Visibility.Collapsed;if(_portraitPlayer)IntroScroll.Visibility=_playerTab=="intro"?Visibility.Visible:Visibility.Collapsed;}
    private async void Related_ItemClick(object sender,ItemClickEventArgs e){if(e.ClickedItem is VideoCard card)await OpenVideoAsync(card);}
    private async Task LoadRelatedAsync(CancellationToken ct)
    {if(_details is null||string.IsNullOrEmpty(_details.Card.Bvid))return;try{var data=await _api.RelatedAsync(_details.Card.Bvid,ct);ct.ThrowIfCancellationRequested();RelatedList.ItemsSource=data.Items().Select(VideoCard.From).ToList();}catch(OperationCanceledException){}catch(Exception ex){Report(ex);}}
    private void UpdateVideoIntroduction()
    {
        if(_details is null)return;var raw=_details.Raw;OwnerNameText.Text=_details.Card.Owner;OwnerMetaText.Text="";
        if(Uri.TryCreate(raw["owner"].Str("face"),UriKind.Absolute,out var face))OwnerFace.ProfilePicture=new Microsoft.UI.Xaml.Media.Imaging.BitmapImage(face){DecodePixelWidth=80};
        VideoDescription.Text=_details.Description;VideoBvid.Text=_details.Card.Bvid;VideoStats.Text=$"▷ {_details.Card.Stats}   ▤ {_details.Card.DanmakuCount}   {_details.Card.PublishDate}";CommentsTab.Content="评论 "+raw["stat"].Str("reply");
        SetAction(LikeButton,"\uE8E1",Json.Count(raw["stat"].Long("like")));SetAction(CoinButton,"\uE7C6",Json.Count(raw["stat"].Long("coin")));SetAction(FavoriteButton,"\uE734",Json.Count(raw["stat"].Long("favorite")));SetAction(LaterButton,"\uE823","再看");SetAction(ShareButton,"\uE72D",Json.Count(raw["stat"].Long("share")));
    }
    private static void SetAction(Button button,string glyph,string label)
    {var stack=new StackPanel{Spacing=6};stack.Children.Add(new FontIcon{Glyph=glyph,FontSize=20});stack.Children.Add(new TextBlock{Text=label,FontSize=12,HorizontalAlignment=HorizontalAlignment.Center});button.Content=stack;}
    private async void Follow_Click(object sender,RoutedEventArgs e)
    {if(_details is null)return;await PlayerActionAsync(async()=>{await _api.PostAsync("/x/relation/modify",new(){["fid"]=_details.Card.Mid.ToString(),["act"]="1",["re_src"]="11"});FollowButton.Content="已关注";});}
    private void Share_Click(object sender,RoutedEventArgs e)
    {if(_details is null)return;var data=new Windows.ApplicationModel.DataTransfer.DataPackage();data.SetText("https://www.bilibili.com/video/"+_details.Card.Bvid);Windows.ApplicationModel.DataTransfer.Clipboard.SetContent(data);Tip("已复制链接");}
    private void Surface_ManipulationStarted(object sender,ManipulationStartedRoutedEventArgs e)
    {_pan=IsPlayerControl(e.OriginalSource)?PlayerPan.Disabled:PlayerPan.Pending;_gestureStartX=e.Position.X;_gestureBrightness=_brightness.Value;_gesturePosition=_playback.Player.PlaybackSession.Position.TotalSeconds;_gestureVolume=_playback.Player.Volume;_gestureX=_gestureY=0;_panFullscreenChanged=false;_seekCanceled=false;}
    private void Surface_ManipulationDelta(object sender,ManipulationDeltaRoutedEventArgs e)
    {
        _gestureX+=e.Delta.Translation.X;_gestureY+=e.Delta.Translation.Y;
        if(_pan==PlayerPan.Pending)_pan=PlayerGesturePolicy.Pan(_gestureX,_gestureY,_gestureStartX,VideoSurface.ActualWidth,_brightness.Supported,_store.Backup.Bool("enableSlideVolumeBrightness",true),_store.Backup.Bool("enableSlideFS",true));
        if(_pan is PlayerPan.Pending or PlayerPan.Disabled)return;
        GestureText.Visibility=Visibility.Visible;
        if(_pan==PlayerPan.Seek){if(_details is null)return;_seekCanceled=e.Position.Y<=VideoSurface.ActualHeight*.125&&(e.Position.X>=VideoSurface.ActualWidth*.875||e.Position.X<=VideoSurface.ActualWidth*.125);GestureText.Text=_seekCanceled?"松开手指，取消进退":FormatTime(PlayerGesturePolicy.SeekTarget(_gesturePosition,_gestureX,VideoSurface.ActualWidth,SeekBar.Maximum,_store.Backup.Number("sliderDuration",90),_store.Backup.Bool("useRelativeSlide")));}
        else if(_pan==PlayerPan.Volume){var volume=Math.Clamp(_gestureVolume-_gestureY/Math.Max(1,VideoSurface.ActualHeight*.5),0,1);_playback.Player.Volume=volume;VolumeBar.Value=volume*100;GestureText.Text=$"音量 {volume:P0}";}
        else if(_pan==PlayerPan.Brightness){var level=Math.Clamp(_gestureBrightness-_gestureY/Math.Max(1,VideoSurface.ActualHeight*3),0,1);_brightness.Set(level);GestureText.Text=$"亮度 {level:P0}";}
        else if(!_panFullscreenChanged&&Math.Abs(_gestureY)>2.5){_panFullscreenChanged=true;var target=(_gestureY<0)^_store.Backup.Bool("fullScreenGestureReverse");if(target!=_fullScreen)ToggleFullscreen();}
    }
    private void Surface_ManipulationCompleted(object sender,ManipulationCompletedRoutedEventArgs e)
    {if(_pan==PlayerPan.Seek&&!_seekCanceled&&_details is not null)Seek(PlayerGesturePolicy.SeekTarget(_gesturePosition,_gestureX,VideoSurface.ActualWidth,SeekBar.Maximum,_store.Backup.Number("sliderDuration",90),_store.Backup.Bool("useRelativeSlide")));_pan=PlayerPan.Pending;GestureText.Visibility=Visibility.Collapsed;}
    private async Task PlayerActionAsync(Func<Task> action)
    {try{await action();Tip("已完成");}catch(Exception ex){Report(ex);}}
    private async void Like_Click(object sender,RoutedEventArgs e)
    {if(_details is null)return;await PlayerActionAsync(async()=>{await _api.PostAsync("/x/web-interface/archive/like",new(){["aid"]=_details.Card.Aid.ToString(),["like"]=_liked?"2":"1"});_liked=!_liked;((Button)sender).Content=_liked?"已点赞":"点赞";});}
    private async void Later_Click(object sender,RoutedEventArgs e)
    {if(_details is null)return;await PlayerActionAsync(async()=>await _api.PostAsync("/x/v2/history/toview/add",new(){["aid"]=_details.Card.Aid.ToString()}));}
    private async void Coin_Click(object sender,RoutedEventArgs e)
    {
        if(_details is null)return;
        var dialog=new ContentDialog{XamlRoot=Root.XamlRoot,Title="投币",Content="投 1 枚硬币给这个视频？",PrimaryButtonText="投币",CloseButtonText="取消",DefaultButton=ContentDialogButton.Close};
        if(await dialog.ShowAsync()==ContentDialogResult.Primary)await PlayerActionAsync(async()=>await _api.PostAsync("/x/web-interface/coin/add",new(){["aid"]=_details.Card.Aid.ToString(),["multiply"]="1",["select_like"]="0"}));
    }
    private async void Favorite_Click(object sender,RoutedEventArgs e)
    {
        if(_details is null)return;
        try
        {
            var folders=await _api.FavoriteFoldersAsync(default);var combo=new ComboBox{HorizontalAlignment=HorizontalAlignment.Stretch};
            foreach(var f in folders["list"].Items())combo.Items.Add(new ComboBoxItem{Content=f.Str("title"),Tag=f.Long("id")});
            combo.SelectedIndex=0;var dialog=new ContentDialog{XamlRoot=Root.XamlRoot,Title="收藏到",Content=combo,PrimaryButtonText="收藏",CloseButtonText="取消",IsPrimaryButtonEnabled=combo.Items.Count>0};
            if(await dialog.ShowAsync()==ContentDialogResult.Primary && combo.SelectedItem is ComboBoxItem folder)
                await PlayerActionAsync(async()=>await _api.PostAsync("/x/v3/fav/resource/deal",new(){["rid"]=_details.Card.Aid.ToString(),["type"]="2",["add_media_ids"]=folder.Tag.ToString()!}));
        }
        catch(Exception ex){Report(ex);}
    }
    private void WritePlaybackDiagnostic()
    {
        var diagnostic=new JsonObject{["phase"]=_playerPhase,["positionSeconds"]=_playback.Player.PlaybackSession.Position.TotalSeconds,["durationSeconds"]=_playback.Player.PlaybackSession.NaturalDuration.TotalSeconds};
        File.WriteAllText(Path.Combine(AppStore.Root,"playback-diagnostic.json"),diagnostic.ToJsonString());
    }
}
