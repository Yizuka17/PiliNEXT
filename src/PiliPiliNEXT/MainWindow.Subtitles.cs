using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using PiliPiliNEXT.Core;
namespace PiliPiliNEXT;
public sealed partial class MainWindow
{
    private SubtitleTrack[]? _subtitleTracks;
    private SubtitleTrack? _subtitleSelected;
    private SubtitleCue[] _subtitleCues=[];
    private CancellationTokenSource? _subtitleLoad;
    private bool _subtitleLoading;
    private void ResetSubtitles()
    {
        _subtitleLoad?.Cancel();_subtitleLoad=null;_subtitleTracks=null;_subtitleSelected=null;_subtitleCues=[];_subtitleLoading=false;UpdateSubtitleText();UpdateSubtitleTimer();
    }
    private void UpdateSubtitleTimer()
    {
        if(_playerTimer is not null)_playerTimer.Interval=TimeSpan.FromMilliseconds(_subtitleCues.Length>0||DanmakuSwitch.IsOn?100:_store.Bool("eco",true)?500:250);
    }
    private void UpdateSubtitleText()
    {
        if(SubtitleText is null)return;
        var text=_subtitleCues.Length>0&&_playback.Player.Source is not null?SubtitlePreferences.TextAt(_subtitleCues,_playback.Player.PlaybackSession.Position.TotalSeconds):"";
        if(SubtitleText.Text!=text)SubtitleText.Text=text;
        SubtitleOverlay.Visibility=text.Length==0?Visibility.Collapsed:Visibility.Visible;
    }
    private async Task LoadSubtitleTracksAsync(bool automatic=false)
    {
        if(_subtitleLoading||_details is not {} details||_playerLoad is null)return;
        if(automatic&&_store.Backup.Number("subtitlePreferenceV2")==0)return;
        var cid=_cid;var token=_playerLoad.Token;_subtitleLoading=true;
        try
        {
            var aid=details.Parts.FirstOrDefault(x=>x.Cid==cid)?.Aid??0;if(aid<=0)aid=details.Card.Aid;
            var tracks=await _api.SubtitleTracksAsync(aid,cid,token);token.ThrowIfCancellationRequested();if(!ReferenceEquals(details,_details)||cid!=_cid)return;
            _subtitleTracks=tracks;
            if(automatic)await SetSubtitleAsync(SubtitlePreferences.Select(tracks,(int)_store.Backup.Number("subtitlePreferenceV2"),_playback.Player.Volume<=0));
        }
        catch(OperationCanceledException){}catch(Exception){if(!automatic&&!token.IsCancellationRequested)Tip("字幕列表加载失败，请重试");}
        finally{if(ReferenceEquals(details,_details)&&cid==_cid)_subtitleLoading=false;}
    }
    private async Task SetSubtitleAsync(SubtitleTrack? track)
    {
        _subtitleLoad?.Cancel();_subtitleSelected=null;_subtitleCues=[];UpdateSubtitleText();UpdateSubtitleTimer();
        if(track is null||_playerLoad is null)return;
        using var request=CancellationTokenSource.CreateLinkedTokenSource(_playerLoad.Token);_subtitleLoad=request;
        try{var cues=await _api.SubtitleCuesAsync(track,request.Token);request.Token.ThrowIfCancellationRequested();if(!ReferenceEquals(request,_subtitleLoad))return;_subtitleSelected=track;_subtitleCues=cues;UpdateSubtitleTimer();UpdateSubtitleText();}
        catch(OperationCanceledException){}catch(Exception){if(!request.IsCancellationRequested)Tip("字幕加载失败");}
        finally{if(ReferenceEquals(request,_subtitleLoad))_subtitleLoad=null;}
    }
    private async void Subtitle_Click(object sender,RoutedEventArgs e)
    {
        if(_details is null)return;if(_subtitleTracks is null)await LoadSubtitleTracksAsync();
        if(_subtitleTracks is not {Length:>0} tracks){Tip(_subtitleLoading?"字幕正在加载":"暂无可用字幕");return;}
        var list=new ListView{SelectionMode=ListViewSelectionMode.Single,MaxHeight=340};list.Items.Add("关闭字幕");foreach(var track in tracks)list.Items.Add(track);
        list.SelectedItem=_subtitleSelected is null?"关闭字幕":_subtitleSelected;var dialog=new ContentDialog{XamlRoot=Root.XamlRoot,Title="字幕",Content=list,PrimaryButtonText="确定",CloseButtonText="取消"};
        if(await dialog.ShowAsync()==ContentDialogResult.Primary)await SetSubtitleAsync(list.SelectedItem as SubtitleTrack);
    }
}
