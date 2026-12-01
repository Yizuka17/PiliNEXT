using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using PiliPiliNEXT.Core;

namespace PiliPiliNEXT;

public sealed partial class MainWindow
{
    private sealed class RankViewState(List<VideoCard> videos){internal List<VideoCard> Videos=videos;internal double Offset;}
    private readonly Dictionary<int,RankViewState> _rankViews=[];
    private int _rankIndex;
    private CancellationTokenSource? _rankLoad;
    // pages/rank/view.dart::build,_buildTab; pages/rank/zone/view.dart::_buildBody.
    private async Task ShowOriginalRankAsync()
    {
        var ct=_pageLoad.Token;var page=new Grid();page.ColumnDefinitions.Add(new(){Width=new(51)});page.ColumnDefinitions.Add(new(){Width=new(1,GridUnitType.Star)});
        var zones=new ListView{ItemsSource=RankCategory.All,DisplayMemberPath="Name",SelectionMode=ListViewSelectionMode.Single,IsItemClickEnabled=true,FontSize=14,Padding=new(0,0,0,105)};
        var itemStyle=new Style(typeof(ListViewItem));itemStyle.Setters.Add(new Setter(Control.HorizontalContentAlignmentProperty,HorizontalAlignment.Center));itemStyle.Setters.Add(new Setter(FrameworkElement.HeightProperty,46d));itemStyle.Setters.Add(new Setter(Control.PaddingProperty,new Thickness(0)));zones.ItemContainerStyle=itemStyle;
        var grid=new GridView{IsItemClickEnabled=true,SelectionMode=ListViewSelectionMode.None,ItemContainerStyle=(Style)Root.Resources["HorizontalFeedItem"],HorizontalContentAlignment=HorizontalAlignment.Stretch,Padding=new(0,7,0,100)};
        var body=new Grid();var refresh=new RefreshContainer{Content=grid};body.Children.Add(refresh);var empty=new StackPanel{Visibility=Visibility.Collapsed,HorizontalAlignment=HorizontalAlignment.Center,VerticalAlignment=VerticalAlignment.Center,Spacing=12};var errorText=new TextBlock{Text="暂无内容",TextWrapping=TextWrapping.Wrap};empty.Children.Add(errorText);var retry=new Button{Content="重试",HorizontalAlignment=HorizontalAlignment.Center};empty.Children.Add(retry);body.Children.Add(empty);
        grid.ItemsPanel=(ItemsPanelTemplate)Microsoft.UI.Xaml.Markup.XamlReader.Load("<ItemsPanelTemplate xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation'><ItemsWrapGrid Orientation='Horizontal' ItemWidth='480' ItemHeight='112'/></ItemsPanelTemplate>");
        void Reflow(){if(grid.ItemsPanelRoot is ItemsWrapGrid panel)panel.ItemWidth=Math.Max(1,grid.ActualWidth/Math.Max(1,Math.Ceiling(grid.ActualWidth/(_store.Backup.Number("smallCardWidth",240)*2))));}grid.SizeChanged+=(_,_)=>Reflow();
        RankViewState? active=null;ScrollViewer? scroll=null;grid.Loaded+=(_,_)=>{Reflow();scroll=FindScroll(grid);if(scroll is not null){scroll.ViewChanged+=(_,_)=>{if(active is not null)active.Offset=scroll.VerticalOffset;};if(active is not null)scroll.ChangeView(null,active.Offset,null,true);}};
        async Task Load(int index,bool refresh=false)
        {
            if(index<0||index>=RankCategory.All.Count)return;
            _rankLoad?.Cancel();_rankLoad?.Dispose();_rankLoad=CancellationTokenSource.CreateLinkedTokenSource(ct);var token=_rankLoad.Token;_rankIndex=index;active=null;Busy.IsActive=true;grid.ItemsSource=null;empty.Visibility=Visibility.Collapsed;
            try
            {
                if(refresh||!_rankViews.TryGetValue(index,out var state)){state=new(await _api.RankingAsync(RankCategory.All[index],token));token.ThrowIfCancellationRequested();_rankViews[index]=state;if(_rankViews.Count>6)_rankViews.Remove(_rankViews.Keys.First());}
                token.ThrowIfCancellationRequested();active=state;grid.ItemTemplate=(DataTemplate)Root.Resources[RankCategory.All[index].Rid is null?"PgcRankTemplate":"HorizontalVideoTemplate"];grid.ItemsSource=state.Videos;
                if(state.Videos.Count==0){errorText.Text="暂无内容";empty.Visibility=Visibility.Visible;}
                DispatcherQueue.TryEnqueue(()=>{if(!token.IsCancellationRequested)scroll?.ChangeView(null,state.Offset,null,true);});
            }
            catch(OperationCanceledException){}catch(Exception ex){if(!token.IsCancellationRequested){errorText.Text=Friendly(ex);empty.Visibility=Visibility.Visible;}}finally{if(!token.IsCancellationRequested)Busy.IsActive=false;}
        }
        retry.Click+=async(_,_)=>await Load(_rankIndex,true);
        refresh.RefreshRequested+=async(_,args)=>{var deferral=args.GetDeferral();try{await Load(_rankIndex,true);}finally{deferral.Complete();}};
        zones.SelectedIndex=_rankIndex;zones.SelectionChanged+=async(_,_)=>{if(zones.SelectedIndex>=0)await Load(zones.SelectedIndex);};object? lastClicked=RankCategory.All[_rankIndex];zones.ItemClick+=(_,e)=>{if(ReferenceEquals(lastClicked,e.ClickedItem))scroll?.ChangeView(null,0,null);lastClicked=e.ClickedItem;};
        grid.ItemClick+=async(_,e)=>{if(e.ClickedItem is VideoCard card&&(card.Bvid.Length>0||card.Aid>0||card.SeasonId>0||card.EpisodeId>0))await OpenVideoAsync(card);};Grid.SetColumn(body,1);page.Children.Add(zones);page.Children.Add(body);ShowPage(page);
        await Load(_rankIndex);
    }
}
