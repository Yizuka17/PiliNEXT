using System.Collections.ObjectModel;
using System.Text.Json.Nodes;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Media.Imaging;
using PiliPiliNEXT.Controls;
using PiliPiliNEXT.Core;
using PiliPiliNEXT.Services;
using Windows.ApplicationModel.DataTransfer;

namespace PiliPiliNEXT;

public sealed partial class MainWindow
{
    private sealed class ArticleRouteState
    {
        internal ArticleContent? Content;
        internal List<ArticleBlock>? Blocks;
        internal ReplyController? Replies;
        internal double BodyOffset,ReplyOffset;
    }
    private ArticleRouteState? _activeArticle;
    private async void ArticleLink_Requested(object? sender,string url)
    {try{await OpenContentLinkAsync(url);}catch(OperationCanceledException){}catch(Exception ex){Report(ex);}}
    private void ArticleBlock_Loaded(object sender,RoutedEventArgs args){if(sender is ArticleBlockView view)view.ContentId=_activeArticle?.Content?.Id??"";}
    private async void ArticleVote_Requested(object? sender,long id)
    {try{await ShowVoteDialogAsync(id,"0",_pageLoad.Token);}catch(OperationCanceledException){}catch(Exception ex){Report(ex);}}
    private async void ArticleUnknownCard_Requested(object? sender,string id)
    {
        if(!long.TryParse(id,out var number))return;var ct=_pageLoad.Token;
        try{var dialog=new ContentDialog{XamlRoot=Root.XamlRoot,PrimaryButtonText="视频",SecondaryButtonText="动态/专栏",CloseButtonText="取消"};var choice=await dialog.ShowAsync();ct.ThrowIfCancellationRequested();if(choice==ContentDialogResult.Primary)await OpenVideoAsync(new("",number,"","","",0,"",""));else if(choice==ContentDialogResult.Secondary){var entry=await _api.DynamicDetailAsync(id,ct);ct.ThrowIfCancellationRequested();if(entry.CommentType==12)await ShowArticleAsync(id);else await ShowDynamicDetailAsync(entry);}}
        catch(OperationCanceledException){}catch(Exception ex){Report(ex);}
    }
    private async Task OpenContentLinkAsync(string url)
    {
        var route=ContentRoute.Parse(url);var ct=_pageLoad.Token;long Number()=>long.TryParse(route.Id,out var number)?number:0;
        switch(route.Kind)
        {
            case ContentRouteKind.Root:_routes.Clear();await NavigateAsync("首页",false);return;
            case ContentRouteKind.Video:await OpenVideoAsync(new(route.Bvid,Number(),"","","",0,"","",Cid:route.Cid),part:route.Part,progressSeconds:route.ProgressMilliseconds/1000d);return;
            case ContentRouteKind.Season:case ContentRouteKind.Episode:case ContentRouteKind.Course:await OpenVideoAsync(new("",0,"","","",0,"","",SeasonId:route.Kind==ContentRouteKind.Season?Number():0,EpisodeId:route.Kind==ContentRouteKind.Episode?Number():0,CourseId:route.Kind==ContentRouteKind.Course?Number():0),progressSeconds:route.ProgressMilliseconds/1000d);return;
            case ContentRouteKind.Member:if(Number()>0)await ShowUserAsync(Number());return;
            case ContentRouteKind.Live:await OpenVideoAsync(new("",0,"","","",0,"","",RoomId:Number()));return;
            case ContentRouteKind.Dynamic:var entry=await _api.DynamicDetailAsync(route.Id,ct,route.ResourceId);ct.ThrowIfCancellationRequested();if(entry.CommentType==12)await ShowArticleAsync(entry.Id);else await ShowDynamicDetailAsync(entry,route.CommentRoot is >0);return;
            case ContentRouteKind.Article:await ShowArticleAsync(route.Id,true);return;
            case ContentRouteKind.ArticleCollection:await ShowArticleCollectionAsync(Number());return;
            case ContentRouteKind.MusicDetail:await ShowMusicDetailAsync(route.Id);return;
            case ContentRouteKind.Match:await ShowMatchInfoAsync(Number());return;
            case ContentRouteKind.Bubble:await ShowBubbleAsync(Number());return;
            case ContentRouteKind.Topic:await ShowTopicAsync(route.Id,"");return;
            case ContentRouteKind.Vote:await ShowVoteDialogAsync(Number(),"0",ct);return;
            case ContentRouteKind.Search:if(route.Id.Length==0)await ShowSearchAsync();else{RememberRoute();SaveFeedState();_keyword=route.Id;SearchBox.Text=route.Id;await NavigateAsync("搜索",false,false);}return;
            case ContentRouteKind.Favorites:_requestedFavoriteTab=route.FavoriteTab;await NavigateAsync("收藏");return;
            case ContentRouteKind.FavoriteFolder:BeginSourceRoute("收藏内容");_folder=Number();await ShowLibraryAsync(new(LibraryKind.Favorite,_folder));return;
            case ContentRouteKind.History:await NavigateAsync("历史记录");return;
            case ContentRouteKind.Ranking:await ShowLinkedRankAsync();return;
            case ContentRouteKind.LiveArea:await ShowLinkedLiveAreaAsync();return;
            case ContentRouteKind.Downloads:await ShowDownloadsAsync();return;
            case ContentRouteKind.Login:await ShowQrAsync();return;
            case ContentRouteKind.Unknown:return;
        }
        if(!Uri.TryCreate(route.Url,UriKind.Absolute,out var uri)||uri.Scheme is not("http" or "https"))return;var host=uri.Host.ToLowerInvariant();
        if(host.EndsWith(".hdslb.com")&&uri.AbsolutePath.EndsWith(".jpg",StringComparison.OrdinalIgnoreCase)||host.EndsWith(".hdslb.com")&&uri.AbsolutePath.EndsWith(".png",StringComparison.OrdinalIgnoreCase))
        {var image=new Image{Source=new BitmapImage(uri){DecodePixelWidth=1600},Stretch=Stretch.Uniform,MaxHeight=Math.Max(240,Root.ActualHeight-200)};await new ContentDialog{XamlRoot=Root.XamlRoot,Content=image,CloseButtonText="关闭"}.ShowAsync();return;}
        if(_store.Backup.Bool("openInBrowser"))await Windows.System.Launcher.LaunchUriAsync(uri);else ShowNoteWebPage(uri,"");
    }
    // pages/article/view.dart::_buildPage,_buildContent,_buildAuthor: 60/40 content/reply split.
    private async Task ShowArticleAsync(string id,bool read=false,bool remember=true,ArticleRouteState? state=null)
    {
        state??=new();BeginSourceRoute("专栏",remember);_activeArticle=state;PageTitle.Text="";_restoreSourcePage=()=>ShowArticleAsync(id,read,false,state);var ct=_pageLoad.Token;Busy.IsActive=true;
        try
        {
            var article=state.Content??await _api.ArticleAsync(id,read,ct);ct.ThrowIfCancellationRequested();state.Content=article;var url=article.IsLegacy?"https://www.bilibili.com/read/cv"+article.Id:"https://www.bilibili.com/opus/"+article.Id;
            if(state.Blocks is null)
            {
                var original=article.Blocks.ToList();
                if(article.Blocked.Length>0)original.Add(new ArticleBlock(new JsonObject{["para_type"]=1,["text"]=new JsonObject{["nodes"]=new JsonArray(new JsonObject{["word"]=new JsonObject{["words"]=article.Blocked}})}}));
                if(article.Html.Length>0&&article.Blocks.Count==0){var parsed=await Task.Run(()=>ArticleHtml.Parse(article.Html),ct);ct.ThrowIfCancellationRequested();original.AddRange(parsed);}state.Blocks=original;
            }
            var page=new Grid();page.RowDefinitions.Add(new(){Height=new(1,GridUnitType.Star)});page.RowDefinitions.Add(new(){Height=GridLength.Auto});page.ColumnDefinitions.Add(new(){Width=new(6,GridUnitType.Star)});page.ColumnDefinitions.Add(new(){Width=new(4,GridUnitType.Star)});
            var body=new ObservableCollection<object>(state.Blocks);var controller=state.Replies??=new(_api,article.CommentId,article.CommentType,PreferredReplySort());var replies=controller.Items;var blocks=new ListView{ItemsSource=body,SelectionMode=ListViewSelectionMode.None,HorizontalContentAlignment=HorizontalAlignment.Stretch,Padding=new(12,8,12,100),ItemTemplateSelector=new ArticleTemplateSelector{Paragraph=(DataTemplate)Root.Resources["ArticleBlockTemplate"],Comment=(DataTemplate)Root.Resources["SourceReplyTemplate"]}};
            var style=new Style(typeof(ListViewItem));style.Setters.Add(new Setter(Control.HorizontalContentAlignmentProperty,HorizontalAlignment.Stretch));style.Setters.Add(new Setter(Control.PaddingProperty,new Thickness(0)));style.Setters.Add(new Setter(Control.IsTabStopProperty,false));blocks.ItemContainerStyle=style;page.Children.Add(blocks);
            var heading=new StackPanel{Spacing=12,Margin=new(0,0,0,12)};if(article.Title.Length>0)heading.Children.Add(new TextBlock{Text=article.Title,FontSize=17,FontWeight=Microsoft.UI.Text.FontWeights.Bold,TextWrapping=TextWrapping.Wrap});
            var authorRow=new StackPanel{Orientation=Orientation.Horizontal,Spacing=12};var avatar=new PersonPicture{Width=40,Height=40};if(Uri.TryCreate(article.Face,UriKind.Absolute,out var face))avatar.ProfilePicture=new BitmapImage(face){DecodePixelWidth=80};authorRow.Children.Add(avatar);var author=new Button{Content=article.Author,Padding=new(0),BorderThickness=new(0),Background=null};author.Click+=async(_,_)=>await ShowUserAsync(article.AuthorId);authorRow.Children.Add(author);var dateLabel=new TextBlock{Text=article.Date,VerticalAlignment=VerticalAlignment.Center,FontSize=12};ThemeBinding.Foreground(dateLabel,"PiliMutedBrush");authorRow.Children.Add(dateLabel);heading.Children.Add(authorRow);if(article.ShowHeader)blocks.Header=heading;
            var comments=new ListView{ItemsSource=replies,Header="评论",SelectionMode=ListViewSelectionMode.None,ItemTemplate=(DataTemplate)Root.Resources["SourceReplyTemplate"],HorizontalContentAlignment=HorizontalAlignment.Stretch,Padding=new(12,8,12,100)};Grid.SetColumn(comments,1);page.Children.Add(comments);
            var loading=false;var failed=false;var portrait=false;var context=BindReplies(controller,ct,1,comments);blocks.Tag=context;
            var storedRatio=_store.Backup.Settings["dynamicDetailRatio"] as JsonArray;var contentRatio=storedRatio?.FirstOrDefault() is {} ratio&&double.TryParse(ratio.ToString(),out var parsedRatio)&&double.IsFinite(parsedRatio)?Math.Clamp(parsedRatio,10,90):60;
            var ratioButton=IconAction("\uE7B5","页面比例调节",()=>{});var ratioSlider=new Slider{Minimum=1,Maximum=100,Value=contentRatio,Width=Math.Max(200,Root.ActualWidth/4)};var ratioFlyout=new Flyout{Content=ratioSlider};ratioButton.Flyout=ratioFlyout;
            var replyHeading=new ArticleBlock(new JsonObject{["para_type"]=8,["heading"]=new JsonObject{["nodes"]=new JsonArray(new JsonObject{["word"]=new JsonObject{["words"]="评论"}})}});
            void SyncArticleReplies(object? sender,System.Collections.Specialized.NotifyCollectionChangedEventArgs e)
            {
                if(!portrait||ct.IsCancellationRequested)return;var offset=body.IndexOf(replyHeading)+1;if(offset<=0)return;
                if(e.Action==System.Collections.Specialized.NotifyCollectionChangedAction.Add&&e.NewItems is {} added){for(var i=0;i<added.Count;i++)body.Insert(offset+e.NewStartingIndex+i,added[i]!);}
                else if(e.Action==System.Collections.Specialized.NotifyCollectionChangedAction.Remove&&e.OldItems is {} removed){for(var i=0;i<removed.Count;i++)body.RemoveAt(offset+e.OldStartingIndex);}
                else if(e.Action==System.Collections.Specialized.NotifyCollectionChangedAction.Replace&&e.NewItems is {} changed){for(var i=0;i<changed.Count;i++)body[offset+e.NewStartingIndex+i]=changed[i]!;}
                else{while(body.Count>offset)body.RemoveAt(body.Count-1);foreach(var item in replies)body.Add(item);}
            }
            replies.CollectionChanged+=SyncArticleReplies;ct.Register(()=>replies.CollectionChanged-=SyncArticleReplies);
            var replyHeader=new StackPanel{Spacing=4};var countLabel=Text("评论");var sortButton=new Button{Content="按热度"};var retry=new Button{Content="重新加载",Visibility=Visibility.Collapsed};replyHeader.Children.Add(countLabel);replyHeader.Children.Add(sortButton);replyHeader.Children.Add(retry);comments.Header=replyHeader;
            void RefreshReplyHeader(){countLabel.Text=controller.LastPage is {} last?"评论 "+Json.Count(last.Subject.Count):"评论";sortButton.Content=controller.LastPage?.Subject.Title=="精选评论"?"精选评论":controller.Sort==ReplySort.Hot?"按热度":"按时间";sortButton.IsEnabled=controller.LastPage?.Subject.Title!="精选评论";}
            context.RefreshHeader=RefreshReplyHeader;
            async Task LoadComments(bool reset=false)
            {
                if(ct.IsCancellationRequested||loading||!reset&&(failed||!controller.HasMore)||article.CommentId<=0)return;loading=true;failed=false;retry.Visibility=Visibility.Collapsed;
                try{await controller.LoadAsync(ct,reset);ct.ThrowIfCancellationRequested();RefreshReplyHeader();}
                catch(OperationCanceledException){}catch(Exception ex){if(!ct.IsCancellationRequested){failed=true;retry.Visibility=Visibility.Visible;Report(ex);}}finally{loading=false;}
            }
            retry.Click+=async(_,_)=>await LoadComments(true);
            sortButton.Click+=async(_,_)=>{if(loading||controller.Loading||controller.LastPage?.Subject.Title=="精选评论")return;loading=true;try{await controller.ChangeSortAsync(controller.Sort==ReplySort.Hot?ReplySort.Time:ReplySort.Hot,ct);if(!ct.IsCancellationRequested){failed=false;RefreshReplyHeader();}}catch(OperationCanceledException){}catch(Exception ex){if(!ct.IsCancellationRequested){failed=true;retry.Visibility=Visibility.Visible;Report(ex);}}finally{loading=false;}};

            void Layout(){var narrow=page.ActualWidth<720||Root.ActualHeight>Root.ActualWidth;page.ColumnDefinitions[0].Width=new(narrow?1:contentRatio,GridUnitType.Star);page.ColumnDefinitions[1].Width=narrow?new(0):new(100-contentRatio,GridUnitType.Star);comments.Visibility=narrow?Visibility.Collapsed:Visibility.Visible;ratioButton.Visibility=narrow?Visibility.Collapsed:Visibility.Visible;if(portrait==narrow)return;portrait=narrow;if(narrow){body.Add(replyHeading);foreach(var item in replies)body.Add(item);}else{body.Remove(replyHeading);foreach(var item in body.OfType<ReplyEntry>().ToArray())body.Remove(item);}}
            ratioSlider.ValueChanged+=(_,args)=>{if(args.NewValue is >=10 and <=90){contentRatio=Math.Round(args.NewValue,2);Layout();}};void SaveRatio(){_store.Backup.Settings["dynamicDetailRatio"]=new JsonArray(contentRatio,100-contentRatio);_store.Save();}ratioFlyout.Closed+=(_,_)=>SaveRatio();
            page.SizeChanged+=(_,_)=>Layout();blocks.ContainerContentChanging+=(sender,args)=>{if(!args.InRecycleQueue&&args.ItemIndex>=body.Count-2&&portrait)_=LoadComments();};comments.ContainerContentChanging+=(sender,args)=>{if(!args.InRecycleQueue&&args.ItemIndex>=replies.Count-2)_=LoadComments();};
            var actions=new Grid{Visibility=_store.Backup.Bool("showDynActionBar",true)?Visibility.Visible:Visibility.Collapsed,Background=(Brush)Application.Current.Resources["ApplicationPageBackgroundThemeBrush"]};Grid.SetRow(actions,1);Grid.SetColumnSpan(actions,2);page.Children.Add(actions);
            var stats=article.Stats;var liked=stats["like"].Bool("status");var favorite=stats["favorite"].Bool("status");
            Button Action(int column,string label,Func<Task> run){actions.ColumnDefinitions.Add(new(){Width=new(1,GridUnitType.Star)});var button=new Button{Content=label,HorizontalAlignment=HorizontalAlignment.Stretch,MinHeight=48,Background=null,BorderThickness=new(0)};Grid.SetColumn(button,column);actions.Children.Add(button);button.Click+=async(_,_)=>{button.IsEnabled=false;try{await run();}catch(OperationCanceledException){}catch(Exception ex){Report(ex);}finally{button.IsEnabled=true;}};return button;}
            long Stat(string key)=>stats[key].Long("count");
            void SaveStat(string key,long count,bool selected){if(stats[key] is JsonObject value){value["count"]=Math.Max(0,count);value["status"]=selected;}}
            void Label(Button button,string glyph,string name,long count,bool selected=false){var label=name switch{"forward"=>"转发","favorite"=>"收藏","comment"=>"评论",_=>"点赞"};var row=new StackPanel{Orientation=Orientation.Horizontal,Spacing=8,HorizontalAlignment=HorizontalAlignment.Center};row.Children.Add(new FontIcon{Glyph=glyph,FontSize=16});row.Children.Add(new TextBlock{Text=stats[name] is null?label:Json.Count(count),FontSize=13});button.Content=row;ThemeBinding.Foreground(button,selected?"AccentTextFillColorPrimaryBrush":"PiliMutedBrush");Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(button,label+" "+count);}
            var forwardCount=Stat("forward");var favoriteCount=Stat("favorite");var likeCount=Stat("like");
            var forwardButton=Action(0,"转发",async()=>await ComposeRepostAsync(article.DynamicId,ct));Label(forwardButton,"\uE72D","forward",forwardCount);
            Button? favButton=null;favButton=Action(1,"收藏",async()=>{if(article.IsLegacy)await _api.PostAsync(favorite?"/x/article/favorites/del":"/x/article/favorites/add",new(){["id"]=article.CommentId.ToString()},ct:ct);else await _api.ArticleFavoriteAsync(article.Id,!favorite,ct);ct.ThrowIfCancellationRequested();favoriteCount+=favorite?-1:1;favorite=!favorite;SaveStat("favorite",favoriteCount,favorite);Label(favButton!,"\uE734","favorite",favoriteCount,favorite);});Label(favButton,"\uE734","favorite",favoriteCount,favorite);favButton.IsEnabled=stats["favorite"] is not null;
            var commentButton=Action(2,"评论",()=>{if(portrait)blocks.ScrollIntoView(replyHeading);else{comments.Focus(FocusState.Programmatic);FindScroll(comments)?.ChangeView(null,0,null);}return Task.CompletedTask;});Label(commentButton,"\uE8F2","comment",Stat("comment"));
            Button? likeButton=null;likeButton=Action(3,"点赞",async()=>{await _api.DynamicLikeAsync(article.DynamicId,!liked,ct);ct.ThrowIfCancellationRequested();likeCount+=liked?-1:1;liked=!liked;SaveStat("like",likeCount,liked);Label(likeButton!,"\uE8E1","like",likeCount,liked);});Label(likeButton,"\uE8E1","like",likeCount,liked);
            var compose=IconAction("\uE70F","写评论",async()=>await ComposeSourceReplyAsync(context));compose.Width=compose.Height=56;compose.CornerRadius=new(16);compose.Background=(Brush)Application.Current.Resources["PiliSelectedBrush"];compose.HorizontalAlignment=HorizontalAlignment.Right;compose.VerticalAlignment=VerticalAlignment.Bottom;compose.Margin=new(0,0,20,20);Grid.SetColumnSpan(compose,2);page.Children.Add(compose);
            blocks.Loaded+=(_,_)=>{RestoreNativeScroll(blocks,state.BodyOffset,value=>{state.BodyOffset=value;PageTitle.Text=value>42?article.Title:"";},ct);};comments.Loaded+=(_,_)=>RestoreNativeScroll(comments,state.ReplyOffset,value=>state.ReplyOffset=value,ct);
            HeaderActions.Children.Add(ratioButton);HeaderActions.Children.Add(IconAction("\uE774","浏览器打开",()=>ShowNoteWebPage(new(url),article.Title)));HeaderActions.Children.Add(IconAction("\uE8C8","复制链接",()=>{var data=new DataPackage();data.SetText(url);Clipboard.SetContent(data);Tip("已复制链接");}));
            _replySheetHost=page;_replyMainCompose=compose;ShowPage(page);Layout();if(!controller.Ready)await LoadComments();else RefreshReplyHeader();
        }
        catch(OperationCanceledException){}catch(Exception ex){if(!ct.IsCancellationRequested){var error=new StackPanel{Spacing=12,Padding=new(24)};error.Children.Add(Text(Friendly(ex)));var retry=new Button{Content="重试"};retry.Click+=async(_,_)=>await ShowArticleAsync(id,read,false);error.Children.Add(retry);ShowPage(error);}}finally{if(!ct.IsCancellationRequested)Busy.IsActive=false;}
    }
    private async Task ComposeCommentAsync(long id,int type,CancellationToken ct)
    {var input=new TextBox{AcceptsReturn=true,TextWrapping=TextWrapping.Wrap,MinHeight=100,PlaceholderText="发一条友善的评论"};var dialog=new ContentDialog{XamlRoot=Root.XamlRoot,Title="发表评论",Content=input,PrimaryButtonText="发送",CloseButtonText="取消"};if(await dialog.ShowAsync()!=ContentDialogResult.Primary||string.IsNullOrWhiteSpace(input.Text))return;await _api.PostAsync("/x/v2/reply/add",new(){["oid"]=id.ToString(),["type"]=type.ToString(),["message"]=input.Text,["plat"]="1"},ct:ct);Tip("发送成功");}
    private async Task ComposeRepostAsync(string id,CancellationToken ct)
    {
        if(id.Length==0)return;var input=new TextBox{AcceptsReturn=true,TextWrapping=TextWrapping.Wrap,MinHeight=100,PlaceholderText="说点什么吧"};var dialog=new ContentDialog{XamlRoot=Root.XamlRoot,Title="转发动态",Content=input,PrimaryButtonText="转发",CloseButtonText="取消"};if(await dialog.ShowAsync()!=ContentDialogResult.Primary)return;
        await _api.PostJsonAsync("/x/dynamic/feed/create/dyn",new(){["dyn_req"]=new JsonObject{["content"]=new JsonObject{["contents"]=new JsonArray(new JsonObject{["raw_text"]=input.Text.Length>0?input.Text:"转发动态",["type"]=1,["biz_id"]=""})},["scene"]=4,["attach_card"]=null,["upload_id"]=_store.Backup.Mid()+"_"+DateTimeOffset.UtcNow.ToUnixTimeSeconds()+"_"+Random.Shared.Next(1000,10000),["meta"]=new JsonObject{["app_meta"]=new JsonObject{["from"]="create.dynamic.web",["mobi_app"]="web"}}},["web_repost_src"]=new JsonObject{["dyn_id_str"]=id}},ct,query:new(){["platform"]="web",["x-bili-device-req-json"]="{\"platform\": \"web\", \"device\": \"pc\"}",["x-bili-web-req-json"]="{\"spm_id\": \"333.999\"}"});Tip("转发成功");
    }
}
