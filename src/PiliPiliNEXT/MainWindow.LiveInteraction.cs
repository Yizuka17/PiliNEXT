using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using PiliPiliNEXT.Core;
using PiliPiliNEXT.Controls;
using Windows.ApplicationModel.DataTransfer;
namespace PiliPiliNEXT;
public sealed partial class MainWindow
{
    private LiveSendTarget? _liveReplyTarget;
    private ContentDialog? _liveInteractionDialog;
    private bool _liveShieldWriting;
    private void ClearLiveReply()
    {
        _liveReplyTarget=null;LiveReplyBar.Visibility=Visibility.Collapsed;LiveReplyLabel.Text="";
    }
    private void ResetLiveInteraction()
    {
        ClearLiveReply();_liveInteractionDialog?.Hide();_liveInteractionDialog=null;_liveShieldWriting=false;
    }
    private void SetLiveReply(LiveSendTarget target)
    {
        _liveReplyTarget=target;LiveReplyLabel.Text="@"+target.Name;LiveReplyBar.Visibility=Visibility.Visible;
        LiveInput.Focus(FocusState.Programmatic);
    }
    private void LiveReplyCancel_Click(object sender,RoutedEventArgs e)=>ClearLiveReply();
    private async void LiveInput_KeyDown(object sender,KeyRoutedEventArgs e)
    {
        if(e.Key!=Windows.System.VirtualKey.Enter)return;e.Handled=true;await SendLiveInputAsync();
    }
    private async Task SendLiveInputAsync(string? unique=null)
    {
        if(_liveSending||_liveRoom<=0||_playerLoad is null)return;
        var room=_liveRoom;var text=unique??LiveInput.Text;var target=unique is null?_liveReplyTarget:null;
        if(string.IsNullOrWhiteSpace(text))return;
        var account=_store.Backup.Mid();var ct=_playerLoad.Token;
        _liveSending=true;LiveSend.IsEnabled=LiveEmoteButton.IsEnabled=false;
        try
        {
            await _api.SendLiveChatAsync(room,text,ct,target,unique is not null);ct.ThrowIfCancellationRequested();
            if(room!=_liveRoom||account!=_store.Backup.Mid())return;
            if(unique is null&&LiveInput.Text==text&&ReferenceEquals(target,_liveReplyTarget)){LiveInput.Text="";ClearLiveReply();}
            Tip("发送成功");
        }
        catch(OperationCanceledException){}catch(Exception ex){if(!ct.IsCancellationRequested)Report(ex);}
        finally{if(!ct.IsCancellationRequested&&room==_liveRoom){_liveSending=false;LiveSend.IsEnabled=LiveEmoteButton.IsEnabled=true;}}
    }
    private void LiveSenderRequested(object? sender,LiveEvent item)
    {
        if(sender is not FrameworkElement anchor||_liveRoom<=0||item.Mid<=0)return;
        var room=_liveRoom;var ct=_playerLoad?.Token??CancellationToken.None;var account=_store.Backup.Mid();
        bool Current()=>!_closed&&!ct.IsCancellationRequested&&room==_liveRoom&&account==_store.Backup.Mid();
        var menu=new MenuFlyout();
        menu.Items.Add(new MenuFlyoutItem{Text=item.Name,IsEnabled=false});
        menu.Items.Add(new MenuFlyoutSeparator());
        void Add(string label,Action action){var entry=new MenuFlyoutItem{Text=label};entry.Click+=(_,_)=>{if(Current())action();};menu.Items.Add(entry);}
        Add("复制弹幕信息",()=>{var data=new DataPackage();data.SetText(System.Text.Json.JsonSerializer.Serialize(item));Clipboard.SetContent(data);Tip("已复制");});
        Add("去TA的个人空间",async()=>{ClosePlayer();await ShowUserAsync(item.Mid);});
        if((_store.Backup.Mid()!="0")&&!_api.Incognito)
        {
            if(LiveInteraction.Target(item) is {} target)Add("@TA",()=>SetLiveReply(target));
            Add("屏蔽发送者",async()=>await ChangeLiveShieldAsync(item.Mid,null,true,room,account,ct));
            if(LiveReports.CanReport(item))Add(item.Paid is null?"举报选中弹幕":"举报醒目留言",async()=>await ReportLiveMessageAsync(item,room,account,ct));
        }
        var auto=LiveAutoScroll.IsOn;LiveAutoScroll.IsOn=false;
        menu.Closed+=(_,_)=>{if(Current()&&auto){LiveAutoScroll.IsOn=true;if(!_livePaidOpen&&_liveMessages.Count>0)LiveMessages.ScrollIntoView(_liveMessages[^1]);}};
        menu.ShowAt(anchor);
    }
    private async Task ReportLiveMessageAsync(LiveEvent item,long room,string account,CancellationToken ct)
    {
        if(_liveInteractionDialog is not null||!LiveReports.CanReport(item)||ct.IsCancellationRequested)return;
        var reason=new ComboBox{Header="举报原因",ItemsSource=LiveReports.Reasons.Values.ToArray(),SelectedIndex=0,HorizontalAlignment=HorizontalAlignment.Stretch};
        var panel=new StackPanel{Spacing=8};panel.Children.Add(new TextBlock{Text=item.Text,TextWrapping=TextWrapping.Wrap,MaxLines=5});panel.Children.Add(reason);
        var dialog=new ContentDialog{Title="举报",Content=panel,PrimaryButtonText="提交",CloseButtonText="取消",XamlRoot=Root.XamlRoot};_liveInteractionDialog=dialog;ContentDialogResult result;
        try{result=await dialog.ShowAsync();}finally{if(ReferenceEquals(_liveInteractionDialog,dialog))_liveInteractionDialog=null;}
        if(result!=ContentDialogResult.Primary||reason.SelectedIndex<0||ct.IsCancellationRequested||room!=_liveRoom||account!=_store.Backup.Mid()||_api.Incognito)return;
        try{await _api.LiveReportAsync(room,item,LiveReports.Reasons.Keys.ElementAt(reason.SelectedIndex),ct);if(!ct.IsCancellationRequested)Tip("举报成功");}catch(OperationCanceledException){}catch(Exception ex){if(!ct.IsCancellationRequested)Report(ex);}
    }
    private async void LiveReplyRequested(object? sender,LiveReply reply)
    {
        if(_liveRoom<=0||reply.Mid<=0)return;ClosePlayer();await ShowUserAsync(reply.Mid);
    }
    private async Task ChangeLiveShieldAsync(long uid,string? keyword,bool add,long room,string account,CancellationToken ct)
    {
        if(_liveShieldWriting||ct.IsCancellationRequested||room!=_liveRoom||account!=_store.Backup.Mid()||_api.Incognito)return;
        _liveShieldWriting=true;
        try
        {
            if(keyword is not null)await _api.LiveShieldKeywordAsync(keyword,add,ct);
            else await _api.LiveShieldUserAsync(room,uid,add,ct);
            if(ct.IsCancellationRequested||room!=_liveRoom||account!=_store.Backup.Mid())return;
            var keys=_liveShield.Keywords.ToHashSet(StringComparer.Ordinal);var users=_liveShield.Users.ToHashSet();
            if(keyword is not null){if(add)keys.Add(keyword);else keys.Remove(keyword);}
            else{if(add)users.Add(uid);else users.Remove(uid);}
            _liveShield=new(keys.ToArray(),users);Tip(add?"屏蔽成功":"已取消屏蔽");
        }
        catch(OperationCanceledException){}catch(Exception ex){if(!ct.IsCancellationRequested)Report(ex);}
        finally{if(!ct.IsCancellationRequested&&room==_liveRoom)_liveShieldWriting=false;}
    }
    private async void LiveShield_Click(object sender,RoutedEventArgs e)
    {
        if(_liveInteractionDialog is not null||_playerLoad is null||_liveRoom<=0)return;
        if(!(_store.Backup.Mid()!="0")||_api.Incognito){Tip("请先登录");return;}
        var room=_liveRoom;var account=_store.Backup.Mid();var ct=_playerLoad.Token;
        var panel=new StackPanel{Spacing=8};var keyword=new TextBox{Header="屏蔽关键词"};var add=new Button{Content="添加"};var rows=new StackPanel{Spacing=4};var page=0;var prev=new Button{Content="上一页"};var next=new Button{Content="下一页"};var pages=new StackPanel{Orientation=Orientation.Horizontal,Spacing=6};pages.Children.Add(prev);pages.Children.Add(next);panel.Children.Add(keyword);panel.Children.Add(add);panel.Children.Add(new ScrollViewer{Content=rows,MaxHeight=320});panel.Children.Add(pages);
        var dialog=new ContentDialog{Title="直播屏蔽设置",Content=panel,CloseButtonText="关闭",XamlRoot=Root.XamlRoot};_liveInteractionDialog=dialog;
        bool Current()=>!ct.IsCancellationRequested&&room==_liveRoom&&account==_store.Backup.Mid()&&ReferenceEquals(_liveInteractionDialog,dialog);
        void Render()
        {
            rows.Children.Clear();
            void Row(string label,long uid,string? key){var row=new Grid{ColumnSpacing=6};row.ColumnDefinitions.Add(new(){Width=new(1,GridUnitType.Star)});row.ColumnDefinitions.Add(new(){Width=GridLength.Auto});row.Children.Add(new TextBlock{Text=label,VerticalAlignment=VerticalAlignment.Center,TextWrapping=TextWrapping.Wrap});var remove=new Button{Content="移除"};Grid.SetColumn(remove,1);row.Children.Add(remove);remove.Click+=async(_,_)=>{if(!Current())return;await ChangeLiveShieldAsync(uid,key,false,room,account,ct);if(Current())Render();};rows.Children.Add(row);}
            var entries=_liveShield.Keywords.Select(x=>(Label:x,Uid:0L,Key:(string?)x)).Concat(_liveShield.Users.Order().Select(x=>(Label:"UID "+x,Uid:x,Key:(string?)null))).ToArray();
            page=Math.Clamp(page,0,Math.Max(0,(entries.Length-1)/50));foreach(var entry in entries.Skip(page*50).Take(50))Row(entry.Label,entry.Uid,entry.Key);
            prev.IsEnabled=page>0;next.IsEnabled=(page+1)*50<entries.Length;
        }
        add.Click+=async(_,_)=>{var key=keyword.Text.Trim();if(!Current()||key.Length==0||_liveShieldWriting)return;await ChangeLiveShieldAsync(0,key,true,room,account,ct);if(Current()){if(_liveShield.Keywords.Contains(key))keyword.Text="";Render();}};
        prev.Click+=(_,_)=>{page--;Render();};next.Click+=(_,_)=>{page++;Render();};Render();try{await dialog.ShowAsync();}finally{if(ReferenceEquals(_liveInteractionDialog,dialog))_liveInteractionDialog=null;}
    }
    private async void LiveEmote_Click(object sender,RoutedEventArgs e)
    {
        if(_liveInteractionDialog is not null||_playerLoad is null||_liveRoom<=0)return;
        if(!(_store.Backup.Mid()!="0")||_api.Incognito){Tip("请先登录");return;}
        var room=_liveRoom;var account=_store.Backup.Mid();var ct=_playerLoad.Token;
        var panel=new StackPanel{Spacing=8};var tabs=new ComboBox{HorizontalAlignment=HorizontalAlignment.Stretch,PlaceholderText="表情包"};var tiles=new GridView{SelectionMode=ListViewSelectionMode.None,IsItemClickEnabled=true,MaxHeight=300};var status=new TextBlock{Text="加载中…"};panel.Children.Add(tabs);panel.Children.Add(status);panel.Children.Add(tiles);
        var dialog=new ContentDialog{Title="表情",Content=panel,CloseButtonText="关闭",XamlRoot=Root.XamlRoot};_liveInteractionDialog=dialog;LiveEmoteChoice? picked=null;LiveEmotePack[] packs=[];
        bool Current()=>!ct.IsCancellationRequested&&room==_liveRoom&&account==_store.Backup.Mid()&&ReferenceEquals(_liveInteractionDialog,dialog);
        tabs.SelectionChanged+=(_,_)=>{tiles.Items.Clear();if(tabs.SelectedIndex<0||tabs.SelectedIndex>=packs.Length)return;foreach(var item in packs[tabs.SelectedIndex].Items){var scale=Math.Min(1,56/Math.Max(item.Width,item.Height));var image=new ViewportImage{Url=item.Url,Width=Math.Max(20,item.Width*scale),Height=Math.Max(20,item.Height*scale),DecodeWidth=96};var tile=new Border{Width=64,Height=64,Padding=new(4),Child=image,Tag=item};ToolTipService.SetToolTip(tile,item.Text);tiles.Items.Add(tile);}};
        tiles.ItemClick+=(_,args)=>{if(Current()&&args.ClickedItem is Border{Tag:LiveEmoteChoice choice}){picked=choice;dialog.Hide();}};
        dialog.Opened+=async(_,_)=>{try{packs=await _api.LiveEmotesAsync(room,ct);if(!Current())return;status.Text=packs.Length==0?"没有数据":"";for(var i=0;i<packs.Length;i++){var pack=packs[i];var row=new StackPanel{Orientation=Orientation.Horizontal,Spacing=8};if(pack.Cover.Length>0)row.Children.Add(new ViewportImage{Url=pack.Cover,Width=24,Height=24,DecodeWidth=48});row.Children.Add(new TextBlock{Text="表情包 "+(i+1)});tabs.Items.Add(new ComboBoxItem{Content=row});}if(packs.Length>0)tabs.SelectedIndex=0;}catch(OperationCanceledException){}catch(Exception){if(Current())status.Text="加载失败，请关闭后重试";}};
        try{await dialog.ShowAsync();}finally{if(ReferenceEquals(_liveInteractionDialog,dialog))_liveInteractionDialog=null;}
        if(picked is null||ct.IsCancellationRequested||room!=_liveRoom||account!=_store.Backup.Mid())return;
        if(picked.Inline){var start=Math.Clamp(LiveInput.SelectionStart,0,LiveInput.Text.Length);var length=Math.Clamp(LiveInput.SelectionLength,0,LiveInput.Text.Length-start);LiveInput.Text=LiveInput.Text.Remove(start,length).Insert(start,picked.Text);LiveInput.SelectionStart=start+picked.Text.Length;LiveInput.Focus(FocusState.Programmatic);}
        else await SendLiveInputAsync(picked.Unique);
    }
    private async void LiveRank_Click(object sender,RoutedEventArgs e)
    {
        if(_liveInteractionDialog is not null||_playerLoad is null||_liveRoom<=0||_liveOwner<=0)return;
        var room=_liveRoom;var owner=_liveOwner;var ct=_playerLoad.Token;var panel=new StackPanel{Spacing=8};var types=new ComboBox{ItemsSource=LiveInteraction.RankTypes.Select(x=>x.Label).ToArray(),SelectedIndex=0};var list=new ListView{SelectionMode=ListViewSelectionMode.None,MaxHeight=380,IsItemClickEnabled=true};var more=new Button{Content="加载更多"};var status=new TextBlock();panel.Children.Add(types);panel.Children.Add(status);panel.Children.Add(list);panel.Children.Add(more);
        var dialog=new ContentDialog{Title="贡献榜",Content=panel,CloseButtonText="关闭",XamlRoot=Root.XamlRoot};_liveInteractionDialog=dialog;var generation=0;var page=1;var loading=false;
        bool Current()=>!ct.IsCancellationRequested&&room==_liveRoom&&ReferenceEquals(_liveInteractionDialog,dialog);
        async Task Load(bool reset)
        {
            if(!Current()||(!reset&&loading))return;if(reset){page=1;list.Items.Clear();}
            var version=++generation;var type=types.SelectedIndex;var requested=page;loading=true;more.IsEnabled=false;status.Text="加载中…";
            try
            {
                var entries=await _api.LiveRankAsync(room,owner,type,requested,ct);if(!Current()||version!=generation)return;
                foreach(var entry in entries){var row=new StackPanel{Orientation=Orientation.Horizontal,Spacing=8,Tag=entry};row.Children.Add(new TextBlock{Text=(list.Items.Count+1).ToString(),Width=28,VerticalAlignment=VerticalAlignment.Center});if(entry.Face.Length>0)row.Children.Add(new ViewportImage{Url=entry.Face,Width=32,Height=32,DecodeWidth=64});row.Children.Add(new TextBlock{Text=entry.Name+" · "+Json.Count(entry.Score),VerticalAlignment=VerticalAlignment.Center});list.Items.Add(row);}
                status.Text=list.Items.Count==0?"暂无数据":"";page++;more.IsEnabled=entries.Length==100&&list.Items.Count<1000;
            }
            catch(OperationCanceledException){}catch(Exception){if(Current()&&version==generation){status.Text="加载失败";more.IsEnabled=true;}}
            finally{if(version==generation)loading=false;}
        }
        types.SelectionChanged+=async(_,_)=>await Load(true);more.Click+=async(_,_)=>await Load(false);dialog.Opened+=async(_,_)=>await Load(true);
        long selected=0;list.ItemClick+=(_,args)=>{if(args.ClickedItem is StackPanel{Tag:LiveRankEntry entry}&&entry.Mid>0){selected=entry.Mid;dialog.Hide();}};
        try{await dialog.ShowAsync();}finally{if(ReferenceEquals(_liveInteractionDialog,dialog))_liveInteractionDialog=null;}
        if(selected>0&&!ct.IsCancellationRequested&&room==_liveRoom){ClosePlayer();await ShowUserAsync(selected);}
    }
}
