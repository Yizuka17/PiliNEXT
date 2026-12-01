namespace PiliPiliNEXT;

public sealed partial class MainWindow
{
    private string _accountIdentity="";
    // A role change invalidates controller state as well as HTTP credentials.
    private void RefreshAccountSession()
    {
        var identity=string.Join(':',Enumerable.Range(0,4).Select(_store.Backup.Mid));
        if(_accountIdentity==identity)return;
        var initial=_accountIdentity.Length==0;_accountIdentity=identity;if(initial)return;
        BeginPage();_rankLoad?.Cancel();_loading=false;
        foreach(var view in _pgcViews.Values)view.Controller.Dispose();_pgcViews.Clear();_activePgc=null;
        foreach(var view in _pgcFollowViews.Values)view.Controller.Dispose();_pgcFollowViews.Clear();_activePgcFollow=null;
        foreach(var view in _otherFavoriteViews.Values)view.Controller.Dispose();_otherFavoriteViews.Clear();
        foreach(var view in _dynamicViews.Values)view.Controller.Dispose();_dynamicViews.Clear();_dynamicUps.Clear();_dynamicLiveUps.Clear();_dynamicBlocked.Clear();_dynamicPortalReady=false;_dynamicUpHasMore=true;_dynamicUpFailed=false;_dynamicUpOffset=null;_dynamicUpPage=1;_dynamicHost=_dynamicCurrent=-1;
        foreach(var view in _libraryViews.Values)view.Controller.Dispose();_libraryViews.Clear();_lastLibraryQueries.Clear();_activeLibraryController=null;_librarySearchBase=null;
        _feedCache.Clear();_videos.Clear();_rankViews.Clear();_popularIssues.Clear();_routes.Clear();_folder=0;
        if(_initialized&&PlayerPanel.Visibility==Microsoft.UI.Xaml.Visibility.Visible)ClosePlayer();
    }
}
