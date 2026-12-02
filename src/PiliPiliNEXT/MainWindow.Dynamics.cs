using System.Collections.ObjectModel;
using System.Text.Json.Nodes;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using Microsoft.UI.Xaml.Media;
using PiliPiliNEXT.Controls;
using PiliPiliNEXT.Core;
using PiliPiliNEXT.Services;

namespace PiliPiliNEXT;

public sealed partial class MainWindow
{
    private void DynamicPanel_Loaded(object sender,RoutedEventArgs args){if(sender is DynamicPanelView panel)panel.ApplyOptions(_store.Backup.Bool("showDynDispute"),_store.Backup.Bool("showDynInteraction",true),_store.Backup.Bool("showDecorate",true));}
    private sealed class DynamicView(DynamicFeedController controller,long host){internal DynamicFeedController Controller=controller;internal long Host=host;internal double Offset;}
    private readonly Dictionary<string,DynamicView> _dynamicViews=[];
    private readonly ObservableCollection<DynamicUp> _dynamicUps=[];
    private List<DynamicUp> _dynamicLiveUps=[];
    private readonly HashSet<long> _dynamicBlocked=[];
    private DynamicFeedController? _activeDynamicFeed;
    private int? _dynamicTab;
    private long _dynamicHost=-1,_dynamicCurrent=-1;
    private bool _dynamicPortalReady,_dynamicUpLoading,_dynamicUpHasMore=true,_dynamicUpFailed;
    private bool? _dynamicShowLive;
    private string? _dynamicUpOffset;
    private int _dynamicUpPage=1,_dynamicLiveCount,_dynamicPortalGeneration;
    private double _dynamicUpScroll;
    // pages/dynamics/view.dart::build,upPanelPart and dynamics_tab/view.dart::_buildBody.
    private async Task ShowOriginalDynamicsAsync(bool refresh=false)
    {
        _dynamicTab??=Math.Clamp((int)_store.Backup.Number("defaultDynamicType"),0,4);_dynamicShowLive??=_store.Backup.Bool("expandDynLivePanel");
        Header.Visibility=Tabs.Visibility=Visibility.Collapsed;BackButton.Visibility=Visibility.Collapsed;var ct=_pageLoad.Token;
        var names=new[]{"全部","投稿","番剧","专栏","UP"};var types=new[]{"all","video","pgc","article","up"};var type=types[_dynamicTab.Value];var host=type=="up"?_dynamicHost:-1;
        if(!_dynamicViews.TryGetValue(type,out var state)||state.Host!=host){state?.Controller.Dispose();state=new(new(_api,type,host),host);_dynamicViews[type]=state;}
        var controller=state.Controller;_activeDynamicFeed=controller;controller.TemporarilyBlocked.Clear();controller.TemporarilyBlocked.UnionWith(_dynamicBlocked);
        var page=new Grid();page.RowDefinitions.Add(new(){Height=new(50)});page.RowDefinitions.Add(new(){Height=new(1,GridUnitType.Star)});var bar=new Grid();bar.ColumnDefinitions.Add(new(){Width=GridLength.Auto});bar.ColumnDefinitions.Add(new(){Width=new(1,GridUnitType.Star)});bar.ColumnDefinitions.Add(new(){Width=GridLength.Auto});page.Children.Add(bar);
        var tabRow=new StackPanel{Orientation=Orientation.Horizontal};for(var index=0;index<names.Length;index++){var value=index;var button=new ToggleButton{Content=names[index],IsChecked=_dynamicTab==index,Style=(Style)Application.Current.Resources["PiliTab"]};button.Click+=async(_,_)=>{if(_dynamicTab==value){button.IsChecked=true;if(FindChild<MasonryFeedView>(page) is {} current)current.Scroll.ChangeView(null,0,null);return;}_dynamicTab=value;BeginPage();await ShowOriginalDynamicsAsync();};tabRow.Children.Add(button);}tabRow.Children.Add(AsyncButton("话题",()=>ShowRecommendedTopicsAsync()));var tabs=new ScrollViewer{Content=tabRow,HorizontalScrollMode=ScrollMode.Enabled,VerticalScrollMode=ScrollMode.Disabled,HorizontalScrollBarVisibility=ScrollBarVisibility.Hidden};Grid.SetColumn(tabs,1);bar.Children.Add(tabs);
        var feed=new MasonryFeedView{ItemsSource=controller.Items,ItemTemplate=(DataTemplate)Root.Resources["DynamicPanelTemplate"]};feed.Masonry.MaximumItemWidth=_store.Backup.Number("smallCardWidth",240)*2;feed.Masonry.SingleColumn=!_store.Backup.Bool("dynamicsWaterfallFlow",Root.ActualWidth>Root.ActualHeight);
        var error=new StackPanel{Spacing=8,Padding=new(16),HorizontalAlignment=HorizontalAlignment.Center};var status=Text("暂无内容");error.Children.Add(status);var retry=new Button{Content="重新加载",HorizontalAlignment=HorizontalAlignment.Center};error.Children.Add(retry);feed.Footer=error;
        var failed=false;
        async Task Load(bool reset=false){if(ct.IsCancellationRequested||controller.Loading&&!reset||failed&&!reset)return;try{if(reset){state.Offset=0;failed=false;}error.Visibility=Visibility.Collapsed;Busy.IsActive=controller.Items.Count==0;await controller.LoadAsync(ct,reset);if(ct.IsCancellationRequested)return;status.Text=type=="up"&&host<0?"请选择 UP 主":"暂无内容";error.Visibility=controller.Items.Count==0?Visibility.Visible:Visibility.Collapsed;}catch(OperationCanceledException){}catch(Exception ex){if(!ct.IsCancellationRequested){failed=true;status.Text=Friendly(ex);error.Visibility=Visibility.Visible;}}finally{if(!ct.IsCancellationRequested)Busy.IsActive=false;}}
        retry.Click+=async(_,_)=>await Load(true);feed.LoadMoreRequested+=(_,_)=>{if(!controller.Loading&&controller.HasMore)_=Load();};feed.Loaded+=(_,_)=>RestoreNativeScroll(feed,state.Offset,value=>state.Offset=value,ct);
        var pull=new RefreshContainer{Content=feed};
        var upList=new ListView{SelectionMode=ListViewSelectionMode.None,IsItemClickEnabled=true,ItemTemplate=(DataTemplate)Root.Resources["DynamicUpTemplate"],HorizontalContentAlignment=HorizontalAlignment.Stretch,Padding=new(0)};var upDisplay=new ObservableCollection<DynamicUp>();upList.ItemsSource=upDisplay;
        var position=Math.Clamp((int)_store.Backup.Number("upPanelPosition",1),0,4);var top=position==0;
        if(top){upList.Height=76;upList.ItemsPanel=(ItemsPanelTemplate)Microsoft.UI.Xaml.Markup.XamlReader.Load("<ItemsPanelTemplate xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation'><ItemsStackPanel Orientation='Horizontal'/></ItemsPanelTemplate>");ScrollViewer.SetHorizontalScrollMode(upList,ScrollMode.Enabled);ScrollViewer.SetVerticalScrollMode(upList,ScrollMode.Disabled);ScrollViewer.SetHorizontalScrollBarVisibility(upList,ScrollBarVisibility.Hidden);}else upList.Width=80;
        var upStyle=new Style(typeof(ListViewItem));upStyle.Setters.Add(new Setter(FrameworkElement.WidthProperty,top?76d:80d));upStyle.Setters.Add(new Setter(FrameworkElement.HeightProperty,76d));upStyle.Setters.Add(new Setter(Control.PaddingProperty,new Thickness(0)));upStyle.Setters.Add(new Setter(Control.HorizontalContentAlignmentProperty,HorizontalAlignment.Stretch));upList.ItemContainerStyle=upStyle;
        var liveHeader=new Button{Content="Live(0)",Padding=new(0),MinWidth=64,MinHeight=top?76:60,BorderThickness=new(0),Background=null,Foreground=(Brush)Application.Current.Resources["AccentTextFillColorPrimaryBrush"]};upList.Header=liveHeader;
        ThemeBinding.Foreground(liveHeader,"AccentTextFillColorPrimaryBrush");
        void Ups(){upDisplay.Clear();if(_dynamicShowLive==true)foreach(var up in _dynamicLiveUps)upDisplay.Add(up);upDisplay.Add(new(-1,"全部动态",""));upDisplay.Add(new(long.Parse(_store.Backup.Mid()),"我",_profile.Str("face")));foreach(var up in _dynamicUps)upDisplay.Add(up);liveHeader.Content=$"Live({_dynamicLiveCount})"+(top?(_dynamicShowLive==true?" ❮":" ❯"):_dynamicShowLive==true?"\n⌃":"\n⌄");}
        liveHeader.Click+=async(_,_)=>{if(_dynamicUpFailed){await LoadUps(true);return;}_dynamicShowLive=!_dynamicShowLive;Ups();};
        async Task LoadUps(bool reset=false)
        {
            if(ct.IsCancellationRequested||_dynamicUpLoading||!reset&&(_dynamicUpFailed||_dynamicPortalReady&&!_dynamicUpHasMore))return;var generation=++_dynamicPortalGeneration;_dynamicUpLoading=true;_dynamicUpFailed=false;
            try{var data=await _api.DynamicPortalAsync(reset?null:_dynamicUpOffset,_store.Backup.Bool("dynamicsShowAllFollowedUp"),_dynamicUpPage,ct);ct.ThrowIfCancellationRequested();if(generation!=_dynamicPortalGeneration)return;if(reset||!_dynamicPortalReady){_dynamicUps.Clear();_dynamicLiveUps=data.LiveUps;_dynamicLiveCount=data.LiveCount;_dynamicUpPage=1;}else if(_store.Backup.Bool("dynamicsShowAllFollowedUp"))_dynamicUpPage++;foreach(var up in data.Ups)if(!_dynamicUps.Any(x=>x.Mid==up.Mid))_dynamicUps.Add(up);_dynamicUpOffset=data.Offset;_dynamicUpHasMore=data.HasMore;_dynamicPortalReady=true;Ups();}
            catch(OperationCanceledException){}catch(Exception ex){if(!ct.IsCancellationRequested){_dynamicUpFailed=true;liveHeader.Content="刷新";ToolTipService.SetToolTip(liveHeader,Friendly(ex));}}finally{if(generation==_dynamicPortalGeneration)_dynamicUpLoading=false;}
        }
        async Task SelectUp(DynamicUp up)
        {
            if(up.RoomId>0){await OpenVideoAsync(new("",0,up.Title,"",up.Name,up.Mid,"","",RoomId:up.RoomId));return;}
            var repeat=_dynamicCurrent==up.Mid;_dynamicCurrent=up.Mid;if(up.Mid!=-1)_dynamicHost=up.Mid;_dynamicTab=up.Mid==-1?0:4;var index=_dynamicUps.IndexOf(up);if(index>=0)_dynamicUps[index]=up with{Updated=false};BeginPage();await ShowOriginalDynamicsAsync(repeat);
        }
        upList.ItemClick+=async(_,args)=>{if(args.ClickedItem is DynamicUp up)await SelectUp(up);};upList.ContainerContentChanging+=(sender,args)=>{if(!args.InRecycleQueue&&args.Item is DynamicUp up)args.ItemContainer.Opacity=up.RoomId>0||_dynamicCurrent==-1||_dynamicCurrent==up.Mid?1:.6;if(!args.InRecycleQueue&&args.ItemIndex==upDisplay.Count-1&&!_dynamicUpLoading&&_dynamicUpHasMore)_=LoadUps();};
        upList.RightTapped+=async(_,args)=>{if(args.OriginalSource is DependencyObject origin){while(origin is not null&&origin is not ListViewItem)origin=VisualTreeHelper.GetParent(origin);if(origin is ListViewItem{Content:DynamicUp{Mid:>0} up}){args.Handled=true;await ShowUserAsync(up.Mid);}}};
        upList.Loaded+=(_,_)=>{if(FindScroll(upList) is {} scroll){scroll.ChangeView(top?_dynamicUpScroll:null,top?null:_dynamicUpScroll,null,true);scroll.ViewChanged+=(_,_)=>{if(ct.IsCancellationRequested)return;_dynamicUpScroll=top?scroll.HorizontalOffset:scroll.VerticalOffset;if((top?scroll.ScrollableWidth-scroll.HorizontalOffset:scroll.ScrollableHeight-scroll.VerticalOffset)<300&&!_dynamicUpLoading&&_dynamicUpHasMore)_=LoadUps();};}};
        var body=new Grid();Grid.SetRow(body,1);page.Children.Add(body);SplitView? drawer=null;
        if(position is 3 or 4){drawer=new SplitView{DisplayMode=SplitViewDisplayMode.Overlay,PanePlacement=position==3?SplitViewPanePlacement.Left:SplitViewPanePlacement.Right,OpenPaneLength=80,Pane=upList,Content=pull};body.Children.Add(drawer);var open=IconAction("\uE700","UP 主列表",()=>drawer.IsPaneOpen=true);Grid.SetColumn(open,position==3?0:2);bar.Children.Add(open);}
        else if(top){body.RowDefinitions.Add(new(){Height=new(76)});body.RowDefinitions.Add(new(){Height=new(1,GridUnitType.Star)});body.Children.Add(upList);Grid.SetRow(pull,1);body.Children.Add(pull);}
        else{body.ColumnDefinitions.Add(new(){Width=position==1?new(80):new(1,GridUnitType.Star)});body.ColumnDefinitions.Add(new(){Width=position==1?new(1,GridUnitType.Star):new(80)});Grid.SetColumn(upList,position==1?0:1);Grid.SetColumn(pull,position==1?1:0);body.Children.Add(upList);body.Children.Add(pull);}
        var publish=IconAction("\uE710","发布动态",async()=>await ComposeDynamicAsync(ct));publish.Width=publish.Height=34;publish.MinWidth=publish.MinHeight=34;publish.Background=(Brush)Application.Current.Resources["PiliSelectedBrush"];publish.Margin=new(0,0,16,0);Grid.SetColumn(publish,position==4?0:2);bar.Children.Add(publish);
        ThemeBinding.Background(publish,"PiliSelectedBrush");
        pull.RefreshRequested+=async(_,args)=>{var deferral=args.GetDeferral();try{await Task.WhenAll(Load(true),LoadUps(true));}finally{deferral.Complete();}};
        ShowPage(page);Ups();await Task.WhenAll(!controller.Ready||refresh?Load(refresh):Task.CompletedTask,!_dynamicPortalReady?LoadUps():Task.CompletedTask);
    }
    private async void DynamicPanel_Requested(object? sender,DynamicRequest args)
    {
        var ct=_pageLoad.Token;try
        {
            switch(args.Action)
            {
                case "user":if(args.Data is long mid&&mid>0)await ShowUserAsync(mid);break;
                case "link":case "image":if(args.Data is string link)await OpenContentLinkAsync(link);break;
                case "play":if(args.Data is VideoCard video)await OpenVideoAsync(video);break;
                case "topic":if(args.Data is JsonNode topic)await ShowTopicAsync(topic.Str("id"),topic.Str("name"));break;
                case "detail":if(args.Entry.Video is {} card)await OpenVideoAsync(card);else if(args.Entry.CommentType==12)await ShowArticleAsync(args.Entry.Id);else await ShowDynamicDetailAsync(args.Entry);break;
                case "comments":if(args.Entry.CommentType==12)await ShowArticleAsync(args.Entry.Id);else await ShowDynamicDetailAsync(args.Entry,true);break;
                case "repost":await ComposeRepostAsync(args.Entry.Id,ct);break;
                case "vote":if(args.Data is long voteId)await ShowVoteDialogAsync(voteId,args.Entry.Id,ct);break;
                case "reserve":if(args.Data is JsonNode reserve){if(sender is not DynamicPanelView reservePanel)break;reservePanel.IsHitTestVisible=false;try{await new DynamicReserveController(_api,reserve,args.Entry.Id).ClickAsync(ct);ct.ThrowIfCancellationRequested();if(reservePanel.IsLoaded)reservePanel.RefreshAdditional();}finally{reservePanel.IsHitTestVisible=true;}}break;
                case "like":
                    await ToggleDynamicLikeAsync(args.Entry,sender as DynamicPanelView,ct);break;
                case "unfold":if(args.Data is JsonNode fold){var ids=fold["ids"].Items().Select(x=>x.ToString()).ToHashSet();if(_activeDynamicFeed is {} active)for(var i=0;i<active.Items.Count;i++)if(ids.Contains(active.Items[i].Id)&&active.Items[i].Raw is JsonObject raw){raw["visible"]=true;active.Items[i]=active.Items[i] with{};}if(args.Entry.Modules is JsonObject modules)modules.Remove("module_fold");if(sender is DynamicPanelView unfolded)unfolded.Item=unfolded.Item is {} same?same with{}:null;}break;
                case "more":ShowDynamicMenu(args.Entry,sender as FrameworkElement);break;
            }
        }
        catch(OperationCanceledException){}catch(Exception ex){Report(ex);}
    }
    private async Task ToggleDynamicLikeAsync(DynamicEntry entry,DynamicPanelView? panel,CancellationToken ct)
    {
        var stat=entry.Modules?["module_stat"]?["like"];var liked=stat.Bool("status");panel?.SetLikeBusy(true);
        try{await _api.DynamicLikeAsync(entry.Id,!liked,ct);ct.ThrowIfCancellationRequested();if(stat is JsonObject mutable){mutable["count"]=Math.Max(0,stat.Long("count")+(liked?-1:1));mutable["status"]=!liked;}if(panel?.IsLoaded==true)panel.RefreshStats();}
        finally{panel?.SetLikeBusy(false);}
    }
    private void ShowDynamicMenu(DynamicEntry entry,FrameworkElement? anchor)
    {
        if(anchor is null)return;var menu=new MenuFlyout();void Add(string text,Func<Task> run){var item=new MenuFlyoutItem{Text=text};item.Click+=async(_,_)=>{try{await run();}catch(OperationCanceledException){}catch(Exception ex){Report(ex);}};menu.Items.Add(item);}
        Add("复制链接",()=>{var data=new Windows.ApplicationModel.DataTransfer.DataPackage();data.SetText("https://t.bilibili.com/"+entry.Id);Windows.ApplicationModel.DataTransfer.Clipboard.SetContent(data);Tip("已复制链接");return Task.CompletedTask;});Add("浏览器打开",()=>{ShowNoteWebPage(new("https://t.bilibili.com/"+entry.Id),"动态");return Task.CompletedTask;});
        if(entry.Video is {Aid:>0,RoomId:0} video)Add("稍后再看",async()=>{await _api.PostAsync("/x/v2/history/toview/add",new(){["aid"]=video.Aid.ToString()},ct:_pageLoad.Token);Tip("已添加稍后再看");});
        if(entry.Cover.Length>0)Add("保存封面",()=>{ShowCoverMenu(new(entry.Id,entry.Content,entry.Cover));return Task.CompletedTask;});
        if(entry.AuthorId.ToString()==_store.Backup.Mid())Add("删除动态",async()=>{if(!await ConfirmLibraryAsync("提示","确定删除该动态？"))return;await _api.PostJsonAsync("/x/dynamic/feed/operate/remove",new(){["dyn_id_str"]=entry.Id},_pageLoad.Token,query:new(){["platform"]="web"});foreach(var view in _dynamicViews.Values)foreach(var item in view.Controller.Items.Where(x=>x.Id==entry.Id).ToArray())view.Controller.Items.Remove(item);Tip("删除成功");});
        menu.ShowAt(anchor);
    }
    private async Task ComposeDynamicAsync(CancellationToken ct)
    {
        if(!_api.HasMainAccount||_store.Bool("incognito")){Tip("请先登录并退出无痕模式");return;}
        var account=_store.Backup.Mid();using var lifetime=CancellationTokenSource.CreateLinkedTokenSource(ct);var token=lifetime.Token;
        var panel=new StackPanel{Spacing=10,MinWidth=300};
        var title=new TextBox{PlaceholderText="标题（选填）",MaxLength=40};panel.Children.Add(title);
        var input=new TextBox{AcceptsReturn=true,TextWrapping=TextWrapping.Wrap,MinHeight=130,MaxHeight=280,PlaceholderText="说点什么吧"};panel.Children.Add(input);
        var toolbar=new StackPanel{Orientation=Orientation.Horizontal,Spacing=6};panel.Children.Add(toolbar);
        var mentions=new Dictionary<string,long>();var selectedEmotes=new HashSet<string>();
        void Insert(string value){var start=Math.Clamp(input.SelectionStart,0,input.Text.Length);var length=Math.Clamp(input.SelectionLength,0,input.Text.Length-start);input.Text=input.Text.Remove(start,length).Insert(start,value);input.Select(start+value.Length,0);}
        var packages=new ComboBox{DisplayMemberPath="Name",HorizontalAlignment=HorizontalAlignment.Stretch};var emoji=new GridView{Height=220,Width=300,IsItemClickEnabled=true,SelectionMode=ListViewSelectionMode.None,ItemTemplate=(DataTemplate)Root.Resources["ReplyComposerEmoteTemplate"]};var emojiStatus=Text("正在加载",12);
        var emojiFlyout=new Flyout{Content=new StackPanel{Spacing=6,Children={emojiStatus,packages,emoji}}};toolbar.Children.Add(new Button{Content="表情",Flyout=emojiFlyout});
        packages.SelectionChanged+=(_,_)=>emoji.ItemsSource=(packages.SelectedItem as ComposerEmotePackage)?.Emotes;
        emoji.ItemClick+=(_,e)=>{if(e.ClickedItem is ComposerEmote item){selectedEmotes.Add(item.Text);Insert(item.Text);emojiFlyout.Hide();input.Focus(FocusState.Programmatic);}};
        var emojiLoading=false;emojiFlyout.Opened+=async(_,_)=>{if(emojiLoading||packages.Items.Count>0)return;emojiLoading=true;try{packages.ItemsSource=await _api.ComposerEmotesAsync("dynamic",token);token.ThrowIfCancellationRequested();packages.SelectedIndex=packages.Items.Count>0?0:-1;emojiStatus.Text=packages.Items.Count==0?"暂无表情":"";}catch(OperationCanceledException){}catch(Exception ex){if(!token.IsCancellationRequested)emojiStatus.Text=Friendly(ex);}finally{emojiLoading=false;}};
        var search=new TextBox{PlaceholderText="搜索用户",Width=210};var people=new ListView{Height=220,DisplayMemberPath="Name",IsItemClickEnabled=true,SelectionMode=ListViewSelectionMode.None};var searchButton=new Button{Content="搜索"};var searchStatus=Text("",12);
        var mentionFlyout=new Flyout{Content=new StackPanel{Width=300,Spacing=6,Children={new StackPanel{Orientation=Orientation.Horizontal,Spacing=4,Children={search,searchButton}},searchStatus,people}}};toolbar.Children.Add(new Button{Content="@",Flyout=mentionFlyout});
        var searching=false;async Task Search(){if(searching)return;searching=true;searchButton.IsEnabled=false;try{people.ItemsSource=await _api.ReplyMentionsAsync(search.Text.Trim(),token);token.ThrowIfCancellationRequested();searchStatus.Text=people.Items.Count==0?"暂无用户":"";}catch(OperationCanceledException){}catch(Exception ex){if(!token.IsCancellationRequested)searchStatus.Text=Friendly(ex);}finally{searching=false;searchButton.IsEnabled=true;}}
        searchButton.Click+=async(_,_)=>await Search();mentionFlyout.Opened+=async(_,_)=>{if(people.Items.Count==0)await Search();};people.ItemClick+=(_,e)=>{if(e.ClickedItem is ComposerMention item){mentions[item.Name]=item.Mid;Insert("@"+item.Name+" ");mentionFlyout.Hide();input.Focus(FocusState.Programmatic);}};
        long? voteId=null;string voteTitle="";var voteEditor=BuildVoteEditor(token,(id,name)=>{if(voteId.HasValue&&input.Text.Contains(" "+voteTitle+" ",StringComparison.Ordinal))input.Text=input.Text.Replace(" "+voteTitle+" "," "+name+" ",StringComparison.Ordinal);else Insert("我发起了一个投票 "+name+" ");voteId=id;voteTitle=name;});panel.Children.Add(voteEditor);
        var privacy=new ComboBox{Header="可见范围",ItemsSource=new[]{"所有人可见","仅自己可见"},SelectedIndex=0,HorizontalAlignment=HorizontalAlignment.Stretch};panel.Children.Add(privacy);
        var reply=new ComboBox{Header="评论权限",ItemsSource=new[]{"允许评论","关闭评论","精选评论"},SelectedIndex=0,HorizontalAlignment=HorizontalAlignment.Stretch};panel.Children.Add(reply);
        var scheduled=new ToggleSwitch{Header="定时发布"};panel.Children.Add(scheduled);
        var now=DateTimeOffset.Now;var date=new CalendarDatePicker{Header="发布日期",MinDate=now.Date,MaxDate=now.Date.AddDays(7),Date=now.AddMinutes(7).Date};var time=new TimePicker{Header="发布时间",Time=now.AddMinutes(7).TimeOfDay,ClockIdentifier="24HourClock"};var timing=new StackPanel{Spacing=4,Visibility=Visibility.Collapsed,Children={date,time}};panel.Children.Add(timing);
        var status=Text("",12);panel.Children.Add(status);
        var dialog=new ContentDialog{XamlRoot=Root.XamlRoot,Title="发布动态",Content=new ScrollViewer{Content=panel,MaxHeight=620},PrimaryButtonText="发布",CloseButtonText="取消",IsPrimaryButtonEnabled=false};
        input.TextChanged+=(_,_)=>dialog.IsPrimaryButtonEnabled=!string.IsNullOrWhiteSpace(input.Text);
        scheduled.Toggled+=(_,_)=>{timing.Visibility=scheduled.IsOn?Visibility.Visible:Visibility.Collapsed;dialog.PrimaryButtonText=scheduled.IsOn?"定时发布":"发布";};
        privacy.SelectionChanged+=(_,_)=>{scheduled.IsEnabled=privacy.SelectedIndex==0;if(!scheduled.IsEnabled)scheduled.IsOn=false;};
        var acknowledged=false;var busy=false;
        dialog.PrimaryButtonClick+=async(_,args)=>
        {
            args.Cancel=true;if(busy)return;var deferral=args.GetDeferral();busy=true;dialog.IsPrimaryButtonEnabled=false;
            try
            {
                token.ThrowIfCancellationRequested();if(account!=_store.Backup.Mid())throw new InvalidOperationException("账号已切换，请重新打开发布页面。");
                long? publishTime=null;
                if(scheduled.IsOn){var local=(date.Date??throw new ArgumentException("请选择日期")).Date+time.Time;if(local<DateTime.Now.AddMinutes(6))throw new ArgumentException("时间设置错误，至少选择6分钟之后");publishTime=new DateTimeOffset(local).ToUnixTimeSeconds();}
                await _api.PublishDynamicAsync(new(input.Text,title.Text,privacy.SelectedIndex==1,reply.SelectedIndex,publishTime,mentions,selectedEmotes,voteId,voteTitle),token);acknowledged=true;args.Cancel=false;
            }
            catch(OperationCanceledException){}catch(Exception ex){status.Text=Friendly(ex);}
            finally{busy=false;dialog.IsPrimaryButtonEnabled=!string.IsNullOrWhiteSpace(input.Text);deferral.Complete();}
        };
        dialog.Closing+=(_,args)=>{if(busy&&!acknowledged)args.Cancel=true;};
        await dialog.ShowAsync();
        if(acknowledged&&!ct.IsCancellationRequested){Tip(scheduled.IsOn?"定时发布成功":"发布成功");await ShowOriginalDynamicsAsync(true);}
    }
}
