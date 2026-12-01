using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using PiliPiliNEXT.Core;

namespace PiliPiliNEXT;

public sealed partial class MainWindow
{
    private bool _queueTransition;
    // later/controller.dart::toViewPlayAll; fav_detail/controller.dart::toViewPlayAll,onViewFav.
    private async Task StartLibraryQueueAsync(LibraryQuery query,VideoCard? current=null)
    {
        try
        {
            var id=query.Kind==LibraryKind.Later?long.Parse(_store.Backup.Mid()):query.Folder;
            var source=new QueueSource(query.Kind,id,query.Kind==LibraryKind.Later?"稍后再看":PageTitle.Text,query.Kind==LibraryKind.Later?query.Ascending:true);
            await _queue.StartAsync(source,current is null?null:new(current,2),_pageLoad.Token);
            if(_queue.Current is not {} item){Tip("暂无可播放内容");return;}
            await OpenVideoAsync(item.Video,true);
        }
        catch(OperationCanceledException){}catch(Exception ex){Report(ex);}
    }
    // introduction/ugc/controller.dart::nextPlay,prevPlay: parts precede source list.
    private async Task<bool> AdvancePlaybackAsync(bool previous,bool cycle=false,bool related=false)
    {
        if(_queueTransition||_playerLoad is null||_details is null)return false;
        _queueTransition=true;var ct=_playerLoad.Token;
        try
        {
            var index=_details.Parts.FindIndex(x=>x.Cid==_cid);var next=index+(previous?-1:1);
            if(next>=0&&next<_details.Parts.Count)
            {
                CaptureHistory(true);_playerPhase="Resolving";_cid=_details.Parts[next].Cid;_resumePosition=null;_changingSource=true;PartBox.SelectedIndex=next;_changingSource=false;await OpenPartAsync(ct);return true;
            }
            if(_queue.Source is not null)
            {if(await _queue.MoveAsync(previous,cycle,ct) is {} item){if(item.Video.Aid==_details.Card.Aid){Seek(0);_playback.Player.Play();}else await OpenVideoAsync(item.Video,true);return true;}return false;}
            if(cycle&&_details.Parts.Count>0)
            {CaptureHistory(true);_playerPhase="Resolving";_cid=_details.Parts[previous?_details.Parts.Count-1:0].Cid;_resumePosition=null;_changingSource=true;PartBox.SelectedIndex=previous?_details.Parts.Count-1:0;_changingSource=false;await OpenPartAsync(ct);return true;}
            if(!previous&&related&&RelatedList.Items.FirstOrDefault() is VideoCard card){await OpenVideoAsync(card);return true;}
            return false;
        }
        finally{_queueTransition=false;}
    }
    private async void PreviousVideo_Click(object sender,RoutedEventArgs e)
    {try{if(!await AdvancePlaybackAsync(true,_store.Backup.Video.Long("playRepeat")==3))Tip("已经是第一集");}catch(OperationCanceledException){}catch(Exception ex){Report(ex);}}
    private async void NextVideo_Click(object sender,RoutedEventArgs e)
    {try{if(!await AdvancePlaybackAsync(false,_store.Backup.Video.Long("playRepeat")==3))Tip("已经是最后一集");}catch(OperationCanceledException){}catch(Exception ex){Report(ex);}}
    // video/controller.dart::showMediaListPanel. ListView virtualizes rows; requests follow source cursor.
    private async void Queue_Click(object sender,RoutedEventArgs e)
    {
        if(_queue.Source is null||_playerLoad is null)return;
        var ct=_playerLoad.Token;var list=new ListView{ItemsSource=_queue.Items,DisplayMemberPath="Video.Title",SelectionMode=ListViewSelectionMode.Single,IsItemClickEnabled=true,MaxHeight=440,SelectedItem=_queue.Current};
        var panel=new StackPanel{Spacing=8};panel.Children.Add(list);var actions=new StackPanel{Orientation=Orientation.Horizontal,Spacing=8};panel.Children.Add(actions);
        var dialog=new ContentDialog{XamlRoot=Root.XamlRoot,Title=_queue.Source.Title,Content=panel,CloseButtonText="关闭"};
        async Task Load(bool previous){try{await _queue.LoadAsync(previous,ct);}catch(OperationCanceledException){}catch(Exception ex){Report(ex);}}
        var previousButton=new Button{Content="加载前面的内容"};previousButton.Click+=async(_,_)=>await Load(true);actions.Children.Add(previousButton);
        var moreButton=new Button{Content="加载更多"};moreButton.Click+=async(_,_)=>await Load(false);actions.Children.Add(moreButton);
        QueueItem? selected=null;list.ItemClick+=(_,args)=>{if(args.ClickedItem is QueueItem{Playable:true} item){selected=item;dialog.Hide();}else Tip("此条目无法播放");};
        var reverse=new Button{Content="倒序"};reverse.Click+=async(_,_)=>{try{var source=_queue.Source!;await _queue.StartAsync(source with{Descending=!source.Descending},ct:ct);selected=_queue.Current;dialog.Hide();}catch(OperationCanceledException){}catch(Exception ex){Report(ex);}};actions.Children.Add(reverse);
        await dialog.ShowAsync();
        if(selected is not null){try{_queue.Select(selected);await OpenVideoAsync(selected.Video,true);}catch(Exception ex){Report(ex);}}
    }
}
