using System.Collections.ObjectModel;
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
    private sealed class DynamicDetailState(DynamicEntry entry)
    {
        internal DynamicEntry Entry=entry;
        internal int Tab=1;
        internal readonly ObservableCollection<object>[] Items=[[],[],[]];
        internal readonly int[] Pages=[1,1,1];
        internal readonly string[] Cursors=["","",""];
        internal readonly bool[] Ready=[false,false,false],HasMore=[true,true,true];
        internal readonly double[] Offsets=[0,0,0];
        internal readonly long[] Counts=new[]{"forward","comment","like"}.Select(key=>entry.Modules?["module_stat"]?[key].Long("count",-1)??-1).ToArray();
        internal double ContentOffset;
        internal ReplyController? Replies;
    }
    private DynamicDetailState? _activeDynamicDetail;
    private Func<int,Task>? _switchDynamicDetailTab;
    // dynamics_detail/view.dart::_buildHorizontal,_buildPortrait,_buildTabBar,_buildBottom.
    private async Task ShowDynamicDetailAsync(DynamicEntry entry,bool viewComments=false,bool remember=true,DynamicDetailState? state=null)
    {
        state??=new(entry);BeginSourceRoute("动态详情",remember);_activeDynamicDetail=state;_restoreSourcePage=()=>ShowDynamicDetailAsync(entry,false,false,state);var ct=_pageLoad.Token;
        var replyController=state.Replies??=new(_api,entry.CommentId,entry.CommentType,PreferredReplySort());
        System.Collections.IEnumerable ItemsAt(int tab)=>tab==1?replyController.Items:state.Items[tab];
        int CountAt(int tab)=>tab==1?replyController.Items.Count:state.Items[tab].Count;
        var root=new Grid();root.RowDefinitions.Add(new(){Height=new(1,GridUnitType.Star)});root.RowDefinitions.Add(new(){Height=GridLength.Auto});root.ColumnDefinitions.Add(new(){Width=new(6,GridUnitType.Star)});root.ColumnDefinitions.Add(new(){Width=new(4,GridUnitType.Star)});
        PageTitle.Text="";
        var caption=new DynamicPanelView{HeaderOnly=true,IsDetail=true,ShowDecorate=_store.Backup.Bool("showDecorate",true),Item=entry};caption.Requested+=DynamicPanel_Requested;HeaderTitle.Content=caption;
        var card=new DynamicPanelView{IsDetail=true,ShowDecorate=_store.Backup.Bool("showDecorate",true),ShowDispute=_store.Backup.Bool("showDynDispute"),ShowInteraction=_store.Backup.Bool("showDynInteraction",true),Item=entry};card.Requested+=DynamicPanel_Requested;
        var content=new ScrollViewer{Content=card,HorizontalScrollMode=ScrollMode.Disabled,Padding=new(0,0,0,100)};root.Children.Add(content);
        var right=new Grid();right.RowDefinitions.Add(new(){Height=new(40)});right.RowDefinitions.Add(new(){Height=new(1,GridUnitType.Star)});Grid.SetColumn(right,1);root.Children.Add(right);
        var tabs=new StackPanel{Orientation=Orientation.Horizontal};right.Children.Add(tabs);var replies=new ListView{ItemsSource=ItemsAt(state.Tab),SelectionMode=ListViewSelectionMode.None,IsItemClickEnabled=true,HorizontalContentAlignment=HorizontalAlignment.Stretch,ItemTemplateSelector=new DynamicReplyTemplateSelector{Comment=(DataTemplate)Root.Resources["SourceReplyTemplate"],Reaction=(DataTemplate)Root.Resources["DynamicReactionTemplate"]},Padding=new(0,0,0,100)};Grid.SetRow(replies,1);var pull=new RefreshContainer{Content=replies};right.Children.Add(pull);Grid.SetRow(pull,1);
        var replyContext=BindReplies(replyController,ct,1,replies);
        var feedback=new StackPanel{Spacing=12,Padding=new(16),HorizontalAlignment=HorizontalAlignment.Center};var status=Text("暂无内容");feedback.Children.Add(status);var retry=new Button{Content="重新加载",HorizontalAlignment=HorizontalAlignment.Center};feedback.Children.Add(retry);replies.Footer=feedback;
        var portraitHeader=new StackPanel();var tabPlaceholder=new Border{Height=40};var portrait=false;var tabsPinned=false;var movingTabs=false;var stickyQueued=false;var loading=false;var failed=false;var changingTab=false;var generation=0;CancellationTokenSource? request=null;
        var tabButtons=new List<ToggleButton>();
        var savedRatio=_store.Backup.Settings["dynamicDetailRatio"] as System.Text.Json.Nodes.JsonArray;var contentRatio=savedRatio?.FirstOrDefault() is {} ratioValue&&double.TryParse(ratioValue.ToString(),out var parsedRatio)&&double.IsFinite(parsedRatio)?Math.Clamp(parsedRatio,10,90):60;
        var ratioSlider=new Slider{Minimum=1,Maximum=100,Value=contentRatio,Width=Math.Max(200,Root.ActualWidth/4)};var ratioFlyout=new Flyout{Content=ratioSlider};var ratioButton=new Button{Content=new FontIcon{Glyph="\uE819",FontFamily=(FontFamily)Application.Current.Resources["PiliCustomIcons"],FontSize=19},Flyout=ratioFlyout};ToolTipService.SetToolTip(ratioButton,"页面比例调节");Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(ratioButton,"页面比例调节");HeaderActions.Children.Add(ratioButton);
        void UpdateTabs(){foreach(var (tab,i) in tabButtons.Select((x,i)=>(x,i)))tab.Content=new[]{"转发","评论","赞"}[i]+(state.Counts[i]>=0?" "+Json.Count(state.Counts[i]):"");}
        void RefreshReplyHeader(){if(replyController.LastPage is {} page)state.Counts[1]=page.Subject.Count;state.Ready[1]=replyController.Ready;state.HasMore[1]=replyController.HasMore;UpdateTabs();}
        replyContext.RefreshHeader=RefreshReplyHeader;
        void SizeReplyBody(){if(replies.ItemsPanelRoot is FrameworkElement items)items.MinHeight=portrait&&CountAt(state.Tab)>0?replies.ActualHeight:0;feedback.MinHeight=portrait&&CountAt(state.Tab)==0?replies.ActualHeight:0;}
        async Task Load(bool reset=false)
        {
            if(ct.IsCancellationRequested)return;var tab=state.Tab;if(reset){generation++;request?.Cancel();loading=false;failed=false;if(tab!=1)state.Items[tab].Clear();state.Pages[tab]=1;state.Cursors[tab]="";state.HasMore[tab]=true;state.Ready[tab]=false;}if(loading||failed||!state.HasMore[tab])return;
            request?.Dispose();request=CancellationTokenSource.CreateLinkedTokenSource(ct);var token=request.Token;var version=generation;loading=true;Busy.IsActive=CountAt(tab)==0;feedback.Visibility=Visibility.Collapsed;
            try
            {
                if(tab==1){if(entry.CommentId<=0){state.HasMore[1]=false;return;}await replyController.LoadAsync(token,reset);token.ThrowIfCancellationRequested();if(version!=generation)return;RefreshReplyHeader();}
                else{var page=await _api.DynamicReactionsAsync(entry.Id,tab==2,state.Cursors[tab],state.Pages[tab],token);token.ThrowIfCancellationRequested();if(version!=generation)return;foreach(var row in page.Items)if(!state.Items[tab].OfType<DynamicReaction>().Any(x=>tab==2?x.Mid==row.Mid:x.Id==row.Id))state.Items[tab].Add(row);state.HasMore[tab]=page.HasMore&&page.Offset!=state.Cursors[tab];state.Cursors[tab]=page.Offset;state.Counts[tab]=page.Total;}
                state.Pages[tab]++;state.Ready[tab]=true;UpdateTabs();status.Text="暂无内容";feedback.Visibility=CountAt(tab)==0?Visibility.Visible:Visibility.Collapsed;SizeReplyBody();
            }
            catch(OperationCanceledException){}catch(Exception ex){if(!token.IsCancellationRequested){failed=true;status.Text=Friendly(ex);feedback.Visibility=Visibility.Visible;}}finally{if(version==generation){loading=false;if(!ct.IsCancellationRequested)Busy.IsActive=false;}}
        }
        async Task SelectTab(int selected)
        {
            if(ct.IsCancellationRequested||selected<0||selected>2)return;
            if(state.Tab==selected){tabButtons[selected].IsChecked=true;if(portrait)FindScroll(replies)?.ChangeView(null,0,null);else await Load(true);return;}
            var previous=state.Tab;var restore=state.Offsets[selected];if(FindScroll(replies) is {} old)state.Offsets[previous]=old.VerticalOffset;
            generation++;var version=generation;request?.Cancel();if(previous==1)replyController.Cancel();loading=false;failed=false;changingTab=true;state.Tab=selected;
            foreach(var (tab,i) in tabButtons.Select((x,i)=>(x,i)))tab.IsChecked=i==selected;
            replies.ItemsSource=ItemsAt(selected);feedback.Visibility=CountAt(selected)==0?Visibility.Visible:Visibility.Collapsed;
            SizeReplyBody();
            try
            {
                if(!state.Ready[selected])await Load();
                for(var attempt=0;attempt<32&&!ct.IsCancellationRequested&&version==generation;attempt++)
                {
                    await Task.Delay(16,ct);if(FindScroll(replies) is not {} scroll)continue;
                    if(scroll.ViewportHeight>0&&(scroll.ScrollableHeight>=restore||attempt==31)){scroll.ChangeView(null,Math.Min(restore,scroll.ScrollableHeight),null,true);await Task.Delay(32,ct);break;}
                }
            }
            catch(OperationCanceledException){}
            finally{if(version==generation)changingTab=false;}
        }
        foreach(var index in Enumerable.Range(0,3))
        {
            var selected=index;var button=new ToggleButton{IsChecked=index==state.Tab,Style=(Style)Application.Current.Resources["PiliTab"]};button.Click+=async(_,_)=>await SelectTab(selected);tabButtons.Add(button);tabs.Children.Add(button);
        }
        UpdateTabs();_switchDynamicDetailTab=SelectTab;
        void StickyTabs()
        {
            if(movingTabs||stickyQueued||!portrait||ct.IsCancellationRequested)return;stickyQueued=true;
            // ViewChanged can fire synchronously while a child is being detached. Queue the
            // reparenting after the native layout transaction and guard its own notifications.
            DispatcherQueue.TryEnqueue(()=>
            {
                stickyQueued=false;if(!portrait||ct.IsCancellationRequested||card.ActualHeight<=0||FindScroll(replies) is not {} scroll)return;
                var pinned=scroll.VerticalOffset>=card.ActualHeight;if(pinned==tabsPinned)return;movingTabs=true;
                try
                {
                    if(pinned){portraitHeader.Children.Remove(tabs);if(!portraitHeader.Children.Contains(tabPlaceholder))portraitHeader.Children.Add(tabPlaceholder);if(!right.Children.Contains(tabs))right.Children.Add(tabs);right.RowDefinitions[0].Height=new(40);}
                    else{right.Children.Remove(tabs);portraitHeader.Children.Remove(tabPlaceholder);if(!portraitHeader.Children.Contains(tabs))portraitHeader.Children.Add(tabs);right.RowDefinitions[0].Height=new(0);}
                    tabsPinned=pinned;
                }
                finally{movingTabs=false;}
            });
        }
        void Layout()
        {
            var narrow=root.ActualWidth<720||Root.ActualHeight>Root.ActualWidth;root.ColumnDefinitions[0].Width=narrow?new(0):new(contentRatio,GridUnitType.Star);root.ColumnDefinitions[1].Width=new(narrow?1:100-contentRatio,GridUnitType.Star);content.Visibility=narrow?Visibility.Collapsed:Visibility.Visible;ratioButton.Visibility=narrow?Visibility.Collapsed:Visibility.Visible;if(portrait==narrow)return;portrait=narrow;
            tabsPinned=false;if(narrow){content.Content=null;right.Children.Remove(tabs);portraitHeader.Children.Clear();portraitHeader.Children.Add(card);portraitHeader.Children.Add(tabs);replies.Header=portraitHeader;right.RowDefinitions[0].Height=new(0);}else{replies.Header=null;portraitHeader.Children.Clear();content.Content=card;if(!right.Children.Contains(tabs))right.Children.Add(tabs);right.RowDefinitions[0].Height=new(40);}SizeReplyBody();
        }
        ratioSlider.ValueChanged+=(_,args)=>{if(args.NewValue is >=10 and <=90){contentRatio=Math.Round(args.NewValue,2);Layout();}};ratioFlyout.Closed+=(_,_)=>{_store.Backup.Settings["dynamicDetailRatio"]=new System.Text.Json.Nodes.JsonArray(contentRatio,100-contentRatio);_store.Save();};
        void Caption(){if(!ct.IsCancellationRequested)HeaderTitle.Visibility=(portrait?FindScroll(replies)?.VerticalOffset:content.VerticalOffset)>55?Visibility.Visible:Visibility.Collapsed;}
        root.SizeChanged+=(_,_)=>{Layout();Caption();};replies.ContainerContentChanging+=(sender,args)=>{if(!args.InRecycleQueue&&args.ItemIndex==CountAt(state.Tab)-1&&!loading&&!failed&&state.HasMore[state.Tab])_=Load();};
        replies.SizeChanged+=(_,_)=>SizeReplyBody();
        replies.Loaded+=(_,_)=>{RestoreNativeScroll(replies,state.Offsets[state.Tab],value=>{if(!changingTab)state.Offsets[state.Tab]=value;},ct);if(FindScroll(replies) is {} scroll)scroll.ViewChanged+=(_,_)=>{if(!ct.IsCancellationRequested){StickyTabs();Caption();}};};content.Loaded+=(_,_)=>RestoreNativeScroll(content,state.ContentOffset,value=>state.ContentOffset=value,ct);content.ViewChanged+=(_,_)=>Caption();
        replies.ItemClick+=async(_,args)=>{if(args.ClickedItem is DynamicReaction row){if(state.Tab==2)await ShowUserAsync(row.Mid);else if(row.Id.Length>0){var dynamic=await _api.DynamicDetailAsync(row.Id,ct);ct.ThrowIfCancellationRequested();await ShowDynamicDetailAsync(dynamic);}}};
        retry.Click+=async(_,_)=>await Load(true);pull.RefreshRequested+=async(_,args)=>{var deferral=args.GetDeferral();try{await Load(true);}finally{deferral.Complete();}};
        var actions=new Grid{Visibility=_store.Backup.Bool("showDynActionBar",true)?Visibility.Visible:Visibility.Collapsed};Grid.SetRow(actions,1);Grid.SetColumnSpan(actions,2);root.Children.Add(actions);
        foreach(var (label,index) in new[]{"转发","分享","评论","点赞"}.Select((x,i)=>(x,i)))
        {
            actions.ColumnDefinitions.Add(new(){Width=new(1,GridUnitType.Star)});var button=new Button{MinHeight=48,HorizontalAlignment=HorizontalAlignment.Stretch,Background=null,BorderThickness=new(0)};Grid.SetColumn(button,index);actions.Children.Add(button);var key=index;
            Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(button,label);
            void UpdateLabel()
            {
                var stat=index==1?null:entry.Modules?["module_stat"]?[new[]{"forward","","comment","like"}[index]];var content=new StackPanel{Orientation=Orientation.Horizontal,Spacing=8,HorizontalAlignment=HorizontalAlignment.Center};content.Children.Add(new FontIcon{Glyph=index==1?"\uE814":new[]{"\uF14D","","\uF075","\uF164"}[index],FontFamily=(FontFamily)Application.Current.Resources[index==1?"PiliCustomIcons":index==3&&stat.Bool("status")?"PiliAwesomeSolid":"PiliAwesomeRegular"],FontSize=16});content.Children.Add(new TextBlock{Text=stat?["count"] is not null?Json.Count(stat.Long("count")):label,FontSize=13});button.Content=content;ThemeBinding.Foreground(button,stat.Bool("status")?"AccentTextFillColorPrimaryBrush":"PiliMutedBrush");
            }
            UpdateLabel();button.Click+=async(_,_)=>
            {
                button.IsEnabled=false;
                try
                {
                    if(key==0)await ComposeRepostAsync(entry.Id,ct);
                    else if(key==1){var data=new Windows.ApplicationModel.DataTransfer.DataPackage();data.SetText("https://www.bilibili.com/opus/"+entry.Id);Windows.ApplicationModel.DataTransfer.Clipboard.SetContent(data);Tip("已复制链接");}
                    else if(key==2){if(state.Tab!=1)await SelectTab(1);if(portrait){if(ItemsAt(state.Tab).Cast<object>().FirstOrDefault() is {} first)replies.ScrollIntoView(first);else FindScroll(replies)?.ChangeView(null,card.ActualHeight,null);}}
                    else await ToggleDynamicLikeAsync(entry,card,ct);
                    if(!ct.IsCancellationRequested)UpdateLabel();
                }
                catch(OperationCanceledException){}catch(Exception ex){Report(ex);}finally{button.IsEnabled=true;}
            };
        }
        var compose=IconAction("\uE70F","写评论",async()=>{if(state.Tab!=1)await SelectTab(1);if(!ct.IsCancellationRequested)await ComposeSourceReplyAsync(replyContext);});compose.Width=compose.Height=56;compose.CornerRadius=new(16);ThemeBinding.Background(compose,"PiliSelectedBrush");compose.HorizontalAlignment=HorizontalAlignment.Right;compose.VerticalAlignment=VerticalAlignment.Bottom;compose.Margin=new(0,0,20,20);Grid.SetColumnSpan(compose,2);root.Children.Add(compose);
        _replySheetHost=right;_replyMainCompose=compose;ShowPage(root);Layout();if(viewComments&&state.Tab!=1)await SelectTab(1);if(!state.Ready[state.Tab])await Load();if(viewComments&&portrait&&replyController.Items.FirstOrDefault() is {} first)replies.ScrollIntoView(first);
    }
}
