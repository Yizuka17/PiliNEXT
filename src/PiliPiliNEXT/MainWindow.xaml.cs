using System.Collections.ObjectModel;
using System.Numerics;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Media.Animation;
using Microsoft.UI.Xaml.Media.Imaging;
using PiliPiliNEXT.Core;
using PiliPiliNEXT.Services;
using Windows.System;
using Windows.UI.ViewManagement;
using Windows.Storage.Pickers;
using WinRT.Interop;

namespace PiliPiliNEXT;

public sealed partial class MainWindow : Window
{
    private readonly AppStore _store = new();
    private readonly BiliClient _api;
    private readonly PlaybackQueueController _queue;
    private readonly DanmakuSegments _danmakuSegments;
    private readonly PlaybackService _playback = new();
    private readonly UISettings _uiSettings = new();
    private readonly ObservableCollection<VideoCard> _videos = [];
    private CancellationTokenSource _pageLoad = new();
    private CancellationTokenSource? _playerLoad;
    private CancellationTokenSource? _qrLoad;
    private readonly Dictionary<string,(List<VideoCard> Cards,int Page,double Offset,bool HasMore)> _feedCache = new();
    private string _section = "首页", _feed = "推荐", _keyword = "";
    private int _page;
    private bool _loading, _initialized, _closed, _isHidden;
    private bool _resumeAfterMinimize;
    private AdjustableBackdrop? _backdrop;
    private JsonNode? _profile;
    private long _folder;
    private long _memberMid;
    private readonly Stack<(string Section,string Feed,string Keyword,long Folder,Func<Task>? Restore)> _routes=new();
    private Func<Task>? _restoreSourcePage;
    private string _mainSection="首页";
    internal bool Animate => _store.Bool("animations",true) && _uiSettings.AnimationsEnabled && !_closed && !_isHidden;
    public MainWindow()
    {
        _api = new(_store.Backup);
        _queue=new(_api);
        _danmakuSegments=new(_api);
        InitializeComponent();
        ExtendsContentIntoTitleBar = true; SetTitleBar(TitleBar);
        AppWindow.Resize(new(1280,840));
        if (AppWindow.Presenter is OverlappedPresenter presenter) presenter.PreferredMinimumWidth=420;
        AppWindow.TitleBar.ButtonBackgroundColor = Microsoft.UI.Colors.Transparent;
        AppWindow.TitleBar.ButtonInactiveBackgroundColor = Microsoft.UI.Colors.Transparent;
        VideoGrid.ItemsSource=_videos;
        Media.SetMediaPlayer(_playback.Player);
        InitializePlayer();
        BackButton.RegisterPropertyChangedCallback(UIElement.VisibilityProperty,(_,_)=>UpdateWindowBack());
        Header.RegisterPropertyChangedCallback(UIElement.VisibilityProperty,(_,_)=>UpdateWindowBack());
        PlayerPanel.RegisterPropertyChangedCallback(UIElement.VisibilityProperty,(_,_)=>UpdateWindowBack());
        UpdateWindowBack();
        Root.Loaded += Root_Loaded;
        Root.ActualThemeChanged += (_,_)=> ApplyAppearance();
        _store.Changed += ApplyAppearance;
        AppWindow.Changed += AppWindow_Changed;
        AppWindow.Closing += MainWindow_Closing;
        Closed += (_,_) => WriteShutdownTrace("closed");
        ApplyAppearance();
    }
    private async void Root_Loaded(object sender,RoutedEventArgs e)
    {
        if(_initialized||_closed) return;
        _initialized=true;
        var work=DisplayArea.GetFromWindowId(AppWindow.Id,DisplayAreaFallback.Nearest).WorkArea;
        var scale=Root.XamlRoot.RasterizationScale;
        var width=(int)Math.Min(work.Width*.9,1280*scale);var height=(int)Math.Min(work.Height*.9,840*scale);
        AppWindow.Resize(new(width,height));AppWindow.Move(new(work.X+(work.Width-width)/2,work.Y+(work.Height-height)/2));UpdateShellRoute();
        if(AppWindow.Presenter is OverlappedPresenter initialPresenter){initialPresenter.PreferredMinimumWidth=(int)(420*scale);initialPresenter.PreferredMinimumHeight=(int)(360*scale);}
        try
        {
            var args=Environment.GetCommandLineArgs(); var import=Array.IndexOf(args,"--import-account");
            if(import>=0 && import+1<args.Length) { _store.Backup.ImportAccounts(await File.ReadAllTextAsync(args[import+1])); _store.Save(); }
            await _api.InitializeAsync(_pageLoad.Token);
            var navigation=AppearancePort.Navigation(_store.Backup.Settings["navBarSort"]);var preferred=(int)_store.Backup.Number("defaultHomePage",0);var start=navigation.Contains(preferred)?preferred:navigation[0];
            if(start==0)await Task.WhenAll(LoadFeedAsync(true),RefreshAccountAsync());else{await RefreshAccountAsync();await NavigateAsync(AppearancePort.Destinations[start],false,false);}
            if(_closed)return;AttachFeedScroll();
            if(args.Contains("--verify-ui"))_ = RunDiagnosticsAsync();
            else if(args.Contains("--verify-content-ui"))_ = RunContentDiagnosticsAsync();
            else if(args.Contains("--verify-detail-ui"))_ = RunDynamicDetailDiagnosticsAsync();
            else if(args.Contains("--verify-idle-ui"))_ = RunIdleDiagnosticsAsync();
        }
        catch(Exception ex) { Report(ex); }
    }
    private void ApplyAppearance()
    {
        if(_closed || Root is null) return;
        RefreshAccountSession();
        RestoreDanmakuRules();
        _api.ReplyBlockedMids=LocalBlacklist.Read(_store.Backup);
        var incognito=_store.Bool("incognito");if(_api.Incognito!=incognito)foreach(var key in _feedCache.Keys.Where(x=>x.StartsWith("搜索:",StringComparison.Ordinal)).ToArray())_feedCache.Remove(key);_api.Incognito=incognito;
        var mode=(int)_store.Backup.Number("themeMode",2);
        var requested=mode==0?ElementTheme.Light:mode==1?ElementTheme.Dark:ElementTheme.Default;
        if(Root.RequestedTheme != requested)Root.RequestedTheme=requested;
        ApplyThemePalette();ApplyNavigationOrder();ApplyAppTypography();
        var theme=Root.ActualTheme;
        var dark=theme==ElementTheme.Dark;
        TitleIcon.Source=new BitmapImage(new Uri($"ms-appx:///Assets/{(dark?"AppIconDark":"AppIcon")}.png"));
        AppWindow.SetIcon(Path.Combine(AppContext.BaseDirectory,"Assets",dark?"AppIconDark.ico":"AppIcon.ico"));
        AppWindow.TitleBar.ButtonForegroundColor=dark?Microsoft.UI.Colors.White:Microsoft.UI.Colors.Black;
        var kind=_store.Text("material","Mica");
        var amount=Math.Clamp(_store.Number("materialStrength",65),0,100);
        var defaults=_store.Bool("materialSystemDefault",true);
        if(kind=="Acrylic" && !Microsoft.UI.Composition.SystemBackdrops.DesktopAcrylicController.IsSupported() || kind is "Mica" or "MicaAlt" && !Microsoft.UI.Composition.SystemBackdrops.MicaController.IsSupported()) kind="Solid";
        if(_backdrop is null) { _backdrop=new(kind,amount,defaults,theme); SystemBackdrop=_backdrop; }
        else _backdrop.UpdateMaterial(kind,amount,defaults,theme);
        var opacity=kind=="Solid"?255:(byte)Math.Round(255*_backdrop.SolidBlend);
        var shade=dark?(_store.Backup.Bool("isPureBlackTheme")?(byte)0:(byte)32):(byte)250;
        Root.Background=new SolidColorBrush(Windows.UI.Color.FromArgb(dark&&shade==0?(byte)255:(byte)opacity,shade,shade,shade));
        DanmakuView.Opacity=Math.Clamp(_store.Backup.Number("danmakuOpacity",1),0,1);
        DanmakuView.Configure(DanmakuPreferences.From(_store.Backup,_fullScreen));DanmakuSwitch.IsOn=_store.Backup.Bool("enableShowDanmaku",true);
        PlayerPanel.RequestedTheme=_store.Backup.Bool("darkVideoPage")?ElementTheme.Dark:ElementTheme.Default;
        _playback.Player.CommandManager.IsEnabled=_store.Backup.Bool("enableSmtc");
        foreach(var panel in RailDestinations.Children.OfType<ToggleButton>().Select(x=>x.Content).OfType<StackPanel>())if(panel.Children.Count>1&&panel.Children[1] is TextBlock label)label.Visibility=_store.Backup.Bool("hideSideBarLabel")?Visibility.Collapsed:Visibility.Visible;
    }
    private async Task RefreshAccountAsync()
    {
        try
        {
            _profile=await _api.NavAsync(_pageLoad.Token);
            ToolTipService.SetToolTip(AccountButton,_profile.Str("uname","账户"));
            if(Uri.TryCreate(_profile.Str("face"),UriKind.Absolute,out var face)){RailAvatar.ProfilePicture=new BitmapImage(face){DecodePixelWidth=80};PortraitAvatar.ProfilePicture=RailAvatar.ProfilePicture;}if(!_closed)_=RefreshMessageBadgeAsync(_pageLoad.Token);
        }
        catch(OperationCanceledException) {}
        catch(Exception ex) { Report(ex); }
    }
    private void BeginPage()
    {
        ClearReplySurface();_settingsBack=null;
        _restoreSourcePage=null;
        _activeArticle=null;_activeTopic=null;_activeDynamicDetail=null;_switchDynamicDetailTab=null;
        HeaderTitle.Content=null;HeaderTitle.Visibility=Visibility.Collapsed;
        _activeDynamicFeed?.Cancel();_activeDynamicFeed=null;_dynamicPortalGeneration++;_dynamicUpLoading=false;
        _exitLibrarySelection?.Invoke();_activePgcFollow?.Cancel();_activePgcFollow=null;
        _favoriteChildLoad?.Cancel();_activeOtherFavorites?.Cancel();_activeOtherFavorites=null;_pgcFollowMore=null;_removeOtherFavorite=null;
        _activeNoteWeb?.Close();_activeNoteWeb=null;
        _activePgc?.Cancel();_activePgc=null;
        VideoGrid.LayoutUpdated-=ReflowSourceFeed;_restoreFeedOffset=null;
        _exitLibrarySelection=null;_setLibrarySelection=null;_libraryViewGeneration++;
        HeaderActions.Children.Clear();
        _pageLoad.Cancel(); _pageLoad.Dispose(); _pageLoad=new(); _loading=false;
        Busy.IsActive=false; EmptyPanel.Visibility=Visibility.Collapsed;
        Notice.IsOpen=false;
    }
    private void ShowFeed()
    {
        ConfigureSourceFeed();
        FeedRefreshButton.Visibility=_section=="首页"?Visibility.Visible:Visibility.Collapsed;
        FeedPanel.Visibility=Visibility.Visible; PageContent.Visibility=Visibility.Collapsed;
        PageContent.Content=null; BackButton.Visibility=_section=="首页"?Visibility.Collapsed:Visibility.Visible;
        Tabs.Visibility=_section=="首页"?Visibility.Visible:Visibility.Collapsed;
        Header.Visibility=_section=="首页"?Visibility.Collapsed:Visibility.Visible;
        MoreButton.Visibility=Visibility.Collapsed;
    }
    private async Task LoadFeedAsync(bool reset,bool retainRecommendation=false)
    {
        if(_loading || _closed) return;
        var ct=_pageLoad.Token; _loading=true; Busy.IsActive=true; MoreButton.IsEnabled=false;
        var recommendation=_section=="首页"&&_feed=="推荐";
        var retained=reset&&retainRecommendation&&recommendation&&_store.Backup.Bool("enableSaveLastData",true)?_videos.ToArray():Array.Empty<VideoCard>();
        if(reset) { _page=0;if(retained.Length==0)_videos.Clear(); EmptyPanel.Visibility=Visibility.Collapsed; }
        try
        {
            List<VideoCard> cards;
            var next=_page+1;
            if(_section is "每周必看" or "入站必刷")
            {var data=await _api.PopularAsync(_section=="入站必刷",_weeklyNumber,next,ct);ct.ThrowIfCancellationRequested();cards=data.Videos;_popularMediaId=data.MediaId;_popularLabel=data.Label;_popularReminder=data.Reminder;UpdatePopularHeader();}
            else if(_section=="收藏" && _folder>0)
            { var data=await _api.FavoriteItemsAsync(_folder,next,ct); cards=data["medias"].Items().Select(VideoCard.From).ToList(); }
            else if(_section=="用户投稿")
            {var data=await _api.UserVideosAsync(_memberMid,next,ct);cards=data["list"]?["vlist"].Items().Select(VideoCard.From).ToList()??[];}
            else cards=await _api.FeedAsync(_section=="首页"?_feed:_section,next,_keyword,ct);
            if(recommendation&&cards.Count==0)
            {
                // A filtered page is not the end of the source feed. Bound each attempt.
                for(var attempt=0;attempt<4&&cards.Count==0;attempt++)cards=await _api.FeedAsync("推荐",++next,_keyword,ct);
            }
            ct.ThrowIfCancellationRequested();
            if(retained.Length>0&&cards.Count>0){_videos.Clear();cards.AddRange(retained.Length>200?retained.Take(50):retained);}
            foreach(var card in cards) if(!_videos.Any(x=>card.Aid>0?x.Aid==card.Aid:x.Bvid==card.Bvid && x.RoomId==card.RoomId && x.SeasonId==card.SeasonId)) _videos.Add(card);
            _page=next;
            _hasMore=(recommendation||cards.Count>0) && (_section!="首页"||_feed is not("排行榜" or "分区")) && _section is not("历史记录" or "稍后再看" or "每周必看");
            MoreButton.Visibility=recommendation&&cards.Count==0&&_videos.Count>0?Visibility.Visible:Visibility.Collapsed;
            EmptyText.Text=recommendation&&cards.Count==0?"当前推荐均被过滤或暂无可用视频，可刷新重试":"暂无内容"; EmptyPanel.Visibility=_videos.Count==0?Visibility.Visible:Visibility.Collapsed;
        }
        catch(OperationCanceledException) {}
        catch(Exception ex) { if(!ct.IsCancellationRequested) { EmptyText.Text=Friendly(ex); EmptyPanel.Visibility=_videos.Count==0?Visibility.Visible:Visibility.Collapsed; Report(ex); } }
        finally { if(!ct.IsCancellationRequested) { Busy.IsActive=false; _loading=false; MoreButton.IsEnabled=true; } }
    }
    private void SaveFeedState()
    {
        if(_videos.Count==0 || FeedPanel.Visibility!=Visibility.Visible) return;
        var key=FeedCacheKey;
        _feedCache[key]=(_videos.ToList(),_page,FindScroll(VideoGrid)?.VerticalOffset??0,_hasMore);
        if(_feedCache.Count>6) _feedCache.Remove(_feedCache.Keys.First());
    }
    private async Task NavigateAsync(string section,bool remember=true,bool saveFeed=true)
    {
        if(remember&&section=="收藏"&&_requestedFavoriteTab<0)_requestedFavoriteTab=0;
        if(remember && section!=_section && section is not("首页" or "动态" or "我的"))RememberRoute();
        if(section is "首页" or "动态" or "我的")_mainSection=section;
        if(saveFeed)SaveFeedState(); BeginPage(); _section=section; Tabs.Visibility=section=="首页"?Visibility.Visible:Visibility.Collapsed;
        UpdateShellRoute();
        Header.Visibility=section=="首页"?Visibility.Collapsed:Visibility.Visible;
        SearchBox.Visibility=section=="搜索"?Visibility.Visible:Visibility.Collapsed;PageTitle.Text=section=="搜索"?"":section;BackButton.Visibility=section=="首页"?Visibility.Collapsed:Visibility.Visible;
        foreach(var tab in Tabs.Children.OfType<ToggleButton>())tab.IsChecked=tab.Tag?.ToString()==_feed;
        foreach(var destination in RailDestinations.Children.OfType<ToggleButton>())
        {
            var selected=destination.Tag.ToString()==section;destination.IsChecked=selected;
            if(destination.Content is StackPanel panel && panel.Children[0] is FontIcon icon)icon.Glyph=destination.Tag.ToString() switch{"首页"=>selected?"\uE318":"\uF107","动态"=>selected?"\uE80A":"\uE80B",_=>selected?"\uE491":"\uE497"};
        }
        if(section=="设置") { ShowSettings(); return; }
        if(section=="我的") { ShowMine(); return; }
        if(section=="动态") { await ShowDynamicsAsync(); return; }
        if(section=="收藏") { await ShowFoldersAsync(); return; }
        if(section=="历史记录" || section=="稍后再看"){await ShowLibraryAsync(RestoreLibraryQuery(section=="历史记录"?LibraryKind.History:LibraryKind.Later));return;}
        if(section=="收藏内容"){await ShowLibraryAsync(RestoreLibraryQuery(LibraryKind.Favorite,_folder));return;}
        if(IsLibrarySearch&&_librarySearchBase is {} libraryQuery){SearchBox.Text=_keyword;await ShowLibraryAsync(libraryQuery with{Keyword=_keyword});return;}
        if(section=="关注") { await ShowFollowingAsync(); return; }
        if(section is "每周必看" or "入站必刷"){await ShowPopularAsync(section=="入站必刷");return;}
        if(section=="首页"&&_feed=="分区"){await ShowRankAsync();return;}
        if(section=="首页"&&_feed is "番剧" or "影视"){await ShowOriginalPgcAsync(_feed=="影视");return;}
        ShowFeed();
        var key=FeedCacheKey;
        if(_feedCache.TryGetValue(key,out var state))
        {
            _videos.Clear(); foreach(var card in state.Cards) _videos.Add(card); _page=state.Page;_hasMore=state.HasMore;
            _restoreFeedOffset=state.Offset;
            MoreButton.Visibility=Visibility.Collapsed;
        }
        else await LoadFeedAsync(true);
    }
    private async void Rail_Click(object sender,RoutedEventArgs args)
    {
        if(!_initialized) return;
        var button=(ToggleButton)sender;
        if(Animate && button.Content is StackPanel panel && panel.Children[0] is FontIcon icon)FluentMotion.Bounce(icon,new(6,0,0));
        var section=button.Tag.ToString();
        if(section==_section){FindScroll(VideoGrid)?.ChangeView(null,0,null);return;}
        if(section is not null){_routes.Clear();await NavigateAsync(section,false);}
    }
    private async void Tab_Click(object sender,RoutedEventArgs e)
    {
        if(((ToggleButton)sender).Tag.ToString()==_feed && _section=="首页"){FindScroll(VideoGrid)?.ChangeView(null,0,null);return;}
        await SwitchHomeFeedAsync(((ToggleButton)sender).Tag.ToString()!);
    }
    private async void Search_QuerySubmitted(AutoSuggestBox sender,AutoSuggestBoxQuerySubmittedEventArgs args)
    {
        if(IsLibrarySearch&&_librarySearchBase is {} libraryQuery){_keyword=args.QueryText.Trim();await ShowLibraryAsync(libraryQuery with{Keyword=_keyword},true);return;}
        await SubmitSearchAsync(args.ChosenSuggestion as string??args.QueryText.Trim());
    }
    private async void Refresh_Click(object sender,RoutedEventArgs e)
        =>await RefreshCurrentPageAsync();
    private async void FeedPullRefresh_RefreshRequested(RefreshContainer sender,RefreshRequestedEventArgs args)
    {var deferral=args.GetDeferral();try{await RefreshCurrentPageAsync();}finally{deferral.Complete();}}
    private async Task RefreshCurrentPageAsync()
    {
        if(_section=="动态") { BeginPage();await ShowDynamicsAsync();return; }
        if(_section=="用户投稿"){await ShowUserAsync(_memberMid,false);return;}
        if(_section=="收藏"&&_folder==0){BeginPage();await ShowFoldersAsync();return;}
        if(_section=="每周必看"&&_weeklyNumber==0){BeginPage();await ShowPopularAsync(false);return;}
        BeginPage();ShowFeed();await LoadFeedAsync(true,retainRecommendation:true);
    }
    private async void More_Click(object sender,RoutedEventArgs e) => await LoadFeedAsync(false);
    private async void VideoGrid_ItemClick(object sender,ItemClickEventArgs e)
    {
        if(e.ClickedItem is not VideoCard card)return;
        if(_section is "每周必看" or "入站必刷"){await StartPopularQueueAsync(card);return;}
        if(Animate && VideoGrid.ContainerFromItem(card) is DependencyObject container && FindChild<Image>(container) is {} image)
            ConnectedAnimationService.GetForCurrentView().PrepareToAnimate("VideoCover",image);
        await OpenVideoAsync(card);
    }
    private void VideoGrid_SizeChanged(object sender,SizeChangedEventArgs e)
    {UpdateVideoGridLayout(e.NewSize.Width);if(VideoGrid.Header is Grid header)header.Width=Math.Max(1,e.NewSize.Width-24);}
    private void UpdateVideoGridLayout(double width)
    {
        if(VideoGrid.ItemsPanelRoot is ItemsWrapGrid panel)
        {
            var available=Math.Max(200,width-(HorizontalFeed?0:4)); var columns=Math.Max(1,(int)Math.Ceiling(available/(HorizontalFeed?_store.Backup.Number("smallCardWidth",240)*2:_store.Backup.Number("recommendCardWidth",240)+8)));
            panel.ItemWidth=available/columns; panel.ItemHeight=HorizontalFeed?112:(panel.ItemWidth-8)/1.6+98;
            foreach(var item in _videos)if(VideoGrid.ContainerFromItem(item) is GridViewItem{ContentTemplateRoot:FrameworkElement root})root.Width=panel.ItemWidth-(HorizontalFeed?0:8);
        }
    }
    private void VideoGrid_ContainerContentChanging(ListViewBase sender,ContainerContentChangingEventArgs args)
    {
        if(args.InRecycleQueue) return;
        if(args.ItemContainer.ContentTemplateRoot is FrameworkElement element && VideoGrid.ItemsPanelRoot is ItemsWrapGrid panel)element.Width=panel.ItemWidth-(HorizontalFeed?0:8);
        AutomationProperties.SetName(args.ItemContainer,(args.Item as VideoCard)?.Title??"");
    }
    private void Cover_ImageOpened(object sender,RoutedEventArgs e)
    {
        if(sender is Image {Source:BitmapImage image}) { image.DecodePixelWidth=640; image.DecodePixelType=DecodePixelType.Physical; }
    }
    private void ShowPage(UIElement element)
    {
        FeedRefreshButton.Visibility=Visibility.Collapsed;
        FeedPanel.Visibility=Visibility.Collapsed; PageContent.Visibility=Visibility.Visible; PageContent.Content=element; MoreButton.Visibility=Visibility.Collapsed;
    }
    private void UpdateWindowBack()
    {
        if(_closed||WindowBackButton is null)return;
        var visible=PlayerPanel.Visibility==Visibility.Visible||Header.Visibility==Visibility.Visible&&BackButton.Visibility==Visibility.Visible;
        WindowBackButton.Visibility=visible?Visibility.Visible:Visibility.Collapsed;TitleBar.Margin=new(visible?40:0,0,0,0);
    }
    private void WindowBack_Click(object sender,RoutedEventArgs e)
    {
        if(PlayerPanel.Visibility==Visibility.Visible){if(_closeReplySheet is {} closeReply){closeReply();return;}if(_closePlayerSubPage is {} closePage){closePage();return;}if(_fullScreen){ToggleFullscreen();return;}ClosePlayer();return;}
        Back_Click(sender,e);
    }
    private async void Back_Click(object sender,RoutedEventArgs e)
    {if(_settingsBack?.Invoke()==true)return;if(_closeReplySheet is {} close){close();return;}if(_exitLibrarySelection is {} exit){exit();return;}await ReturnToSourceRouteAsync();}
    private async void Account_Click(object sender,RoutedEventArgs e) { await NavigateAsync("我的"); }
    private void Root_KeyDown(object sender,KeyRoutedEventArgs e)
    {
        if(e.Handled)return;if(e.Key==VirtualKey.Escape&&_settingsBack?.Invoke()==true){e.Handled=true;return;}if(e.Key==VirtualKey.Escape&&_closeReplySheet is {} closeReply){closeReply();e.Handled=true;return;}
        if(e.Key==VirtualKey.Escape&&_closePlayerSubPage is {} close){close();e.Handled=true;return;}
        if(e.Key==VirtualKey.Escape && PlayerPanel.Visibility==Visibility.Visible) { ClosePlayer();e.Handled=true; }
    }
    private void AppWindow_Changed(AppWindow sender,AppWindowChangedEventArgs e)
    {
        if(_closed||sender.Presenter is not OverlappedPresenter presenter)return;
        var hidden=presenter.State==OverlappedPresenterState.Minimized;
        if(hidden==_isHidden)return;_isHidden=hidden;
        if(hidden)
        {
            CancelScreenshotPreview();ClearSponsorPrompt();_liveTimer?.Stop();_playerTimer.Stop();_controlsTimer?.Stop();DanmakuView.Clear();_quickSeekTimer?.Stop();_mouseTapTimer?.Stop();_tripleTimer?.Stop();_quickSeekSeconds=0;QuickSeekButton.Visibility=Visibility.Collapsed;CancelPlayerGesture();
            _resumeAfterMinimize=_store.Backup.Bool("pauseOnMinimize",false)&&_playback.Player.PlaybackSession.PlaybackState==Windows.Media.Playback.MediaPlaybackState.Playing;
            if(_resumeAfterMinimize)_playback.Player.Pause();
        }
        else if(PlayerPanel.Visibility==Visibility.Visible){if(_liveRoom>0&&_liveEvents is not null)_liveTimer?.Start();if(_resumeAfterMinimize)_playback.Player.Play();_resumeAfterMinimize=false;if(PlayerControls.Visibility==Visibility.Visible)_controlsTimer?.Start();DanmakuView.Seek(_timelineLive?_liveClock.Elapsed.TotalSeconds:_playback.Player.PlaybackSession.Position.TotalSeconds);UpdatePlayerTimer();}
    }
    private static ScrollViewer? FindScroll(DependencyObject root)
    {
        if(root is ScrollViewer sv)return sv;
        for(var i=0;i<VisualTreeHelper.GetChildrenCount(root);i++) if(FindScroll(VisualTreeHelper.GetChild(root,i)) is {} child)return child;
        return null;
    }
    private static T? FindChild<T>(DependencyObject root) where T:DependencyObject
    {
        if(root is T value)return value;
        for(var i=0;i<VisualTreeHelper.GetChildrenCount(root);i++)if(FindChild<T>(VisualTreeHelper.GetChild(root,i)) is {} child)return child;
        return null;
    }
    private void Report(Exception ex) { if(_closed||ex is OperationCanceledException)return; CaptureDiagnostic(ex);Notice.Severity=InfoBarSeverity.Error;Notice.Message=Friendly(ex);Notice.IsOpen=true; }
    private static string Friendly(Exception ex) => ex switch
    {
        BiliApiException e=>e.Message,
        HttpRequestException=>"网络连接失败，请稍后重试。",
        TaskCanceledException=>"请求超时，请重试。",
        FormatException e=>e.Message,
        _=>"操作未完成，请重试。"
    };
    private void Tip(string text){if(_closed)return;Notice.Severity=InfoBarSeverity.Informational;Notice.Message=text;Notice.IsOpen=true;}
    private static TextBlock Text(string text,double size=14){var label=new TextBlock{Text=text,FontSize=size,TextWrapping=TextWrapping.Wrap};if(_appTypography!=new FontPreference("",3,1))ApplyTextTypography(label);return label;}
    private static Button ActionButton(string label,Action action)
    {var b=new Button{Content=label};b.Click+=(_,_)=>action();return b;}
    private static Button AsyncButton(string label,Func<Task> action)
    {var b=new Button{Content=label};b.Click+=async(_,_)=>{b.IsEnabled=false;try{await action();}finally{b.IsEnabled=true;}};return b;}
    private static Border Card(UIElement child)=>new(){Style=(Style)Application.Current.Resources["CardBorder"],Child=child};
    private static ScrollViewer Scroller(UIElement content)=>new(){Content=content,HorizontalContentAlignment=HorizontalAlignment.Stretch,HorizontalScrollMode=ScrollMode.Disabled,HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled,VerticalScrollBarVisibility=ScrollBarVisibility.Auto};
}
