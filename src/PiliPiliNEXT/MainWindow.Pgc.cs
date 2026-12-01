using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using PiliPiliNEXT.Core;

namespace PiliPiliNEXT;

public sealed partial class MainWindow
{
    private sealed class PgcViewState(PgcHomeController controller){internal PgcHomeController Controller=controller;internal double Offset,FollowOffset;}
    private readonly Dictionary<bool,PgcViewState> _pgcViews=[];
    private PgcHomeController? _activePgc;
    private int _requestedFavoriteTab=-1;
    // pages/pgc/widgets/pgc_card_v*.dart: 3:4 cover above the source metadata area.
    private void PgcCard_SizeChanged(object sender,SizeChangedEventArgs e)
    {if(sender is Border{Child:Grid layout}&&layout.Children[0] is Border cover)cover.Height=e.NewSize.Width/.75;}
    private ListView PgcHorizontalList(double width)
    {
        var list=new ListView{Height=width/.75+50,ItemTemplate=(DataTemplate)Root.Resources["PgcCardTemplate"],SelectionMode=ListViewSelectionMode.None,IsItemClickEnabled=true,HorizontalContentAlignment=HorizontalAlignment.Stretch,Padding=new(0)};
        list.ItemsPanel=(ItemsPanelTemplate)Microsoft.UI.Xaml.Markup.XamlReader.Load("<ItemsPanelTemplate xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation'><ItemsStackPanel Orientation='Horizontal'/></ItemsPanelTemplate>");
        var style=new Style(typeof(ListViewItem));style.Setters.Add(new Setter(FrameworkElement.WidthProperty,width));style.Setters.Add(new Setter(FrameworkElement.MarginProperty,new Thickness(12,0,0,0)));style.Setters.Add(new Setter(Control.PaddingProperty,new Thickness(0)));style.Setters.Add(new Setter(Control.HorizontalContentAlignmentProperty,HorizontalAlignment.Stretch));list.ItemContainerStyle=style;
        ScrollViewer.SetHorizontalScrollMode(list,ScrollMode.Enabled);ScrollViewer.SetVerticalScrollMode(list,ScrollMode.Disabled);ScrollViewer.SetHorizontalScrollBarVisibility(list,ScrollBarVisibility.Hidden);ScrollViewer.SetVerticalScrollBarVisibility(list,ScrollBarVisibility.Disabled);
        list.ItemClick+=async(_,args)=>{if(args.ClickedItem is PgcCard card)await OpenVideoAsync(card.ToVideo());};return list;
    }
    private GridView PgcGrid()
    {
        var grid=new GridView{ItemTemplate=(DataTemplate)Root.Resources["PgcCardTemplate"],ItemContainerStyle=(Style)Root.Resources["PgcGridItem"],SelectionMode=ListViewSelectionMode.None,IsItemClickEnabled=true,HorizontalContentAlignment=HorizontalAlignment.Stretch,Padding=new(12,0,4,100)};
        grid.ItemsPanel=(ItemsPanelTemplate)Microsoft.UI.Xaml.Markup.XamlReader.Load("<ItemsPanelTemplate xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation'><ItemsWrapGrid Orientation='Horizontal' ItemWidth='144' ItemHeight='250'/></ItemsPanelTemplate>");
        void Reflow(){if(grid.ItemsPanelRoot is ItemsWrapGrid panel){var columns=Math.Max(1,Math.Ceiling(Math.Max(1,grid.ActualWidth-24)/(_store.Backup.Number("smallCardWidth",240)*.6+8)));panel.ItemWidth=Math.Max(1,(grid.ActualWidth-16)/columns);panel.ItemHeight=(panel.ItemWidth-8)/.75+58;}if(grid.Header is FrameworkElement header)header.Width=Math.Max(1,grid.ActualWidth-16);}
        grid.SizeChanged+=(_,_)=>Reflow();grid.Loaded+=(_,_)=>Reflow();grid.ItemClick+=async(_,args)=>{if(args.ClickedItem is PgcCard card)await OpenVideoAsync(card.ToVideo());};return grid;
    }
    // pages/pgc/view.dart::_buildFollow,_buildTimeline,_buildRcmd, in source order.
    private async Task ShowOriginalPgcAsync(bool cinema)
    {
        var ct=_pageLoad.Token;if(!_pgcViews.TryGetValue(cinema,out var state)){state=new(new(_api,cinema));_pgcViews[cinema]=state;}
        var controller=state.Controller;controller.Attach(ct);_activePgc=controller;var width=_store.Backup.Number("smallCardWidth",240)/2;
        var grid=PgcGrid();grid.ItemsSource=controller.Recommendations;var header=new StackPanel{Width=Math.Max(1,PageContent.ActualWidth-16)};grid.Header=header;var refresh=new RefreshContainer{Content=grid};
        var followSection=new StackPanel{Visibility=_api.HasMainAccount?Visibility.Visible:Visibility.Collapsed};header.Children.Add(followSection);
        var followHeader=new Grid{Margin=new(4,0,0,0)};followHeader.ColumnDefinitions.Add(new(){Width=new(1,GridUnitType.Star)});followHeader.ColumnDefinitions.Add(new(){Width=GridLength.Auto});followHeader.ColumnDefinitions.Add(new(){Width=GridLength.Auto});var followTitle=Text(cinema?"最近追剧":"最近追番",16);followTitle.VerticalAlignment=VerticalAlignment.Center;followHeader.Children.Add(followTitle);
        var refreshFollow=IconAction("\uE72C","刷新",async()=>await controller.LoadFollowsAsync(true));Grid.SetColumn(refreshFollow,1);followHeader.Children.Add(refreshFollow);var all=new Button{Content="查看全部",Margin=new(0,0,10,0),Background=null,BorderThickness=new(0)};Grid.SetColumn(all,2);followHeader.Children.Add(all);all.Click+=async(_,_)=>{_requestedFavoriteTab=cinema?2:1;await NavigateAsync("收藏");};followSection.Children.Add(followHeader);
        var followBody=new Grid{Height=width/.75+50};var follows=PgcHorizontalList(width);follows.ItemsSource=controller.Follows;followBody.Children.Add(follows);var followEmpty=new TextBlock{HorizontalAlignment=HorizontalAlignment.Center,VerticalAlignment=VerticalAlignment.Center};followBody.Children.Add(followEmpty);var followBusy=new ProgressRing{Width=32,Height=32};followBody.Children.Add(followBusy);followSection.Children.Add(followBody);
        follows.ContainerContentChanging+=(sender,args)=>{if(!args.InRecycleQueue&&args.ItemIndex==controller.Follows.Count-1&&controller.HasMoreFollows&&!controller.FollowLoading)_=controller.LoadFollowsAsync();};
        follows.Loaded+=(_,_)=>{if(FindScroll(follows) is {} scroll){scroll.ChangeView(state.FollowOffset,null,null,true);scroll.ViewChanged+=(_,_)=>state.FollowOffset=scroll.HorizontalOffset;}};
        var timelineSection=new StackPanel{Visibility=!cinema&&_store.Backup.Bool("showPgcTimeline",true)?Visibility.Visible:Visibility.Collapsed};header.Children.Add(timelineSection);var calendar=new Grid{Height=46,Margin=new(4,0,0,0),ColumnSpacing=16};calendar.ColumnDefinitions.Add(new(){Width=GridLength.Auto});calendar.ColumnDefinitions.Add(new(){Width=new(1,GridUnitType.Star)});var calendarTitle=Text("追番时间表",16);calendarTitle.VerticalAlignment=VerticalAlignment.Center;calendar.Children.Add(calendarTitle);var days=new StackPanel{Orientation=Orientation.Horizontal,Spacing=4};var dayScroll=new ScrollViewer{Content=days,HorizontalScrollMode=ScrollMode.Enabled,VerticalScrollMode=ScrollMode.Disabled,HorizontalScrollBarVisibility=ScrollBarVisibility.Hidden};Grid.SetColumn(dayScroll,1);calendar.Children.Add(dayScroll);timelineSection.Children.Add(calendar);
        var episodes=PgcHorizontalList(width);timelineSection.Children.Add(episodes);var timelineStatus=new Button{Background=null,BorderThickness=new(0),HorizontalAlignment=HorizontalAlignment.Stretch,Visibility=Visibility.Collapsed};timelineStatus.Click+=async(_,_)=>await controller.LoadTimelineAsync();timelineSection.Children.Add(timelineStatus);
        var recommendationHeader=new Grid{Margin=new(4,10,0,10)};recommendationHeader.ColumnDefinitions.Add(new(){Width=new(1,GridUnitType.Star)});recommendationHeader.ColumnDefinitions.Add(new(){Width=GridLength.Auto});var recommendationTitle=Text("推荐",16);recommendationTitle.VerticalAlignment=VerticalAlignment.Center;recommendationHeader.Children.Add(recommendationTitle);var index=new Button{Content="更多 ❯",Background=null,BorderThickness=new(0),Margin=new(0,0,10,0)};index.Click+=async(_,_)=>await ShowPgcIndexPageAsync(cinema);Grid.SetColumn(index,1);recommendationHeader.Children.Add(index);header.Children.Add(recommendationHeader);
        var error=new StackPanel{Spacing=8,HorizontalAlignment=HorizontalAlignment.Center};var errorText=new TextBlock{TextWrapping=TextWrapping.Wrap};error.Children.Add(errorText);var retry=new Button{Content="重试",HorizontalAlignment=HorizontalAlignment.Center};retry.Click+=async(_,_)=>await controller.LoadRecommendationsAsync();error.Children.Add(retry);header.Children.Add(error);
        List<PgcDay>? renderedDays=null;
        void Update()
        {
            if(ct.IsCancellationRequested)return;
            followTitle.Text=(cinema?"最近追剧":"最近追番")+(controller.FollowCount>=0?" "+controller.FollowCount:"");followBusy.IsActive=controller.FollowLoading&&controller.Follows.Count==0;
            followEmpty.Text=controller.FollowError is {} ex?Friendly(ex):controller.FollowLoading?"":cinema?"还没有追剧":"还没有追番";followEmpty.Visibility=controller.Follows.Count==0?Visibility.Visible:Visibility.Collapsed;
            if(!ReferenceEquals(renderedDays,controller.Timeline))
            {
                renderedDays=controller.Timeline;days.Children.Clear();for(var i=0;i<renderedDays.Count;i++){var selected=i;var button=new ToggleButton{Content=renderedDays[i].Label,IsChecked=i==controller.TimelineIndex,Style=(Style)Application.Current.Resources["PiliPillTab"]};button.Click+=(_,_)=>{controller.TimelineIndex=selected;foreach(var (child,position) in days.Children.Select((x,n)=>(x,n)))if(child is ToggleButton tab)tab.IsChecked=position==selected;episodes.ItemsSource=controller.Timeline[selected].Episodes;};days.Children.Add(button);}episodes.ItemsSource=controller.Timeline.ElementAtOrDefault(controller.TimelineIndex)?.Episodes;
            }
            timelineStatus.Content=controller.TimelineError is {} timelineError?Friendly(timelineError):controller.TimelineLoading?"加载中…":"";timelineStatus.Visibility=controller.Timeline.Count==0&&timelineStatus.Content?.ToString()?.Length>0?Visibility.Visible:Visibility.Collapsed;
            calendar.Visibility=controller.Timeline.Count>0?Visibility.Visible:Visibility.Collapsed;episodes.Visibility=controller.Timeline.Count>0?Visibility.Visible:Visibility.Collapsed;
            errorText.Text=controller.RecommendationError is {} recommendationError?Friendly(recommendationError):"暂无内容";error.Visibility=controller.Recommendations.Count==0&&!controller.RecommendationLoading?Visibility.Visible:Visibility.Collapsed;
        }
        controller.Updated=Update;refresh.RefreshRequested+=async(_,args)=>{var deferral=args.GetDeferral();try{state.Offset=0;await controller.EnsureAsync(!cinema&&_store.Backup.Bool("showPgcTimeline",true),true);}finally{deferral.Complete();}};
        grid.ContainerContentChanging+=(sender,args)=>{if(!args.InRecycleQueue&&args.ItemIndex==controller.Recommendations.Count-1&&controller.HasMoreRecommendations&&!controller.RecommendationLoading)_=controller.LoadRecommendationsAsync();};
        grid.Loaded+=(_,_)=>{if(FindScroll(grid) is {} scroll){scroll.ChangeView(null,state.Offset,null,true);scroll.ViewChanged+=(_,_)=>state.Offset=scroll.VerticalOffset;}};
        ShowPage(refresh);Tabs.Visibility=Visibility.Visible;Header.Visibility=Visibility.Collapsed;Update();await controller.EnsureAsync(!cinema&&_store.Backup.Bool("showPgcTimeline",true));
    }
}
