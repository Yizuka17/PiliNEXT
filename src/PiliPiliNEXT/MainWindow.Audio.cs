using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using PiliPiliNEXT.Core;
using PiliPiliNEXT.Controls;
using Windows.Media.Playback;
namespace PiliPiliNEXT;
public sealed partial class MainWindow
{
    private bool _audioPageActive;
    private Action? _abortAudioPage,_updateAudioPage;
    private Func<Task>? _advanceAudioPage;
    private async void AudioPage_Click(object sender,RoutedEventArgs e)
    {
        if(_closed||_audioPageActive||_timelineLive||_offlinePlayback||_details is not {} details||_playerLoad is null||_closePlayerSubPage is not null||_resolvedSource is not {} initial||_openingSourceVersion==_sourceVersion){Tip("当前视频无法进入音频模式");return;}
        StreamSource? initialAudio;
        try{initialAudio=MusicPort.AudioOnly(initial);}catch(Exception){initialAudio=null;}
        if(initialAudio is null){Tip("当前没有独立音轨");return;}
        if(_fullScreen)ToggleFullscreen();
        if(AppWindow.Presenter.Kind==Microsoft.UI.Windowing.AppWindowPresenterKind.CompactOverlay)AppWindow.SetPresenter(Microsoft.UI.Windowing.AppWindowPresenterKind.Overlapped);
        CaptureHistory(true);CancelPlayerGesture();ClearSponsorPrompt();_playback.Player.Pause();_controlsTimer?.Stop();
        var initialPosition=_playback.Player.PlaybackSession.Position.TotalSeconds;var currentSource=initial;var ct=_playerLoad.Token;
        var request=CancellationTokenSource.CreateLinkedTokenSource(ct);var token=request.Token;
        var page=new Grid{Padding=new(20),RowSpacing=8,ColumnSpacing=16};page.RowDefinitions.Add(new(){Height=GridLength.Auto});page.RowDefinitions.Add(new(){Height=new(1,GridUnitType.Star)});page.RowDefinitions.Add(new(){Height=new(1,GridUnitType.Star)});page.ColumnDefinitions.Add(new(){Width=new(1,GridUnitType.Star)});page.ColumnDefinitions.Add(new(){Width=new(1,GridUnitType.Star)});
        var header=new StackPanel{Orientation=Orientation.Horizontal,Spacing=8};Grid.SetColumnSpan(header,2);page.Children.Add(header);
        var back=new Button{Content="返回视频"};header.Children.Add(back);header.Children.Add(Text("音频播放",20));
        var cover=new ViewportImage{Url=details.Card.Cover,DecodeWidth=640,CornerRadius=new(12),MaxWidth=380,MaxHeight=380,HorizontalAlignment=HorizontalAlignment.Stretch,VerticalAlignment=VerticalAlignment.Stretch};
        Grid.SetRow(cover,1);page.Children.Add(cover);
        var panel=new StackPanel{Spacing=12,VerticalAlignment=VerticalAlignment.Center,Padding=new(8)};var controls=Scroller(panel);Grid.SetRow(controls,1);Grid.SetColumn(controls,1);page.Children.Add(controls);
        var title=Text(details.Card.Title,20);panel.Children.Add(title);panel.Children.Add(Text(details.Card.Owner,14));var status=Text("准备音轨…",13);panel.Children.Add(status);
        var seek=new Slider{Minimum=0,Maximum=1,StepFrequency=1};panel.Children.Add(seek);var time=Text("0:00 / 0:00",13);panel.Children.Add(time);
        var transport=new StackPanel{Orientation=Orientation.Horizontal,Spacing=8};panel.Children.Add(transport);var previous=new Button{Content="上一首"};var play=new Button{Content="暂停"};var next=new Button{Content="下一首"};transport.Children.Add(previous);transport.Children.Add(play);transport.Children.Add(next);
        var mode=new ComboBox{Header="播放顺序",ItemsSource=SourceSettings.RepeatLabels.Take(4).ToArray(),SelectedIndex=(int)Math.Clamp(_store.Backup.Number("audioPlayMode",1),0,3),HorizontalAlignment=HorizontalAlignment.Stretch};panel.Children.Add(mode);
        var speed=new ComboBox{Header="倍速",ItemsSource=SourceSettings.Speeds(_store.Backup).ToArray(),HorizontalAlignment=HorizontalAlignment.Stretch};speed.SelectedItem=_playback.Player.PlaybackSession.PlaybackRate;panel.Children.Add(speed);
        var volume=new Slider{Header="音量",Minimum=0,Maximum=100,Value=_playback.Player.Volume*100};panel.Children.Add(volume);
        var parts=new ListView{ItemsSource=details.Parts,DisplayMemberPath="Title",IsItemClickEnabled=true,SelectionMode=ListViewSelectionMode.Single,MaxHeight=180,Header="播放列表"};panel.Children.Add(parts);
        void Layout(){var narrow=page.ActualWidth<720;page.ColumnDefinitions[1].Width=narrow?new(0):new(1,GridUnitType.Star);page.RowDefinitions[1].Height=new(narrow?.36:1,GridUnitType.Star);page.RowDefinitions[2].Height=narrow?new(.64,GridUnitType.Star):new(0);Grid.SetColumn(controls,narrow?0:1);Grid.SetRow(controls,narrow?2:1);}
        var closed=false;var busy=false;var syncing=false;var pendingPosition=initialPosition;int operations=0;
        bool Current()=>!closed&&!_closed&&!token.IsCancellationRequested&&ReferenceEquals(details,_details)&&ReferenceEquals(PlayerSubPage.Content,page);
        int Index()=>details.Parts.FindIndex(x=>x.Cid==_cid);
        void Update()
        {
            if(!Current()||_isHidden)return;var session=_playback.Player.PlaybackSession;var playing=session.PlaybackState==MediaPlaybackState.Playing;
            syncing=true;try{seek.Maximum=Math.Max(1,session.NaturalDuration.TotalSeconds);seek.Value=Math.Clamp(session.Position.TotalSeconds,0,seek.Maximum);time.Text=FormatTime(session.Position.TotalSeconds)+" / "+FormatTime(session.NaturalDuration.TotalSeconds);play.Content=playing?"暂停":"播放";parts.SelectedIndex=Index();}finally{syncing=false;}
            status.Text=busy?"正在加载…":_playerPhase.StartsWith("Failed",StringComparison.Ordinal)?"音频播放失败":_playerPhase=="Opened"?"": "正在打开…";
            previous.IsEnabled=next.IsEnabled=play.IsEnabled=seek.IsEnabled=!busy;back.IsEnabled=!busy;
        }
        void Release(){if(closed&&operations==0)request.Dispose();}
        void Abort()
        {
            if(closed)return;closed=true;_audioPageActive=false;_abortAudioPage=null;_updateAudioPage=null;_advanceAudioPage=null;request.Cancel();
            if(ReferenceEquals(PlayerSubPage.Content,page)){_closePlayerSubPage=null;PlayerSubPage.Content=null;PlayerSubPage.Visibility=Visibility.Collapsed;}
            Release();
        }
        async Task Restore()
        {
            if(!Current()||busy)return;CaptureHistory(true);var pos=_playerPhase=="Opened"?_playback.Player.PlaybackSession.Position.TotalSeconds:pendingPosition;var playing=_playback.Player.PlaybackSession.PlaybackState==MediaPlaybackState.Playing;Abort();
            try{_resumePosition=pos;_playerPhase="Resolving";await OpenPartAsync(ct,currentSource.Quality);if(!playing&&!ct.IsCancellationRequested)_playback.Player.Pause();}
            catch(OperationCanceledException){}catch(Exception ex){Report(ex);}
        }
        async Task Select(int index,bool first=false)
        {
            if(!Current()||busy||index<0||index>=details.Parts.Count)return;
            busy=true;operations++;Update();
            try
            {
                if(!first)CaptureHistory(true);var part=details.Parts[index];var source=first?currentSource:await _api.PlayAsync(details,part.Cid,currentSource.Quality,token);
                if(!Current())return;var audio=MusicPort.AudioOnly(source);if(audio is null){Tip("该分集没有独立音轨");return;}
                _playback.Player.Pause();_playerTimer.Stop();_sourceVersion++;ResetTimeline();ResetSubtitles();_cid=part.Cid;_resolvedSource=currentSource=source;pendingPosition=first?initialPosition:0;_resumePosition=pendingPosition;_playerPhase="Opening";
                title.Text=details.Card.Title+(details.Parts.Count>1?" · "+part.Title:"");_changingSource=true;try{PartBox.SelectedItem=part;}finally{_changingSource=false;}
                await _playback.OpenAsync(audio,_store.Backup.CookieHeader(3),token,true);token.ThrowIfCancellationRequested();
                if(Current())_=LoadSponsorAsync(details,source,_cid,_sourceVersion,token);
            }
            catch(OperationCanceledException){}catch(Exception ex){if(Current()){_playerPhase="Failed:audio";Report(ex);}}
            finally{busy=false;operations--;Update();Release();}
        }
        async Task Move(bool prev,bool ended=false)
        {
            if(!Current()||busy)return;var repeat=mode.SelectedIndex;if(!ended&&repeat==2)repeat=1;
            if(ended&&repeat==0)return;
            var target=MusicPort.NextPart(Index(),details.Parts.Count,repeat,prev);
            if(target<0){if(!ended)Tip(prev?"已经是第一集":"已经是最后一集");return;}
            if(target==Index()){Seek(0);_playback.Player.Play();Update();return;}await Select(target);
        }
        mode.SelectionChanged+=(_,_)=>{if(mode.SelectedIndex>=0){_store.Backup.Set("audioPlayMode",mode.SelectedIndex);_store.Save();}};
        speed.SelectionChanged+=(_,_)=>{if(speed.SelectedItem is double value&&Current())_playback.Player.PlaybackSession.PlaybackRate=value;};
        volume.ValueChanged+=(_,e)=>{if(Current())_playback.Player.Volume=e.NewValue/100;};
        seek.ValueChanged+=(_,e)=>{if(!syncing&&Current()&&!busy)Seek(e.NewValue);};play.Click+=(_,_)=>{if(!Current()||busy||_playerPhase!="Opened")return;if(_playback.Player.PlaybackSession.PlaybackState==MediaPlaybackState.Playing)_playback.Player.Pause();else{if(_playback.Player.PlaybackSession.Position>=_playback.Player.PlaybackSession.NaturalDuration)Seek(0);_playback.Player.Play();}Update();};
        previous.Click+=async(_,_)=>await Move(true);next.Click+=async(_,_)=>await Move(false);parts.ItemClick+=async(_,e)=>{if(e.ClickedItem is VideoPart part&&part.Cid!=_cid)await Select(details.Parts.IndexOf(part));};
        back.Click+=async(_,_)=>await Restore();page.SizeChanged+=(_,_)=>Layout();page.Unloaded+=(_,_)=>Abort();
        _audioPageActive=true;_abortAudioPage=Abort;_closePlayerSubPage=()=>{_=Restore();};_updateAudioPage=Update;_advanceAudioPage=()=>Move(false,true);
        PlayerSubPage.Content=page;PlayerSubPage.Visibility=Visibility.Visible;Layout();await Select(Math.Max(0,Index()),true);
    }
}
