using System.Text.Json.Nodes;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using PiliPiliNEXT.Core;
using PiliPiliNEXT.Services;
using Windows.Media.Playback;

namespace PiliPiliNEXT;

public sealed partial class MainWindow
{
    private async Task RunDiagnosticsAsync()
    {
        var results=new JsonObject();
        var unhandledAtStart=App.UiUnhandledCount;
        void Check(string name,bool pass)=>results[name]=pass;
        async Task WaitFor(Func<bool> ready){var until=DateTimeOffset.UtcNow.AddSeconds(2);while(!ready()&&!_closed&&DateTimeOffset.UtcNow<until)await Task.Delay(16);}
        try
        {
            _store.BeginVerification();
            _store.Backup.Set("autoPlayEnable",true);
            Check("signedIn",_profile?["isLogin"]?.GetValue<bool>()==true);
            Check("feedLoaded",_videos.Count>0);
            Check("idleTimerStopped",!_playerTimer.IsRunning);
            Check("source-main-three-destinations",RailDestinations.Children.Count==3);
            Check("source-home-tab-order",Tabs.Children.OfType<Microsoft.UI.Xaml.Controls.Primitives.ToggleButton>().Select(x=>x.Tag.ToString()).SequenceEqual(new[]{"直播","推荐","热门","分区","番剧","影视"}));
            Check("source-home-no-search-toolbar",Header.Visibility==Visibility.Collapsed);
            var recommendedIds=_videos.Select(x=>x.Bvid).ToArray();
            await SwitchHomeFeedAsync("热门");await Task.Delay(100);Check("source-hot-horizontal-grid",HorizontalFeed&&ReferenceEquals(VideoGrid.ItemTemplate,Root.Resources["HorizontalVideoTemplate"])&&VideoGrid.ItemsPanelRoot is Microsoft.UI.Xaml.Controls.ItemsWrapGrid{ItemHeight:112});
            results["hotPanelHeight"]=(VideoGrid.ItemsPanelRoot as Microsoft.UI.Xaml.Controls.ItemsWrapGrid)?.ItemHeight;Check("hotTemplateMatched",ReferenceEquals(VideoGrid.ItemTemplate,Root.Resources["HorizontalVideoTemplate"]));
            var hotIds=_videos.Select(x=>x.Bvid).ToArray();await SwitchHomeFeedAsync("推荐");Check("source-tab-keeps-recommendation-state",_videos.Select(x=>x.Bvid).SequenceEqual(recommendedIds));
            await SwitchHomeFeedAsync("热门");Check("source-tab-keeps-hot-state",_videos.Select(x=>x.Bvid).SequenceEqual(hotIds));
            _store.Backup.Set("showHotRcmd",true);ShowFeed();Check("source-hot-three-entrances",VideoGrid.Header is Microsoft.UI.Xaml.Controls.Grid{Children.Count:3});
            _weeklyNumber=0;await NavigateAsync("每周必看");Check("source-weekly-native-page",HorizontalFeed&&_weeklyNumber>0&&_popularMediaId>0&&VideoGrid.Header is Microsoft.UI.Xaml.Controls.StackPanel);
            await ReturnToSourceRouteAsync();Check("source-weekly-back-keeps-hot",_section=="首页"&&_feed=="热门"&&_videos.Select(x=>x.Bvid).SequenceEqual(hotIds));
            await NavigateAsync("入站必刷");Check("source-precious-page",HorizontalFeed&&_popularMediaId>0&&_videos.Count>0);await ReturnToSourceRouteAsync();await SwitchHomeFeedAsync("推荐");
            await SwitchHomeFeedAsync("分区");Check("source-rank-complete-sidebar",PageContent.Content is DependencyObject rankingPage&&FindChild<Microsoft.UI.Xaml.Controls.ListView>(rankingPage)?.Items.Count==21);
            await WaitFor(()=>PageContent.Content is DependencyObject page&&FindChild<Microsoft.UI.Xaml.Controls.GridView>(page) is not null);
            Check("source-rank-horizontal-rows",PageContent.Content is DependencyObject rankingBody&&ReferenceEquals(FindChild<Microsoft.UI.Xaml.Controls.GridView>(rankingBody)?.ItemTemplate,Root.Resources["HorizontalVideoTemplate"]));await SwitchHomeFeedAsync("推荐");
            await SwitchHomeFeedAsync("番剧");await Task.Delay(200);var animeController=_activePgc;
            Check("source-anime-three-sections",animeController is {Recommendations.Count:>0,Timeline.Count:>0}&&PageContent.Content is Microsoft.UI.Xaml.Controls.RefreshContainer&&Header.Visibility==Visibility.Collapsed);
            Check("source-anime-native-portrait-covers",PageContent.Content is DependencyObject animePage&&ReferenceEquals(FindChild<Microsoft.UI.Xaml.Controls.GridView>(animePage)?.ItemTemplate,Root.Resources["PgcCardTemplate"]));
            await SwitchHomeFeedAsync("影视");Check("source-cinema-native-recommendations",_activePgc is {Recommendations.Count:>0}&&!ReferenceEquals(animeController,_activePgc));
            await SwitchHomeFeedAsync("番剧");Check("source-anime-restores-controller",ReferenceEquals(animeController,_activePgc));await ShowPgcIndexPageAsync(false);await Task.Delay(100);
            Check("source-pgc-index-native-filters",_section=="番剧索引"&&PageTitle.Text=="索引"&&PageContent.Content is DependencyObject pgcIndex&&FindChild<Microsoft.UI.Xaml.Controls.GridView>(pgcIndex) is {Items.Count:>0,Header:Microsoft.UI.Xaml.Controls.StackPanel});
            await ReturnToSourceRouteAsync();Check("source-pgc-index-return",_section=="首页"&&_feed=="番剧"&&ReferenceEquals(animeController,_activePgc));await SwitchHomeFeedAsync("推荐");
            var themeProbe=new Microsoft.UI.Xaml.Controls.TextBlock{Text="",IsHitTestVisible=false};ThemeBinding.Foreground(themeProbe,"PiliMutedBrush");Root.Children.Add(themeProbe);
            foreach(var theme in new[]{0,1})
            {
                _store.Backup.Set("themeMode",theme);
                foreach(var material in new[]{"Mica","MicaAlt","Acrylic"})
                {
                    _store.Preferences["material"]=material;ApplyAppearance();
                    await Task.Delay(350);
                    await WaitFor(()=>_backdrop?.Kind==material&&_backdrop.NativeProfileReady);
                    Check($"{material}-{(theme==0?"Light":"Dark")}",_backdrop?.Kind==material && _backdrop.NativeProfileReady);
                    Check($"theme-{theme}",Root.ActualTheme==(theme==0?ElementTheme.Light:ElementTheme.Dark));
                    var palette=(ResourceDictionary)Microsoft.UI.Xaml.Application.Current.Resources.ThemeDictionaries[theme==0?"Light":"Dark"];Check($"code-created-theme-brush-{theme}",themeProbe.Foreground is Microsoft.UI.Xaml.Media.SolidColorBrush actual&&palette["PiliMutedBrush"] is Microsoft.UI.Xaml.Media.SolidColorBrush expected&&actual.Color==expected.Color);
                }
            }
            Root.Children.Remove(themeProbe);
            if(_videos.FirstOrDefault() is {} card)
            {
                await OpenVideoAsync(card);
                Check("source-player-core-initializes-independently",_resolvedSource is not null&&_videoStage=="ready");
                results["relatedState"]=_relatedState;results["relatedCount"]=_relatedCount;results["relatedApiCode"]=_relatedApiCode;results["relatedErrorType"]=_relatedErrorType;
                Check("related-request-completes",_relatedState is "ready" or "empty");
                Check("source-player-default-tab",(_portraitPlayer?IntroScroll.Visibility==Visibility.Visible:RelatedList.Visibility==Visibility.Visible) && CommentsContainer.Visibility==Visibility.Collapsed);
                var timeout=DateTimeOffset.UtcNow.AddSeconds(30);
                while(_playback.Player.PlaybackSession.Position.TotalSeconds<1 && DateTimeOffset.UtcNow<timeout && !_playerPhase.StartsWith("Failed"))await Task.Delay(250);
                Check("nativePlaybackAdvances",_playback.Player.PlaybackSession.Position.TotalSeconds>=1);
                results["playbackPhase"]=_playerPhase;results["playbackState"]=_playback.Player.PlaybackSession.PlaybackState.ToString();
                Check("durationAvailable",_playback.Player.PlaybackSession.NaturalDuration.TotalSeconds>0);
                Check("playingTimerRunning",_playerTimer.IsRunning);
                Check("source-danmaku-segment-cache",_danmakuSegments.CachedSegments is >0 and <=3);
                _playback.Player.Pause();await Task.Delay(250);
                Check("pausedTimerStopped",!_playerTimer.IsRunning);
                await ShowDanmakuBlockAsync();Check("source-danmaku-block-native-page",PlayerSubPage.Visibility==Visibility.Visible&&PlayerPanel.Visibility==Visibility.Collapsed&&PlayerSubPage.Content is DependencyObject rulesPage&&FindChild<Microsoft.UI.Xaml.Controls.ListView>(rulesPage)?.ItemTemplate is not null);
                _closePlayerSubPage?.Invoke();Check("source-danmaku-block-back",PlayerSubPage.Visibility==Visibility.Collapsed&&PlayerPanel.Visibility==Visibility.Visible&&!_playerTimer.IsRunning);
                var position=Math.Min(20,_playback.Player.PlaybackSession.NaturalDuration.TotalSeconds/2);Seek(position);await Task.Delay(300);
                Check("seekUpdatesPosition",Math.Abs(_playback.Player.PlaybackSession.Position.TotalSeconds-position)<2);
                ClosePlayer();await Task.Delay(300);
                Check("closeReleasesMediaSource",_playback.Player.Source is null && !_playerTimer.IsRunning && PlayerCover.Source is null);
                Check("backPreservesFeed",_videos.Count>0 && Navigation.Visibility==Visibility.Visible);
                _store.Backup.Set("autoPlayEnable",false);_store.Backup.Set("preInitPlayer",false);
                await OpenContentLinkAsync("bilibili://video/"+card.Aid+"?t=5");await Task.Delay(200);
                Check("source-disabled-autoplay-skips-media-resources",_resolvedSource is not null&&_playerPhase=="Ready"&&_playback.Player.Source is null&&!_playerTimer.IsRunning);
                Check("source-video-link-lazy-seek",_details?.Card.Aid==card.Aid&&_linkPosition==5&&_playback.Player.Source is null);
                await StartResolvedPlaybackAsync(true,_playerLoad!.Token);
                timeout=DateTimeOffset.UtcNow.AddSeconds(30);while(_playback.Player.PlaybackSession.Position.TotalSeconds<1&&DateTimeOffset.UtcNow<timeout&&!_playerPhase.StartsWith("Failed"))await Task.Delay(250);
                Check("source-lazy-play-starts-native-media",_playback.Player.PlaybackSession.Position.TotalSeconds>=1);
                Check("source-video-link-seek-on-native-open",_playback.Player.PlaybackSession.Position.TotalSeconds>=5&&_linkPosition is null);
                ClosePlayer();_store.Backup.Set("autoPlayEnable",true);
            }
            var linkedHomeCards=_videos.Select(x=>x.Bvid).ToArray();var linkedHomeFeed=_feed;
            await OpenContentLinkAsync("bilibili://livearea");var linkedLiveCards=_videos.Select(x=>x.RoomId).ToArray();
            Check("source-link-live-standalone-scaffold",_section=="直播"&&linkedLiveCards.Any(x=>x>0)&&Rail.Visibility==Visibility.Collapsed&&Tabs.Visibility==Visibility.Collapsed);
            await OpenContentLinkAsync("bilibili://rank");Check("source-link-rank-standalone-scaffold",_section=="排行榜"&&PageContent.Content is DependencyObject linkedRank&&FindChild<Microsoft.UI.Xaml.Controls.ListView>(linkedRank) is not null);
            await ReturnToSourceRouteAsync();Check("source-link-live-back-retains-feed",_section=="直播"&&_videos.Select(x=>x.RoomId).SequenceEqual(linkedLiveCards));
            await ReturnToSourceRouteAsync();Check("source-link-root-back-retains-home",_section=="首页"&&_feed==linkedHomeFeed&&_videos.Select(x=>x.Bvid).SequenceEqual(linkedHomeCards));
            await NavigateAsync("收藏");Check("favoritesPage",PageContent.Content is not null && PageContent.Visibility==Visibility.Visible);
            _requestedFavoriteTab=1;await NavigateAsync("收藏");Check("source-favorites-anime-default-watching",_favoriteTab==1&&_activePgcFollow is {Type:1,Status:2,Loading:false});
            _requestedFavoriteTab=2;await NavigateAsync("收藏");Check("source-favorites-cinema-default-watching",_favoriteTab==2&&_activePgcFollow is {Type:2,Status:2,Loading:false});
            foreach(var favoriteTab in new[]{3,4,5,6}){_requestedFavoriteTab=favoriteTab;await NavigateAsync("收藏");Check("source-favorites-category-"+favoriteTab,_favoriteTab==favoriteTab&&_activeOtherFavorites is {Ready:true,Loading:false});}
            if(_otherFavoriteViews.GetValueOrDefault(OtherFavoriteKind.Article)?.Controller.Items.FirstOrDefault() is {} favoriteArticle)
            {
                await ShowArticleAsync(favoriteArticle.Id);await Task.Delay(150);var originalArticle=_activeArticle;
                Check("source-article-native-content",originalArticle?.Blocks is {Count:>0}&&PageContent.Content is DependencyObject articlePage&&FindChild<Controls.ArticleBlockView>(articlePage) is not null);
                if(PageContent.Content is DependencyObject articleBody&&FindChild<Microsoft.UI.Xaml.Controls.ListView>(articleBody) is {} articleList&&FindScroll(articleList) is {} articleScroll)
                {
                    articleScroll.ChangeView(null,Math.Min(180,articleScroll.ScrollableHeight),null,true);await Task.Delay(150);var savedOffset=originalArticle?.BodyOffset??0;
                    await ShowArticleAsync(favoriteArticle.Id);await ReturnToSourceRouteAsync();await Task.Delay(150);
                    Check("source-article-nested-return-keeps-model",ReferenceEquals(originalArticle,_activeArticle));
                    results["articleSavedOffset"]=savedOffset;results["articleRestoredOffset"]=PageContent.Content is DependencyObject articleOffsetPage&&FindChild<Microsoft.UI.Xaml.Controls.ListView>(articleOffsetPage) is {} articleOffsetList?FindScroll(articleOffsetList)?.VerticalOffset:null;
                    Check("source-article-return-keeps-scroll",PageContent.Content is DependencyObject restoredArticle&&FindChild<Microsoft.UI.Xaml.Controls.ListView>(restoredArticle) is {} restoredList&&Math.Abs((FindScroll(restoredList)?.VerticalOffset??0)-savedOffset)<2);
                }
                await ReturnToSourceRouteAsync();
            }
            if(_otherFavoriteViews.GetValueOrDefault(OtherFavoriteKind.Topic)?.Controller.Items.FirstOrDefault() is {} favoriteTopic)
            {
                await ShowTopicAsync(favoriteTopic.Id,favoriteTopic.Title);await Task.Delay(150);var originalTopic=_activeTopic;
                Check("source-topic-native-masonry",originalTopic is {Ready:true,Entries.Count:>0}&&PageContent.Content is DependencyObject topicPage&&FindChild<Controls.MasonryFeedView>(topicPage) is not null);
                if(_otherFavoriteViews.GetValueOrDefault(OtherFavoriteKind.Article)?.Controller.Items.FirstOrDefault() is {} nestedArticle){await ShowArticleAsync(nestedArticle.Id);await ReturnToSourceRouteAsync();Check("source-topic-nested-return-keeps-controller",ReferenceEquals(originalTopic,_activeTopic));}
                await ReturnToSourceRouteAsync();
            }
            BeginSourceRoute("布局验证");
            var syntheticCards=Enumerable.Range(0,2000).Select(i=>new DynamicEntry(i.ToString(),"fixture",string.Join(' ',Enumerable.Repeat("fixture",i%9+1)),"",null,"","fixture")).ToList();
            var masonry=new Controls.MasonryFeedView{ItemsSource=syntheticCards,ItemTemplate=(Microsoft.UI.Xaml.DataTemplate)Root.Resources["DynamicEntryTemplate"]};ShowPage(masonry);await Task.Delay(200);
            Check("native-masonry-initial-realization-bounded",masonry.Masonry.RealizedCount is >0 and <180);results["masonryInitialRealized"]=masonry.Masonry.RealizedCount;
            masonry.Scroll.ChangeView(null,masonry.Scroll.ScrollableHeight*.75,null,true);await Task.Delay(250);
            var realized=Enumerable.Range(0,syntheticCards.Count).Count(i=>masonry.Repeater.TryGetElement(i) is not null);Check("native-masonry-scroll-recycles",realized is >0 and <180);results["masonryScrolledRealized"]=realized;
            await ReturnToSourceRouteAsync();
            await NavigateAsync("收藏");
            await ShowFavoriteEditorAsync();Check("source-folder-create-route",_section=="创建"&&PageContent.Content is Microsoft.UI.Xaml.Controls.ScrollViewer&&HeaderActions.Children.OfType<Microsoft.UI.Xaml.Controls.Button>().Any(x=>x.Content?.ToString()=="完成"));
            await ReturnToSourceRouteAsync();Check("source-folder-editor-back",_section=="收藏"&&_activeLibraryController?.Query.Kind==LibraryKind.Folders);
            if(_activeLibraryController is {} foldersController&&!foldersController.HasMore&&foldersController.Entries.Count>0)
            {await ShowFavoriteSortAsync(foldersController);Check("source-folder-sort-route",_section=="收藏夹排序"&&PageContent.Content is DependencyObject sortPage&&FindChild<Microsoft.UI.Xaml.Controls.ListView>(sortPage)?.CanReorderItems==true);await ReturnToSourceRouteAsync();}
            if(_activeLibraryController?.Entries.FirstOrDefault() is {Folder:>0} favoriteFolder)
            {
                await StartLibraryQueueAsync(new(LibraryKind.Favorite,favoriteFolder.Folder));
                Check("source-play-all-source-queue",_queue.Source is {Kind:LibraryKind.Favorite}&&_queue.Items.Count>0&&QueueButton.Visibility==Visibility.Visible);
                var currentAid=_details?.Card.Aid;var currentCid=_cid;
                var advanced=await AdvancePlaybackAsync(false);
                Check("source-queue-next-part-or-video",!advanced||_details?.Card.Aid!=currentAid||_cid!=currentCid);
                ClosePlayer();Check("source-close-clears-queue",_queue.Source is null&&_queue.Items.Count==0);
            }
            await NavigateAsync("历史记录");
            Check("source-history-native-virtualized-grid",PageContent.Content is Microsoft.UI.Xaml.Controls.Grid historyPage && FindChild<Microsoft.UI.Xaml.Controls.GridView>(historyPage)?.ItemsPanelRoot is Microsoft.UI.Xaml.Controls.ItemsWrapGrid);
            Check("source-history-role-controller",_activeLibraryController?.Query.Kind==LibraryKind.History && _activeLibraryController.Loading==false);
            _setLibrarySelection?.Invoke(true);Check("source-history-enter-selection",_exitLibrarySelection is not null);
            Back_Click(BackButton,new());await Task.Delay(100);
            Check("source-history-back-exits-selection",_exitLibrarySelection is null&&_section=="历史记录"&&App.UiUnhandledCount==unhandledAtStart);
            if(_activeLibraryController?.Categories.FirstOrDefault() is {} category)
            {
                await ShowLibraryAsync(new(LibraryKind.History,HistoryType:category.Type));
                Check("source-history-category-query",_activeLibraryController?.Query.HistoryType==category.Type);
            }
            await NavigateAsync("稍后再看");
            Check("source-later-controller",_activeLibraryController?.Query.Kind==LibraryKind.Later);
            await ShowLibraryAsync(new(LibraryKind.Later,Viewed:2,Ascending:true));
            Check("source-later-filter-sort",_activeLibraryController?.Query is {Viewed:2,Ascending:true});
            _librarySearchBase=new(LibraryKind.Later);BeginSourceRoute("稍后搜索");_keyword="source-port-check";SearchBox.Text=_keyword;
            await ShowLibraryAsync(_librarySearchBase with{Keyword=_keyword},true);
            Check("source-library-search-route",IsLibrarySearch&&SearchBox.Visibility==Visibility.Visible&&_activeLibraryController?.Query.Keyword==_keyword);
            await NavigateAsync("稍后再看");
            Check("source-library-search-preserves-base-filter",_activeLibraryController?.Query is {Viewed:2,Ascending:true,Keyword:""});
            await NavigateAsync("动态");Check("dynamicsPage",PageContent.Content is not null && PageContent.Visibility==Visibility.Visible);
            var dynamicDeadline=DateTimeOffset.UtcNow.AddSeconds(25);while((_activeDynamicFeed?.Ready!=true||!_dynamicPortalReady)&&DateTimeOffset.UtcNow<dynamicDeadline)await Task.Delay(100);
            while(PageContent.Content is DependencyObject loadingDynamic&&FindChild<Controls.DynamicPanelView>(loadingDynamic) is null&&DateTimeOffset.UtcNow<dynamicDeadline)await Task.Delay(100);
            Check("source-dynamic-native-card-tree",_activeDynamicFeed is {Ready:true,Items.Count:>0}&&PageContent.Content is DependencyObject dynamicBody&&FindChild<Controls.DynamicPanelView>(dynamicBody) is not null&&FindChild<Controls.MasonryFeedView>(dynamicBody) is not null);
            Check("source-dynamic-up-portal",_dynamicPortalReady&&_dynamicUps.Count>0&&PageContent.Content is DependencyObject dynamicUpBody&&FindChild<Microsoft.UI.Xaml.Controls.ListView>(dynamicUpBody)?.ActualWidth==64);
            var allDynamic=_activeDynamicFeed;_dynamicTab=1;BeginPage();await ShowOriginalDynamicsAsync();dynamicDeadline=DateTimeOffset.UtcNow.AddSeconds(25);while(_activeDynamicFeed?.Ready!=true&&DateTimeOffset.UtcNow<dynamicDeadline)await Task.Delay(100);Check("source-dynamic-video-tab",_activeDynamicFeed is {Type:"video",Ready:true});_dynamicTab=0;BeginPage();await ShowOriginalDynamicsAsync();Check("source-dynamic-tab-keeps-controller",ReferenceEquals(allDynamic,_activeDynamicFeed));
            if(_activeDynamicFeed?.Items.FirstOrDefault(x=>x.CommentId>0&&x.Modules?["module_stat"]?["like"].Long("count")>0&&x.Modules?["module_stat"]?["like"].Bool("forbidden")!=true) is {} dynamicItem)await VerifyDynamicDetailAsync(dynamicItem,results);
            await NavigateAsync("我的");Check("source-mine-full-width",Header.Visibility==Visibility.Collapsed && PageContent.Content is Microsoft.UI.Xaml.Controls.ScrollViewer);
            await NavigateAsync("设置");Check("source-settings-split",PageContent.Content is Microsoft.UI.Xaml.Controls.Grid {ColumnDefinitions.Count:3});
            await NavigateAsync("首页");Check("feedReturns",_videos.Count>0);
            await Task.Delay(150);Check("no-unhandled-xaml-errors",App.UiUnhandledCount==unhandledAtStart);
            var process=System.Diagnostics.Process.GetCurrentProcess();var cpu=process.TotalProcessorTime;await Task.Delay(2000);process.Refresh();results["postNavigationCpuMillisecondsOver2Seconds"]=(process.TotalProcessorTime-cpu).TotalMilliseconds;
            await Task.Delay(3000);cpu=process.TotalProcessorTime;await Task.Delay(2000);process.Refresh();results["settledIdleCpuMillisecondsOver2Seconds"]=(process.TotalProcessorTime-cpu).TotalMilliseconds;results["workingSetMegabytes"]=Math.Round(process.WorkingSet64/1024d/1024,1);Check("idle-native-media-released",_playback.Player.Source is null&&!_playerTimer.IsRunning);
            var animated=ContentDescendants<Microsoft.UI.Xaml.Controls.Image>(Root).Select(x=>x.Source).OfType<Microsoft.UI.Xaml.Media.Imaging.BitmapImage>().Where(x=>x.IsAnimatedBitmap).Distinct().ToList();results["nativeAnimatedBitmapCount"]=animated.Count;
            if(animated.Count>0){foreach(var bitmap in animated)bitmap.Stop();cpu=process.TotalProcessorTime;await Task.Delay(2000);process.Refresh();results["animationsStoppedCpuMillisecondsOver2Seconds"]=(process.TotalProcessorTime-cpu).TotalMilliseconds;}
        }
        catch(Exception ex){results["errorType"]=ex.GetType().Name;}
        finally
        {
            _store.RestoreVerification();ApplyAppearance();
            var args=Environment.GetCommandLineArgs();var index=Array.IndexOf(args,"--verify-ui");
            var path=index>=0 && index+1<args.Length?args[index+1]:Path.Combine(AppStore.Root,"ui-check.json");
            Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path))!);
            File.WriteAllText(path,results.ToJsonString(BackupDocument.JsonOptions));
            if(args.Contains("--verify-exit"))await RequestShutdownAsync();
        }
    }
}
