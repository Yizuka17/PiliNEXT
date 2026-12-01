using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using PiliPiliNEXT.Core;
using PiliPiliNEXT.Services;
using Windows.Media.Playback;
namespace PiliPiliNEXT;
public sealed partial class MainWindow
{
    private OfflineDownloads? _downloads;
    private bool _offlinePlayback;
    private OfflineDownloads Downloads=>_downloads??=new(Path.Combine(AppStore.Root,"Downloads"),_api);
    private async void Download_Click(object sender,RoutedEventArgs e)
    {
        if(_details is not {} details||details.Card.RoomId>0||_offlinePlayback)return;
        try
        {
            var panel=new StackPanel{Spacing=8};var video=new ComboBox{Header="画质",DisplayMemberPath="Label",ItemsSource=SourceSettings.VideoQualities.Select(x=>new QualityChoice(x.Id,x.Label)).ToArray()};
            var audio=new ComboBox{Header="音质",DisplayMemberPath="Label",ItemsSource=SourceSettings.AudioQualities.Select(x=>new QualityChoice(x.Id,x.Label)).ToArray()};
            video.SelectedItem=video.Items.OfType<QualityChoice>().FirstOrDefault(x=>x.Id==(int)_store.Backup.Number("defaultVideoQa",127))??video.Items[0];audio.SelectedItem=audio.Items.OfType<QualityChoice>().FirstOrDefault(x=>x.Id==(int)_store.Backup.Number("defaultAudioQa",30251))??audio.Items[0];panel.Children.Add(video);panel.Children.Add(audio);
            var rows=new List<(VideoPart Part,CheckBox Box)>();
            foreach(var part in details.Parts)
            {
                var cached=Downloads.Items.Any(x=>x.Cid==part.Cid);var box=new CheckBox{Content=part.Title+(cached?"（已添加）":""),IsEnabled=!cached,IsChecked=!cached&&part.Cid==_cid};rows.Add((part,box));panel.Children.Add(box);
            }
            var all=new CheckBox{Content="全选"};all.Click+=(_,_)=>{foreach(var row in rows.Where(x=>x.Box.IsEnabled))row.Box.IsChecked=all.IsChecked;};panel.Children.Insert(2,all);
            var dialog=new ContentDialog{XamlRoot=Root.XamlRoot,Title="缓存视频",Content=new ScrollViewer{Content=panel,MaxHeight=460},PrimaryButtonText="缓存选中",SecondaryButtonText="查看缓存",CloseButtonText="取消"};
            var result=await dialog.ShowAsync();
            if(result==ContentDialogResult.Secondary){ClosePlayer();await ShowDownloadsAsync();return;}
            if(result!=ContentDialogResult.Primary||!ReferenceEquals(_details,details))return;
            var count=0;foreach(var row in rows.Where(x=>x.Box.IsChecked==true&&x.Box.IsEnabled))
                if(Downloads.Add(details.Card,row.Part,((QualityChoice)video.SelectedItem).Id,((QualityChoice)audio.SelectedItem).Id))count++;
            Tip(count>0?$"已加入 {count} 个缓存任务":"没有选择新的分集");
        }
        catch(Exception ex){Report(ex);}
    }
    private sealed record QualityChoice(int Id,string Label);
    private Task ShowDownloadsAsync()=>ShowDownloadsRouteAsync(true);
    private Task ShowDownloadsRouteAsync(bool remember)
    {
        BeginSourceRoute("离线缓存",remember);_restoreSourcePage=()=>ShowDownloadsRouteAsync(false);var ct=_pageLoad.Token;
        var manager=Downloads;
        var root=new Grid{Padding=new(8),RowSpacing=6};root.RowDefinitions.Add(new(){Height=GridLength.Auto});root.RowDefinitions.Add(new(){Height=new(1,GridUnitType.Star)});
        var tabs=new StackPanel{Orientation=Orientation.Horizontal,Spacing=6};var filter=new ComboBox{ItemsSource=new[]{"已缓存","正在缓存"},SelectedIndex=manager.Items.Any(x=>x.State!="complete")?1:0};var search=new TextBox{PlaceholderText="搜索缓存",MinWidth=180};tabs.Children.Add(filter);tabs.Children.Add(search);root.Children.Add(tabs);
        var list=new StackPanel{Spacing=6};var scroll=Scroller(list);Grid.SetRow(scroll,1);root.Children.Add(scroll);ShowPage(root);
        var labels=new List<(CachedEntry Entry,TextBlock Status,ProgressBar Progress,Button Action)>();string signature="";
        void Render()
        {
            if(ct.IsCancellationRequested)return;
            var entries=manager.Items.Where(x=>(x.State=="complete")== (filter.SelectedIndex==0)&& (x.Card.Title.Contains(search.Text,StringComparison.OrdinalIgnoreCase)||x.Part.Title.Contains(search.Text,StringComparison.OrdinalIgnoreCase))).ToArray();
            var current=string.Join(",",entries.Select(x=>x.Cid+":"+x.State));
            if(current!=signature||list.Children.Count==0)
            {
                signature=current;labels.Clear();list.Children.Clear();
                foreach(var entry in entries)
                {
                    var row=new Grid{ColumnSpacing=8};row.ColumnDefinitions.Add(new(){Width=new(1,GridUnitType.Star)});row.ColumnDefinitions.Add(new(){Width=GridLength.Auto});
                    var body=new StackPanel{Spacing=4};body.Children.Add(Text(entry.Card.Title,15));body.Children.Add(Text(entry.Part.Title,13));
                    var status=Text("",12);var progress=new ProgressBar{Minimum=0,Maximum=100,Height=4};body.Children.Add(status);body.Children.Add(progress);row.Children.Add(body);
                    var buttons=new StackPanel{Orientation=Orientation.Horizontal,Spacing=4};Grid.SetColumn(buttons,1);row.Children.Add(buttons);
                    var action=AsyncButton(entry.State=="complete"?"播放":entry.State is "wait" or "downloading"?"暂停":"继续",async()=>{try{if(entry.State=="complete")await OpenOfflineAsync(entry);else if(entry.State is "wait" or "downloading")await manager.PauseAsync(entry);else manager.Resume(entry);Render();}catch(Exception ex){Report(ex);}});buttons.Children.Add(action);
                    buttons.Children.Add(AsyncButton("删除",async()=>{if(_offlinePlayback||!await ConfirmLibraryAsync("删除缓存？",entry.Card.Title)||ct.IsCancellationRequested)return;try{await manager.DeleteAsync(entry);Render();}catch(Exception ex){Report(ex);}}));
                    labels.Add((entry,status,progress,action));list.Children.Add(Card(row));
                }
                if(entries.Length==0)list.Children.Add(Text(filter.SelectedIndex==0?"暂无缓存":"暂无缓存任务"));
            }
            foreach(var (entry,status,progress,action) in labels)
            {
                status.Text=(entry.State switch{"wait"=>"等待中","downloading"=>"下载中","pause"=>"已暂停","fail"=>"下载失败 "+entry.Error,"complete"=>"已完成",_=>entry.State})+$" · {entry.Received/1048576d:F1} MB";
                progress.IsIndeterminate=entry.State=="downloading"&&entry.Total<=0;progress.Value=entry.Total>0?Math.Clamp(entry.Received*100d/entry.Total,0,100):0;progress.Visibility=entry.State=="complete"?Visibility.Collapsed:Visibility.Visible;
            }
        }
        var timer=DispatcherQueue.CreateTimer();timer.Interval=TimeSpan.FromMilliseconds(500);timer.Tick+=(_,_)=>{if(ct.IsCancellationRequested){timer.Stop();return;}if(!_isHidden&&PlayerPanel.Visibility!=Visibility.Visible)Render();};
        filter.SelectionChanged+=(_,_)=>{signature="";Render();};search.TextChanged+=(_,_)=>{signature="";Render();};Render();timer.Start();
        return Task.CompletedTask;
    }
    private async Task OpenOfflineAsync(CachedEntry entry)
    {
        var media=Downloads.LocalSource(entry);
        if(PlayerPanel.Visibility==Visibility.Visible)ClosePlayer();
        _playerLoad?.Cancel();_playerLoad?.Dispose();_playerLoad=new();var ct=_playerLoad.Token;
        _offlinePlayback=true;_sourceVersion++;_details=null;_cid=entry.Cid;_resolvedSource=media;_playerPhase="Opening";
        ResetTimeline();ResetSubtitles();ResetVideoReplies();DanmakuView.Load([]);_danmakuSegments.Reset(0,ct);_queue.Clear();_resumePosition=_linkPosition=null;
        PlayerPanel.Visibility=Visibility.Visible;Navigation.Visibility=Visibility.Collapsed;PlayerCover.Source=null;PlayerCover.Visibility=Visibility.Collapsed;
        PlayingTitle.Text=entry.Card.Title+" · "+entry.Part.Title;OwnerNameText.Text=entry.Card.Owner;VideoDescription.Text="离线缓存";VideoBvid.Text=entry.Card.Bvid;VideoStats.Text="";OwnerFace.ProfilePicture=null;PartBox.Visibility=Visibility.Collapsed;
        VideoActions.Visibility=Visibility.Collapsed;FollowButton.Visibility=Visibility.Collapsed;CommentsTab.Visibility=RelatedTab.Visibility=Visibility.Collapsed;_playerTab="intro";SelectPlayerTab();
        _changingSource=true;QualityBox.Items.Clear();_changingSource=false;QualityMenuButton.Content=QualityLabel(entry.Quality);
        QueueButton.Visibility=PreviousVideoButton.Visibility=NextVideoButton.Visibility=Visibility.Collapsed;PlayerBusy.IsActive=true;ApplyDefaultSpeed();SetPlayerControlsVisible(false);
        try{await _playback.OpenAsync(media,"",ct);ct.ThrowIfCancellationRequested();}
        catch(OperationCanceledException){}catch(Exception ex){if(!ct.IsCancellationRequested){PlayerBusy.IsActive=false;Report(ex);ClosePlayer();}}
    }
}
