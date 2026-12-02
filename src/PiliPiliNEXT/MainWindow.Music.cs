using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Shapes;
using PiliPiliNEXT.Core;
using PiliPiliNEXT.Controls;
using PiliPiliNEXT.Services;
using Windows.ApplicationModel.DataTransfer;
namespace PiliPiliNEXT;
public sealed partial class MainWindow
{
    private async Task ShowMusicDetailAsync(string id,bool remember=true)
    {
        if(string.IsNullOrWhiteSpace(id)||id.Length>128)return;
        BeginSourceRoute("音乐详情",remember);_restoreSourcePage=()=>ShowMusicDetailAsync(id,false);var ct=_pageLoad.Token;
        var page=new Grid{Padding=new(12),ColumnSpacing=12,RowSpacing=8};page.ColumnDefinitions.Add(new(){Width=new(1,GridUnitType.Star)});page.ColumnDefinitions.Add(new(){Width=new(1,GridUnitType.Star)});page.RowDefinitions.Add(new(){Height=new(1,GridUnitType.Star)});page.RowDefinitions.Add(new(){Height=new(1,GridUnitType.Star)});
        var info=new StackPanel{Spacing=10,Padding=new(8)};info.Children.Add(Text("加载中…"));var scroll=Scroller(info);page.Children.Add(scroll);
        var comments=new ListView{SelectionMode=ListViewSelectionMode.None,ItemTemplate=(DataTemplate)Root.Resources["SourceReplyTemplate"],HorizontalContentAlignment=HorizontalAlignment.Stretch};Grid.SetColumn(comments,1);page.Children.Add(comments);
        void Layout(){var narrow=page.ActualWidth<720;page.ColumnDefinitions[1].Width=narrow?new(0):new(1,GridUnitType.Star);page.RowDefinitions[0].Height=new(narrow?.52:1,GridUnitType.Star);page.RowDefinitions[1].Height=narrow?new(.48,GridUnitType.Star):new(0);Grid.SetColumn(comments,narrow?0:1);Grid.SetRow(comments,narrow?1:0);}
        page.SizeChanged+=(_,_)=>Layout();ShowPage(page);Layout();
        try
        {
            var data=await _api.MusicDetailAsync(id,ct);ct.ThrowIfCancellationRequested();PageTitle.Text=data.Title;info.Children.Clear();
            var hero=new Grid{ColumnSpacing=12};hero.ColumnDefinitions.Add(new(){Width=new(80)});hero.ColumnDefinitions.Add(new(){Width=new(1,GridUnitType.Star)});
            if(data.Cover.Length>0)hero.Children.Add(new ViewportImage{Url=data.Cover,Width=80,Height=80,DecodeWidth=160,CornerRadius=new(8)});
            var labels=new StackPanel{Spacing=5};labels.Children.Add(Text(data.Title,21));labels.Children.Add(Text(data.Artist,14));labels.Children.Add(Text(Json.Count(data.Listens)+" 次收听",12));Grid.SetColumn(labels,1);hero.Children.Add(labels);info.Children.Add(hero);
            var tools=new StackPanel{Spacing=6,Orientation=Orientation.Horizontal};
            if(data.MusicVideo is {} video)tools.Children.Add(AsyncButton("播放 MV",()=>OpenVideoAsync(video)));
            var wished=data.Wished;var count=data.Wishes;var wish=new Button{Content=(wished?"已想听 ":"想听 ")+Json.Count(count)};wish.Click+=async(_,_)=>{wish.IsEnabled=false;try{await _api.WishMusicAsync(id,wished,ct);ct.ThrowIfCancellationRequested();count=Math.Max(0,count+(wished?-1:1));wished=!wished;wish.Content=(wished?"已想听 ":"想听 ")+Json.Count(count);}catch(OperationCanceledException){}catch(Exception ex){Report(ex);}finally{if(!ct.IsCancellationRequested)wish.IsEnabled=true;}};tools.Children.Add(wish);
            tools.Children.Add(ActionButton("复制链接",()=>{var package=new DataPackage();package.SetText("https://music.bilibili.com/h5/music-detail?music_id="+Uri.EscapeDataString(id));Clipboard.SetContent(package);Tip("已复制");}));info.Children.Add(tools);
            foreach(var label in new[]{("专辑",data.Album),("歌曲来源",data.Source),("发行时间",data.Publish)})if(label.Item2.Length>0)info.Children.Add(Text(label.Item1+"："+label.Item2,13));
            foreach(var artist in data.Artists)if(artist.Mid>0)info.Children.Add(AsyncButton(artist.Name+" "+artist.Identity,()=>ShowUserAsync(artist.Mid)));else info.Children.Add(Text(artist.Name+" "+artist.Identity,13));
            if(data.Achievements.Length>0)info.Children.Add(Text(string.Join(" · ",data.Achievements),13));
            if(data.Heat.Length>0)
            {
                info.Children.Add(Text("近 "+data.Heat.Length+" 日热度趋势",16));var chart=new Canvas{Height=160};info.Children.Add(chart);
                void Render(){chart.Children.Clear();var width=chart.ActualWidth;var height=chart.ActualHeight;if(width<=16||height<=16)return;var low=data.Heat.Min(x=>x.Heat);var high=data.Heat.Max(x=>x.Heat);var delta=Math.Max(1d,(double)high-low);var line=new Polyline{StrokeThickness=2,Stroke=(Brush)Application.Current.Resources["AccentTextFillColorPrimaryBrush"]};for(var i=0;i<data.Heat.Length;i++)line.Points.Add(new Windows.Foundation.Point(8+(width-16)*i/Math.Max(1,data.Heat.Length-1),height-8-(height-16)*(data.Heat[i].Heat-low)/delta));chart.Children.Add(line);}
                chart.SizeChanged+=(_,_)=>Render();info.Children.Add(Text("最低 "+Json.Count(data.Heat.Min(x=>x.Heat))+" · 最高 "+Json.Count(data.Heat.Max(x=>x.Heat)),12));
            }
            info.Children.Add(AsyncButton("相关视频",()=>ShowMusicVideosAsync(id,data.Title)));
            if(data.CommentId<=0){comments.Header=Text("暂无评论");return;}
            info.Children.Add(AsyncButton("查看评论",()=>ShowMainRepliesAsync(data.CommentId,data.CommentType)));
            var controller=new ReplyController(_api,data.CommentId,data.CommentType,PreferredReplySort());var context=BindReplies(controller,ct,1,comments);comments.ItemsSource=controller.Items;
            var header=new StackPanel{Spacing=6};var status=Text("评论 "+Json.Count(data.Comments));header.Children.Add(status);var actions=new StackPanel{Orientation=Orientation.Horizontal,Spacing=6};var sort=new Button{Content=controller.Sort==ReplySort.Hot?"按热度":"按时间"};var compose=AsyncButton("写评论",()=>ComposeSourceReplyAsync(context));var more=new Button{Content="加载更多"};actions.Children.Add(sort);actions.Children.Add(compose);header.Children.Add(actions);comments.Header=header;comments.Footer=more;
            _replySheetHost=page;_replyMainCompose=compose;
            void Refresh(){status.Text="评论 "+Json.Count(controller.LastPage?.Subject.Count??data.Comments);sort.Content=controller.Sort==ReplySort.Hot?"按热度":"按时间";more.IsEnabled=controller.HasMore;more.Content=controller.HasMore?"加载更多":"没有更多";}
            context.RefreshHeader=Refresh;
            async Task Load(bool reset=false){if(ct.IsCancellationRequested||controller.Loading||(!reset&&!controller.HasMore))return;try{await controller.LoadAsync(ct,reset);if(!ct.IsCancellationRequested)Refresh();}catch(OperationCanceledException){}catch(Exception){if(!ct.IsCancellationRequested){more.Content="加载失败，点击重试";more.IsEnabled=true;}}}
            sort.Click+=async(_,_)=>{if(controller.Loading||ct.IsCancellationRequested)return;try{await controller.ChangeSortAsync(controller.Sort==ReplySort.Hot?ReplySort.Time:ReplySort.Hot,ct);if(!ct.IsCancellationRequested)Refresh();}catch(OperationCanceledException){}catch(Exception ex){Report(ex);}};
            more.Click+=async(_,_)=>await Load();comments.ContainerContentChanging+=(sender,args)=>{if(!args.InRecycleQueue&&args.ItemIndex>=controller.Items.Count-2)_=Load();};await Load(true);
        }
        catch(OperationCanceledException){}catch(Exception ex){if(!ct.IsCancellationRequested){info.Children.Clear();info.Children.Add(Text(Friendly(ex)));info.Children.Add(AsyncButton("重试",()=>ShowMusicDetailAsync(id,false)));}}
    }
    private async Task ShowMusicVideosAsync(string id,string title,bool remember=true)
    {
        BeginSourceRoute("相关视频",remember);_restoreSourcePage=()=>ShowMusicVideosAsync(id,title,false);var ct=_pageLoad.Token;
        var panel=MemberExtraPage(title,out var status,out var refresh,out var list,out var more);more.Visibility=Visibility.Collapsed;list.ItemTemplate=(DataTemplate)Root.Resources["HorizontalVideoTemplate"];bool loading=false;
        async Task Load(){if(loading||ct.IsCancellationRequested)return;loading=true;refresh.IsEnabled=false;try{var data=await _api.MusicRecommendationsAsync(id,ct);ct.ThrowIfCancellationRequested();list.ItemsSource=data;status.Text=data.Length==0?"暂无相关视频":title;}catch(OperationCanceledException){}catch(Exception ex){if(!ct.IsCancellationRequested)status.Text=Friendly(ex);}finally{loading=false;if(!ct.IsCancellationRequested)refresh.IsEnabled=true;}}
        refresh.Click+=async(_,_)=>await Load();list.ItemClick+=async(_,args)=>{if(args.ClickedItem is VideoCard video&&!ct.IsCancellationRequested)await OpenVideoAsync(video);};ShowPage(panel);await Load();
    }
    private async Task ShowPowerRankingAsync(long mid,string name,bool remember=true)
    {
        if(mid<=0)return;BeginSourceRoute(name+"的充电排行榜",remember);_restoreSourcePage=()=>ShowPowerRankingAsync(mid,name,false);var ct=_pageLoad.Token;
        var panel=MemberExtraPage("充电排行榜",out var status,out var refresh,out var list,out var more);more.Visibility=Visibility.Collapsed;
        var header=new StackPanel{Spacing=8};var levels=new ComboBox{HorizontalAlignment=HorizontalAlignment.Stretch,Visibility=Visibility.Collapsed};header.Children.Add(levels);header.Children.Add(AsyncButton("充电",async()=>await Windows.System.Launcher.LaunchUriAsync(new Uri("https://member.bilibili.com/mall/upower-pay?mid="+mid+"&oid="+mid))));list.Header=header;
        PowerLevel[] tabs=[];var generation=0;bool populating=false;var cache=new Dictionary<int,PowerRanking>();
        async Task Load(bool reset=false)
        {
            if(ct.IsCancellationRequested)return;var v=++generation;refresh.IsEnabled=false;var index=levels.SelectedIndex;int? privilege=index>0&&index<tabs.Length?tabs[index].Id:null;var key=privilege??-1;status.Text="加载中…";
            try
            {
                if(reset)cache.Remove(key);if(!cache.TryGetValue(key,out var data)){data=await _api.PowerRankingAsync(mid,privilege,ct);ct.ThrowIfCancellationRequested();if(v!=generation)return;cache[key]=data;}
                if(v!=generation)return;
                if(privilege is null&&data.Levels.Length>1){tabs=data.Levels;populating=true;levels.ItemsSource=tabs.Select(x=>x.Name+" ("+Json.Count(x.Count)+")").ToArray();levels.SelectedIndex=0;levels.Visibility=Visibility.Visible;populating=false;}
                list.Items.Clear();int rank=0;foreach(var item in data.Members)
                {
                    var row=new Grid{Tag=item,ColumnSpacing=10,Padding=new(8)};row.ColumnDefinitions.Add(new(){Width=new(32)});row.ColumnDefinitions.Add(new(){Width=new(40)});row.ColumnDefinitions.Add(new(){Width=new(1,GridUnitType.Star)});row.ColumnDefinitions.Add(new(){Width=GridLength.Auto});
                    var number=Text((++rank).ToString(),16);number.FontWeight=Microsoft.UI.Text.FontWeights.Bold;number.VerticalAlignment=VerticalAlignment.Center;row.Children.Add(number);
                    if(item.Avatar.Length>0){var avatar=new ViewportImage{Url=item.Avatar,Width=38,Height=38,DecodeWidth=76,CornerRadius=new(19)};Grid.SetColumn(avatar,1);row.Children.Add(avatar);}
                    var user=Text(item.Name,14);user.VerticalAlignment=VerticalAlignment.Center;Grid.SetColumn(user,2);row.Children.Add(user);var days=Text(item.Day+" 天",12);days.VerticalAlignment=VerticalAlignment.Center;Grid.SetColumn(days,3);row.Children.Add(days);list.Items.Add(row);
                }
                status.Text=list.Items.Count==0?"暂无充电用户":"充电排行榜";
            }
            catch(OperationCanceledException){}catch(Exception ex){if(v==generation&&!ct.IsCancellationRequested)status.Text=Friendly(ex);}finally{if(v==generation&&!ct.IsCancellationRequested)refresh.IsEnabled=true;}
        }
        levels.SelectionChanged+=async(_,_)=>{if(!populating)await Load();};refresh.Click+=async(_,_)=>await Load(true);list.ItemClick+=async(_,args)=>{if(args.ClickedItem is Grid{Tag:PowerMember item}&&!ct.IsCancellationRequested)await ShowUserAsync(item.Mid);};ShowPage(panel);await Load();
    }
}
