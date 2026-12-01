using System.Text.Json.Nodes;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Media.Imaging;
using Microsoft.UI.Xaml.Input;
using PiliPiliNEXT.Core;
using Windows.ApplicationModel.DataTransfer;

namespace PiliPiliNEXT;

public sealed partial class MainWindow
{
    private bool _hasMore=true;
    private void RememberRoute(){if(_routes.Count<12)_routes.Push((_section,_feed,_keyword,_folder,_restoreSourcePage));}
    private void BeginSourceRoute(string title,bool remember=true)
    {if(remember){RememberRoute();SaveFeedState();}BeginPage();_section=title;UpdateShellRoute();Tabs.Visibility=Visibility.Collapsed;Header.Visibility=Visibility.Visible;SearchBox.Visibility=Visibility.Collapsed;PageTitle.Text=title;BackButton.Visibility=Visibility.Visible;}
    private void UpdateShellRoute()
    {
        var main=_section is "首页" or "动态" or "我的";var portrait=Root.ActualHeight>Root.ActualWidth && !_store.Backup.Bool("useSideBar");
        Rail.Visibility=main&&!portrait?Visibility.Visible:Visibility.Collapsed;RailColumn.Width=new(main&&!portrait?(_store.Backup.Bool("hideSideBarLabel")?80:130):0);
        BottomNavigation.Visibility=main&&portrait?Visibility.Visible:Visibility.Collapsed;PortraitHeader.Visibility=portrait&&_section=="首页"?Visibility.Visible:Visibility.Collapsed;
        BottomHomePill.Background=_section=="首页"?(Brush)Application.Current.Resources["PiliSelectedBrush"]:null;BottomDynamicsPill.Background=_section=="动态"?(Brush)Application.Current.Resources["PiliSelectedBrush"]:null;BottomMinePill.Background=_section=="我的"?(Brush)Application.Current.Resources["PiliSelectedBrush"]:null;
    }
    private async void BottomNavigation_Click(object sender,RoutedEventArgs e){_routes.Clear();await NavigateAsync(((Button)sender).Tag.ToString()!,false);}
    // lib/utils/grid.dart::SliverGridDelegateWithExtentAndRatio.
    private void VideoCard_SizeChanged(object sender,SizeChangedEventArgs args)
    {if(sender is Border{Child:Grid grid} && grid.Children[0] is Border cover)cover.Height=Math.Max(1,args.NewSize.Width)/1.6;}
    private void Body_SizeChanged(object sender,SizeChangedEventArgs e)
    {if(!_initialized)return;UpdateShellRoute();}
    private void AttachFeedScroll()
    {
        if(FindScroll(VideoGrid) is not {} scroll)return;
        scroll.ViewChanged+=async(_,_)=>{if(_hasMore && !_loading && FeedPanel.Visibility==Visibility.Visible && Navigation.Visibility==Visibility.Visible && scroll.ScrollableHeight>0 && scroll.ScrollableHeight-scroll.VerticalOffset<300)await LoadFeedAsync(false);};
    }
    private async void SearchEntry_Click(object sender,RoutedEventArgs e) => await ShowSearchAsync();
    private async void Messages_Click(object sender,RoutedEventArgs e)=>await ShowMessagesAsync();
    private async void CardMore_Click(object sender,RoutedEventArgs e)
    {
        if(sender is not Button{Tag:VideoCard card} button)return;
        var menu=new MenuFlyout();
        void Item(string label,Action action){var entry=new MenuFlyoutItem{Text=label};entry.Click+=(_,_)=>action();menu.Items.Add(entry);}
        Item(card.Bvid,()=>{var data=new DataPackage();data.SetText(card.Bvid);Clipboard.SetContent(data);});
        Item("稍后再看",async()=>{try{await _api.PostAsync("/x/v2/history/toview/add",new(){["aid"]=card.Aid.ToString()});Tip("已加入稍后再看");}catch(Exception ex){Report(ex);}});
        Item("访问："+card.Owner,async()=>await ShowUserAsync(card.Mid));
        Item("复制链接",()=>{var data=new DataPackage();data.SetText("https://www.bilibili.com/video/"+card.Bvid);Clipboard.SetContent(data);});
        menu.ShowAt(button);await Task.CompletedTask;
    }
    // lib/pages/search/view.dart: a routed page, not a permanently exposed toolbar.
    private async Task ShowSearchAsync()
    {
        RememberRoute();SaveFeedState();BeginPage();_section="搜索";UpdateShellRoute();Tabs.Visibility=Visibility.Collapsed;Header.Visibility=Visibility.Visible;SearchBox.Visibility=Visibility.Visible;PageTitle.Text="";BackButton.Visibility=Visibility.Visible;
        var ct=_pageLoad.Token;var page=new Grid{ColumnSpacing=28,RowSpacing=18,Margin=new(8,20,8,20)};
        page.ColumnDefinitions.Add(new(){Width=new(1,GridUnitType.Star)});page.ColumnDefinitions.Add(new(){Width=new(1,GridUnitType.Star)});
        page.RowDefinitions.Add(new(){Height=GridLength.Auto});page.RowDefinitions.Add(new(){Height=GridLength.Auto});
        var words=new StackPanel{Spacing=18};var history=new StackPanel{Spacing=10};page.Children.Add(words);page.Children.Add(history);
        void Reflow(){var narrow=page.ActualWidth<720;page.ColumnDefinitions[1].Width=narrow?new(0):new(1,GridUnitType.Star);Grid.SetColumn(history,narrow?0:1);Grid.SetRow(history,narrow?1:0);}
        page.SizeChanged+=(_,_)=>Reflow();
        _defaultSearchTerm="";SearchBox.PlaceholderText="搜索视频或粘贴 BV 号";SearchBox.ItemsSource=null;SearchBox.Text="";
        BuildSearchHistory(history);
        var trending=new Grid{ColumnSpacing=12,RowSpacing=2};if(_store.Backup.Bool("enableHotKey",true)){words.Children.Add(Text("大家都在搜",18));words.Children.Add(trending);}
        var discovery=new Grid{ColumnSpacing=12,RowSpacing=2};if(_store.Backup.Bool("enableSearchRcmd",true)){words.Children.Add(Text("搜索发现",18));words.Children.Add(discovery);}
        ShowPage(Scroller(page));SearchBox.Focus(FocusState.Programmatic);
        if(_store.Backup.Bool("enableSearchWord"))_=PopulateDefaultSearchAsync(ct);
        if(_store.Backup.Bool("enableSearchRcmd",true))_=PopulateSearchDiscoveryAsync(discovery,ct);
        if(!_store.Backup.Bool("enableHotKey",true))return;
        try
        {
            var data=await _api.GetAsync("/x/web-interface/wbi/search/square",new(){["limit"]="20",["platform"]="web"},role:_store.Bool("incognito")?-1:2,wbi:true,ct:ct);
            ct.ThrowIfCancellationRequested();foreach(var item in data["trending"]?["list"].Items()??[])
            {var keyword=item.Str("keyword");if(keyword.Length>0)AddSearchWord(trending,keyword,()=>SubmitSearchAsync(keyword));}
        }
        catch(OperationCanceledException){}catch(Exception){if(!ct.IsCancellationRequested)AddSearchWord(trending,"热搜暂时无法加载",()=>Task.CompletedTask);}
    }
    private async Task ShowMessagesAsync()
    {
        RememberRoute();SaveFeedState();BeginPage();_section="消息";UpdateShellRoute();Tabs.Visibility=Visibility.Collapsed;Header.Visibility=Visibility.Visible;SearchBox.Visibility=Visibility.Collapsed;PageTitle.Text="消息";BackButton.Visibility=Visibility.Visible;
        var list=new ListView{SelectionMode=ListViewSelectionMode.None};ShowPage(list);
        try
        {
            var data=await _api.GetAsync("https://api.vc.bilibili.com/session_svr/v1/session_svr/get_sessions",new(){["session_type"]="1",["group_fold"]="1",["unfollow_fold"]="0",["sort_rule"]="2",["build"]="0",["mobi_app"]="web"},ct:_pageLoad.Token);
            foreach(var session in data["session_list"].Items())
            {
                var content=session["last_msg"].Str("content");try{content=JsonNode.Parse(content).Str("content",content);}catch{}
                list.Items.Add(Text(content,14));
            }
            if(list.Items.Count==0)list.Items.Add(Text("暂无消息"));
        }
        catch(Exception ex){Report(ex);}
    }
    // lib/pages/rank/view.dart and models/common/rank_type.dart.
    private async Task ShowRankAsync()
    {
        await ShowOriginalRankAsync();
    }
    // lib/pages/mine/view.dart::_buildHeaderActions/_buildUserInfo/_buildActions/_buildTab.
    private void ShowOriginalMine()
    {
        _qrLoad?.Cancel();Tabs.Visibility=Visibility.Collapsed;Header.Visibility=Visibility.Collapsed;
        var root=new StackPanel{Spacing=0,Padding=new(0,0,0,120)};
        var tools=new StackPanel{Orientation=Orientation.Horizontal,HorizontalAlignment=HorizontalAlignment.Right,Spacing=4,Margin=new(0,0,12,4)};
        tools.Children.Add(IconAction("\uE8F2","评论记录",ShowReplyRecords));
        tools.Children.Add(IconAction("\uED1A","无痕模式",()=>{_store.Set("incognito",!_store.Bool("incognito"));_api.Incognito=_store.Bool("incognito");Tip(_store.Bool("incognito")?"已进入无痕模式":"已退出无痕模式");}));
        tools.Children.Add(IconAction("\uE748","切换账号",async()=>await ShowAccountModesAsync()));
        tools.Children.Add(IconAction("\uE706","切换主题",()=>{_store.Backup.Set("themeMode",((int)_store.Backup.Number("themeMode",2)+1)%3);_store.Save();}));
        tools.Children.Add(IconAction("\uE713","设置",async()=>await NavigateAsync("设置")));root.Children.Add(tools);
        var info=new Grid{Margin=new(8,6,20,10),ColumnSpacing=16};info.ColumnDefinitions.Add(new(){Width=new(55)});info.ColumnDefinitions.Add(new(){Width=new(1,GridUnitType.Star)});
        var avatar=new PersonPicture{Width=55,Height=55};if(Uri.TryCreate(_profile.Str("face"),UriKind.Absolute,out var face))avatar.ProfilePicture=new BitmapImage(face){DecodePixelWidth=120};info.Children.Add(avatar);
        var labels=new StackPanel{Spacing=6};var name=new StackPanel{Orientation=Orientation.Horizontal,Spacing=8};name.Children.Add(Text(_profile.Str("uname", "点击登录"),18));name.Children.Add(Text("LV"+_profile?["level_info"].Str("current_level","0"),11));labels.Children.Add(name);
        var level=_profile?["level_info"];var nextExp=level.Long("current_level")==6?level.Double("current_exp"):level.Double("next_exp");labels.Children.Add(Text($"硬币 {_profile.Str("money","-")}    经验 {level.Str("current_exp","-")}/{nextExp:0}",12));
        labels.Children.Add(new ProgressBar{Maximum=Math.Max(1,nextExp),Value=level.Double("current_exp"),Height=3,Width=225,HorizontalAlignment=HorizontalAlignment.Left});Grid.SetColumn(labels,1);info.Children.Add(labels);root.Children.Add(info);
        var stats=new Grid{Margin=new(8,0,8,4)};for(var i=0;i<3;i++)stats.ColumnDefinitions.Add(new(){Width=new(1,GridUnitType.Star)});
        var counts=new TextBlock[3];var names=new[]{"动态","关注","粉丝"};
        for(var i=0;i<3;i++){var index=i;var block=new StackPanel{Spacing=4,HorizontalAlignment=HorizontalAlignment.Center};counts[i]=Text("-",18);counts[i].HorizontalAlignment=HorizontalAlignment.Center;block.Children.Add(counts[i]);block.Children.Add(Text(names[i],12));var b=new Button{Content=block,Height=80,HorizontalAlignment=HorizontalAlignment.Stretch,Style=(Style)Application.Current.Resources["PiliIconButton"]};b.Click+=async(_,_)=>{if(index==0)await NavigateAsync("动态");else await ShowRelationListAsync(index==2);};Grid.SetColumn(b,i);stats.Children.Add(b);}root.Children.Add(stats);
        var actions=new Grid{Margin=new(8,0,8,10)};var actionLabels=new[]{"离线缓存","观看记录","我的订阅","稍后再看"};var glyphs=new[]{"\uE896","\uE81C","\uE8A5","\uE823"};
        for(var i=0;i<4;i++){actions.ColumnDefinitions.Add(new(){Width=new(1,GridUnitType.Star)});var index=i;var inner=new StackPanel{Spacing=8,HorizontalAlignment=HorizontalAlignment.Center};inner.Children.Add(new FontIcon{Glyph=glyphs[i],FontSize=20});inner.Children.Add(Text(actionLabels[i],13));var button=new Button{Content=inner,Height=80,HorizontalAlignment=HorizontalAlignment.Stretch,Style=(Style)Application.Current.Resources["PiliIconButton"]};button.Click+=async(_,_)=>{if(index==0)await ShowDownloadsAsync();else if(index==2)await ShowSubscriptionsAsync();else await NavigateAsync(index==1?"历史记录":"稍后再看");};Grid.SetColumn(button,i);actions.Children.Add(button);}root.Children.Add(actions);
        var shelves=new StackPanel();root.Children.Add(shelves);ShowPage(Scroller(root));
        var ct=_pageLoad.Token;
        async Task Fill()
        {
            try
            {
                var statsTask=_api.GetAsync("/x/web-interface/nav/stat",ct:ct);var foldersTask=_api.FavoriteFolderPageAsync(1,ct);
                await Task.WhenAll(statsTask,foldersTask);ct.ThrowIfCancellationRequested();
                var status=await statsTask;for(var i=0;i<3;i++)counts[i].Text=status.Str(new[]{"dynamic_count","following","follower"}[i],"-");
                var folders=(await foldersTask)["list"].Items().ToList();
                var shelf=new StackPanel{Spacing=8};
                var heading=new Grid();heading.ColumnDefinitions.Add(new(){Width=new(1,GridUnitType.Star)});heading.ColumnDefinitions.Add(new(){Width=GridLength.Auto});heading.Children.Add(AsyncButton($"我的收藏  {folders.Count}  ❯",()=>NavigateAsync("收藏")));var refresh=IconAction("\uE72C","刷新收藏",()=>{shelves.Children.Clear();_=Fill();});Grid.SetColumn(refresh,1);heading.Children.Add(refresh);shelf.Children.Add(heading);
                var row=new StackPanel{Orientation=Orientation.Horizontal,Spacing=14,Margin=new(8,0,8,0)};
                foreach(var folder in folders)
                {
                    var id=folder.Long("id");var item=new StackPanel{Spacing=5,Width=180};var cover=new Image{Height=112,Width=180,Stretch=Stretch.UniformToFill};item.Children.Add(new Border{Child=cover,CornerRadius=new(10),Background=(Brush)Application.Current.Resources["ControlAltFillColorSecondaryBrush"]});item.Children.Add(Text(folder.Str("title"),14));item.Children.Add(Text($"共{folder.Long("media_count")}条视频 · {((folder.Long("attr")&1)!=0?"私密":"公开")}",12));
                    var button=new Button{Content=item,Padding=new(0),BorderThickness=new(0),Background=new SolidColorBrush(Microsoft.UI.Colors.Transparent)};button.Click+=async(_,_)=>{RememberRoute();BeginPage();_section="收藏内容";_folder=id;UpdateShellRoute();PageTitle.Text=folder.Str("title");SearchBox.Visibility=Visibility.Collapsed;BackButton.Visibility=Visibility.Visible;await ShowLibraryAsync(RestoreLibraryQuery(LibraryKind.Favorite,id));};row.Children.Add(button);
                    if(Uri.TryCreate(Json.ImageUrl(folder.Str("cover")),UriKind.Absolute,out var uri))cover.Source=new BitmapImage(uri){DecodePixelWidth=400};
                }
                shelf.Children.Add(new ScrollViewer{Content=row,HorizontalScrollBarVisibility=ScrollBarVisibility.Auto,VerticalScrollBarVisibility=ScrollBarVisibility.Disabled,HorizontalScrollMode=ScrollMode.Enabled,VerticalScrollMode=ScrollMode.Disabled,Height=190});shelves.Children.Add(new Border{Height=1,Background=(Brush)Application.Current.Resources["DividerStrokeColorDefaultBrush"]});shelves.Children.Add(shelf);
            }
            catch(OperationCanceledException){}catch(Exception ex){Report(ex);}
        }
        _=Fill();
    }
    private async Task LoadFolderCoverAsync(long id,Image target,CancellationToken ct)
    {try{var data=await _api.FavoriteItemsAsync(id,1,ct);var cover=data["info"].Str("cover",data["medias"].Items().FirstOrDefault().Str("cover"));ct.ThrowIfCancellationRequested();if(Uri.TryCreate(Json.ImageUrl(cover),UriKind.Absolute,out var uri))target.Source=new BitmapImage(uri){DecodePixelWidth=400};}catch(OperationCanceledException){}catch{}}
    private Button IconAction(string glyph,string label,Action action)
    {var button=new Button{Style=(Style)Application.Current.Resources["PiliIconButton"],Content=new FontIcon{Glyph=glyph,FontSize=20}};ToolTipService.SetToolTip(button,label);Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(button,label);button.Click+=(_,_)=>action();return button;}
    private async Task ShowAccountModesAsync()
    {
        var identity=_accountIdentity;Func<Task>? next=null;var stack=new StackPanel{Spacing=12};var dialog=new ContentDialog{XamlRoot=Root.XamlRoot,Title="切换账号",Content=stack,CloseButtonText="关闭"};
        stack.Children.Add(ActionButton("扫码登录",()=>{next=ShowQrAsync;dialog.Hide();}));stack.Children.Add(ActionButton("导入账户 JSON",()=>{next=()=>ImportBackupAsync(true);dialog.Hide();}));
        var titles=new[]{"主账号","记录观看","推荐","视频取流"};
        for(var i=0;i<titles.Length;i++)
        {
            var role=i;var combo=new ComboBox{Header=titles[i],HorizontalAlignment=HorizontalAlignment.Stretch};combo.Items.Add(new ComboBoxItem{Content="不使用账户",Tag=""});foreach(var (id,_) in _store.Backup.Accounts)combo.Items.Add(new ComboBoxItem{Content=id,Tag=id});combo.SelectedItem=combo.Items.OfType<ComboBoxItem>().FirstOrDefault(x=>x.Tag.ToString()==(_store.Backup.Mid(role)=="0"?"":_store.Backup.Mid(role)));
            combo.SelectionChanged+=(_,_)=>{foreach(var (_,account) in _store.Backup.Accounts)if(account?["type"] is JsonArray roles)for(var j=roles.Count-1;j>=0;j--)if(roles[j]?.GetValue<int>()==role)roles.RemoveAt(j);if(combo.SelectedItem is ComboBoxItem{Tag:string id} && id.Length>0 && _store.Backup.Accounts[id] is JsonObject target){if(target["type"] is not JsonArray)target["type"]=new JsonArray();((JsonArray)target["type"]!).Add(role);}_store.Save();};stack.Children.Add(combo);
        }
        await dialog.ShowAsync();if(next is not null)await next();else if(identity!=_accountIdentity){await RefreshAccountAsync();if(_section=="我的")ShowMine();}
    }
    private async Task ShowRelationListAsync(bool fans)
    {
        BeginSourceRoute(fans?"粉丝":"关注");
        try{var data=await _api.GetAsync(fans?"/x/relation/followers":"/x/relation/followings",new(){["vmid"]=_store.Backup.Mid(),["pn"]="1",["ps"]="50"},ct:_pageLoad.Token);var list=new ListView{SelectionMode=ListViewSelectionMode.None};foreach(var item in data["list"].Items()){var mid=item.Long("mid");list.Items.Add(AsyncButton(item.Str("uname"),()=>ShowUserAsync(mid)));}ShowPage(list);}catch(Exception ex){Report(ex);}
    }
    private async Task ShowSubscriptionsAsync()
    {
        BeginSourceRoute("我的订阅");
        try{var data=await _api.GetAsync("/x/v3/fav/folder/collected/list",new(){["up_mid"]=_store.Backup.Mid(),["pn"]="1",["ps"]="20",["platform"]="web"},ct:_pageLoad.Token);var list=new ListView{SelectionMode=ListViewSelectionMode.None};foreach(var item in data["list"].Items())list.Items.Add(Text(item.Str("title"),16));ShowPage(list);}catch(Exception ex){Report(ex);}
    }
    private Task ShowDownloadsAsync()
    {
        BeginSourceRoute("离线缓存");
        var list=new ListView{SelectionMode=ListViewSelectionMode.None};var folder=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"PiliPiliNEXT","Downloads");
        if(Directory.Exists(folder))foreach(var path in Directory.EnumerateFiles(folder))list.Items.Add(Text(Path.GetFileName(path)));if(list.Items.Count==0)list.Items.Add(Text("暂无缓存"));ShowPage(list);return Task.CompletedTask;
    }
}
