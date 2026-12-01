using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Media.Imaging;
using PiliPiliNEXT.Core;
using PiliPiliNEXT.Services;

namespace PiliPiliNEXT;

public sealed partial class MainWindow
{
    private bool HorizontalFeed=>_section is "每周必看" or "入站必刷" or "搜索" or "用户投稿"||_section=="首页"&&_feed=="热门";
    private string FeedCacheKey=>_section=="首页"?"首页:"+_feed:_section=="用户投稿"?"用户投稿:"+_memberMid:_section+":"+_feed+":"+_keyword+":"+_folder;
    private List<PopularIssue> _popularIssues=[];
    private int _weeklyNumber;
    private long _popularMediaId;
    private string _popularLabel="",_popularReminder="";
    private double? _restoreFeedOffset;
    private async Task SwitchHomeFeedAsync(string feed)
    {SaveFeedState();_feed=feed;await NavigateAsync("首页",false,false);}
    private void ConfigureSourceFeed()
    {
        foreach(var tab in Tabs.Children.OfType<Microsoft.UI.Xaml.Controls.Primitives.ToggleButton>())tab.IsChecked=tab.Tag?.ToString()==_feed;
        VideoGrid.ItemTemplate=(DataTemplate)Root.Resources[HorizontalFeed?"HorizontalVideoTemplate":"VideoTemplate"];VideoGrid.ItemContainerStyle=(Style)Root.Resources[HorizontalFeed?"HorizontalFeedItem":"VerticalFeedItem"];
        VideoGrid.Header=_section=="首页"&&_feed=="热门"&&_store.Backup.Bool("showHotRcmd")?BuildHotEntrance():null;
        if(_section=="每周必看")UpdatePopularHeader();
        UpdateVideoGridLayout(VideoGrid.ActualWidth);
        VideoGrid.LayoutUpdated-=ReflowSourceFeed;VideoGrid.LayoutUpdated+=ReflowSourceFeed;
    }
    private void ReflowSourceFeed(object? sender,object args)
    {if(VideoGrid.ItemsPanelRoot is not ItemsWrapGrid||VideoGrid.ActualWidth<=0)return;UpdateVideoGridLayout(VideoGrid.ActualWidth);if(_restoreFeedOffset is double offset){_restoreFeedOffset=null;FindScroll(VideoGrid)?.ChangeView(null,offset,null,true);}VideoGrid.LayoutUpdated-=ReflowSourceFeed;}
    // pages/hot/view.dart::_buildEntranceItem and showHotRcmd SliverToBoxAdapter.
    private Grid BuildHotEntrance()
    {
        var grid=new Grid{Margin=new(12,12,12,7),HorizontalAlignment=HorizontalAlignment.Stretch,Width=Math.Max(1,VideoGrid.ActualWidth-24)};
        var urls=new[]{"a3f11218aaf4521b4967db2ae164ecd3052586b9","552ebe8c4794aeef30ebd1568b59ad35f15e21ad","3693ec9335b78ca57353ac0734f36a46f3d179a9"};var names=new[]{"排行榜","每周必看","入站必刷"};
        for(var i=0;i<3;i++){grid.ColumnDefinitions.Add(new(){Width=new(1,GridUnitType.Star)});var index=i;var content=new StackPanel{Spacing=4};content.Children.Add(new Image{Width=35,Height=35,Source=new BitmapImage(new Uri("https://i0.hdslb.com/bfs/archive/"+urls[i]+".png")){DecodePixelWidth=70}});content.Children.Add(new TextBlock{Text=names[i],FontSize=12,HorizontalAlignment=HorizontalAlignment.Center});var button=new Button{Content=content,HorizontalAlignment=HorizontalAlignment.Stretch,Background=null,BorderThickness=new(0)};Grid.SetColumn(button,i);button.Click+=async(_,_)=>{if(index==0)await SwitchHomeFeedAsync("分区");else{_weeklyNumber=0;await NavigateAsync(index==1?"每周必看":"入站必刷");}};grid.Children.Add(button);}return grid;
    }
    // popular_series/controller.dart::_getSeriesList: first issue is initially selected.
    private async Task ShowPopularAsync(bool precious)
    {
        var ct=_pageLoad.Token;
        try
        {
            if(!precious&&_weeklyNumber==0){_popularLabel="";_popularReminder="";}
            if(!precious&&(_weeklyNumber==0||_popularIssues.Count==0)){Busy.IsActive=true;_popularIssues=await _api.PopularIssuesAsync(ct);ct.ThrowIfCancellationRequested();_weeklyNumber=_popularIssues.FirstOrDefault()?.Number??0;}
            if(!precious&&_weeklyNumber==0){ShowPage(new TextBlock{Text="暂无内容"});return;}
            ShowFeed();await LoadFeedAsync(true);
        }
        catch(OperationCanceledException){}catch(Exception ex){Report(ex);}finally{if(!ct.IsCancellationRequested)Busy.IsActive=false;}
    }
    // popular_series/view.dart::_buildSeriesList: label/reminder row and current-issue picker.
    private void UpdatePopularHeader()
    {
        if(_section!="每周必看")return;
        if(_popularLabel.Length==0){VideoGrid.Header=null;return;}
        var row=new StackPanel{Orientation=Orientation.Horizontal,Spacing=16,Margin=new(14,0,0,7)};var pick=new Button{Content=_popularLabel+" ▾",Background=null,BorderThickness=new(0),Padding=new(0,4,0,4)};row.Children.Add(pick);var reminder=new TextBlock{Text=_popularReminder,FontSize=14,VerticalAlignment=VerticalAlignment.Center};ThemeBinding.Foreground(reminder,"PiliMutedBrush");row.Children.Add(reminder);
        pick.Click+=async(_,_)=>
        {
            var list=new ListView{ItemsSource=_popularIssues,DisplayMemberPath="Name",SelectionMode=ListViewSelectionMode.Single,SelectedItem=_popularIssues.FirstOrDefault(x=>x.Number==_weeklyNumber),IsItemClickEnabled=true,MaxHeight=440};var dialog=new ContentDialog{XamlRoot=Root.XamlRoot,Content=list,CloseButtonText="关闭"};PopularIssue? selected=null;list.ItemClick+=(_,e)=>{if(e.ClickedItem is PopularIssue item&&item.Number!=_weeklyNumber){selected=item;dialog.Hide();}};
            await dialog.ShowAsync();if(selected is not null){_weeklyNumber=selected.Number;BeginPage();ShowFeed();await LoadFeedAsync(true);}
        };VideoGrid.Header=row;
    }
    private async Task StartPopularQueueAsync(VideoCard card)
    {
        if(_popularMediaId<=0){await OpenVideoAsync(card);return;}
        try{await _queue.StartAsync(new(LibraryKind.Playlist,_popularMediaId,_section=="每周必看"?"每周必看 "+_popularLabel:"入站必刷",true),new(card,2),_pageLoad.Token);await OpenVideoAsync(_queue.Current?.Video??card,true);}catch(OperationCanceledException){}catch(Exception ex){Report(ex);}
    }
}
