using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using Microsoft.UI.Xaml.Media;
using PiliPiliNEXT.Core;

namespace PiliPiliNEXT;

public sealed partial class MainWindow
{
    private sealed class PgcFollowView(PgcFollowController controller){internal PgcFollowController Controller=controller;internal double Offset;internal bool Ready;}
    private readonly Dictionary<(int Type,int Status),PgcFollowView> _pgcFollowViews=[];
    private readonly Dictionary<int,int> _pgcFollowStatus=[];
    private PgcFollowController? _activePgcFollow;
    private int _favoriteTab;
    private Action<PgcCard,FrameworkElement>? _pgcFollowMore;
    // pages/fav/view.dart::build and models/common/fav_type.dart: preserve all seven source tabs.
    private async Task ShowFavoritesRootAsync()
    {
        if(_requestedFavoriteTab>=0){_favoriteTab=_requestedFavoriteTab;_requestedFavoriteTab=-1;}
        Header.Visibility=Visibility.Visible;Tabs.Visibility=Visibility.Collapsed;PageTitle.Text="我的收藏";SearchBox.Visibility=Visibility.Collapsed;BackButton.Visibility=Visibility.Visible;
        var page=new Grid();page.RowDefinitions.Add(new(){Height=GridLength.Auto});page.RowDefinitions.Add(new(){Height=new(1,GridUnitType.Star)});
        var tabs=new StackPanel{Orientation=Orientation.Horizontal};var scroller=new ScrollViewer{Content=tabs,HorizontalScrollMode=ScrollMode.Enabled,VerticalScrollMode=ScrollMode.Disabled,HorizontalScrollBarVisibility=ScrollBarVisibility.Hidden};page.Children.Add(scroller);
        var host=new ContentControl{HorizontalContentAlignment=HorizontalAlignment.Stretch,VerticalContentAlignment=VerticalAlignment.Stretch};Grid.SetRow(host,1);page.Children.Add(host);
        async Task Select(int index)
        {
            if(index!=_favoriteTab){BeginPage();_favoriteTab=index;}
            foreach(var (child,position) in tabs.Children.Select((x,n)=>(x,n)))if(child is ToggleButton tab)tab.IsChecked=position==index;
            HeaderActions.Children.Clear();_activeLibraryController?.Cancel();_activeLibraryController=null;_activePgcFollow?.Cancel();_activePgcFollow=null;_favoriteChildLoad?.Cancel();_activeOtherFavorites?.Cancel();_activeOtherFavorites=null;_pgcFollowMore=null;
            if(index==0)await ShowLibraryAsync(new(LibraryKind.Folders),host:host);
            else if(index is 1 or 2)await ShowPgcFollowsAsync(index,host);
            else await ShowOtherFavoritesAsync(index,host);
        }
        foreach(var (name,index) in new[]{"视频","追番","追剧","专栏","笔记","话题","课堂"}.Select((x,i)=>(x,i)))
        {var value=index;var tab=new ToggleButton{Content=name,IsChecked=index==_favoriteTab,Style=(Style)Application.Current.Resources["PiliTab"]};tab.Click+=async(_,_)=>{if(value==_favoriteTab&&FindScroll(host) is {} scroll)scroll.ChangeView(null,0,null);else await Select(value);};tabs.Children.Add(tab);}
        ShowPage(page);await Select(_favoriteTab);
    }
    private void PgcFollowMore_Click(object sender,RoutedEventArgs e)
    {if(sender is FrameworkElement{Tag:PgcCard card} anchor)_pgcFollowMore?.Invoke(card,anchor);}
    // pages/fav/pgc/view.dart::build, child_view.dart::_buildBody and widget/item.dart::build.
    private async Task ShowPgcFollowsAsync(int type,ContentControl host)
    {
        var status=_pgcFollowStatus.GetValueOrDefault(type,2);var key=(type,status);
        if(!_pgcFollowViews.TryGetValue(key,out var state)){state=new(new(_api,type,status));_pgcFollowViews[key]=state;}
        _favoriteChildLoad?.Cancel();_favoriteChildLoad?.Dispose();_favoriteChildLoad=CancellationTokenSource.CreateLinkedTokenSource(_pageLoad.Token);
        var controller=state.Controller;_activePgcFollow=controller;var ct=_favoriteChildLoad.Token;
        var page=new Grid();page.RowDefinitions.Add(new(){Height=GridLength.Auto});page.RowDefinitions.Add(new(){Height=new(1,GridUnitType.Star)});
        var statuses=new[]{"想看","在看","看过"};var tabs=new StackPanel{Orientation=Orientation.Horizontal,Margin=new(8,0,0,0)};page.Children.Add(tabs);
        var grid=new GridView{ItemsSource=controller.Cards,ItemTemplate=(DataTemplate)Root.Resources["PgcFollowTemplate"],ItemContainerStyle=(Style)Root.Resources["HorizontalFeedItem"],IsItemClickEnabled=true,SelectionMode=ListViewSelectionMode.None,HorizontalContentAlignment=HorizontalAlignment.Stretch,Padding=new(0,0,0,100)};
        grid.ItemsPanel=(ItemsPanelTemplate)Microsoft.UI.Xaml.Markup.XamlReader.Load("<ItemsPanelTemplate xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation'><ItemsWrapGrid Orientation='Horizontal' ItemWidth='480' ItemHeight='110'/></ItemsPanelTemplate>");
        void Reflow(){if(grid.ItemsPanelRoot is ItemsWrapGrid panel)panel.ItemWidth=Math.Max(1,grid.ActualWidth/Math.Max(1,Math.Ceiling(grid.ActualWidth/(_store.Backup.Number("smallCardWidth",240)*2))));}
        grid.SizeChanged+=(_,_)=>Reflow();
        var refresh=new RefreshContainer{Content=grid};Grid.SetRow(refresh,1);page.Children.Add(refresh);
        var empty=new StackPanel{Spacing=12,HorizontalAlignment=HorizontalAlignment.Center,VerticalAlignment=VerticalAlignment.Center};var message=Text("暂无内容");empty.Children.Add(message);var retry=new Button{Content="重新加载",HorizontalAlignment=HorizontalAlignment.Center};empty.Children.Add(retry);Grid.SetRow(empty,1);page.Children.Add(empty);
        var toolbar=new Grid{Height=56,VerticalAlignment=VerticalAlignment.Bottom,Visibility=Visibility.Collapsed,Background=(Brush)Application.Current.Resources["ApplicationPageBackgroundThemeBrush"],Padding=new(12,0,12,0),ColumnSpacing=12};Grid.SetRow(toolbar,1);page.Children.Add(toolbar);toolbar.ColumnDefinitions.Add(new(){Width=GridLength.Auto});toolbar.ColumnDefinitions.Add(new(){Width=GridLength.Auto});toolbar.ColumnDefinitions.Add(new(){Width=new(1,GridUnitType.Star)});toolbar.ColumnDefinitions.Add(new(){Width=GridLength.Auto});
        var cancel=IconAction("\uE711","取消",()=>{});toolbar.Children.Add(cancel);var all=new CheckBox{Content="全选",VerticalAlignment=VerticalAlignment.Center};Grid.SetColumn(all,1);toolbar.Children.Add(all);var move=new StackPanel{Orientation=Orientation.Horizontal,Spacing=16,HorizontalAlignment=HorizontalAlignment.Right};Grid.SetColumn(move,3);toolbar.Children.Add(move);
        var selecting=false;var mutating=false;
        void UpdateSelection(){all.IsChecked=controller.Cards.Count>0&&controller.Selected.Count==controller.Cards.Count;foreach(var button in move.Children.OfType<Button>())button.IsEnabled=!mutating&&controller.Selected.Count>0;}
        void Selection(bool enabled){selecting=enabled;controller.Selected.Clear();foreach(var card in controller.Cards)card.IsSelected=false;toolbar.Visibility=enabled?Visibility.Visible:Visibility.Collapsed;_exitLibrarySelection=enabled?()=>Selection(false):null;UpdateSelection();}
        void Toggle(PgcCard card){if(!selecting)Selection(true);if(controller.Selected.Remove(card.SeasonId))card.IsSelected=false;else{controller.Selected.Add(card.SeasonId);card.IsSelected=true;}UpdateSelection();}
        cancel.Click+=(_,_)=>Selection(false);all.Click+=(_,_)=>{var selected=all.IsChecked==true;controller.Selected.Clear();foreach(var card in controller.Cards){card.IsSelected=selected;if(selected)controller.Selected.Add(card.SeasonId);}UpdateSelection();};
        async Task Move(int target,PgcCard? single=null)
        {
            if(mutating)return;mutating=true;
            if(single is not null){controller.Selected.Clear();controller.Selected.Add(single.SeasonId);}UpdateSelection();
            try{var moved=await controller.MoveSelectedAsync(target,ct);if(ct.IsCancellationRequested)return;foreach(var card in moved)card.IsSelected=false;if(_pgcFollowViews.TryGetValue((type,target),out var destination)&&destination.Ready)destination.Controller.Accept(moved);Selection(false);empty.Visibility=controller.Cards.Count==0?Visibility.Visible:Visibility.Collapsed;Tip("设置成功");}
            catch(OperationCanceledException){}catch(Exception ex){Report(ex);}finally{mutating=false;UpdateSelection();}
        }
        foreach(var target in Enumerable.Range(1,3).Where(x=>x!=status)){var value=target;var action=new Button{Content="标记为"+statuses[target-1],Background=null,BorderThickness=new(0),IsEnabled=false};action.Click+=async(_,_)=>await Move(value);move.Children.Add(action);}
        _pgcFollowMore=(card,anchor)=>
        {
            var menu=new MenuFlyout();foreach(var target in new[]{3,2,1}){var value=target;var item=new MenuFlyoutItem{Text=statuses[target-1],IsEnabled=target!=status};item.Click+=async(_,_)=>await Move(value,card);menu.Items.Add(item);}
            var remove=new MenuFlyoutItem{Text=type==1?"取消追番":"取消追剧"};remove.Click+=async(_,_)=>{try{await controller.RemoveAsync(card,ct);if(ct.IsCancellationRequested)return;Selection(false);empty.Visibility=controller.Cards.Count==0?Visibility.Visible:Visibility.Collapsed;Tip(remove.Text);}catch(OperationCanceledException){}catch(Exception ex){Report(ex);}};menu.Items.Add(remove);menu.ShowAt(anchor);
        };
        PgcCard? ItemAt(object origin){if(origin is not DependencyObject element)return null;while(element is not null&&element is not GridViewItem)element=VisualTreeHelper.GetParent(element);return (element as GridViewItem)?.Content as PgcCard;}
        grid.ItemClick+=async(_,args)=>{if(args.ClickedItem is not PgcCard card)return;if(selecting)Toggle(card);else await OpenVideoAsync(card.ToVideo());};
        grid.RightTapped+=(_,args)=>{if(ItemAt(args.OriginalSource) is {} card){if(!selecting)Toggle(card);args.Handled=true;}};
        grid.Holding+=(_,args)=>{if(args.HoldingState==Microsoft.UI.Input.HoldingState.Started&&ItemAt(args.OriginalSource) is {} card){if(!selecting)Toggle(card);args.Handled=true;}};
        async Task Load(bool reset=false)
        {
            if(ct.IsCancellationRequested)return;
            try{if(reset){Selection(false);state.Offset=0;state.Ready=false;}empty.Visibility=Visibility.Collapsed;Busy.IsActive=controller.Cards.Count==0;await controller.LoadAsync(ct,reset);if(ct.IsCancellationRequested)return;state.Ready=true;message.Text="暂无内容";empty.Visibility=controller.Cards.Count==0?Visibility.Visible:Visibility.Collapsed;UpdateSelection();}
            catch(OperationCanceledException){}catch(Exception ex){if(!ct.IsCancellationRequested){message.Text=Friendly(ex);empty.Visibility=Visibility.Visible;}}finally{if(!ct.IsCancellationRequested)Busy.IsActive=false;}
        }
        retry.Click+=async(_,_)=>await Load(true);refresh.RefreshRequested+=async(_,args)=>{var deferral=args.GetDeferral();try{await Load(true);}finally{deferral.Complete();}};
        grid.ContainerContentChanging+=(sender,args)=>{if(!args.InRecycleQueue&&args.ItemIndex==controller.Cards.Count-1&&controller.HasMore&&!controller.Loading)_=Load();};
        grid.Loaded+=(_,_)=>{Reflow();if(FindScroll(grid) is {} scroll){scroll.ChangeView(null,state.Offset,null,true);scroll.ViewChanged+=(_,_)=>state.Offset=scroll.VerticalOffset;}};
        foreach(var target in Enumerable.Range(1,3)){var value=target;var tab=new ToggleButton{Content=statuses[target-1],IsChecked=target==status,Style=(Style)Application.Current.Resources["PiliPillTab"]};tab.Click+=async(_,_)=>{if(value==status){tab.IsChecked=true;FindScroll(grid)?.ChangeView(null,0,null);return;}Selection(false);controller.Cancel();_pgcFollowStatus[type]=value;await ShowPgcFollowsAsync(type,host);};tabs.Children.Add(tab);}
        host.Content=page;empty.Visibility=controller.Cards.Count==0?Visibility.Visible:Visibility.Collapsed;if(!state.Ready)await Load();
    }
}
