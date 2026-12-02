using System.Collections.ObjectModel;
using System.Text.Json.Nodes;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Media.Imaging;
using PiliPiliNEXT.Core;
using PiliPiliNEXT.Controls;
using PiliPiliNEXT.Services;

namespace PiliPiliNEXT;

public sealed partial class MainWindow
{
    private sealed class TopicRouteState
    {
        internal readonly ObservableCollection<DynamicEntry> Entries=[];
        internal JsonNode? Top;
        internal string Offset="";
        internal int Sort;
        internal bool Ready,HasMore=true;
        internal double ScrollOffset;
        internal List<PgcOption> Sorts=[];
    }
    private TopicRouteState? _activeTopic;
    private async Task ShowRecommendedTopicsAsync(bool remember=true)
    {
        BeginSourceRoute("话题",remember);_restoreSourcePage=()=>ShowRecommendedTopicsAsync(false);var ct=_pageLoad.Token;
        var panel=MemberExtraPage("话题",out var status,out var refresh,out var list,out var more);more.Visibility=Visibility.Collapsed;var loading=false;
        async Task Load()
        {
            if(loading||ct.IsCancellationRequested)return;loading=true;refresh.IsEnabled=false;status.Text="加载中…";
            try
            {
                var data=await _api.RecommendedTopicsAsync(ct);ct.ThrowIfCancellationRequested();list.Items.Clear();
                foreach(var item in data)
                {
                    var row=new StackPanel{Spacing=4,Padding=new(8,6,8,6),Tag=item};
                    row.Children.Add(Text("# "+item.Name,14));var stats=Text(Json.Count(item.Views)+"浏览 · "+Json.Count(item.Discussions)+"讨论",12);stats.Margin=new(23,0,0,0);ThemeBinding.Foreground(stats,"PiliMutedBrush");row.Children.Add(stats);list.Items.Add(row);
                }
                status.Text=data.Length==0?"暂无话题":"";
            }
            catch(OperationCanceledException){}catch(Exception ex){if(!ct.IsCancellationRequested)status.Text=Friendly(ex);}
            finally{loading=false;if(!ct.IsCancellationRequested)refresh.IsEnabled=true;}
        }
        list.ItemClick+=async(_,args)=>{if(args.ClickedItem is StackPanel{Tag:RecommendedTopic item}&&!ct.IsCancellationRequested)await ShowTopicAsync(item.Id.ToString(),item.Name);};
        refresh.Click+=async(_,_)=>await Load();var pull=new RefreshContainer{Content=panel};pull.RefreshRequested+=async(_,args)=>{var deferral=args.GetDeferral();try{await Load();}finally{deferral.Complete();}};ShowPage(pull);await Load();
    }
    // pages/dynamics_topic/view.dart::_buildAppBar,_buildBody and controller.dart::onSort,topicFold.
    private async Task ShowTopicAsync(string id,string title,bool remember=true,TopicRouteState? state=null)
    {
        state??=new();BeginSourceRoute(title,remember);_activeTopic=state;_restoreSourcePage=()=>ShowTopicAsync(id,title,false,state);var ct=_pageLoad.Token;
        var entries=state.Entries;var list=new MasonryFeedView{ItemsSource=entries,ItemTemplate=new TopicTemplateSelector{Card=(DataTemplate)Root.Resources["DynamicPanelTemplate"],Fold=(DataTemplate)Root.Resources["TopicFoldTemplate"]}};list.Masonry.MaximumItemWidth=_store.Backup.Number("smallCardWidth",240)*2;list.Masonry.SingleColumn=!_store.Backup.Bool("dynamicsWaterfallFlow",Root.ActualWidth>Root.ActualHeight);
        var header=new StackPanel{Spacing=10};var hero=new StackPanel{Spacing=8,Padding=new(12,0,12,8)};var heroBackground=new Border{Background=new ImageBrush{ImageSource=new BitmapImage(new Uri("ms-appx:///Assets/topic-header-bg.png")){DecodePixelWidth=1280},Stretch=Stretch.UniformToFill},Child=hero};header.Children.Add(heroBackground);
        var creatorFace=new PersonPicture{Width=28,Height=28};var creatorName=new TextBlock{VerticalAlignment=VerticalAlignment.Center};var creatorRow=new StackPanel{Orientation=Orientation.Horizontal,Spacing=10,Children={creatorFace,creatorName}};var creator=new Button{Content=creatorRow,Background=null,BorderThickness=new(0),Padding=new(0),MinHeight=48,Margin=new(45,0,78,0)};hero.Children.Add(creator);var topicName=new TextBlock{Text=title,FontWeight=Microsoft.UI.Text.FontWeights.Bold,FontSize=16,TextWrapping=TextWrapping.Wrap};hero.Children.Add(topicName);var description=new TextBlock{TextWrapping=TextWrapping.Wrap,IsTextSelectionEnabled=true,Foreground=(Brush)Application.Current.Resources["PiliMutedBrush"]};hero.Children.Add(description);
        var counts=new Grid{ColumnSpacing=10,Margin=new(0,2,0,0)};counts.ColumnDefinitions.Add(new(){Width=new(1,GridUnitType.Star)});counts.ColumnDefinitions.Add(new(){Width=GridLength.Auto});counts.ColumnDefinitions.Add(new(){Width=GridLength.Auto});var reads=new TextBlock{VerticalAlignment=VerticalAlignment.Center,FontSize=13,Foreground=(Brush)Application.Current.Resources["PiliMutedBrush"]};counts.Children.Add(reads);var like=new Button{CornerRadius=new(18)};Grid.SetColumn(like,1);counts.Children.Add(like);var favorite=new Button{CornerRadius=new(18)};Grid.SetColumn(favorite,2);counts.Children.Add(favorite);hero.Children.Add(counts);
        var sorts=new StackPanel{Orientation=Orientation.Horizontal,Spacing=4,Padding=new(12,6,0,6)};var sortSlot=new Border{Child=sorts};header.Children.Add(sortSlot);var error=new Button{Visibility=Visibility.Collapsed,HorizontalAlignment=HorizontalAlignment.Center};header.Children.Add(error);list.Header=header;
        ThemeBinding.Foreground(description,"PiliMutedBrush");ThemeBinding.Foreground(reads,"PiliMutedBrush");
        var offset=state.Offset;var sort=state.Sort;var loading=false;var failed=false;var hasMore=state.HasMore;var generation=0;CancellationTokenSource? request=null;var liked=false;var favored=false;long likes=0,favorites=0;
        void Stats(){void Content(Button button,string glyph,long count){var row=new StackPanel{Orientation=Orientation.Horizontal,Spacing=6};row.Children.Add(new FontIcon{Glyph=glyph,FontFamily=(FontFamily)Application.Current.Resources["PiliMaterialIcons"],FontSize=13});row.Children.Add(new TextBlock{Text=Json.Count(count),FontSize=13});button.Content=row;}Content(like,"\uE8DC",likes);Content(favorite,favored?"\uE838":"\uE83A",favorites);ThemeBinding.Foreground(like,liked?"AccentTextFillColorPrimaryBrush":"TextFillColorPrimaryBrush");ThemeBinding.Foreground(favorite,favored?"AccentTextFillColorPrimaryBrush":"TextFillColorPrimaryBrush");if(state.Top?["top_details"]?["topic_item"] is JsonObject item){item["is_like"]=liked;item["is_fav"]=favored;item["like"]=likes;item["fav"]=favorites;}}
        async Task Top(bool refresh=false)
        {
            try{var data=!refresh&&state.Top is {} cached?cached:await _api.TopicTopAsync(id,ct);ct.ThrowIfCancellationRequested();state.Top=data;var details=data["top_details"];var item=details?["topic_item"];topicName.Text=item.Str("name",title);PageTitle.Text=topicName.Text;description.Text=item.Str("description");reads.Text=Json.Count(item.Long("view"))+"浏览 · "+Json.Count(item.Long("discuss"))+"讨论";var owner=details?["topic_creator"];creatorName.Text=owner.Str("name")+" 发起";creator.Tag=owner.Long("uid");if(Uri.TryCreate(owner.Str("face"),UriKind.Absolute,out var face))creatorFace.ProfilePicture=new BitmapImage(face){DecodePixelWidth=56};liked=item.Bool("is_like");favored=item.Bool("is_fav");likes=item.Long("like");favorites=item.Long("fav");Stats();}
            catch(OperationCanceledException){}catch(Exception ex){if(!ct.IsCancellationRequested){error.Content=Friendly(ex);error.Visibility=Visibility.Visible;}}
        }
        void RenderSorts(){sorts.Children.Clear();foreach(var option in state.Sorts){var selected=int.TryParse(option.Value,out var parsed)?parsed:0;var button=new ToggleButton{Content=option.Label,Tag=selected,IsChecked=sort==selected,Style=(Style)Application.Current.Resources["PiliPillTab"]};button.Click+=async(_,_)=>{sort=selected;state.ScrollOffset=0;foreach(var tab in sorts.Children.OfType<ToggleButton>())tab.IsChecked=(int)tab.Tag==selected;await Load(true);};sorts.Children.Add(button);}}
        async Task Load(bool reset=false,bool folded=false)
        {
            if(ct.IsCancellationRequested||failed&&!reset)return;if(reset)failed=false;
            if(reset){generation++;request?.Cancel();loading=false;offset="";hasMore=true;state.Ready=false;state.Offset="";state.HasMore=true;state.Sort=sort;entries.Clear();}if(loading||!hasMore&&!folded)return;request?.Dispose();request=CancellationTokenSource.CreateLinkedTokenSource(ct);var token=request.Token;var version=generation;loading=true;Busy.IsActive=entries.Count==0;error.Visibility=Visibility.Collapsed;
            try{var page=await _api.TopicFeedAsync(id,offset,sort,token,folded);token.ThrowIfCancellationRequested();if(version!=generation)return;if(folded)foreach(var item in entries.Where(x=>x.Fold.Length>0).ToArray())entries.Remove(item);foreach(var item in page.Entries)if(item.Fold.Length>0||!entries.Any(x=>x.Id==item.Id))entries.Add(item);if(!folded){hasMore=page.HasMore&&page.Offset!=offset;offset=page.Offset;sort=page.Sort;state.HasMore=hasMore;state.Offset=offset;state.Sort=sort;state.Sorts=page.Sorts;state.Ready=true;RenderSorts();}if(entries.Count==0){error.Content="暂无内容，点击重试";error.Visibility=Visibility.Visible;}}
            catch(OperationCanceledException){}catch(Exception ex){if(!token.IsCancellationRequested){failed=true;error.Content=Friendly(ex);error.Visibility=Visibility.Visible;}}finally{if(version==generation){loading=false;if(!ct.IsCancellationRequested)Busy.IsActive=false;}}
        }
        async Task Write(Button button,Func<Task> run){button.IsEnabled=false;try{await run();}catch(OperationCanceledException){}catch(Exception ex){Report(ex);}finally{button.IsEnabled=true;}}
        like.Click+=async(_,_)=>await Write(like,async()=>{await _api.PostAsync("/x/topic/like",new(){["action"]=liked?"cancel_like":"like",["up_mid"]=_store.Backup.Mid(),["topic_id"]=id,["business"]="topic"},ct:ct);ct.ThrowIfCancellationRequested();likes+=liked?-1:1;liked=!liked;Stats();});favorite.Click+=async(_,_)=>await Write(favorite,async()=>{await _api.PostAsync(favored?"/x/topic/fav/sub/cancel":"/x/topic/fav/sub/add",new(){["topic_id"]=id},ct:ct);ct.ThrowIfCancellationRequested();favorites+=favored?-1:1;favored=!favored;Stats();});
        list.ItemInvoked+=async(_,args)=>{if(args is not DynamicEntry item)return;if(item.Fold.Length>0)await Load(folded:true);else if(item.Video is {} video)await OpenVideoAsync(video);else if(item.Id.Length>0)await ShowArticleAsync(item.Id);};list.LoadMoreRequested+=(_,_)=>{if(!loading&&hasMore)_=Load();};
        creator.Click+=async(_,_)=>{if(creator.Tag is long mid&&mid>0)await ShowUserAsync(mid);};
        var refresh=new RefreshContainer{Content=list};refresh.RefreshRequested+=async(_,args)=>{var deferral=args.GetDeferral();try{await Task.WhenAll(Top(true),Load(true));}finally{deferral.Complete();}};error.Click+=async(_,_)=>await Task.WhenAll(Top(true),Load(true));
        var root=new Grid();root.Children.Add(refresh);var pinned=new Border{VerticalAlignment=VerticalAlignment.Top,Background=(Brush)Application.Current.Resources["ApplicationPageBackgroundThemeBrush"],Visibility=Visibility.Collapsed};root.Children.Add(pinned);
        list.Loaded+=(_,_)=>{RestoreNativeScroll(list,state.ScrollOffset,value=>state.ScrollOffset=value,ct);if(FindScroll(list) is {} scroll)scroll.ViewChanged+=(_,_)=>{if(ct.IsCancellationRequested)return;var stick=scroll.VerticalOffset>heroBackground.ActualHeight+10;if(stick&&pinned.Child is null){sortSlot.Height=sorts.ActualHeight;sortSlot.Child=null;pinned.Child=sorts;pinned.Visibility=Visibility.Visible;}else if(!stick&&pinned.Child is not null){pinned.Child=null;sortSlot.Child=sorts;sortSlot.Height=double.NaN;pinned.Visibility=Visibility.Collapsed;}};};
        var joinLabel=new StackPanel{Orientation=Orientation.Horizontal,Spacing=8};joinLabel.Children.Add(new FontIcon{Glyph="\uE81D",FontFamily=(FontFamily)Application.Current.Resources["PiliCustomIcons"],FontSize=20});joinLabel.Children.Add(Text("参与话题"));var join=new Button{Content=joinLabel,CornerRadius=new(16),MinHeight=56,Margin=new(0,0,20,20),HorizontalAlignment=HorizontalAlignment.Right,VerticalAlignment=VerticalAlignment.Bottom,Background=(Brush)Application.Current.Resources["PiliSelectedBrush"]};join.Click+=async(_,_)=>{try{await ComposeTopicAsync(id,topicName.Text,ct);}catch(OperationCanceledException){}catch(Exception ex){Report(ex);}};root.Children.Add(join);
        HeaderActions.Children.Add(IconAction("\uE72D","分享",()=>{var data=new Windows.ApplicationModel.DataTransfer.DataPackage();data.SetText(topicName.Text+" https://m.bilibili.com/topic-detail?topic_id="+id);Windows.ApplicationModel.DataTransfer.Clipboard.SetContent(data);Tip("已复制链接");}));
        RenderSorts();ShowPage(root);await Task.WhenAll(Top(),state.Ready?Task.CompletedTask:Load());
    }
    private async Task ComposeTopicAsync(string id,string name,CancellationToken ct)
    {
        if(!_api.HasMainAccount){Tip("账号未登录");return;}var input=new TextBox{AcceptsReturn=true,TextWrapping=TextWrapping.Wrap,MinHeight=100,PlaceholderText="说点什么吧"};var dialog=new ContentDialog{XamlRoot=Root.XamlRoot,Title="参与话题",Content=input,PrimaryButtonText="发布",CloseButtonText="取消"};if(await dialog.ShowAsync()!=ContentDialogResult.Primary||string.IsNullOrWhiteSpace(input.Text))return;
        await _api.PostJsonAsync("/x/dynamic/feed/create/dyn",new(){["dyn_req"]=new System.Text.Json.Nodes.JsonObject{["content"]=new System.Text.Json.Nodes.JsonObject{["contents"]=new System.Text.Json.Nodes.JsonArray(new System.Text.Json.Nodes.JsonObject{["raw_text"]=input.Text,["type"]=1,["biz_id"]=""})},["scene"]=1,["attach_card"]=null,["upload_id"]=_store.Backup.Mid()+"_"+DateTimeOffset.UtcNow.ToUnixTimeSeconds()+"_"+Random.Shared.Next(1000,10000),["meta"]=new System.Text.Json.Nodes.JsonObject{["app_meta"]=new System.Text.Json.Nodes.JsonObject{["from"]="create.dynamic.web",["mobi_app"]="web"}},["topic"]=new System.Text.Json.Nodes.JsonObject{["id"]=long.Parse(id),["name"]=name,["from_source"]="dyn.web.list",["from_topic_id"]=0}}},ct,query:new(){["platform"]="web",["x-bili-device-req-json"]="{\"platform\": \"web\", \"device\": \"pc\"}",["x-bili-web-req-json"]="{\"spm_id\": \"333.999\"}"});Tip("发布成功");
    }
}
