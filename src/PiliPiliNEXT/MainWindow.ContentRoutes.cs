namespace PiliPiliNEXT;

public sealed partial class MainWindow
{
    // app_scheme.dart::routePush livearea/rank creates a separate SimpleScaffold;
    // it does not switch the home tab or replace the user's home controller.
    private async Task ShowLinkedRankAsync(bool remember=true)
    {BeginSourceRoute("排行榜",remember);_restoreSourcePage=()=>ShowLinkedRankAsync(false);await ShowRankAsync();}
    private async Task ShowLinkedLiveAreaAsync(bool remember=true)
    {
        BeginSourceRoute("直播",remember);_restoreSourcePage=()=>ShowLinkedLiveAreaAsync(false);ShowFeed();
        if(!remember&&_feedCache.TryGetValue(FeedCacheKey,out var cached)){_videos.Clear();foreach(var card in cached.Cards)_videos.Add(card);_page=cached.Page;_hasMore=cached.HasMore;_restoreFeedOffset=cached.Offset;}
        else await LoadFeedAsync(true);
    }
}
