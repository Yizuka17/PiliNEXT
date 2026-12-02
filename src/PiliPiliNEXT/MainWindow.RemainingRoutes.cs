using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using PiliPiliNEXT.Core;
using PiliPiliNEXT.Controls;
using System.Globalization;
namespace PiliPiliNEXT;
public sealed partial class MainWindow
{
    private async Task ShowLikeDetailAsync(long card,string link,long count,bool remember=true)
    {
        if(card<=0||_api.Incognito||!_api.HasMainAccount)return;
        BeginSourceRoute("点赞详情",remember);_restoreSourcePage=()=>ShowLikeDetailAsync(card,link,count,false);var ct=_pageLoad.Token;var account=_store.Backup.Mid();
        var panel=MemberExtraPage("点赞详情",out var status,out var refresh,out var list,out var more);int page=1;long last=0;bool busy=false,hasMore=true;var seen=new HashSet<long>();
        bool Current()=>!ct.IsCancellationRequested&&account==_store.Backup.Mid()&&!_api.Incognito;
        async Task Load(bool reset)
        {
            if(!Current()||busy||(!reset&&!hasMore))return;busy=true;refresh.IsEnabled=more.IsEnabled=false;
            if(reset){list.Items.Clear();seen.Clear();page=1;last=0;hasMore=true;}
            try
            {
                var data=await _api.LikeDetailAsync(card,page,last,ct);if(!Current())return;
                if(page==1){var label=data.Business+": "+data.Title;list.Header=link.Length>0?AsyncButton(label,()=>OpenContentLinkAsync(link)):Text(label,15);}
                foreach(var item in data.Users)
                {
                    if(!seen.Add(item.Mid))continue;var row=new StackPanel{Orientation=Orientation.Horizontal,Spacing=10,Padding=new(8),Tag=item};
                    if(item.Avatar.Length>0)row.Children.Add(new ViewportImage{Url=item.Avatar,Width=45,Height=45,DecodeWidth=90,CornerRadius=new(23)});
                    var labels=new StackPanel{Spacing=4};labels.Children.Add(Text(item.Name+" 赞了我",14));labels.Children.Add(Text(RouteDate(item.Time),12));row.Children.Add(labels);list.Items.Add(row);
                }
                var next=data.Users.LastOrDefault()?.Mid??0;hasMore=data.HasMore&&next>0&&next!=last&&(count<=0||seen.Count<count);last=next;page++;status.Text=seen.Count==0?"暂无点赞":"";more.Content=hasMore?"加载更多":"没有更多";
            }
            catch(OperationCanceledException){}catch(Exception ex){if(Current())status.Text=Friendly(ex);}finally{busy=false;if(Current()){refresh.IsEnabled=true;more.IsEnabled=hasMore;}}
        }
        list.ItemClick+=async(_,e)=>{if(e.ClickedItem is StackPanel{Tag:LikePerson user}&&Current())await ShowUserAsync(user.Mid);};refresh.Click+=async(_,_)=>await Load(true);more.Click+=async(_,_)=>await Load(false);list.ContainerContentChanging+=(sender,e)=>{if(!e.InRecycleQueue&&e.ItemIndex==list.Items.Count-1)_=Load(false);};ShowPage(panel);await Load(true);
    }
    private static string RouteDate(long stamp)=>stamp is >0 and <253402300799?DateTimeOffset.FromUnixTimeSeconds(stamp).ToLocalTime().ToString("yyyy-MM-dd HH:mm",CultureInfo.InvariantCulture):"";
    private async Task ShowBubbleAsync(long id,bool remember=true)
    {
        if(id<=0)return;BeginSourceRoute("小站",remember);_restoreSourcePage=()=>ShowBubbleAsync(id,false);var ct=_pageLoad.Token;
        var panel=MemberExtraPage("小站",out var status,out var refresh,out var list,out var more);
        var filters=new StackPanel{Spacing=6,Orientation=Orientation.Horizontal};var categories=new ComboBox{Visibility=Visibility.Collapsed};var sorts=new ComboBox{Visibility=Visibility.Collapsed};filters.Children.Add(categories);filters.Children.Add(sorts);list.Header=filters;
        BubbleCategory[] categoryList=[];BubbleSort[] sortList=[];string? category=null;int? sort=null;int page=1,generation=0;bool busy=false,hasMore=true,populating=false;var seen=new HashSet<string>();
        async Task Load(bool reset)
        {
            if(ct.IsCancellationRequested||!reset&&(busy||!hasMore))return;if(reset){page=1;hasMore=true;seen.Clear();list.Items.Clear();}
            var v=++generation;busy=true;refresh.IsEnabled=more.IsEnabled=false;status.Text="加载中…";
            try
            {
                var data=await _api.BubbleAsync(id,category,sort,page,ct);if(ct.IsCancellationRequested||v!=generation)return;
                if(data.Title.Length>0)PageTitle.Text=data.Title+"小站";
                if(page==1)
                {
                    populating=true;
                    if(data.Categories.Length>0){categoryList=data.Categories;categories.ItemsSource=categoryList.Select(x=>x.Name).ToArray();categories.SelectedIndex=Math.Max(0,Array.FindIndex(categoryList,x=>x.Id==category));categories.Visibility=Visibility.Visible;}
                    sortList=data.Sorts;sorts.Visibility=sortList.Length>0?Visibility.Visible:Visibility.Collapsed;sorts.ItemsSource=sortList.Select(x=>x.Name).ToArray();sorts.SelectedIndex=Array.FindIndex(sortList,x=>x.Id==data.CurrentSort);populating=false;
                }
                var added=0;foreach(var post in data.Posts){if(!seen.Add(post.Id))continue;added++;var row=new StackPanel{Tag=post,Spacing=4,Padding=new(8)};var title=Text(post.Title,15);title.TextTrimming=TextTrimming.CharacterEllipsis;row.Children.Add(title);row.Children.Add(Text(string.Join(" · ",new[]{post.Author,post.Time,post.Replies,post.Views}.Where(x=>x.Length>0)),12));list.Items.Add(row);}
                hasMore=data.Posts.Length>=20&&added>0;page++;status.Text=seen.Count==0?"暂无内容":"";more.Content=hasMore?"加载更多":"没有更多";
            }
            catch(OperationCanceledException){}catch(Exception ex){if(v==generation&&!ct.IsCancellationRequested)status.Text=Friendly(ex);}
            finally{if(v==generation&&!ct.IsCancellationRequested){busy=false;refresh.IsEnabled=true;more.IsEnabled=hasMore;}}
        }
        categories.SelectionChanged+=async(_,_)=>{if(!populating&&categories.SelectedIndex>=0&&categories.SelectedIndex<categoryList.Length){category=categories.SelectedIndex==0?null:categoryList[categories.SelectedIndex].Id;await Load(true);}};
        sorts.SelectionChanged+=async(_,_)=>{if(!populating&&sorts.SelectedIndex>=0&&sorts.SelectedIndex<sortList.Length){sort=sortList[sorts.SelectedIndex].Id;await Load(true);}};
        list.ItemClick+=async(_,e)=>{if(e.ClickedItem is StackPanel{Tag:BubblePost item}&&!ct.IsCancellationRequested)await ShowArticleAsync(item.Id);};refresh.Click+=async(_,_)=>await Load(true);more.Click+=async(_,_)=>await Load(false);list.ContainerContentChanging+=(sender,e)=>{if(!e.InRecycleQueue&&e.ItemIndex==list.Items.Count-1)_=Load(false);};ShowPage(panel);await Load(true);
    }
    private async Task ShowMainRepliesAsync(long oid,int type,bool remember=true,Func<CancellationToken,Task<UIElement>>? headerFactory=null,string title="查看评论")
    {
        if(oid<=0||type<=0)return;BeginSourceRoute(title,remember);_restoreSourcePage=()=>ShowMainRepliesAsync(oid,type,false,headerFactory,title);var ct=_pageLoad.Token;
        var page=new Grid{MaxWidth=850};var list=new ListView{SelectionMode=ListViewSelectionMode.None,ItemTemplate=(DataTemplate)Root.Resources["SourceReplyTemplate"],HorizontalContentAlignment=HorizontalAlignment.Stretch,Padding=new(8,8,8,90)};page.Children.Add(list);
        var controller=new ReplyController(_api,oid,type,PreferredReplySort());var context=BindReplies(controller,ct,1,list);list.ItemsSource=controller.Items;
        var header=new StackPanel{Spacing=6};var extra=new ContentControl{HorizontalContentAlignment=HorizontalAlignment.Stretch};header.Children.Add(extra);var bar=new StackPanel{Spacing=8,Orientation=Orientation.Horizontal};header.Children.Add(bar);var count=Text("评论");bar.Children.Add(count);var sort=new Button{Content="按热度"};bar.Children.Add(sort);var refresh=new Button{Content="刷新"};bar.Children.Add(refresh);list.Header=header;
        var more=new Button{Content="加载更多",HorizontalAlignment=HorizontalAlignment.Center};list.Footer=more;
        var compose=AsyncButton("写评论",()=>ComposeSourceReplyAsync(context));compose.HorizontalAlignment=HorizontalAlignment.Right;compose.VerticalAlignment=VerticalAlignment.Bottom;compose.Margin=new(0,0,18,18);page.Children.Add(compose);_replySheetHost=page;_replyMainCompose=compose;
        bool failed=false;
        void Update(){count.Text=Json.Count(controller.LastPage?.Subject.Count??0)+" 条回复";sort.Content=controller.LastPage?.Subject.Title=="精选评论"?"精选评论":controller.Sort==ReplySort.Hot?"按热度":"按时间";sort.IsEnabled=controller.LastPage?.Subject.Title!="精选评论";more.Content=controller.HasMore?"加载更多":"没有更多了";more.IsEnabled=controller.HasMore;}
        context.RefreshHeader=Update;
        async Task Load(bool reset=false){if(ct.IsCancellationRequested||controller.Loading||!reset&&(failed||!controller.HasMore))return;failed=false;try{await controller.LoadAsync(ct,reset);if(!ct.IsCancellationRequested)Update();}catch(OperationCanceledException){}catch(Exception){if(!ct.IsCancellationRequested){failed=true;more.Content="加载失败，点击重试";more.IsEnabled=true;}}}
        sort.Click+=async(_,_)=>{if(controller.Loading||ct.IsCancellationRequested)return;try{await controller.ChangeSortAsync(controller.Sort==ReplySort.Hot?ReplySort.Time:ReplySort.Hot,ct);if(!ct.IsCancellationRequested){failed=false;Update();}}catch(OperationCanceledException){}catch(Exception ex){Report(ex);}};
        async Task Extra(){if(headerFactory is null)return;try{var element=await headerFactory(ct);if(!ct.IsCancellationRequested)extra.Content=element;}catch(OperationCanceledException){}catch(Exception ex){if(!ct.IsCancellationRequested)extra.Content=Text(Friendly(ex));}}
        refresh.Click+=async(_,_)=>await Task.WhenAll(Extra(),Load(true));more.Click+=async(_,_)=>await Load(failed);list.ContainerContentChanging+=(sender,e)=>{if(!e.InRecycleQueue&&e.ItemIndex>=controller.Items.Count-2)_=Load();};
        ShowPage(page);await Task.WhenAll(Extra(),Load(true));
    }
    private Task ShowMatchInfoAsync(long id,bool remember=true)=>ShowMainRepliesAsync(id,27,remember,async ct=>
    {
        var match=await _api.MatchDetailAsync(id,ct);ct.ThrowIfCancellationRequested();var panel=new StackPanel{Spacing=12,Padding=new(12)};panel.Children.Add(Text(match.Season,19));panel.Children.Add(Text(match.Stage+" · "+RouteDate(match.Start)+(match.Status==3?" 已结束":match.Status==2?" 进行中":""),13));
        var teams=new Grid{ColumnSpacing=8};teams.ColumnDefinitions.Add(new(){Width=new(1,GridUnitType.Star)});teams.ColumnDefinitions.Add(new(){Width=GridLength.Auto});teams.ColumnDefinitions.Add(new(){Width=new(1,GridUnitType.Star)});
        FrameworkElement Side(MatchSide team){var row=new StackPanel{Spacing=6,HorizontalAlignment=HorizontalAlignment.Center};if(team.Logo.Length>0)row.Children.Add(new ViewportImage{Url=team.Logo,Width=64,Height=64,DecodeWidth=128});var label=Text(team.Name,14);label.TextAlignment=TextAlignment.Center;row.Children.Add(label);return row;}
        teams.Children.Add(Side(match.Home));var score=Text(match.Status==1?"VS":match.HomeScore+" : "+match.AwayScore,24);score.VerticalAlignment=VerticalAlignment.Center;Grid.SetColumn(score,1);teams.Children.Add(score);var away=Side(match.Away);Grid.SetColumn(away,2);teams.Children.Add(away);panel.Children.Add(teams);
        if(match.Room>0)panel.Children.Add(AsyncButton(match.Status==2?"观看直播":"直播间",()=>OpenVideoAsync(new("",0,"","","",0,"","",RoomId:match.Room))));
        if(match.Status!=2&&match.Playback.Length>0)panel.Children.Add(AsyncButton("观看回放",()=>OpenContentLinkAsync(match.Playback)));
        return panel;
    },"赛事详情");
}
