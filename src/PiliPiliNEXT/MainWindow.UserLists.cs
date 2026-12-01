using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Markup;
using PiliPiliNEXT.Core;
namespace PiliPiliNEXT;

public sealed partial class MainWindow
{
    private sealed record UserListView(Grid Root,ListView List,Button More,Button Refresh,Func<bool,Task> Load);
    private UserListView BuildUserList(SourceUserPager pager,CancellationToken ct,Func<SourceUserRow,Task> open,Func<SourceUserRow,MenuFlyout?>? menu=null,UIElement? header=null,bool autoLoad=true)
    {
        var root=new Grid{Padding=new(8),RowSpacing=6};
        root.RowDefinitions.Add(new(){Height=GridLength.Auto});root.RowDefinitions.Add(new(){Height=new(1,GridUnitType.Star)});root.RowDefinitions.Add(new(){Height=GridLength.Auto});
        if(header is not null)root.Children.Add(header);
        var list=new ListView{ItemsSource=pager.Items,SelectionMode=ListViewSelectionMode.None,IsItemClickEnabled=true,HorizontalContentAlignment=HorizontalAlignment.Stretch};
        list.ItemTemplate=(DataTemplate)XamlReader.Load("""
        <DataTemplate xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation">
          <Grid Padding="6,6,6,6" ColumnSpacing="12" MinHeight="64">
            <Grid.ColumnDefinitions><ColumnDefinition Width="80"/><ColumnDefinition Width="*"/></Grid.ColumnDefinitions>
            <Border CornerRadius="6" Height="50" Width="80"><Image Source="{Binding CoverUri}" Stretch="UniformToFill"/></Border>
            <StackPanel Grid.Column="1" VerticalAlignment="Center" Spacing="3"><TextBlock Text="{Binding Title}" FontSize="15" MaxLines="2" TextTrimming="CharacterEllipsis" TextWrapping="Wrap"/><TextBlock Text="{Binding Secondary}" Opacity=".75" FontSize="12" MaxLines="1" TextTrimming="CharacterEllipsis"/><TextBlock Text="{Binding Meta}" Opacity=".65" FontSize="11"/></StackPanel>
          </Grid>
        </DataTemplate>
        """);
        Grid.SetRow(list,1);root.Children.Add(list);
        var footer=new StackPanel{Orientation=Orientation.Horizontal,Spacing=8,HorizontalAlignment=HorizontalAlignment.Center};
        var status=Text("",12);footer.Children.Add(status);var more=new Button{Content="加载更多"};var refresh=new Button{Content="刷新"};footer.Children.Add(more);footer.Children.Add(refresh);Grid.SetRow(footer,2);root.Children.Add(footer);
        async Task Load(bool reset)
        {
            if(ct.IsCancellationRequested)return;
            if(!reset&&pager.Loading)return;
            try{status.Text="正在加载…";more.IsEnabled=false;await pager.LoadAsync(ct,reset);if(ct.IsCancellationRequested)return;status.Text=pager.Items.Count==0?"暂无内容":"";}
            catch(OperationCanceledException){}catch(Exception ex){if(!ct.IsCancellationRequested)status.Text=Friendly(ex);}
            finally{if(!ct.IsCancellationRequested){more.Content=pager.HasMore?"加载更多":"没有更多";more.IsEnabled=pager.HasMore&&!pager.Loading;}}
        }
        more.Click+=async(_,_)=>await Load(false);refresh.Click+=async(_,_)=>await Load(true);
        list.ItemClick+=async(_,args)=>{if(args.ClickedItem is SourceUserRow row&&!ct.IsCancellationRequested)try{await open(row);}catch(OperationCanceledException){}catch(Exception ex){if(!ct.IsCancellationRequested)Report(ex);}};
        list.ContainerContentChanging+=(sender,args)=>
        {
            if(args.InRecycleQueue){args.ItemContainer.ContextFlyout=null;return;}
            if(args.Item is SourceUserRow row)args.ItemContainer.ContextFlyout=menu?.Invoke(row);
            if(autoLoad&&args.ItemIndex>=pager.Items.Count-2&&pager.HasMore&&!pager.Loading)_=Load(false);
        };
        var pull=new RefreshContainer{Content=list};root.Children.Remove(list);Grid.SetRow(pull,1);root.Children.Add(pull);
        pull.RefreshRequested+=async(_,args)=>{var deferral=args.GetDeferral();try{await Load(true);}finally{deferral.Complete();}};
        ct.Register(pager.Dispose);
        return new(root,list,more,refresh,Load);
    }
    private async Task ShowSourceRelationsAsync(long mid,bool fans,bool remember=true)
    {
        BeginSourceRoute(fans?"粉丝":"关注",remember);_restoreSourcePage=()=>ShowSourceRelationsAsync(mid,fans,false);var ct=_pageLoad.Token;
        var own=mid.ToString()==_store.Backup.Mid()&&mid>0;var query=new RelationQuery(mid,fans,Attention:_store.Backup.Number("followOrderType")==1);
        var panel=new StackPanel{Spacing=6};var toolbar=new StackPanel{Orientation=Orientation.Horizontal,Spacing=6};panel.Children.Add(toolbar);
        var tags=new ComboBox{DisplayMemberPath="Label",MinWidth=160};var order=new ComboBox{ItemsSource=new[]{"最近关注","最常访问"},SelectedIndex=query.Attention?1:0};var search=new TextBox{PlaceholderText="搜索关注",MinWidth=140};
        var pager=new SourceUserPager((page,token)=>_api.RelationPageAsync(query,page,token));var view=BuildUserList(pager,ct,row=>ShowUserAsync(row.Id),header:panel);
        if(!fans)
        {
            toolbar.Children.Add(tags);toolbar.Children.Add(order);
            var bar=new StackPanel{Orientation=Orientation.Horizontal,Spacing=6};bar.Children.Add(search);bar.Children.Add(AsyncButton("搜索",async()=>{query=query with{Keyword=search.Text.Trim()};await view.Load(true);}));panel.Children.Add(bar);
            tags.Visibility=own?Visibility.Visible:Visibility.Collapsed;
            order.SelectionChanged+=async(_,_)=>{query=query with{Attention=order.SelectedIndex==1};if(own){_store.Backup.Set("followOrderType",order.SelectedIndex);_store.Save();}await view.Load(true);};
            bool refreshingTags=false;
            async Task Tags()
            {
                refreshingTags=true;
                try{var items=await _api.FollowTagsAsync(ct);ct.ThrowIfCancellationRequested();tags.ItemsSource=items;tags.SelectedItem=items.FirstOrDefault(x=>x.Id==query.Tag)??items.First();}
                catch(OperationCanceledException){}catch(Exception ex){if(!ct.IsCancellationRequested)Tip(Friendly(ex));}
                finally{refreshingTags=false;}
            }
            tags.SelectionChanged+=async(_,_)=>{if(!refreshingTags&&tags.SelectedItem is FollowTag tag){query=query with{Tag=tag.Id,Keyword=""};search.Text="";await view.Load(true);}};
            if(own)
            {
                async Task Change(string action)
                {
                    var selected=tags.SelectedItem as FollowTag;if(action!="create"&&selected?.Id is not >0){Tip("请选择自定义分组");return;}
                    var name=new TextBox{Text=action=="update"?selected?.Name??"":"",PlaceholderText="分组名称"};
                    var dialog=new ContentDialog{XamlRoot=Root.XamlRoot,Title=action=="create"?"新建分组":action=="update"?"重命名分组":"删除分组",Content=action=="del"?Text("确定删除该分组？"):name,PrimaryButtonText="确定",CloseButtonText="取消"};
                    if(await dialog.ShowAsync()!=ContentDialogResult.Primary)return;
                    try{ct.ThrowIfCancellationRequested();await _api.ChangeFollowTagAsync(action,selected?.Id??0,name.Text.Trim(),ct);ct.ThrowIfCancellationRequested();if(action=="del")query=query with{Tag=null};await Tags();await view.Load(true);}
                    catch(OperationCanceledException){}catch(Exception ex){if(!ct.IsCancellationRequested)Report(ex);}
                }
                var actions=new Button{Content="分组管理"};var menu=new MenuFlyout();foreach(var (label,action) in new[]{("新建","create"),("重命名","update"),("删除","del")}){var item=new MenuFlyoutItem{Text=label};item.Click+=async(_,_)=>await Change(action);menu.Items.Add(item);}actions.Flyout=menu;toolbar.Children.Add(actions);
                ShowPage(view.Root);await Tags();await view.Load(false);return;
            }
        }
        ShowPage(view.Root);await view.Load(false);
    }
    private async Task ShowSourceSubscriptionsAsync(long mid,bool collected,bool remember=true)
    {
        BeginSourceRoute(collected?"我的订阅":"收藏夹",remember);_restoreSourcePage=()=>ShowSourceSubscriptionsAsync(mid,collected,false);var ct=_pageLoad.Token;
        var pager=new SourceUserPager((page,token)=>_api.SubscriptionPageAsync(mid,page,collected,token));
        MenuFlyout? Menu(SourceUserRow row)
        {
            var menu=new MenuFlyout();var cover=new MenuFlyoutItem{Text="保存封面"};cover.Click+=(_,_)=>ShowCoverMenu(new(row.Id.ToString(),row.Title,row.Cover));menu.Items.Add(cover);
            if(collected&&mid.ToString()==_store.Backup.Mid())
            {
                var remove=new MenuFlyoutItem{Text="取消订阅"};remove.Click+=async(_,_)=>{try{if(!await ConfirmLibraryAsync("提示","确定取消订阅吗？"))return;ct.ThrowIfCancellationRequested();await _api.CancelSubscriptionAsync(row,ct);ct.ThrowIfCancellationRequested();pager.Items.Remove(row);Tip("取消订阅成功");}catch(OperationCanceledException){}catch(Exception ex){if(!ct.IsCancellationRequested)Report(ex);}};menu.Items.Add(remove);
            }
            return menu;
        }
        var view=BuildUserList(pager,ct,row=>{if(!row.Available){Tip("该订阅已失效");return Task.CompletedTask;}return ShowSubscriptionVideosAsync(row);},Menu);ShowPage(view.Root);await view.Load(false);
    }
    private async Task ShowSubscriptionVideosAsync(SourceUserRow folder,bool remember=true)
    {
        BeginSourceRoute(folder.Title,remember);_restoreSourcePage=()=>ShowSubscriptionVideosAsync(folder,false);var ct=_pageLoad.Token;
        var pager=new SourceUserPager((page,token)=>_api.SubscriptionVideosAsync(folder,page,token));var view=BuildUserList(pager,ct,row=>row.Available?OpenVideoAsync(new(row.Bvid,row.Id,row.Title,row.Cover,row.Secondary,row.Owner,"","")):Task.CompletedTask,header:Text(folder.Title+" · "+folder.Meta,16));ShowPage(view.Root);await view.Load(false);
    }
    // Real native ButtonAutomationPeer dispatches the same Click handlers as the
    // user; the data source is local and cannot reach account APIs.
    private async Task VerifyUserListInteractionAsync(System.Text.Json.Nodes.JsonObject result)
    {
        BeginSourceRoute("关注与订阅交互验证");var ct=_pageLoad.Token;var requests=new List<int>();
        var pager=new SourceUserPager((page,token)=>{token.ThrowIfCancellationRequested();requests.Add(page);return Task.FromResult(new SourceUserPage([new(page,"fixture "+page,"","fixture")],page<2));});
        var view=BuildUserList(pager,ct,_=>Task.CompletedTask,autoLoad:false);ShowPage(view.Root);await view.Load(false);await Task.Delay(100);
        result["native-source-list-first-page"]=pager.Items.Count==1&&view.List.Items.Count==1&&view.More.IsEnabled;
        bool Invoke(Button button)
        {
            var peer=new Microsoft.UI.Xaml.Automation.Peers.ButtonAutomationPeer(button);
            if(peer.GetPattern(Microsoft.UI.Xaml.Automation.Peers.PatternInterface.Invoke) is not Microsoft.UI.Xaml.Automation.Provider.IInvokeProvider invoke)return false;
            invoke.Invoke();return true;
        }
        var clicked=Invoke(view.More);for(var i=0;i<30&&pager.Items.Count<2;i++)await Task.Delay(30);
        result["native-source-list-load-more-click"]=clicked&&requests.SequenceEqual(new[]{1,2})&&view.List.Items.Count==2&&!view.More.IsEnabled;
        clicked=Invoke(view.Refresh);for(var i=0;i<30&&requests.Count<3;i++)await Task.Delay(30);
        result["native-source-list-refresh-click"]=clicked&&requests.SequenceEqual(new[]{1,2,1})&&view.List.Items.Count==1&&view.More.IsEnabled;
    }
}
