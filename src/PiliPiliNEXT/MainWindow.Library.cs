using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using PiliPiliNEXT.Core;

namespace PiliPiliNEXT;

public sealed partial class MainWindow
{
    private sealed class LibraryViewState(LibraryController controller){internal LibraryController Controller=controller;internal double Offset;}
    private readonly Dictionary<LibraryQuery,LibraryViewState> _libraryViews=[];
    private readonly Dictionary<(LibraryKind,long),LibraryQuery> _lastLibraryQueries=[];
    private LibraryController? _activeLibraryController;
    private LibraryQuery? _librarySearchBase;
    private Action? _exitLibrarySelection;
    private Action<bool>? _setLibrarySelection;
    private List<LibraryCategory> _historyCategories=[];
    private bool _historyPaused;
    private long _libraryViewGeneration;
    private bool IsLibrarySearch=>_section is "历史搜索" or "稍后搜索" or "收藏搜索";
    private LibraryQuery RestoreLibraryQuery(LibraryKind kind,long folder=0)=>_lastLibraryQueries.GetValueOrDefault((kind,folder))??new(kind,folder);
    // pages/fav/video/view.dart, history/view.dart, later/child_view.dart:
    // virtualized horizontal-card grid, refresh/paging and shared multi-select state.
    private async Task ShowLibraryAsync(LibraryQuery query,bool refresh=false,ContentControl? host=null)
    {
        if(!IsLibrarySearch)_lastLibraryQueries[(query.Kind,query.Folder)]=query;
        if(!_libraryViews.TryGetValue(query,out var state))
        {
            state=new(new(_api));_libraryViews.Add(query,state);refresh=true;
            if(_libraryViews.Count>6){var oldest=_libraryViews.Keys.First();_libraryViews[oldest].Controller.Dispose();_libraryViews.Remove(oldest);}
        }
        var controller=state.Controller;var ct=_pageLoad.Token;var viewGeneration=++_libraryViewGeneration;
        controller.Selected.Clear();
        if(!ReferenceEquals(_activeLibraryController,controller))_activeLibraryController?.Cancel();_activeLibraryController=controller;
        FeedPanel.Visibility=Visibility.Collapsed;Tabs.Visibility=Visibility.Collapsed;Header.Visibility=Visibility.Visible;SearchBox.Visibility=IsLibrarySearch?Visibility.Visible:Visibility.Collapsed;BackButton.Visibility=Visibility.Visible;
        if(IsLibrarySearch)PageTitle.Text="";
        else if(query.Kind==LibraryKind.History)PageTitle.Text="观看记录";
        var grid=new GridView{ItemsSource=controller.Entries,ItemTemplate=(DataTemplate)Root.Resources["LibraryTemplate"],IsItemClickEnabled=true,SelectionMode=ListViewSelectionMode.None,HorizontalContentAlignment=HorizontalAlignment.Stretch};
        grid.ItemsPanel=(ItemsPanelTemplate)Microsoft.UI.Xaml.Markup.XamlReader.Load("<ItemsPanelTemplate xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation'><ItemsWrapGrid Orientation='Horizontal' ItemWidth='480' ItemHeight='108'/></ItemsPanelTemplate>");
        var containerStyle=new Style(typeof(GridViewItem));containerStyle.Setters.Add(new Setter(Control.HorizontalContentAlignmentProperty,HorizontalAlignment.Stretch));containerStyle.Setters.Add(new Setter(Control.PaddingProperty,new Thickness(0)));containerStyle.Setters.Add(new Setter(FrameworkElement.MarginProperty,new Thickness(0)));grid.ItemContainerStyle=containerStyle;
        void Reflow(){if(grid.ItemsPanelRoot is ItemsWrapGrid panel){var columns=Math.Max(1,(int)Math.Floor(grid.ActualWidth/Math.Max(300,_store.Backup.Number("smallCardWidth",240)*1.55)));panel.ItemWidth=Math.Max(1,grid.ActualWidth/columns);}}
        grid.ContainerContentChanging+=(sender,args)=>{if(!args.InRecycleQueue&&args.ItemContainer.ContentTemplateRoot is FrameworkElement root&&grid.ItemsPanelRoot is ItemsWrapGrid panel)root.Width=panel.ItemWidth;};
        grid.Loaded+=(_,_)=>Reflow();
        grid.SizeChanged+=(_,_)=>Reflow();
        grid.ItemClick+=async(_,e)=>
        {
            if(grid.SelectionMode!=ListViewSelectionMode.None||e.ClickedItem is not LibraryEntry entry)return;
            if(entry.Video is {} video){if(query.Kind==LibraryKind.Favorite&&_store.Backup.Bool("enablePlayAll",true))await StartLibraryQueueAsync(query,video);else await OpenVideoAsync(video);return;}
            RememberRoute();BeginPage();_section="收藏内容";_folder=entry.Folder;UpdateShellRoute();PageTitle.Text=entry.Title;await ShowLibraryAsync(new(LibraryKind.Favorite,entry.Folder));
        };
        var normalActions=new StackPanel{Orientation=Orientation.Horizontal,Spacing=4};
        var selectionActions=new StackPanel{Orientation=Orientation.Horizontal,Spacing=4,Visibility=Visibility.Collapsed};
        var selectionCount=new TextBlock{VerticalAlignment=VerticalAlignment.Center};selectionActions.Children.Add(selectionCount);
        void UpdateSelection(){selectionCount.Text=$"已选择 {controller.Selected.Count} 项";}
        void SelectionMode(bool enabled){if(grid.SelectionMode!=ListViewSelectionMode.None)grid.SelectedItems.Clear();grid.SelectionMode=enabled?ListViewSelectionMode.Multiple:ListViewSelectionMode.None;controller.Selected.Clear();normalActions.Visibility=enabled?Visibility.Collapsed:Visibility.Visible;selectionActions.Visibility=enabled?Visibility.Visible:Visibility.Collapsed;_exitLibrarySelection=enabled?()=>SelectionMode(false):null;UpdateSelection();}
        _setLibrarySelection=SelectionMode;_exitLibrarySelection=null;
        grid.SelectionChanged+=(_,_)=>{controller.Selected.Clear();foreach(var item in grid.SelectedItems.OfType<LibraryEntry>())controller.Selected.Add(item.Key);UpdateSelection();};
        grid.RightTapped+=(_,e)=>{if(e.OriginalSource is DependencyObject origin){while(origin is not null&&origin is not GridViewItem)origin=VisualTreeHelper.GetParent(origin);if(origin is GridViewItem{Content:LibraryEntry entry}){ShowLibraryContext(grid,entry,controller,query,SelectionMode,ct);e.Handled=true;}}};
        var page=new Grid();page.RowDefinitions.Add(new(){Height=GridLength.Auto});page.RowDefinitions.Add(new(){Height=new(1,GridUnitType.Star)});var pull=new RefreshContainer{Content=grid};Grid.SetRow(pull,1);page.Children.Add(pull);
        var pageHeader=new StackPanel();page.Children.Add(pageHeader);
        if(query.Kind is LibraryKind.Later or LibraryKind.Favorite)
        {
            var playAll=new Button{Content="▷ 播放全部",CornerRadius=new(18),MinHeight=48,HorizontalAlignment=HorizontalAlignment.Right,VerticalAlignment=VerticalAlignment.Bottom,Margin=new(0,0,20,20)};Grid.SetRow(playAll,1);Canvas.SetZIndex(playAll,2);playAll.Click+=async(_,_)=>await StartLibraryQueueAsync(query);page.Children.Add(playAll);
        }
        var laterTabs=new List<(Microsoft.UI.Xaml.Controls.Primitives.ToggleButton Button,int Viewed,string Title)>();
        pull.RefreshRequested+=async(_,args)=>{var deferral=args.GetDeferral();try{SelectionMode(false);state.Offset=0;await controller.ResetAsync(query,ct);FindScroll(grid)?.ChangeView(null,0,null,true);foreach(var (tab,viewed,title) in laterTabs)if(viewed==query.Viewed)tab.Content=$"{title}({controller.Total})";}catch(OperationCanceledException){}catch(Exception ex){Report(ex);}finally{deferral.Complete();}};
        if(query.Kind==LibraryKind.Later)
        {
            var tabs=new StackPanel{Orientation=Orientation.Horizontal};
            foreach(var (name,viewed) in new[]{("全部",0),("未看完",2)})
            {var value=viewed;var tab=new Microsoft.UI.Xaml.Controls.Primitives.ToggleButton{Content=name,IsChecked=query.Viewed==viewed,Style=(Style)Application.Current.Resources["PiliTab"]};tab.Click+=async(_,_)=>{if(query.Viewed==value)FindScroll(grid)?.ChangeView(null,0,null);else await ShowLibraryAsync(query with{Viewed=value});};tabs.Children.Add(tab);laterTabs.Add((tab,viewed,name));}pageHeader.Children.Add(tabs);
        }
        async Task LoadMore(){try{await controller.LoadMoreAsync(ct);}catch(OperationCanceledException){}catch(Exception ex){Report(ex);}}
        grid.Loaded+=(_,_)=>
        {
            Reflow();
            if(FindScroll(grid) is not {} scroll)return;
            scroll.ChangeView(null,state.Offset,null,true);
            scroll.ViewChanged+=async(_,_)=>{state.Offset=scroll.VerticalOffset;if(scroll.ScrollableHeight>0&&scroll.ScrollableHeight-scroll.VerticalOffset<250&&controller.HasMore&&!controller.Loading)await LoadMore();};
        };
        HeaderActions.Children.Clear();
        HeaderActions.Children.Add(normalActions);HeaderActions.Children.Add(selectionActions);
        selectionActions.Children.Add(IconAction("\uE8B3","全选／取消全选",()=>{if(grid.SelectedItems.Count==controller.Entries.Count)grid.SelectedItems.Clear();else grid.SelectAll();}));
        if(!IsLibrarySearch)normalActions.Children.Add(IconAction("\uE721","搜索",async()=>
        {
            if(query.Kind==LibraryKind.Folders&&controller.Entries.Count==0)return;
            _librarySearchBase=query.Kind==LibraryKind.Folders?new(LibraryKind.Favorite,controller.Entries[0].Folder):query;
            BeginSourceRoute(query.Kind==LibraryKind.History?"历史搜索":query.Kind==LibraryKind.Later?"稍后搜索":"收藏搜索");
            _keyword=query.Keyword;
            SearchBox.Visibility=Visibility.Visible;SearchBox.Text=query.Keyword;PageTitle.Text="";SearchBox.Focus(FocusState.Programmatic);
            await ShowLibraryAsync(_librarySearchBase with{Keyword=query.Keyword});
        }));
        if(host is null)normalActions.Children.Add(IconAction("\uE72C","刷新",async()=>{state.Offset=0;await ShowLibraryAsync(query,true);}));
        if(query.Kind==LibraryKind.Folders)
        {PageTitle.Text="我的收藏";normalActions.Children.Insert(0,IconAction("\uE710","新建收藏夹",async()=>await ShowFavoriteEditorAsync()));normalActions.Children.Insert(1,IconAction("\uE8CB","收藏夹排序",async()=>await ShowFavoriteSortAsync(controller)));}
        if(query.Kind==LibraryKind.Favorite&&!IsLibrarySearch)
        {
            var menu=new MenuFlyout();void Option(string label,Func<Task> action){var item=new MenuFlyoutItem{Text=label};item.Click+=async(_,_)=>{try{await action();}catch(Exception ex){Report(ex);}};menu.Items.Add(item);}
            Option("排序",()=>ShowFavoriteSortAsync(controller));Option("编辑信息",()=>ShowFavoriteEditorAsync(query.Folder));
            Option("清除失效内容",async()=>{await _api.CleanFavoriteAsync(query.Folder,ct);InvalidateOtherLibraryViews(query);await ShowLibraryAsync(query,true);Tip("清除成功");});
            Option("删除",async()=>{var folder=await _api.FavoriteFolderAsync(query.Folder,ct);if(folder.IsDefault){Tip("默认收藏夹不能删除");return;}if(!await ConfirmLibraryAsync("确定删除该收藏夹?",folder.Title))return;await _api.DeleteFavoriteFolderAsync(query.Folder,ct);InvalidateLibrary(LibraryKind.Favorite);InvalidateLibrary(LibraryKind.Folders);await ReturnToSourceRouteAsync();Tip("删除成功");});
            var options=IconAction("\uE712","更多",()=>{});options.Flyout=menu;normalActions.Children.Add(options);
        }
        if(query.Kind!=LibraryKind.Folders)
        {
            normalActions.Children.Add(IconAction("\uE762","多选",()=>SelectionMode(true)));
            selectionActions.Children.Add(IconAction("\uE74D","删除所选",async()=>
            {
                if(controller.Selected.Count==0){Tip("请先选择条目");return;}
                if(!await ConfirmLibraryAsync("提示",query.Kind==LibraryKind.History?"确认删除所选历史记录吗？":query.Kind==LibraryKind.Later?"确认删除所选稍后再看吗？":"确认删除所选收藏吗？"))return;
                try{await controller.RemoveSelectedAsync(ct);InvalidateOtherLibraryViews(query);SelectionMode(false);}catch(Exception ex){Report(ex);}
            }));
            if(query.Kind is LibraryKind.Later or LibraryKind.Favorite)
                foreach(var copy in new[]{true,false}){var isCopy=copy;var action=new Button{Content=copy?"复制":"移动"};action.Click+=async(_,_)=>{try{if(await TransferLibrarySelectionAsync(controller,isCopy,ct)){InvalidateOtherLibraryViews(query);SelectionMode(false);}}catch(Exception ex){Report(ex);}};selectionActions.Children.Add(action);}
            var sort=new ComboBox{Width=110};foreach(var label in query.Kind==LibraryKind.Favorite?new[]{"收藏时间","播放量","投稿时间"}:new[]{"最近添加","最早添加"})sort.Items.Add(label);
            sort.SelectedIndex=query.Kind==LibraryKind.Favorite?Array.IndexOf(new[]{"mtime","view","pubtime"},query.Order):(query.Ascending?1:0);
            sort.SelectionChanged+=async(_,_)=>await ShowLibraryAsync(query.Kind==LibraryKind.Favorite?query with{Order=new[]{"mtime","view","pubtime"}[sort.SelectedIndex]}:query with{Ascending=sort.SelectedIndex==1},true);
            if(query.Kind!=LibraryKind.History)normalActions.Children.Add(sort);
            if(query.Kind is LibraryKind.History or LibraryKind.Later)
            {
                var options=new MenuFlyout();
                void Option(string title,Func<Task> run){var item=new MenuFlyoutItem{Text=title};item.Click+=async(_,_)=>{try{await run();}catch(Exception ex){Report(ex);}};options.Items.Add(item);}
                async Task Clear(int? cleanType,string message){if(!await ConfirmLibraryAsync("确认",message))return;await _api.ClearLibraryAsync(query.Kind,cleanType,ct);InvalidateLibrary(query.Kind);await ShowLibraryAsync(query,true);}
                if(query.Kind==LibraryKind.Later)
                {Option("清空全部",()=>Clear(null,"确定清空稍后再看列表吗？"));Option("清空已失效",()=>Clear(1,"确定清空已失效视频吗？"));Option("清空已看完",()=>Clear(2,"确定清空已看完视频吗？"));}
                else
                {
                    Option("暂停／恢复观看记录",async()=>{if(await ToggleHistoryPauseAsync(ct))await ShowLibraryAsync(query);});
                    Option("清空观看记录",()=>Clear(null,"啊叻？你要清空历史记录功能吗？"));
                    Option("删除已看记录",async()=>{controller.Selected.Clear();foreach(var item in controller.Entries.Where(x=>x.Progress==-1))controller.Selected.Add(item.Key);if(controller.Selected.Count==0){Tip("无已看记录");return;}if(await ConfirmLibraryAsync("提示","确认删除已看历史记录吗？"))await controller.RemoveSelectedAsync(ct);});
                }
                var menuButton=IconAction("\uE712","更多",()=>{});menuButton.Flyout=options;normalActions.Children.Add(menuButton);
            }
        }
        if(host is null)ShowPage(page);else host.Content=page;Busy.IsActive=refresh;
        try{if(refresh)await controller.ResetAsync(query,ct);}
        catch(OperationCanceledException){}catch(Exception ex){Report(ex);}
        finally{if(!ct.IsCancellationRequested&&viewGeneration==_libraryViewGeneration)Busy.IsActive=false;}
        if(ct.IsCancellationRequested||viewGeneration!=_libraryViewGeneration)return;
        if(!IsLibrarySearch&&controller.Folder is {} folderInfo)PageTitle.Text=folderInfo.Title;
        foreach(var (button,viewed,title) in laterTabs){var cached=_libraryViews.FirstOrDefault(x=>x.Key.Kind==LibraryKind.Later&&x.Key.Viewed==viewed&&x.Key.Keyword.Length==0).Value;if(cached is not null)button.Content=$"{title}({cached.Controller.Total})";}
        if(query.Kind==LibraryKind.History && query.Keyword.Length==0)
        {
            if(controller.Categories.Count>0)_historyCategories=controller.Categories;
            var tabs=new StackPanel{Orientation=Orientation.Horizontal};
            foreach(var category in new[]{new LibraryCategory("全部","all")}.Concat(_historyCategories).DistinctBy(x=>x.Type))
            {var type=category.Type;var tab=new Microsoft.UI.Xaml.Controls.Primitives.ToggleButton{Content=category.Name,IsChecked=query.HistoryType==type,Style=(Style)Application.Current.Resources["PiliTab"]};tab.Click+=async(_,_)=>await ShowLibraryAsync(query with{HistoryType=type});tabs.Children.Add(tab);}
            pageHeader.Children.Add(new ScrollViewer{Content=tabs,HorizontalScrollMode=ScrollMode.Enabled,VerticalScrollMode=ScrollMode.Disabled,HorizontalScrollBarVisibility=ScrollBarVisibility.Hidden});
            try{_historyPaused=await _api.HistoryPausedAsync(ct);}catch(OperationCanceledException){return;}catch(Exception ex){Report(ex);}
            if(ct.IsCancellationRequested||viewGeneration!=_libraryViewGeneration)return;
            if(_historyPaused){var banner=new Grid{Height=38,Padding=new(16,0,6,0),Background=(Brush)Application.Current.Resources["PiliSelectedBrush"]};banner.ColumnDefinitions.Add(new(){Width=new(1,GridUnitType.Star)});banner.ColumnDefinitions.Add(new(){Width=GridLength.Auto});banner.Children.Add(new TextBlock{Text="ⓘ 历史记录功能已关闭",VerticalAlignment=VerticalAlignment.Center});var restore=new Button{Content="点击开启",BorderThickness=new(0)};Grid.SetColumn(restore,1);restore.Click+=async(_,_)=>{try{if(await ToggleHistoryPauseAsync(ct))await ShowLibraryAsync(query);}catch(Exception ex){Report(ex);}};banner.Children.Add(restore);pageHeader.Children.Insert(0,banner);}
        }
    }
    private async Task<bool> ToggleHistoryPauseAsync(CancellationToken ct)
    {var paused=await _api.HistoryPausedAsync(ct);if(!await ConfirmLibraryAsync("提示",paused?"啊叻？要恢复历史记录功能吗？":"啊叻？你要暂停历史记录功能吗？"))return false;await _api.SetHistoryPausedAsync(!paused,ct);_historyPaused=!paused;return true;}
    private void InvalidateOtherLibraryViews(LibraryQuery keep)
    {foreach(var key in _libraryViews.Keys.Where(x=>x!=keep&&(x.Kind==keep.Kind||x.Kind==LibraryKind.Folders||x.Kind==LibraryKind.Favorite)).ToArray()){_libraryViews[key].Controller.Dispose();_libraryViews.Remove(key);}}
    // utils/request_utils.dart::onCopyOrMove: radio destination, copy retains rows, move removes after success.
    private async Task<bool> TransferLibrarySelectionAsync(LibraryController controller,bool copy,CancellationToken ct)
    {
        if(controller.Selected.Count==0){Tip("请先选择条目");return false;}
        var folders=await _api.FavoriteFoldersAsync(ct);var list=new ListView{SelectionMode=ListViewSelectionMode.Single,MaxHeight=380};
        foreach(var folder in folders["list"].Items().Where(x=>x.Long("id")!=controller.Query.Folder))list.Items.Add(new ListViewItem{Content=folder.Str("title"),Tag=folder.Long("id")});
        if(list.Items.Count==0){Tip("没有可用的其它收藏夹");return false;}
        var dialog=new ContentDialog{XamlRoot=Root.XamlRoot,Title=copy?"复制到":"移动到",Content=list,PrimaryButtonText="确认",CloseButtonText="取消",IsPrimaryButtonEnabled=false};list.SelectionChanged+=(_,_)=>dialog.IsPrimaryButtonEnabled=list.SelectedItem is not null;
        if(await dialog.ShowAsync()!=ContentDialogResult.Primary||list.SelectedItem is not ListViewItem selected)return false;
        await controller.TransferSelectedAsync((long)selected.Tag,copy,ct);Tip(copy?"复制成功":"移动成功");return true;
    }
    private void ShowLibraryContext(GridView grid,LibraryEntry entry,LibraryController controller,LibraryQuery query,Action<bool> selection,CancellationToken ct)
    {
        var menu=new MenuFlyout();
        void Item(string label,Func<Task> action){var item=new MenuFlyoutItem{Text=label};item.Click+=async(_,_)=>{try{await action();}catch(OperationCanceledException){}catch(Exception ex){Report(ex);}};menu.Items.Add(item);}
        Item("多选",()=>{selection(true);grid.SelectedItems.Add(entry);return Task.CompletedTask;});
        if(entry.Video is {} video)
        {
            Item("复制链接",()=>{var data=new Windows.ApplicationModel.DataTransfer.DataPackage();data.SetText(video.RoomId>0?"https://live.bilibili.com/"+video.RoomId:"https://www.bilibili.com/video/"+video.Bvid);Windows.ApplicationModel.DataTransfer.Clipboard.SetContent(data);Tip("已复制链接");return Task.CompletedTask;});
            if(query.Kind!=LibraryKind.Later&&video.RoomId==0)Item("稍后再看",async()=>{await _api.PostAsync("/x/v2/history/toview/add",new(){["aid"]=video.Aid.ToString()},ct:ct);Tip("已添加稍后再看");});
            Item(query.Kind==LibraryKind.Favorite?"取消收藏":"删除",async()=>{if(!await ConfirmLibraryAsync("提示",query.Kind==LibraryKind.Later?"即将移除该视频，确定是否移除":"确认删除此条记录吗？"))return;controller.Selected.Clear();controller.Selected.Add(entry.Key);await controller.RemoveSelectedAsync(ct);InvalidateOtherLibraryViews(query);});
        }
        menu.ShowAt(grid);
    }
    private void InvalidateLibrary(LibraryKind kind)
    {foreach(var key in _libraryViews.Keys.Where(x=>x.Kind==kind).ToArray()){_libraryViews[key].Controller.Dispose();_libraryViews.Remove(key);}_activeLibraryController=null;}
    private async Task<bool> ConfirmLibraryAsync(string title,string message)=>await new ContentDialog{XamlRoot=Root.XamlRoot,Title=title,Content=message,PrimaryButtonText="确认",CloseButtonText="取消",DefaultButton=ContentDialogButton.Close}.ShowAsync()==ContentDialogResult.Primary;
}
