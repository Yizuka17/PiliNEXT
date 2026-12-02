using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media.Imaging;
using PiliPiliNEXT.Core;
using PiliPiliNEXT.Controls;
namespace PiliPiliNEXT;
public sealed partial class MainWindow
{
    private Grid CreateMemberHeader(long mid,CancellationToken ct)
    {
        var header=new Grid{Width=Math.Max(1,VideoGrid.ActualWidth-24),Padding=new(8,8,8,16)};
        var stack=new StackPanel{Spacing=10};header.Children.Add(stack);
        var info=new Grid{ColumnSpacing=14};info.ColumnDefinitions.Add(new(){Width=GridLength.Auto});info.ColumnDefinitions.Add(new(){Width=new(1,GridUnitType.Star)});info.ColumnDefinitions.Add(new(){Width=GridLength.Auto});
        var avatar=new PersonPicture{Width=68,Height=68};info.Children.Add(avatar);
        var labels=new StackPanel{Spacing=5,VerticalAlignment=VerticalAlignment.Center};var name=Text("UID "+mid,21);var stats=Text("正在加载资料…",12);labels.Children.Add(name);labels.Children.Add(stats);Grid.SetColumn(labels,1);info.Children.Add(labels);
        var follow=new Button{Content="关注",Visibility=Visibility.Collapsed};Grid.SetColumn(follow,2);info.Children.Add(follow);stack.Children.Add(info);
        var sign=new TextBlock{TextWrapping=TextWrapping.Wrap,FontSize=13,Opacity=.8};stack.Children.Add(sign);
        var tabs=new StackPanel{Orientation=Orientation.Horizontal,Spacing=8};tabs.Children.Add(AsyncButton("搜索",()=>ShowMemberSearchAsync(mid,name.Text)));tabs.Children.Add(AsyncButton("网页投稿",()=>ShowWebArchiveAsync(mid,name.Text)));tabs.Children.Add(AsyncButton("合集与系列",()=>ShowMemberCollectionsAsync(mid,name.Text)));tabs.Children.Add(ActionButton("投稿",()=>{FindScroll(VideoGrid)?.ChangeView(null,0,null,true);}));tabs.Children.Add(AsyncButton("动态",()=>ShowMemberDynamicsAsync(mid)));if(mid.ToString()!=_store.Backup.Mid()&&_store.Backup.Mid()!="0")tabs.Children.Add(AsyncButton("私信",()=>ShowConversationAsync(mid,1,"私信")));tabs.Children.Add(AsyncButton("收藏",()=>ShowSourceSubscriptionsAsync(mid,false)));tabs.Children.Add(AsyncButton("订阅",()=>ShowSourceSubscriptionsAsync(mid,true)));tabs.Children.Add(AsyncButton("关注",()=>ShowSourceRelationsAsync(mid,false)));tabs.Children.Add(AsyncButton("粉丝",()=>ShowSourceRelationsAsync(mid,true)));tabs.Children.Add(AsyncButton("舰队",()=>ShowMemberGuardAsync(mid,name.Text)));tabs.Children.Add(AsyncButton("充电排行榜",()=>ShowPowerRankingAsync(mid,name.Text)));if(mid.ToString()==_store.Backup.Mid())tabs.Children.Add(AsyncButton("编辑资料",()=>ShowEditProfileAsync()));else if(_store.Backup.Mid()!="0"){tabs.Children.Add(AsyncButton("共同关注",()=>ShowMutualAsync(mid,name.Text,false)));tabs.Children.Add(AsyncButton("也关注了TA",()=>ShowMutualAsync(mid,name.Text,true)));}stack.Children.Add(new ScrollViewer{Content=tabs,HorizontalScrollMode=ScrollMode.Enabled,HorizontalScrollBarVisibility=ScrollBarVisibility.Hidden,VerticalScrollMode=ScrollMode.Disabled});
        async Task Populate()
        {
            try
            {
                var data=await _api.MemberInfoAsync(mid,ct);ct.ThrowIfCancellationRequested();
                name.Text=data.Str("name","UID "+mid)+"  LV"+data.Long("level");PageTitle.Text=data.Str("name","用户主页");sign.Text=data.Str("sign");if(Uri.TryCreate(Json.ImageUrl(data.Str("face")),UriKind.Absolute,out var face))avatar.ProfilePicture=new BitmapImage(face){DecodePixelWidth=144};
                if(mid.ToString()!=_store.Backup.Mid()&&_store.Backup.Mid()!="0")
                {
                    var followed=data.Bool("is_followed");follow.Content=followed?"已关注":"关注";follow.Visibility=Visibility.Visible;
                    follow.Click+=async(_,_)=>{follow.IsEnabled=false;try{await _api.PostAsync("/x/relation/modify",new(){["fid"]=mid.ToString(),["act"]=followed?"2":"1",["re_src"]="11"},ct:ct);ct.ThrowIfCancellationRequested();followed=!followed;follow.Content=followed?"已关注":"关注";}catch(OperationCanceledException){}catch(Exception ex){Report(ex);}finally{if(!ct.IsCancellationRequested)follow.IsEnabled=true;}};
                }
            }
            catch(OperationCanceledException){return;}catch(Exception){if(!ct.IsCancellationRequested)sign.Text="用户资料暂时无法加载";}
            try{var data=await _api.MemberStatsAsync(mid,ct);ct.ThrowIfCancellationRequested();stats.Text=$"{Json.Count(data.Long("following"))} 关注    {Json.Count(data.Long("follower"))} 粉丝    UID {mid}";}catch(OperationCanceledException){}catch(Exception){if(!ct.IsCancellationRequested)stats.Text="UID "+mid;}
        }
        _=Populate();return header;
    }
    private async Task ShowMemberDynamicsAsync(long mid,bool remember=true)
    {
        BeginSourceRoute("用户动态",remember);_restoreSourcePage=()=>ShowMemberDynamicsAsync(mid,false);var ct=_pageLoad.Token;
        var controller=new DynamicFeedController(_api,"up",mid);_activeDynamicFeed=controller;ct.Register(controller.Dispose);
        var view=new MasonryFeedView{ItemsSource=controller.Items,ItemTemplate=(DataTemplate)Root.Resources["DynamicPanelTemplate"]};view.Masonry.MaximumItemWidth=480;
        var footer=new Button{Content="加载更多",HorizontalAlignment=HorizontalAlignment.Center};view.Footer=footer;
        async Task Load(){if(ct.IsCancellationRequested||controller.Loading)return;try{await controller.LoadAsync(ct);if(!ct.IsCancellationRequested)footer.Content=controller.HasMore?"加载更多":"没有更多动态";}catch(OperationCanceledException){}catch(Exception ex){if(!ct.IsCancellationRequested)footer.Content=Friendly(ex)+" · 重试";}}
        footer.Click+=async(_,_)=>await Load();view.LoadMoreRequested+=(_,_)=>{if(controller.HasMore)_=Load();};ShowPage(view);await Load();
    }
}
