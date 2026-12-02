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
    private ReplyController? _videoReplies;
    private ReplyViewContext? _videoReplyContext;
    private bool _videoReplyFailed;
    private bool _relatedLoading,_relatedFailed;
    private string _relatedState="idle";
    private int? _relatedApiCode;
    private string? _relatedErrorType;
    private string _videoStage="idle";
    private int? _videoApiCode;
    private string? _videoErrorType;
    private int _relatedCount;
    private bool _coined,_favorited,_tripleTriggered,_tripleBusy;
    private long _likeCount,_coinCount,_favoriteCount,_shareCount;
    private DispatcherQueueTimer? _tripleTimer;
    private double _videoScale=1,_gestureScale=1;
    private bool _scaling,_controlsLocked,_shortTransport,_optionsExpanded;
    private double _gestureWidth,_gestureHeight;
    private bool _syncSeek,_seeking,_changingSource,_liked,_fullScreen;
    private double _gesturePosition,_gestureVolume,_gestureX,_gestureY;
    private double? _resumePosition;
    private double? _linkPosition;
    private double _holdRate=1;
    private string _playerPhase="Idle";
    private int _sourceVersion;
    private DateTimeOffset _controlsUntil;
    private bool _portraitPlayer;
    private string _playerTab="related";
    private readonly DisplayBrightness _brightness=new();
    private PlayerPan _pan;
    private double _gestureStartX,_gestureBrightness;
    private bool _panFullscreenChanged,_seekCanceled,_holding;
    private DispatcherQueueTimer? _quickSeekTimer,_mouseTapTimer,_controlsTimer;
    private bool _tapIsMouse;
    private Windows.Foundation.Point? _lastMousePoint;
    private DateTimeOffset _lastDoubleTap;
    [System.Runtime.InteropServices.DllImport("user32.dll")]private static extern uint GetDoubleClickTime();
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
        _playerTimer=DispatcherQueue.CreateTimer();_playerTimer.Interval=TimeSpan.FromMilliseconds(DanmakuSwitch.IsOn?100:_store.Bool("eco",true)?500:250);
        DanmakuView.Density=_store.Bool("eco",true)?.7:1;
        SeekBar.AddHandler(UIElement.PointerPressedEvent,new PointerEventHandler(SeekBar_PointerPressed),true);
        SeekBar.AddHandler(UIElement.PointerReleasedEvent,new PointerEventHandler(SeekBar_PointerReleased),true);
        SeekBar.PointerCaptureLost+=(_,_)=>{if(_seeking){_seeking=false;Seek(SeekBar.Value);ShowPlayerControls();}};
        SeekBar.PointerCanceled+=(_,_)=>{_seeking=false;HideProgressHover();UpdatePlayer();};
        SeekBar.PointerEntered+=ProgressHover;SeekBar.PointerMoved+=ProgressHover;SeekBar.PointerExited+=(_,_)=>HideProgressHover();
        _playerTimer.Tick+=(_,_)=>UpdatePlayer();
        _controlsTimer=DispatcherQueue.CreateTimer();_controlsTimer.Interval=TimeSpan.FromMilliseconds(200);_controlsTimer.Tick+=(_,_)=>CheckControlsTimeout();
        VideoSurface.PointerEntered+=(_,e)=>{if(e.Pointer.PointerDeviceType==Microsoft.UI.Input.PointerDeviceType.Mouse)ShowPlayerControls();};
        VideoSurface.PointerExited+=(_,e)=>{if(e.Pointer.PointerDeviceType!=Microsoft.UI.Input.PointerDeviceType.Mouse)return;var pt=e.GetCurrentPoint(VideoSurface).Position;if(pt.X<=0||pt.Y<=0||pt.X>=VideoSurface.ActualWidth||pt.Y>=VideoSurface.ActualHeight){_lastMousePoint=null;if(!_seeking&&!_transportMenuOpen)SetPlayerControlsVisible(false);}};
        PlayerGestureSurface.PointerPressed+=Surface_MousePressed;
        PlayerGestureSurface.PointerReleased+=Surface_MouseReleased;
        PlayerGestureSurface.PointerCanceled+=(_,_)=>_pendingMouseFullscreen=null;
        PlayerGestureSurface.PointerCaptureLost+=(_,_)=>_pendingMouseFullscreen=null;
        VideoSurface.AddHandler(UIElement.PointerMovedEvent,new PointerEventHandler(Surface_PointerMoved),true);
        _= _brightness.InitializeAsync();
        VideoSurface.PointerWheelChanged+=(_,e)=>{if(_controlsLocked||!_store.Backup.Bool("enableScrollVolume",true)||IsPlayerControl(e.OriginalSource))return;var point=e.GetCurrentPoint(VideoSurface);_playback.Player.Volume=Math.Clamp(_playback.Player.Volume+point.Properties.MouseWheelDelta/4000d,0,1);VolumeBar.Value=_playback.Player.Volume*100;ShowPlayerControls();e.Handled=true;};
        Canvas.SetZIndex(Notice,100);
        _playback.Player.Volume=Math.Clamp(_store.Backup.Number("playerVolume",70)/100,0,1);
        VolumeBar.Value=_playback.Player.Volume*100;ApplyDefaultSpeed();
        var playerDispatcher=DispatcherQueue;
        _playback.Player.MediaOpened+=(_,_)=>playerDispatcher.TryEnqueue(()=>
        {
            if(_closed)return;
            _playerPhase="Opened";
            PlayerBusy.IsActive=false;
            PlayerCover.Visibility=Visibility.Collapsed;
            if((_resumePosition??_linkPosition) is double position){var duration=_playback.Player.PlaybackSession.NaturalDuration.TotalSeconds;_playback.Player.PlaybackSession.Position=TimeSpan.FromSeconds(Math.Clamp(position,0,Math.Max(0,duration)));_resumePosition=_linkPosition=null;}
            if(_audioPageActive){UpdatePlayerTimer();return;}
            RenderChapterStrip();RenderSponsorTrack();if(PlayerControls.Visibility==Visibility.Visible)ShowPlayerControls();
            UpdatePlayerTimer();if(_videoReplies is not null)UpdateVideoReplyHeader();
        });
        _playback.Player.MediaFailed+=(_,e)=>playerDispatcher.TryEnqueue(()=>
        { if(_closed)return;_playerPhase="Failed:"+e.ExtendedErrorCode.HResult.ToString("X8");PlayerBusy.IsActive=false;Tip("播放失败，可切换清晰度后重试。");WritePlaybackDiagnostic(); });
        _playback.Player.PlaybackSession.PlaybackStateChanged+=(_,_)=>playerDispatcher.TryEnqueue(UpdatePlayerTimer);
        _playback.Player.PlaybackSession.PlaybackRateChanged+=(_,_)=>playerDispatcher.TryEnqueue(()=>{if(_closed)return;DanmakuView.PlaybackRate=_playback.Player.PlaybackSession.PlaybackRate;});
        _playback.Player.MediaEnded+=(_,_)=>playerDispatcher.TryEnqueue(async()=>
        {
            if(_closed||PlayerPanel.Visibility!=Visibility.Visible||_playerPhase!="Opened")return;
            if(_audioPageActive){CaptureHistory(true,true);_playerTimer.Stop();try{if(_advanceAudioPage is {} advance)await advance();}catch(OperationCanceledException){}catch(Exception ex){Report(ex);}return;}
            if(_timelineLive){_playerTimer.Stop();Tip("直播已结束或线路断开，可刷新线路");return;}
            CaptureHistory(true,true);_playerTimer.Stop();DanmakuView.Clear();
            try{var repeat=(int)_store.Backup.Video.Long("playRepeat");var continued=false;if(repeat==2){Seek(0);_playback.Player.Play();continued=true;}else if(repeat is 1 or 3 or 4)continued=await AdvancePlaybackAsync(false,repeat==3,repeat==4);if(!continued&&_fullScreen&&_store.Backup.Bool("enableAutoExit",true))ToggleFullscreen();}catch(OperationCanceledException){}catch(Exception ex){Report(ex);}
        });
        var more=new MenuFlyout();var modes=new MenuFlyoutSubItem{Text="播放顺序"};var modeNames=SourceSettings.RepeatLabels;
        for(var i=0;i<modeNames.Length;i++){var mode=i;var item=new RadioMenuFlyoutItem{Text=modeNames[i],IsChecked=_store.Backup.Video.Long("playRepeat")==i,GroupName="PlaybackOrder"};item.Click+=(_,_)=>{_store.Backup.Video["playRepeat"]=mode;_store.Save();};modes.Items.Add(item);}more.Opening+=(_,_)=>{foreach(var item in modes.Items.OfType<RadioMenuFlyoutItem>().Select((value,index)=>(value,index)))item.value.IsChecked=_store.Backup.Video.Long("playRepeat")==item.index;};more.Items.Add(modes);var danmaku=new MenuFlyoutItem{Text="弹幕设置"};danmaku.Click+=DanmakuSettings_Click;more.Items.Add(danmaku);var sponsor=new MenuFlyoutItem{Text="跳过片段"};sponsor.Click+=SponsorDetails_Click;more.Items.Add(sponsor);var postSponsor=new MenuFlyoutItem{Text="提交片段"};postSponsor.Click+=SponsorSubmit_Click;more.Items.Add(postSponsor);var cast=new MenuFlyoutItem{Text="投屏"};cast.Click+=Cast_Click;more.Items.Add(cast);var audio=new MenuFlyoutItem{Text="音频播放"};audio.Click+=AudioPage_Click;more.Items.Add(audio);PlaybackOrderButton.Flyout=more;
        InitializeVideoActionHold();InitializeFavoriteHold();
        PlayerGestureSurface.PointerCanceled+=(_,_)=>CancelPlayerGesture();
        PlayerGestureSurface.PointerReleased+=(_,_)=>EndPlayerHold();
        PlayerGestureSurface.Holding+=(_,e)=>
        {
            if((_details is null&&!_offlinePlayback)||_controlsLocked)return;
            if(e.HoldingState==Microsoft.UI.Input.HoldingState.Started&&_pan==PlayerPan.Pending&&!_scaling&&_playback.Player.PlaybackSession.PlaybackState==MediaPlaybackState.Playing){_holding=true;_holdRate=_playback.Player.PlaybackSession.PlaybackRate;var speed=_store.Backup.Bool("enableAutoLongPressSpeed")?_holdRate*2:_store.Backup.Video.Double("longPressSpeedDefault",3);_playback.Player.PlaybackSession.PlaybackRate=Math.Clamp(speed,.25,5);GestureText.Text=$"{speed:0.##}x";GestureText.Visibility=Visibility.Visible;}
            else if(_holding)EndPlayerHold();
        };
    }
    private async Task OpenVideoAsync(VideoCard card,bool keepQueue=false,int? part=null,double? progressSeconds=null)
    {
        if(_closed)return;
        _abortAudioPage?.Invoke();_closeCastPage?.Invoke();CaptureHistory(true);ResetSubtitles();ResetVideoReplies();CancelPlayerGesture();ResetVideoScale();_controlsLocked=false;_optionsExpanded=false;UpdateTransportOptions();_quickSeekTimer?.Stop();_mouseTapTimer?.Stop();_quickSeekSeconds=0;QuickSeekButton.Visibility=Visibility.Collapsed;_tripleTimer?.Stop();_tripleTriggered=false;
        _autoEnteredFullscreen=false;_relatedLoading=_relatedFailed=false;_relatedState="idle";_relatedCount=0;_relatedApiCode=null;_relatedErrorType=null;_videoApiCode=null;_videoErrorType=null;_videoStage="details";if(!keepQueue)_queue.Clear();
        ResetLive();ResetTimeline(card.RoomId>0);_offlinePlayback=false;VideoActions.Visibility=FollowButton.Visibility=Visibility.Visible;_sourceVersion++;_details=null;_resolvedSource=null;_resumePosition=null;_linkPosition=progressSeconds;_playback.Stop();_playerTimer.Stop();_playerPhase="Resolving";
        _playerLoad?.Cancel();_playerLoad?.Dispose();_playerLoad=new();var ct=_playerLoad.Token;
        _danmakuSegments.Reset(0,ct);DanmakuView.Load([]);_danmakuNeedsDisplay=false;
        _danmakuPrepare?.Cancel();_pendingDanmaku=null;if(_holding){_playback.Player.PlaybackSession.PlaybackRate=_holdRate;_holding=false;}
        PlayerPanel.Visibility=Visibility.Visible;Navigation.Visibility=Visibility.Collapsed;
        PlayerCover.Source=card.CoverUri is {} cover?new Microsoft.UI.Xaml.Media.Imaging.BitmapImage(cover):null;PlayerCover.Visibility=Visibility.Visible;
        if(Animate)DispatcherQueue.TryEnqueue(()=>Microsoft.UI.Xaml.Media.Animation.ConnectedAnimationService.GetForCurrentView().GetAnimation("VideoCover")?.TryStart(PlayerCover));
        PlayingTitle.Text=card.Title;PlayerBusy.IsActive=true;DanmakuView.Clear();CommentsList.ItemsSource=null;
        _lastMousePoint=null;_lastDoubleTap=default;MiniPlaybackProgress.Value=0;RelatedList.ItemsSource=null;_playerTab=_portraitPlayer?"intro":"related";ApplyDefaultSpeed();SelectPlayerTab();ShowPlayerControls();
        _changingSource=true;QualityBox.Items.Clear();PartBox.ItemsSource=null;_changingSource=false;
        QueueButton.Visibility=PreviousVideoButton.Visibility=NextVideoButton.Visibility=Visibility.Collapsed;
        try
        {
            if(card.RoomId>0)
            {
                await OpenLiveRoomAsync(card,ct);return;
            }
            var details=await _api.DetailsAsync(card,ct);ct.ThrowIfCancellationRequested();_details=details;_videoStage="introduction";
            PlayingTitle.Text=details.Card.Title;
            UpdateVideoIntroduction();ConfigurePlayerTabs(true);
            var requestedCid=card.Cid>0?card.Cid:part is >0&&part<=_details.Parts.Count?_details.Parts[part.Value-1].Cid:_details.Card.Cid;_cid=_details.Parts.FirstOrDefault(x=>x.Cid==requestedCid)?.Cid??_details.Parts.FirstOrDefault()?.Cid??_details.Card.Cid;
            _changingSource=true;PartBox.ItemsSource=_details.Parts;PartBox.SelectedItem=_details.Parts.FirstOrDefault(x=>x.Cid==_cid);PartBox.Visibility=_details.Parts.Count>1?Visibility.Visible:Visibility.Collapsed;_changingSource=false;
            QueueButton.Visibility=_queue.Source is null?Visibility.Collapsed:Visibility.Visible;
            PreviousVideoButton.Visibility=NextVideoButton.Visibility=_queue.Source is not null||_details.Parts.Count>1?Visibility.Visible:Visibility.Collapsed;
            // Optional data must never determine whether native playback can initialize.
            var related=LoadRelatedAsync(ct);var relation=LoadVideoRelationAsync(details,ct);
            _videoStage="resolve";await OpenPartAsync(ct);ct.ThrowIfCancellationRequested();
            _videoStage="ready";WritePlaybackDiagnostic();
            if(_playerTab=="comments")await LoadCommentsAsync(false,ct);
            await Task.WhenAll(related,relation);
        }
        catch(OperationCanceledException){}
        catch(Exception ex){if(!ct.IsCancellationRequested){_videoErrorType=ex.GetType().Name;_videoApiCode=(ex as BiliApiException)?.Code;_playerPhase="Failed:"+_videoStage;Report(ex);PlayerBusy.IsActive=false;WritePlaybackDiagnostic();}}
    }
    private async Task LoadVideoRelationAsync(VideoDetails details,CancellationToken ct)
    {
        if(details.Card.Bvid.Length==0||!_api.HasMainAccount)return;
        try
        {
            var relation=await _api.GetAsync("/x/web-interface/archive/relation",new(){["bvid"]=details.Card.Bvid},ct:ct);
            ct.ThrowIfCancellationRequested();if(!ReferenceEquals(details,_details))return;
            _liked=relation.Bool("like");_coined=relation.Long("coin")>0;_favorited=relation.Bool("favorite");UpdateVideoActions();
        }
        catch(OperationCanceledException){}
        catch(Exception){/* Relation is optional, including guests and unsupported video types. */}
    }
    private async Task OpenPartAsync(CancellationToken ct,int? quality=null)
    {
        if(_closed||_details is null)return;
        _abortAudioPage?.Invoke();_closeCastPage?.Invoke();CaptureHistory(true);var version=++_sourceVersion;
        ResetTimeline(preserveSponsor:quality is not null);ResetSubtitles();_danmakuSegments.Reset(_cid,ct);
        _danmakuPrepare?.Cancel();_pendingDanmaku=null;
        _playerPhase="Resolving";_resolvedSource=null;_playback.Stop();_playerTimer.Stop();PlayerBusy.IsActive=true;DanmakuView.Clear();
        var source=await _api.PlayAsync(_details,_cid,quality??(int)_store.Backup.Number("defaultVideoQa",127),ct);
        ct.ThrowIfCancellationRequested();if(version!=_sourceVersion)return;
        _changingSource=true;QualityBox.Items.Clear();
        foreach(var (id,name) in source.Qualities)QualityBox.Items.Add(new ComboBoxItem{Content=name,Tag=id});
        QualityBox.SelectedItem=QualityBox.Items.OfType<ComboBoxItem>().FirstOrDefault(x=>(int)x.Tag==source.Quality);QualityMenuButton.Content=QualityLabel(source.Quality);_changingSource=false;
        _resolvedSource=source;_=LoadSponsorAsync(_details,source,_cid,version,ct);
        var autoPlay=_resumePosition is not null||_queueTransition||_store.Backup.Bool("autoPlayEnable",false);
        if(autoPlay||_store.Backup.Bool("preInitPlayer"))await StartResolvedPlaybackAsync(autoPlay,ct);
        else{_playback.Stop();_playerPhase="Ready";PlayerBusy.IsActive=false;PlayerCover.Visibility=Visibility.Visible;}
        UpdatePlayerTimer();_=LoadSubtitleTracksAsync(true);_=LoadTimelineAsync(_details,_cid,version,ct);
    }
    private async Task StartResolvedPlaybackAsync(bool autoPlay,CancellationToken ct)
    {
        if(_closed||_resolvedSource is null||_openingSourceVersion==_sourceVersion)return;var version=_sourceVersion;_openingSourceVersion=version;var cid=_cid;var source=_resolvedSource;
        try{_playerPhase="Opening";PlayerBusy.IsActive=true;if(autoPlay)SetPlayerControlsVisible(false);await _playback.OpenAsync(source,_store.Backup.CookieHeader(3),ct,autoPlay);ct.ThrowIfCancellationRequested();if(!_closed&&version==_sourceVersion&&DanmakuSwitch.IsOn)_=LoadDanmakuAsync(cid,version,ct);}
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
    private bool _autoEnteredFullscreen;
    private void ApplyDefaultSpeed()
    {
        var desired=SourceSettings.Speed(_store.Backup,"playSpeedDefault",1);var speeds=SourceSettings.Speeds(_store.Backup).Append(desired).Distinct().Order().Select(x=>x.ToString("0.##",CultureInfo.InvariantCulture)+"x").ToArray();
        SpeedBox.Items.Clear();foreach(var item in speeds)SpeedBox.Items.Add(item);SpeedBox.SelectedItem=desired.ToString("0.##",CultureInfo.InvariantCulture)+"x";_playback.Player.PlaybackSession.PlaybackRate=desired;
    }
    private void ConfigurePlayerTabs(bool initial=false)
    {
        if(_timelineLive){CommentsTab.Visibility=RelatedTab.Visibility=Visibility.Collapsed;LiveChatTab.Visibility=Visibility.Visible;if(_playerTab!="intro"||!_portraitPlayer)_playerTab="live";SelectPlayerTab();return;}
        LiveChatTab.Visibility=Visibility.Collapsed;
        var allowReplies=_details is not null&&SourceSettings.ShowReplies(_store.Backup,_details.Card.SeasonId>0||_details.Card.EpisodeId>0);
        var allowRelated=!_offlinePlayback&&_store.Backup.Bool("showRelatedVideo",true);
        CommentsTab.Visibility=allowReplies?Visibility.Visible:Visibility.Collapsed;RelatedTab.Visibility=allowRelated?Visibility.Visible:Visibility.Collapsed;
        if(initial&&allowReplies&&_store.Backup.Bool("defaultShowComment"))_playerTab="comments";
        if(_playerTab=="comments"&&!allowReplies||_playerTab=="related"&&!allowRelated)_playerTab=_portraitPlayer?"intro":allowRelated?"related":allowReplies?"comments":"intro";
        SelectPlayerTab();
    }
    private void UpdatePlayerTimer()
    {
        if(_closed)return;
        var playing=_playback.Player.PlaybackSession.PlaybackState==MediaPlaybackState.Playing;
        if(_audioPageActive){if(!playing)CaptureHistory(true);if(playing&&!_isHidden)_playerTimer.Start();else _playerTimer.Stop();_updateAudioPage?.Invoke();return;}
        if(playing&&!_autoEnteredFullscreen&&_store.Backup.Bool("enableAutoEnter")&&PlayerPanel.Visibility==Visibility.Visible){_autoEnteredFullscreen=true;if(!_fullScreen&&AppWindow.Presenter.Kind!=AppWindowPresenterKind.CompactOverlay)ToggleFullscreen();}
        PlayPauseIcon.Glyph=playing?"\uE769":"\uE768";
        if(!playing){CaptureHistory(true);if(_timelineLive)DanmakuView.Clear();}DanmakuView.SetPaused(!playing);
        if(playing && PlayerPanel.Visibility==Visibility.Visible && !_isHidden)_playerTimer.Start();else _playerTimer.Stop();
        UpdatePlayer();
    }
    private void UpdatePlayer()
    {
        if(_closed||PlayerPanel.Visibility!=Visibility.Visible || _isHidden)return;
        if(_audioPageActive){CaptureHistory();TickSponsor();_updateAudioPage?.Invoke();return;}
        UpdateSubtitleText();CaptureHistory();
        if(_danmakuNeedsDisplay)ApplyCurrentDanmaku();
        var session=_playback.Player.PlaybackSession;
        PlayPauseIcon.Glyph=session.PlaybackState==MediaPlaybackState.Playing?"\uE769":"\uE768";
        if(!_seeking){_syncSeek=true;SeekBar.Maximum=Math.Max(1,session.NaturalDuration.TotalSeconds);SeekBar.Value=session.Position.TotalSeconds;_syncSeek=false;}
        TimeText.Text=_timelineLive?"直播中":$"{FormatTime(session.Position.TotalSeconds)} / {FormatTime(session.NaturalDuration.TotalSeconds)}";
        MiniPlaybackProgress.Maximum=Math.Max(1,session.NaturalDuration.TotalSeconds);MiniPlaybackProgress.Value=Math.Clamp(session.Position.TotalSeconds,0,MiniPlaybackProgress.Maximum);
        var showDanmaku=DanmakuSwitch.IsOn&&!(AppWindow.Presenter.Kind==AppWindowPresenterKind.CompactOverlay&&_store.Backup.Bool("pipNoDanmaku"));DanmakuView.Visibility=showDanmaku?Visibility.Visible:Visibility.Collapsed;
        if(!_timelineLive&&showDanmaku && session.PlaybackState==MediaPlaybackState.Playing){DanmakuView.Tick(session.Position.TotalSeconds);if(_details is not null&&_playerLoad is not null)_=LoadDanmakuAsync(_cid,_sourceVersion,_playerLoad.Token);}
        TickSponsor();RenderSponsorTrack();UpdateBufferedTrack();RefreshBottomProgress();CheckControlsTimeout();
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
        if(_closed||_syncSeek || _seeking || !_initialized)return;
        Seek(e.NewValue);
    }
    private void SeekBar_PointerPressed(object sender,PointerRoutedEventArgs e){HideProgressHover();_seeking=true;ShowPlayerControls();}
    private void SeekBar_PointerReleased(object sender,PointerRoutedEventArgs e){if(!_seeking)return;_seeking=false;Seek(SeekBar.Value);ShowPlayerControls();}
    private void Seek(double seconds)
    {
        if(_closed||_timelineLive||_playback.Player.Source is null)return;
        seconds=Math.Clamp(seconds,0,Math.Max(0,_playback.Player.PlaybackSession.NaturalDuration.TotalSeconds));
        _playback.Player.PlaybackSession.Position=TimeSpan.FromSeconds(seconds);DanmakuView.Seek(seconds);
    }
    private void Volume_ValueChanged(object sender,RangeBaseValueChangedEventArgs e)
    {if(!_closed&&_playback is not null)_playback.Player.Volume=Math.Clamp(e.NewValue/100,0,1);}
    private void Speed_SelectionChanged(object sender,SelectionChangedEventArgs e)
    {
        if(!_closed&&_playback is not null && SpeedBox.SelectedItem is string text && double.TryParse(text.TrimEnd('x'),CultureInfo.InvariantCulture,out var speed)){_playback.Player.PlaybackSession.PlaybackRate=speed;if(SpeedMenuButton is not null)SpeedMenuButton.Content=speed.ToString("0.0#",CultureInfo.InvariantCulture)+"X";}
    }
    private async void Quality_SelectionChanged(object sender,SelectionChangedEventArgs e)
    {
        if(_closed||_changingSource || QualityBox.SelectedItem is not ComboBoxItem{Tag:int quality} || _playerLoad is null)return;
        try{if(_timelineLive){await ChangeLiveStreamAsync(quality,null,_playerLoad.Token);return;}_resumePosition=_playback.Player.PlaybackSession.Position.TotalSeconds;await OpenPartAsync(_playerLoad.Token,quality);}catch(OperationCanceledException){}catch(Exception ex){Report(ex);}
    }
    private async void Part_SelectionChanged(object sender,SelectionChangedEventArgs e)
    {
        if(_closed||_changingSource || PartBox.SelectedItem is not VideoPart part || _playerLoad is null)return;
        CaptureHistory(true);_cid=part.Cid;_resumePosition=_linkPosition=null;_playerPhase="Resolving";
        try{await OpenPartAsync(_playerLoad.Token);if(_playerTab=="comments")await LoadCommentsAsync(false,_playerLoad.Token);}catch(Exception ex){Report(ex);}
    }
    private void Danmaku_Toggled(object sender,RoutedEventArgs e)
    {
        if(DanmakuView is null)return;
        DanmakuView.Visibility=DanmakuSwitch.IsOn?Visibility.Visible:Visibility.Collapsed;
        if(!DanmakuSwitch.IsOn)DanmakuView.Clear();else DanmakuView.Seek(_timelineLive?_liveClock.Elapsed.TotalSeconds:_playback.Player.PlaybackSession.Position.TotalSeconds);
        UpdateSubtitleTimer();
        if(_initialized&&_store.Backup.Bool("enableShowDanmaku",true)!=DanmakuSwitch.IsOn){_store.Backup.Set("enableShowDanmaku",DanmakuSwitch.IsOn);_store.Save();if(!_timelineLive&&!_offlinePlayback&&DanmakuSwitch.IsOn&&_playback.Player.Source is not null&&_playerLoad is not null)_=LoadDanmakuAsync(_cid,_sourceVersion,_playerLoad.Token);}
    }
    private void ResetVideoReplies()
    {
        if(ReferenceEquals(_replySheetHost,CommentsContainer))
        {
            while(_closeReplySheet is {} close)close();
            _replySheetHost=null;_replyMainCompose=null;
        }
        if(ReferenceEquals(_activeReplies,_videoReplyContext))_activeReplies=null;
        _videoReplies?.Dispose();_videoReplies=null;_videoReplyContext=null;_videoReplyFailed=false;CommentsList.ItemsSource=null;CommentsList.Tag=null;
    }
    private async Task LoadCommentsAsync(bool reset,CancellationToken ct)
    {
        if(_details is null||ct.IsCancellationRequested||_playerTab!="comments")return;
        var part=_details.Parts.FirstOrDefault(x=>x.Cid==_cid);var oid=_details.Card.CourseId>0?part?.Aid??_details.Card.Aid:_details.Card.Aid;var type=_details.Card.CourseId>0?33:1;
        if(_videoReplies is null||_videoReplies.Oid!=oid||_videoReplies.Type!=type)
        {
            ResetVideoReplies();_videoReplies=new(_api,oid,type,PreferredReplySort());_videoReplyContext=BindReplies(_videoReplies,ct,1,CommentsList);
            _videoReplyContext.RefreshHeader=UpdateVideoReplyHeader;CommentsList.ItemsSource=_videoReplies.Items;
        }
        _replySheetHost=CommentsContainer;_replyMainCompose=VideoReplyCompose;_activeReplies=_videoReplyContext;
        var controller=_videoReplies;if(controller.Loading&&!reset||_videoReplyFailed&&!reset)return;
        _videoReplyFailed=false;MoreCommentsButton.IsEnabled=false;
        try{await controller.LoadAsync(ct,reset);if(!ct.IsCancellationRequested&&ReferenceEquals(controller,_videoReplies)&&_playerTab=="comments")UpdateVideoReplyHeader();}
        catch(OperationCanceledException){}catch(Exception ex){if(!ct.IsCancellationRequested&&ReferenceEquals(controller,_videoReplies)){_videoReplyFailed=true;MoreCommentsButton.Content="重试";MoreCommentsButton.Visibility=Visibility.Visible;Report(ex);}}
        finally{if(ReferenceEquals(controller,_videoReplies))MoreCommentsButton.IsEnabled=true;}
    }
    private void UpdateVideoReplyHeader()
    {
        if(_videoReplies is not {} controller)return;
        VideoReplyCompose.IsEnabled=controller.LastPage?.Subject.InputDisabled!=true;VideoReplyCompose.Content=controller.LastPage?.Subject.RootText is {Length:>0} hint?hint:"发一条友善的评论";
        VideoReplyCount.Text=controller.LastPage is {} page?"评论 "+Json.Count(page.Subject.Count):"评论";
        VideoReplySort.Content=controller.LastPage?.Subject.Title=="精选评论"?"精选评论":controller.Sort==ReplySort.Hot?"按热度":"按时间";
        VideoReplySort.IsEnabled=controller.LastPage?.Subject.Title!="精选评论";
        MoreCommentsButton.Content="加载更多";MoreCommentsButton.Visibility=controller.HasMore?Visibility.Visible:Visibility.Collapsed;
        foreach(var pair in _replyViews.ToArray())if(ReferenceEquals(pair.Value.Controller,controller))ConfigureReply(pair.Key,pair.Value);
    }
    private async void MoreComments_Click(object sender,RoutedEventArgs e){if(_playerLoad is not null)await LoadCommentsAsync(_videoReplyFailed,_playerLoad.Token);}
    private async void VideoReplyRefresh_Requested(object sender,RefreshRequestedEventArgs e)
    {var deferral=e.GetDeferral();try{if(_playerLoad is not null)await LoadCommentsAsync(true,_playerLoad.Token);}finally{deferral.Complete();}}
    private async void VideoReplySort_Click(object sender,RoutedEventArgs e)
    {
        if(_videoReplies is not {} controller||_playerLoad is null||controller.Loading||controller.LastPage?.Subject.Title=="精选评论")return;
        var ct=_playerLoad.Token;try{await controller.ChangeSortAsync(controller.Sort==ReplySort.Hot?ReplySort.Time:ReplySort.Hot,ct);if(ReferenceEquals(controller,_videoReplies)&&!ct.IsCancellationRequested){_videoReplyFailed=false;UpdateVideoReplyHeader();}}
        catch(OperationCanceledException){}catch(Exception ex){if(!ct.IsCancellationRequested){_videoReplyFailed=true;MoreCommentsButton.Content="重试";MoreCommentsButton.Visibility=Visibility.Visible;Report(ex);}}
    }
    private void VideoReplies_ContainerContentChanging(ListViewBase sender,ContainerContentChangingEventArgs e)
    {if(!e.InRecycleQueue&&_playerTab=="comments"&&_closeReplySheet is null&&_videoReplies is {Ready:true,Loading:false,HasMore:true} controller&&!_videoReplyFailed&&e.ItemIndex==controller.Items.Count-1&&_playerLoad is not null)_=LoadCommentsAsync(false,_playerLoad.Token);}
    private async void VideoReplyCompose_Click(object sender,RoutedEventArgs e)
    {if(_videoReplyContext is {} context)try{await ComposeSourceReplyAsync(context);}catch(OperationCanceledException){}catch(Exception ex){Report(ex);}}
    private void ClosePlayer_Click(object sender,RoutedEventArgs e)=>ClosePlayer();
    private void ClosePlayer()
    {
        _abortAudioPage?.Invoke();_closeCastPage?.Invoke();CaptureHistory(true);ResetLive();_offlinePlayback=false;ResetTimeline();ResetSubtitles();ResetVideoReplies();CancelPlayerGesture();ResetVideoScale();_controlsLocked=false;_optionsExpanded=false;SetPlayerControlsVisible(false);_tripleTimer?.Stop();_quickSeekSeconds=0;
        _relatedLoading=_relatedFailed=false;_relatedState="idle";UpdateRelatedStatus();_sourceVersion++;_playerLoad?.Cancel();_playerTimer.Stop();_playback.Stop();DanmakuView.Load([]);CommentsList.ItemsSource=null;PlayerCover.Source=null;
        _playerPageLoad?.Cancel();PlayerSubPage.Visibility=Visibility.Collapsed;PlayerSubPage.Content=null;_closePlayerSubPage=null;_editDanmakuRule=null;_deleteDanmakuRule=null;PlayerBusy.IsActive=false;RelatedList.ItemsSource=null;_changingSource=true;PartBox.ItemsSource=null;QualityBox.Items.Clear();_changingSource=false;
        _quickSeekTimer?.Stop();_mouseTapTimer?.Stop();QuickSeekButton.Visibility=Visibility.Collapsed;if(_holding)_playback.Player.PlaybackSession.PlaybackRate=_holdRate;_holding=false;
        _queue.Clear();_resolvedSource=null;_resumePosition=_linkPosition=null;_resumeAfterMinimize=false;_playerPhase="Idle";
        _danmakuSegments.Reset(0);
        _danmakuPrepare?.Cancel();_pendingDanmaku=null;
        if(_fullScreen)ToggleFullscreen();
        if(AppWindow.Presenter.Kind==AppWindowPresenterKind.CompactOverlay)AppWindow.SetPresenter(AppWindowPresenterKind.Overlapped);
        PlayerPanel.Visibility=Visibility.Collapsed;MiniPlaybackProgress.Visibility=Visibility.Collapsed;_controlsTimer?.Stop();Navigation.Visibility=Visibility.Visible;
        _store.Backup.Set("playerVolume",VolumeBar.Value);_store.Save();_details=null;
    }
    private void PlayerLayout_SizeChanged(object sender,SizeChangedEventArgs e)=>UpdatePlayerLayout(e.NewSize.Width,e.NewSize.Height);
    private void UpdatePlayerLayout(double width,double height)
    {
        if(_closed||width<1||height<1)return;
        var narrow=height>width || width<720;
        var wasPortrait=_portraitPlayer;_portraitPlayer=narrow;
        if(_fullScreen)
        {CommentsColumn.Width=new(0);PlayerLayout.RowDefinitions[0].Height=new(1,GridUnitType.Star);PlayerLayout.RowDefinitions[1].Height=new(0);CommentsPanel.Visibility=Visibility.Collapsed;VideoSurface.Height=height;IntroScroll.Visibility=Visibility.Collapsed;return;}
        CommentsPanel.Visibility=Visibility.Visible;
        if(narrow)
        {
            CommentsColumn.Width=new(0);PlayerLayout.RowDefinitions[0].Height=GridLength.Auto;PlayerLayout.RowDefinitions[1].Height=new(1,GridUnitType.Star);
            Grid.SetRow(CommentsPanel,1);Grid.SetColumn(CommentsPanel,0);VideoSurface.Height=Math.Max(160,width*9/16);
            if(PlayerLeft.Children.Contains(IntroScroll)){PlayerLeft.Children.Remove(IntroScroll);SidePages.Children.Add(IntroScroll);Grid.SetRow(IntroScroll,0);}
            IntroTab.Visibility=Visibility.Visible;if(!wasPortrait&&_playerTab=="related"&&!_store.Backup.Bool("showRelatedVideo",true))_playerTab="intro";
            Grid.SetColumn(VideoActions,0);Grid.SetRow(VideoActions,1);Grid.SetColumnSpan(VideoActions,2);Grid.SetColumnSpan(OwnerBlock,2);VideoActions.Width=double.NaN;
        }
        else
        {
            // Exact sizing expression from _childWhenDisabledLandscapeInner.
            var left=Math.Clamp(height/width*1.08,.5,.7)*width;left=width-Math.Clamp(width-left,280,425);
            CommentsColumn.Width=new(width-left);PlayerLayout.RowDefinitions[0].Height=new(1,GridUnitType.Star);PlayerLayout.RowDefinitions[1].Height=new(0);Grid.SetRow(CommentsPanel,0);Grid.SetColumn(CommentsPanel,1);VideoSurface.Height=Math.Min(height,left*9/16);
            if(SidePages.Children.Contains(IntroScroll)){SidePages.Children.Remove(IntroScroll);PlayerLeft.Children.Add(IntroScroll);Grid.SetRow(IntroScroll,1);}
            IntroScroll.Visibility=Visibility.Visible;IntroTab.Visibility=Visibility.Collapsed;if(_playerTab=="intro"&&_store.Backup.Bool("showRelatedVideo",true))_playerTab="related";
            var inline=left>=820;Grid.SetColumn(VideoActions,inline?1:0);Grid.SetRow(VideoActions,inline?0:1);Grid.SetColumnSpan(VideoActions,inline?1:2);Grid.SetColumnSpan(OwnerBlock,inline?1:2);VideoActions.Width=inline?360:double.NaN;
        }
        ConfigurePlayerTabs();
    }
    private void Fullscreen_Click(object sender,RoutedEventArgs e)=>ToggleFullscreen();
    private bool _inAppFullscreen;
    private void ToggleFullscreen(bool revealControls=true,bool inApp=false)
    {
        _fullScreen=!_fullScreen;
        if(_fullScreen){_inAppFullscreen=inApp;if(!inApp)AppWindow.SetPresenter(AppWindowPresenterKind.FullScreen);}
        else{_controlsLocked=false;if(!_inAppFullscreen)AppWindow.SetPresenter(AppWindowPresenterKind.Overlapped);_inAppFullscreen=false;}
        DanmakuView.Configure(DanmakuPreferences.From(_store.Backup,_fullScreen));
        Root.RowDefinitions[0].Height=new(_fullScreen&&!_inAppFullscreen?0:32);TitleBar.Visibility=_fullScreen&&!_inAppFullscreen?Visibility.Collapsed:Visibility.Visible;
        WindowBackButton.Visibility=_fullScreen&&!_inAppFullscreen?Visibility.Collapsed:Visibility.Visible;
        UpdatePlayerLayout(PlayerLayout.ActualWidth,PlayerLayout.ActualHeight);RefreshBottomProgress();RefreshScreenshotButton();if(revealControls)ShowPlayerControls();
    }
    private void Compact_Click(object sender,RoutedEventArgs e)
    {var exit=AppWindow.Presenter.Kind==AppWindowPresenterKind.CompactOverlay;if(exit)_controlsLocked=false;AppWindow.SetPresenter(exit?AppWindowPresenterKind.Overlapped:AppWindowPresenterKind.CompactOverlay);ShowPlayerControls();}
    private void Player_KeyDown(object sender,KeyRoutedEventArgs e)
    {
        if(HandleScreenshotKey(e))return;
        if(FocusManager.GetFocusedElement(Root.XamlRoot) is TextBox)return;
        if(!_store.Backup.Bool("keyboardControl",true))return;
        if(e.Key==VirtualKey.Space){PlayPause_Click(sender,new());e.Handled=true;}
        if(e.Key is VirtualKey.Left or VirtualKey.Right){Seek(_playback.Player.PlaybackSession.Position.TotalSeconds+(e.Key==VirtualKey.Left?-5:5));e.Handled=true;}
        if(e.Key==VirtualKey.F){ToggleFullscreen();e.Handled=true;}
        if(e.Key==VirtualKey.Escape){if(_closeReplySheet is {} close)close();else if(_controlsLocked){_controlsLocked=false;ShowPlayerControls();}else if(_fullScreen)ToggleFullscreen();else ClosePlayer();e.Handled=true;}
    }
    private (uint Pointer,bool InApp)? _pendingMouseFullscreen;
    private void Surface_MousePressed(object sender,PointerRoutedEventArgs e)
    {
        if(_closed||e.Pointer.PointerDeviceType!=Microsoft.UI.Input.PointerDeviceType.Mouse||IsPlayerControl(e.OriginalSource))return;
        var properties=e.GetCurrentPoint(PlayerGestureSurface).Properties;
        if(properties.IsRightButtonPressed||properties.IsMiddleButtonPressed)
        {_pendingMouseFullscreen=(e.Pointer.PointerId,properties.IsRightButtonPressed);PlayerGestureSurface.CapturePointer(e.Pointer);e.Handled=true;}
    }
    private void Surface_MouseReleased(object sender,PointerRoutedEventArgs e)
    {
        if(_pendingMouseFullscreen is not {} pending||pending.Pointer!=e.Pointer.PointerId)return;
        var properties=e.GetCurrentPoint(PlayerGestureSurface).Properties;if(properties.IsLeftButtonPressed||properties.IsRightButtonPressed||properties.IsMiddleButtonPressed)return;
        _pendingMouseFullscreen=null;PlayerGestureSurface.ReleasePointerCapture(e.Pointer);_mouseTapTimer?.Stop();_lastDoubleTap=DateTimeOffset.UtcNow;
        if(_controlsLocked){_controlsLocked=false;SetPlayerControlsVisible(false);}
        ToggleFullscreen(false,pending.InApp);e.Handled=true;
    }
    private void Surface_DoubleTapped(object sender,DoubleTappedRoutedEventArgs e)
    {
        if(_closed||IsPlayerControl(e.OriginalSource))return;_mouseTapTimer?.Stop();_lastDoubleTap=DateTimeOffset.UtcNow;
        if(_controlsLocked){e.Handled=true;return;}
        // Do not change control visibility from double-tap actions, including fullscreen.
        switch(PlayerGesturePolicy.DoubleTap(e.PointerDeviceType==Microsoft.UI.Input.PointerDeviceType.Mouse,e.GetPosition(VideoSurface).X,VideoSurface.ActualWidth,_store.Backup.Bool("enableQuickDouble",true),_timelineLive,_controlsLocked))
        {case PlayerDoubleTap.Fullscreen:ToggleFullscreen(false);break;case PlayerDoubleTap.TogglePlay:PlayPause_Click(sender,new());break;case PlayerDoubleTap.Backward:QueueQuickSeek(false);break;case PlayerDoubleTap.Forward:QueueQuickSeek(true);break;}e.Handled=true;
    }
    private bool IsPlayerControl(object? source)
    {for(var node=source as DependencyObject;node is not null&&!ReferenceEquals(node,VideoSurface);node=Microsoft.UI.Xaml.Media.VisualTreeHelper.GetParent(node))if(node is ButtonBase or Slider or ComboBox or ToggleSwitch)return true;return false;}
    private void Surface_Tapped(object sender,TappedRoutedEventArgs e)
    {
        if(_closed||IsPlayerControl(e.OriginalSource))return;
        if(DateTimeOffset.UtcNow-_lastDoubleTap<TimeSpan.FromMilliseconds(80)){e.Handled=true;return;}
        _tapIsMouse=e.PointerDeviceType==Microsoft.UI.Input.PointerDeviceType.Mouse;
        // Defer both touch and mouse single-taps until double-tap recognition completes.
        _mouseTapTimer??=DispatcherQueue.CreateTimer();_mouseTapTimer.IsRepeating=false;_mouseTapTimer.Interval=TimeSpan.FromMilliseconds(Math.Clamp(GetDoubleClickTime(),350u,1000u)+30);_mouseTapTimer.Tick-=MouseTap;_mouseTapTimer.Tick+=MouseTap;_mouseTapTimer.Stop();_mouseTapTimer.Start();e.Handled=true;
    }
    private void MouseTap(DispatcherQueueTimer sender,object args)
    {
        if(_closed||PlayerPanel.Visibility!=Visibility.Visible)return;
        if(_controlsLocked){if(PlayerLockButton.Visibility==Visibility.Visible)SetPlayerControlsVisible(false);else ShowPlayerControls();return;}
        if(_tapIsMouse){if(_timelineLive)return;PlayPause_Click(VideoSurface,new());}
        else if(PlayerControls.Visibility==Visibility.Visible)SetPlayerControlsVisible(false);else ShowPlayerControls();
    }
    private void QueueQuickSeek(bool forward)
    {
        if(_playback.Player.Source is null||_playback.Player.PlaybackSession.NaturalDuration.TotalSeconds<=0)return;
        var step=_store.Backup.Number("fastForBackwardDuration",10)*(forward?1:-1);if(Math.Sign(_quickSeekSeconds)!=Math.Sign(step))_quickSeekSeconds=0;_quickSeekSeconds+=step;
        QuickSeekButton.HorizontalAlignment=forward?HorizontalAlignment.Right:HorizontalAlignment.Left;QuickSeekButton.Width=VideoSurface.ActualWidth/4;QuickSeekButton.Content=$"{(forward?"⏩ 快进":"⏪ 快退")}{Math.Abs(_quickSeekSeconds):0}秒";QuickSeekButton.Visibility=Visibility.Visible;
        _quickSeekTimer??=DispatcherQueue.CreateTimer();_quickSeekTimer.IsRepeating=false;_quickSeekTimer.Interval=TimeSpan.FromMilliseconds(400);_quickSeekTimer.Tick-=SubmitQuickSeek;_quickSeekTimer.Tick+=SubmitQuickSeek;_quickSeekTimer.Stop();_quickSeekTimer.Start();
    }
    private void SubmitQuickSeek(DispatcherQueueTimer sender,object args){var seconds=_quickSeekSeconds;_quickSeekSeconds=0;QuickSeekButton.Visibility=Visibility.Collapsed;if(_playback.Player.Source is null||PlayerPanel.Visibility!=Visibility.Visible||_isHidden)return;Seek(_playback.Player.PlaybackSession.Position.TotalSeconds+seconds);_playback.Player.Play();}
    private void QuickSeek_Click(object sender,RoutedEventArgs e)=>QueueQuickSeek(_quickSeekSeconds>0);
    private void Surface_PointerMoved(object sender,PointerRoutedEventArgs e)
    {
        if(_closed||e.Pointer.PointerDeviceType!=Microsoft.UI.Input.PointerDeviceType.Mouse)return;
        var point=e.GetCurrentPoint(VideoSurface);var properties=point.Properties;
        if(properties.IsLeftButtonPressed||properties.IsRightButtonPressed||properties.IsMiddleButtonPressed)return;
        var pt=point.Position;
        if(_lastMousePoint is {} last&&Math.Abs(last.X-pt.X)+Math.Abs(last.Y-pt.Y)<1)return;
        _lastMousePoint=pt;if(_mouseTapTimer?.IsRunning==true||DateTimeOffset.UtcNow-_lastDoubleTap<TimeSpan.FromMilliseconds(300))return;ShowPlayerControls();
    }
    private void VideoSurface_SizeChanged(object sender,SizeChangedEventArgs e)
    {
        if(VolumeBar is null||DanmakuSwitch is null||QualityBox is null)return;
        VideoSurface.Clip=new Microsoft.UI.Xaml.Media.RectangleGeometry{Rect=new Windows.Foundation.Rect(0,0,e.NewSize.Width,e.NewSize.Height)};
        var compact=PlayerGesturePolicy.CompactControls(e.NewSize.Width);VolumeBar.Visibility=compact?Visibility.Collapsed:Visibility.Visible;DanmakuSwitch.OnContent=DanmakuSwitch.OffContent=compact?"":"弹幕";QualityBox.Width=compact?88:108;Grid.SetRow(TransportOptions,compact?1:0);Grid.SetColumn(TransportOptions,compact?0:2);Grid.SetColumnSpan(TransportOptions,compact?4:1);
        var shortTransport=PlayerGesturePolicy.ShortTransport(e.NewSize.Height);if(shortTransport!=_shortTransport){_shortTransport=shortTransport;_optionsExpanded=false;}UpdateTransportOptions();
    }
    private void SetVideoScale(double scale)
    {
        _videoScale=PlayerGesturePolicy.Scale(scale,_store.Backup.Bool("enableShrinkVideoSize",true));
        Media.RenderTransformOrigin=PlayerCover.RenderTransformOrigin=new Windows.Foundation.Point(.5,.5);
        Media.RenderTransform=new Microsoft.UI.Xaml.Media.ScaleTransform{ScaleX=_videoScale,ScaleY=_videoScale};
        PlayerCover.RenderTransform=new Microsoft.UI.Xaml.Media.ScaleTransform{ScaleX=_videoScale,ScaleY=_videoScale};
        ResetVideoScaleButton.Visibility=Math.Abs(_videoScale-1)>.01?Visibility.Visible:Visibility.Collapsed;
    }
    private void ResetVideoScale()=>SetVideoScale(1);
    private void ResetVideoScale_Click(object sender,RoutedEventArgs e)=>ResetVideoScale();
    private void EndPlayerHold(){if(!_holding)return;_holding=false;_playback.Player.PlaybackSession.PlaybackRate=_holdRate;GestureText.Visibility=Visibility.Collapsed;}
    private void CancelPlayerGesture(){HideSeekPreview();HideProgressHover();EndPlayerHold();_pendingMouseFullscreen=null;_pan=PlayerPan.Pending;_scaling=false;_seekCanceled=true;_seeking=false;GestureText.Visibility=Visibility.Collapsed;}
    private void UpdateTransportOptions()
    {
        if(TransportOptionsToggle is null||TransportOptions is null)return;
        TransportOptionsToggle.Visibility=_shortTransport?Visibility.Visible:Visibility.Collapsed;
        TransportOptions.Visibility=!_shortTransport||_optionsExpanded?Visibility.Visible:Visibility.Collapsed;
    }
    private void TransportOptions_Click(object sender,RoutedEventArgs e){_optionsExpanded=!_optionsExpanded;UpdateTransportOptions();ShowPlayerControls();}
    private void SetPlayerControlsVisible(bool visible)
    {
        PlayerControls.Visibility=visible&&!_controlsLocked?Visibility.Visible:Visibility.Collapsed;
        if(PlayerControls.Visibility!=Visibility.Visible)HideProgressHover();RefreshScreenshotButton();
        RefreshBottomProgress();
        if(visible)_controlsTimer?.Start();else _controlsTimer?.Stop();
        PlayerLockButton.Visibility=visible&&(_controlsLocked||(_fullScreen||AppWindow.Presenter.Kind==AppWindowPresenterKind.CompactOverlay)&&_store.Backup.Bool("showFsLockBtn",true))?Visibility.Visible:Visibility.Collapsed;
        PlayerLockIcon.Glyph=_controlsLocked?"\uE72E":"\uE785";
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(PlayerLockButton,_controlsLocked?"解锁播放器":"锁定播放器");
        if(!visible&&_shortTransport){_optionsExpanded=false;UpdateTransportOptions();}
    }
    private void PlayerLock_Click(object sender,RoutedEventArgs e)
    {
        CancelPlayerGesture();_mouseTapTimer?.Stop();_quickSeekTimer?.Stop();_quickSeekSeconds=0;QuickSeekButton.Visibility=Visibility.Collapsed;
        _controlsLocked=!_controlsLocked;ShowPlayerControls();
    }
    private void ShowPlayerControls(){if(_closed)return;SetPlayerControlsVisible(true);_controlsUntil=DateTimeOffset.UtcNow.AddSeconds(_store.Backup.Bool("enableLongShowControl")?30:3);}
    private bool _transportMenuOpen;
    private void CheckControlsTimeout()
    {
        if(_closed||_isHidden||PlayerPanel.Visibility!=Visibility.Visible){_controlsTimer?.Stop();return;}
        if(PlayerControls.Visibility!=Visibility.Visible&&PlayerLockButton.Visibility!=Visibility.Visible){_controlsTimer?.Stop();return;}
        if(_seeking||_holding||_scaling||_pan!=PlayerPan.Pending||_mouseTapTimer?.IsRunning==true||_transportMenuOpen)return;
        if(DateTimeOffset.UtcNow>_controlsUntil)SetPlayerControlsVisible(false);
    }
    private static string QualityLabel(int quality)=>quality switch{129=>"HDR",127=>"8K",126=>"杜比",125=>"HDR",120=>"4K",116=>"1080P60",112=>"1080P+",100=>"智能修复",80=>"1080P",74=>"720P60",64=>"720P",32=>"480P",16=>"360P",6=>"240P",_=>"画质"};
    private void ShowTransportMenu(Button anchor,ComboBox combo,bool quality)
    {
        var flyout=new MenuFlyout();
        foreach(var value in combo.Items)
        {
            var current=value;var item=new RadioMenuFlyoutItem{Text=quality&&value is ComboBoxItem{Tag:int id}?(_timelineLive?LiveQualityLabel(id):QualityLabel(id)):value.ToString()??"",IsChecked=Equals(value,combo.SelectedItem),GroupName=quality?"quality":"speed"};
            item.Click+=(_,_)=>combo.SelectedItem=current;flyout.Items.Add(item);
        }
        flyout.Closed+=(_,_)=>{_transportMenuOpen=false;ShowPlayerControls();};_transportMenuOpen=true;flyout.ShowAt(anchor);
    }
    private void SpeedMenu_Click(object sender,RoutedEventArgs e)=>ShowTransportMenu(SpeedMenuButton,SpeedBox,false);
    private void QualityMenu_Click(object sender,RoutedEventArgs e)=>ShowTransportMenu(QualityMenuButton,QualityBox,true);
    private async void PlayerHome_Click(object sender,RoutedEventArgs e){ClosePlayer();await NavigateAsync("首页");}
    private async void PlayerTab_Click(object sender,RoutedEventArgs e)
    {
        var selected=((ToggleButton)sender).Tag.ToString()!;
        if(selected!="comments"&&ReferenceEquals(_replySheetHost,CommentsContainer))
        {while(_closeReplySheet is {} close)close();_replySheetHost=null;_replyMainCompose=null;_videoReplies?.Cancel();}
        _playerTab=selected;SelectPlayerTab();
        if(selected=="related"&&_relatedFailed&&_playerLoad is not null)await LoadRelatedAsync(_playerLoad.Token);
        if(selected=="comments"&&_playerLoad is not null){if(!_videoReplyFailed&&_videoReplies is {Ready:true}&&_videoReplyContext is {} context){_replySheetHost=CommentsContainer;_replyMainCompose=VideoReplyCompose;_activeReplies=context;}else await LoadCommentsAsync(_videoReplyFailed,_playerLoad.Token);}
    }
    private void SelectPlayerTab()
    {LiveChatTab.IsChecked=_playerTab=="live";LiveChatPanel.Visibility=_playerTab=="live"&&_timelineLive?Visibility.Visible:Visibility.Collapsed;RelatedTab.IsChecked=_playerTab=="related";CommentsTab.IsChecked=_playerTab=="comments";IntroTab.IsChecked=_playerTab=="intro";RelatedList.Visibility=_playerTab=="related"&&_store.Backup.Bool("showRelatedVideo",true)?Visibility.Visible:Visibility.Collapsed;CommentsContainer.Visibility=_playerTab=="comments"?Visibility.Visible:Visibility.Collapsed;if(_portraitPlayer)IntroScroll.Visibility=_playerTab=="intro"?Visibility.Visible:Visibility.Collapsed;UpdateRelatedStatus();}
    private async void Related_ItemClick(object sender,ItemClickEventArgs e){if(e.ClickedItem is VideoCard card)await OpenVideoAsync(card);}
    private void UpdateRelatedStatus()
    {
        if(RelatedStatusPanel is null)return;
        var visible=_playerTab=="related"&&_store.Backup.Bool("showRelatedVideo",true)&&_relatedState is "loading" or "empty" or "failed";
        RelatedStatusPanel.Visibility=visible?Visibility.Visible:Visibility.Collapsed;RelatedBusy.IsActive=visible&&_relatedLoading;RelatedBusy.Visibility=_relatedLoading?Visibility.Visible:Visibility.Collapsed;RelatedRetryButton.Visibility=_relatedFailed?Visibility.Visible:Visibility.Collapsed;
        RelatedStatusText.Text=_relatedState switch{"loading"=>"正在加载相关视频","empty"=>"暂无相关视频（可能已被过滤）","failed"=>"相关视频加载失败"+(_relatedApiCode is {} code?$"（{code}）":"")+"，不影响播放",_=>""};
    }
    private async void RelatedRetry_Click(object sender,RoutedEventArgs e){if(_playerLoad is not null)await LoadRelatedAsync(_playerLoad.Token);}
    private async Task LoadRelatedAsync(CancellationToken ct)
    {
        if(_relatedLoading||_details is not {} details||!_store.Backup.Bool("showRelatedVideo",true)&&_store.Backup.Video.Long("playRepeat")!=4)return;
        _relatedState="loading";_relatedLoading=true;_relatedFailed=false;_relatedErrorType=null;_relatedApiCode=null;UpdateRelatedStatus();
        try
        {
            if(details.Card.Bvid.Length==0){_relatedState="empty";return;}
            var data=await _api.RelatedAsync(details.Card.Bvid,ct);ct.ThrowIfCancellationRequested();if(!ReferenceEquals(details,_details))return;
            var cards=BiliClient.DecodeRelatedCards(data);RelatedList.ItemsSource=cards;_relatedCount=cards.Count;_relatedState=cards.Count==0?"empty":"ready";
        }
        catch(OperationCanceledException) when(ct.IsCancellationRequested){}
        catch(Exception ex){if(!ct.IsCancellationRequested&&ReferenceEquals(details,_details)){_relatedFailed=true;_relatedState="failed";_relatedApiCode=(ex as BiliApiException)?.Code;_relatedErrorType=ex.GetType().Name;}}
        finally{if(!ct.IsCancellationRequested&&ReferenceEquals(details,_details)){_relatedLoading=false;UpdateRelatedStatus();WritePlaybackDiagnostic();}}
    }
    private void UpdateVideoIntroduction()
    {
        if(_details is null)return;var raw=_details.Raw;OwnerNameText.Text=_details.Card.Owner;OwnerMetaText.Text="";
        if(Uri.TryCreate(raw["owner"].Str("face"),UriKind.Absolute,out var face))OwnerFace.ProfilePicture=new Microsoft.UI.Xaml.Media.Imaging.BitmapImage(face){DecodePixelWidth=80};
        VideoDescription.Text=_details.Description;VideoBvid.Text=_details.Card.Bvid;VideoStats.Text=$"▷ {_details.Card.Stats}   ▤ {_details.Card.DanmakuCount}   {_details.Card.PublishDate}";CommentsTab.Content="评论 "+raw["stat"].Str("reply");
        _liked=_coined=_favorited=false;_likeCount=raw["stat"].Long("like");_coinCount=raw["stat"].Long("coin");_favoriteCount=raw["stat"].Long("favorite");_shareCount=raw["stat"].Long("share");UpdateVideoActions();
    }
    private void UpdateVideoActions()
    {
        SetAction(LikeButton,"\uF164",Json.Count(_likeCount),_liked);
        SetAction(CoinButton,"B",Json.Count(_coinCount),_coined,true);
        SetAction(FavoriteButton,"\uF005",Json.Count(_favoriteCount),_favorited);
        SetAction(DownloadButton,"\uF019","缓存",solid:true);SetAction(LaterButton,"\uF017","再看");
        SetAction(ShareButton,"\uF14D",Json.Count(_shareCount),solid:true);
    }
    private static void SetAction(Button button,string glyph,string label,bool selected=false,bool solid=false)
    {
        var stack=new StackPanel{Spacing=1,HorizontalAlignment=HorizontalAlignment.Center};
        var icon=new FontIcon{Glyph=glyph,FontSize=18,FontFamily=(Microsoft.UI.Xaml.Media.FontFamily)Application.Current.Resources[selected||solid?"PiliAwesomeSolid":"PiliAwesomeRegular"]};
        stack.Children.Add(new Grid{Width=32,Height=28,Children={icon}});
        stack.Children.Add(new TextBlock{Text=label,FontSize=11,TextTrimming=TextTrimming.CharacterEllipsis,MaxLines=1,HorizontalAlignment=HorizontalAlignment.Center});
        ThemeBinding.Foreground(button,selected?"AccentTextFillColorPrimaryBrush":"PiliMutedBrush");button.Content=stack;
    }
    private void InitializeVideoActionHold()
    {
        _tripleTimer=DispatcherQueue.CreateTimer();_tripleTimer.IsRepeating=false;_tripleTimer.Interval=TimeSpan.FromMilliseconds(650);
        _tripleTimer.Tick+=async(_,_)=>{_tripleTriggered=true;await TripleVideoAsync();};
        LikeButton.AddHandler(UIElement.PointerPressedEvent,new PointerEventHandler((_,e)=>{_tripleTriggered=false;if(_details is not null&&_details.Card.Bvid.Length>0&&_details.Card.SeasonId==0&&_details.Card.CourseId==0&&!_tripleBusy&&(e.Pointer.PointerDeviceType!=Microsoft.UI.Input.PointerDeviceType.Mouse||e.GetCurrentPoint(LikeButton).Properties.IsLeftButtonPressed)){_tripleTimer.Stop();_tripleTimer.Start();}}),true);
        LikeButton.AddHandler(UIElement.PointerReleasedEvent,new PointerEventHandler((_,_)=>_tripleTimer.Stop()),true);
        LikeButton.PointerCanceled+=(_,_)=>_tripleTimer.Stop();LikeButton.PointerCaptureLost+=(_,_)=>_tripleTimer.Stop();
        LikeButton.PointerMoved+=(_,e)=>{var point=e.GetCurrentPoint(LikeButton).Position;if(point.X<0||point.Y<0||point.X>LikeButton.ActualWidth||point.Y>LikeButton.ActualHeight)_tripleTimer.Stop();};
    }
    private async Task TripleVideoAsync()
    {
        if(_details is not {} details||_playerLoad is null||_tripleBusy)return;if(_liked&&_coined&&_favorited){Tip("已三连");return;}
        var ct=_playerLoad.Token;_tripleBusy=true;
        try
        {
            var result=await _api.PostAsync("/x/web-interface/archive/like/triple",new(){["aid"]=details.Card.Aid.ToString(),["eab_x"]="2",["ramval"]="0",["source"]="web_normal",["ga"]="1",["spmid"]="333.788.0.0",["statistics"]="{\"appId\":100,\"platform\":5}"},ct:ct);
            if(ct.IsCancellationRequested||!ReferenceEquals(details,_details))return;
            if(result.Bool("like")&&!_liked){_liked=true;_likeCount++;}
            if(result.Bool("coin")&&!_coined){_coined=true;_coinCount+=2;}
            if(result.Bool("fav")&&!_favorited){_favorited=true;_favoriteCount++;}
            UpdateVideoActions();Tip(_liked&&_coined&&_favorited?"三连成功":"三连部分完成，请检查投币与收藏状态");
        }
        catch(OperationCanceledException){}catch(Exception ex){if(!ct.IsCancellationRequested)Report(ex);}finally{_tripleBusy=false;}
    }
    private async void PlayerOwner_Tapped(object sender,TappedRoutedEventArgs e){var mid=_timelineLive?_liveOwner:_details?.Card.Mid??0;if(mid>0){e.Handled=true;ClosePlayer();await ShowUserAsync(mid);}}
    private async void Follow_Click(object sender,RoutedEventArgs e)
    {if(_details is null)return;await PlayerActionAsync(async()=>{await _api.PostAsync("/x/relation/modify",new(){["fid"]=_details.Card.Mid.ToString(),["act"]="1",["re_src"]="11"});FollowButton.Content="已关注";});}
    private void Share_Click(object sender,RoutedEventArgs e)
    {if(_details is null)return;var data=new Windows.ApplicationModel.DataTransfer.DataPackage();data.SetText("https://www.bilibili.com/video/"+_details.Card.Bvid);Windows.ApplicationModel.DataTransfer.Clipboard.SetContent(data);Tip("已复制链接");}
    private void Surface_ManipulationStarted(object sender,ManipulationStartedRoutedEventArgs e)
    {_pan=_controlsLocked?PlayerPan.Disabled:PlayerPan.Pending;_scaling=false;_gestureScale=_videoScale;_gestureStartX=e.Position.X;_gestureWidth=VideoSurface.ActualWidth;_gestureHeight=VideoSurface.ActualHeight;_gestureBrightness=_brightness.Value;_gesturePosition=_playback.Player.PlaybackSession.Position.TotalSeconds;_gestureVolume=_playback.Player.Volume;_gestureX=_gestureY=0;_panFullscreenChanged=false;_seekCanceled=false;}
    private void Surface_ManipulationDelta(object sender,ManipulationDeltaRoutedEventArgs e)
    {
        if(_holding||_controlsLocked)return;
        if(_scaling||PlayerGesturePolicy.IsScaleGesture(e.Cumulative.Scale))
        {
            _scaling=true;_pan=PlayerPan.Disabled;_seekCanceled=true;HideSeekPreview();SetVideoScale(_gestureScale*e.Cumulative.Scale);GestureText.Text=$"{_videoScale:P0}";GestureText.Visibility=Visibility.Visible;return;
        }
        _gestureX+=e.Delta.Translation.X;_gestureY+=e.Delta.Translation.Y;
        if(_pan==PlayerPan.Pending)_pan=PlayerGesturePolicy.Pan(_gestureX,_gestureY,_gestureStartX,_gestureWidth,_brightness.Supported,_store.Backup.Bool("enableSlideVolumeBrightness",true),_store.Backup.Bool("enableSlideFS",true));
        if(_pan is PlayerPan.Pending or PlayerPan.Disabled)return;if(_pan==PlayerPan.Seek&&_playback.Player.Source is null){_pan=PlayerPan.Disabled;return;}
        GestureText.Visibility=Visibility.Visible;
        if(_pan==PlayerPan.Seek){if(_details is null&&!_offlinePlayback)return;_seekCanceled=e.Position.Y<=VideoSurface.ActualHeight*.125&&(e.Position.X>=VideoSurface.ActualWidth*.875||e.Position.X<=VideoSurface.ActualWidth*.125);var target=PlayerGesturePolicy.SeekTarget(_gesturePosition,_gestureX,_gestureWidth,SeekBar.Maximum,_store.Backup.Number("sliderDuration",90),_store.Backup.Bool("useRelativeSlide"));GestureText.Text=_seekCanceled?"松开手指，取消进退":FormatTime(target);if(_seekCanceled)HideSeekPreview();else UpdateSeekPreview(target);}
        else if(_pan==PlayerPan.Volume){var volume=Math.Clamp(_gestureVolume-_gestureY/Math.Max(1,_gestureHeight*.5),0,1);_playback.Player.Volume=volume;VolumeBar.Value=volume*100;GestureText.Text=$"音量 {volume:P0}";}
        else if(_pan==PlayerPan.Brightness){var level=Math.Clamp(_gestureBrightness-_gestureY/Math.Max(1,_gestureHeight*3),0,1);_brightness.Set(level);GestureText.Text=$"亮度 {level:P0}";}
        else if(!_panFullscreenChanged&&Math.Abs(_gestureY)>2.5){_panFullscreenChanged=true;var target=(_gestureY<0)^_store.Backup.Bool("fullScreenGestureReverse");if(target!=_fullScreen)ToggleFullscreen();}
    }
    private void Surface_ManipulationCompleted(object sender,ManipulationCompletedRoutedEventArgs e)
    {HideSeekPreview();if(_pan==PlayerPan.Seek&&!_seekCanceled&&!_scaling&&(_details is not null||_offlinePlayback))Seek(PlayerGesturePolicy.SeekTarget(_gesturePosition,_gestureX,_gestureWidth,SeekBar.Maximum,_store.Backup.Number("sliderDuration",90),_store.Backup.Bool("useRelativeSlide")));_pan=PlayerPan.Pending;_scaling=false;EndPlayerHold();GestureText.Visibility=Visibility.Collapsed;_controlsUntil=DateTimeOffset.UtcNow.AddSeconds(_store.Backup.Bool("enableLongShowControl")?30:3);}
    private async Task PlayerActionAsync(Func<Task> action)
    {try{await action();Tip("已完成");}catch(OperationCanceledException){}catch(Exception ex){Report(ex);}}
    private async void Like_Click(object sender,RoutedEventArgs e)
    {if(_tripleTriggered){_tripleTriggered=false;return;}if(_details is not {} details||_tripleBusy||_playerLoad is null)return;var ct=_playerLoad.Token;var liked=_liked;await PlayerActionAsync(async()=>{await _api.PostAsync("/x/web-interface/archive/like",new(){["aid"]=details.Card.Aid.ToString(),["like"]=liked?"0":"1"},ct:ct);if(ct.IsCancellationRequested||!ReferenceEquals(details,_details))return;_liked=!liked;_likeCount=Math.Max(0,_likeCount+(_liked?1:-1));UpdateVideoActions();});}
    private async void Later_Click(object sender,RoutedEventArgs e)
    {if(_details is null)return;await PlayerActionAsync(async()=>await _api.PostAsync("/x/v2/history/toview/add",new(){["aid"]=_details.Card.Aid.ToString()}));}
    private async void Coin_Click(object sender,RoutedEventArgs e)
    {
        if(_details is null)return;
        var dialog=new ContentDialog{XamlRoot=Root.XamlRoot,Title="投币",Content="投 1 枚硬币给这个视频？",PrimaryButtonText="投币",CloseButtonText="取消",DefaultButton=ContentDialogButton.Close};
        var details=_details;var ct=_playerLoad?.Token??CancellationToken.None;
        if(await dialog.ShowAsync()==ContentDialogResult.Primary&&!ct.IsCancellationRequested&&ReferenceEquals(details,_details))await PlayerActionAsync(async()=>{await _api.PostAsync("/x/web-interface/coin/add",new(){["aid"]=details.Card.Aid.ToString(),["multiply"]="1",["select_like"]="0"},ct:ct);if(ct.IsCancellationRequested||!ReferenceEquals(details,_details))return;_coined=true;_coinCount++;UpdateVideoActions();});
    }
    private async void Favorite_Click(object sender,RoutedEventArgs e)
    {
        if(_favoriteHoldConsumed){_favoriteHoldConsumed=false;return;}
        if(_details is not {} details||_playerLoad is null||_favoriteDialogOpen)return;
        var id=_store.Backup.Settings.Long("quickFavId");
        if(_store.Backup.Bool("enableQuickFav")&&id>0&&!_favorited){await PlayerActionAsync(()=>AddVideoToFolderAsync(details,id,_playerLoad.Token));return;}
        await ShowFavoriteFoldersForVideoAsync();
    }
    private async Task ShowFavoriteFoldersForVideoAsync()
    {
        if(_favoriteDialogOpen||_details is not {} details||_playerLoad is null)return;var ct=_playerLoad.Token;_favoriteDialogOpen=true;
        try
        {
            var folders=await _api.FavoriteFoldersAsync(ct);ct.ThrowIfCancellationRequested();var combo=new ComboBox{HorizontalAlignment=HorizontalAlignment.Stretch};
            foreach(var f in folders["list"].Items())combo.Items.Add(new ComboBoxItem{Content=f.Str("title"),Tag=f.Long("id")});
            combo.SelectedIndex=0;var dialog=new ContentDialog{XamlRoot=Root.XamlRoot,Title="收藏到",Content=combo,PrimaryButtonText="收藏",CloseButtonText="取消",IsPrimaryButtonEnabled=combo.Items.Count>0};
            if(await dialog.ShowAsync()==ContentDialogResult.Primary&&combo.SelectedItem is ComboBoxItem folder&&!ct.IsCancellationRequested&&ReferenceEquals(details,_details))
                await PlayerActionAsync(()=>AddVideoToFolderAsync(details,(long)folder.Tag,ct));
        }
        catch(OperationCanceledException){}catch(Exception ex){Report(ex);}finally{_favoriteDialogOpen=false;}
    }
    private void WritePlaybackDiagnostic()
    {
        var diagnostic=new JsonObject{["phase"]=_playerPhase,["stage"]=_videoStage,["errorType"]=_videoErrorType,["apiCode"]=_videoApiCode,["relatedState"]=_relatedState,["relatedCount"]=_relatedCount,["relatedErrorType"]=_relatedErrorType,["historyStatus"]=_historyStatus,["relatedApiCode"]=_relatedApiCode,["positionSeconds"]=_playback.Player.PlaybackSession.Position.TotalSeconds,["durationSeconds"]=_playback.Player.PlaybackSession.NaturalDuration.TotalSeconds};
        try{AppStore.AtomicWrite(Path.Combine(AppStore.Root,"playback-diagnostic.json"),System.Text.Encoding.UTF8.GetBytes(diagnostic.ToJsonString(BackupDocument.JsonOptions)));}catch(IOException){}catch(UnauthorizedAccessException){}
    }
}
