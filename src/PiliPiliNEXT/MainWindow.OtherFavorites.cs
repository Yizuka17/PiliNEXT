using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using Microsoft.UI.Xaml.Media;
using PiliPiliNEXT.Core;

namespace PiliPiliNEXT;

public sealed partial class MainWindow
{
    private sealed class OtherFavoriteView(OtherFavoritesController controller){internal OtherFavoritesController Controller=controller;internal double Offset;}
    private readonly Dictionary<OtherFavoriteKind,OtherFavoriteView> _otherFavoriteViews=[];
    private OtherFavoritesController? _activeOtherFavorites;
    private CancellationTokenSource? _favoriteChildLoad;
    private bool _publishedNotes;
    private Action<OtherFavorite>? _removeOtherFavorite;
    private void RemoveOtherFavorite_Click(object sender,RoutedEventArgs args){if(sender is FrameworkElement{Tag:OtherFavorite item})_removeOtherFavorite?.Invoke(item);}
    // pages/fav/article, note, topic, cheese: same row placement, separate paging/scroll state.
    private async Task ShowOtherFavoritesAsync(int tab,ContentControl host)
    {
        _activeOtherFavorites?.Cancel();_favoriteChildLoad?.Cancel();_favoriteChildLoad?.Dispose();_favoriteChildLoad=CancellationTokenSource.CreateLinkedTokenSource(_pageLoad.Token);var ct=_favoriteChildLoad.Token;
        var kind=tab switch{3=>OtherFavoriteKind.Article,4=>_publishedNotes?OtherFavoriteKind.PublishedNote:OtherFavoriteKind.PrivateNote,5=>OtherFavoriteKind.Topic,6=>OtherFavoriteKind.Course,_=>throw new ArgumentOutOfRangeException(nameof(tab))};
        if(!_otherFavoriteViews.TryGetValue(kind,out var state)){state=new(new(_api,kind));_otherFavoriteViews[kind]=state;}var controller=state.Controller;_activeOtherFavorites=controller;
        var page=new Grid();page.RowDefinitions.Add(new(){Height=GridLength.Auto});page.RowDefinitions.Add(new(){Height=new(1,GridUnitType.Star)});
        if(tab==4){var tabs=new StackPanel{Orientation=Orientation.Horizontal,Margin=new(8,0,0,0)};foreach(var published in new[]{false,true}){var value=published;var button=new ToggleButton{Content=published?"公开笔记":"未发布笔记",IsChecked=_publishedNotes==published,Style=(Style)Application.Current.Resources["PiliPillTab"]};button.Click+=async(_,_)=>{if(value==_publishedNotes){button.IsChecked=true;return;}_exitLibrarySelection?.Invoke();_publishedNotes=value;await ShowOtherFavoritesAsync(tab,host);};tabs.Children.Add(button);}page.Children.Add(tabs);}
        var grid=new GridView{ItemsSource=controller.Items,SelectionMode=ListViewSelectionMode.None,IsItemClickEnabled=true,HorizontalContentAlignment=HorizontalAlignment.Stretch,ItemTemplate=(DataTemplate)Root.Resources[kind==OtherFavoriteKind.Topic?"FavoriteTopicTemplate":"OtherFavoriteTemplate"],ItemContainerStyle=(Style)Root.Resources["HorizontalFeedItem"],Padding=kind==OtherFavoriteKind.Topic?new(12,12,12,100):new(0,7,0,100)};
        grid.ItemsPanel=(ItemsPanelTemplate)Microsoft.UI.Xaml.Markup.XamlReader.Load("<ItemsPanelTemplate xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation'><ItemsWrapGrid Orientation='Horizontal'/></ItemsPanelTemplate>");
        void Reflow(){if(grid.ItemsPanelRoot is ItemsWrapGrid panel){var topic=kind==OtherFavoriteKind.Topic;var usable=Math.Max(1,grid.ActualWidth-(topic?24:0));var columns=Math.Max(1,Math.Ceiling(usable/(_store.Backup.Number("smallCardWidth",240)*(topic?1:2))));panel.ItemWidth=usable/columns;panel.ItemHeight=topic?42:110;}}
        grid.SizeChanged+=(_,_)=>Reflow();var pull=new RefreshContainer{Content=grid};Grid.SetRow(pull,1);page.Children.Add(pull);
        var empty=new StackPanel{Spacing=10,HorizontalAlignment=HorizontalAlignment.Center,VerticalAlignment=VerticalAlignment.Center};var message=Text("暂无内容");empty.Children.Add(message);var reload=new Button{Content="重新加载",HorizontalAlignment=HorizontalAlignment.Center};empty.Children.Add(reload);Grid.SetRow(empty,1);page.Children.Add(empty);
        var toolbar=new StackPanel{Orientation=Orientation.Horizontal,Spacing=12,Padding=new(12,0,12,0),MinHeight=56,Background=(Brush)Application.Current.Resources["ApplicationPageBackgroundThemeBrush"],HorizontalAlignment=HorizontalAlignment.Stretch,VerticalAlignment=VerticalAlignment.Bottom,Visibility=Visibility.Collapsed};Grid.SetRow(toolbar,1);page.Children.Add(toolbar);var all=new CheckBox{Content="全选",VerticalAlignment=VerticalAlignment.Center};var selecting=false;
        void Update(){all.IsChecked=controller.Items.Count>0&&controller.Selected.Count==controller.Items.Count;}
        void Selection(bool enabled){selecting=enabled;controller.Selected.Clear();foreach(var item in controller.Items)item.IsSelected=false;toolbar.Visibility=enabled?Visibility.Visible:Visibility.Collapsed;_exitLibrarySelection=enabled?()=>Selection(false):null;Update();}
        void Toggle(OtherFavorite item){if(!selecting)Selection(true);if(controller.Selected.Remove(item.Id))item.IsSelected=false;else{controller.Selected.Add(item.Id);item.IsSelected=true;}Update();}
        toolbar.Children.Add(IconAction("\uE711","取消",()=>Selection(false)));toolbar.Children.Add(all);all.Click+=(_,_)=>{var value=all.IsChecked==true;controller.Selected.Clear();foreach(var item in controller.Items){item.IsSelected=value;if(value)controller.Selected.Add(item.Id);}Update();};
        var remove=new Button{Content="删除",VerticalAlignment=VerticalAlignment.Center};toolbar.Children.Add(remove);
        async Task Remove(IEnumerable<OtherFavorite> values,bool notes=false)
        {
            var items=values.ToArray();if(items.Length==0)return;
            if(!await ConfirmLibraryAsync(notes?"删除笔记":kind==OtherFavoriteKind.Course?"确定取消收藏该课堂？":"确定取消收藏？",notes?"确定删除所选笔记？":""))return;
            remove.IsEnabled=false;try{await controller.RemoveAsync(items,ct);if(ct.IsCancellationRequested)return;Selection(false);empty.Visibility=controller.Items.Count==0?Visibility.Visible:Visibility.Collapsed;Tip(notes?"删除成功":"取消收藏成功");}catch(OperationCanceledException){}catch(Exception ex){Report(ex);}finally{remove.IsEnabled=true;}
        }
        remove.Click+=async(_,_)=>await Remove(controller.Items.Where(x=>controller.Selected.Contains(x.Id)),true);_removeOtherFavorite=item=>{_=Remove([item]);};
        OtherFavorite? ItemAt(object origin){if(origin is not DependencyObject element)return null;while(element is not null&&element is not GridViewItem)element=VisualTreeHelper.GetParent(element);return (element as GridViewItem)?.Content as OtherFavorite;}
        void LongPress(OtherFavorite item){if(tab==4){if(!selecting)Toggle(item);}else if(tab==5)_=Remove([item]);else if(tab==6)ShowCoverMenu(item);}
        grid.RightTapped+=(_,args)=>{if(ItemAt(args.OriginalSource) is {} item){LongPress(item);args.Handled=true;}};grid.Holding+=(_,args)=>{if(args.HoldingState==Microsoft.UI.Input.HoldingState.Started&&ItemAt(args.OriginalSource) is {} item){LongPress(item);args.Handled=true;}};
        grid.ItemClick+=async(_,args)=>{if(args.ClickedItem is not OtherFavorite item)return;if(selecting)Toggle(item);else if(tab==3)await ShowArticleAsync(item.Id);else if(tab==5)await ShowTopicAsync(item.Id,item.Title);else if(tab==6)await OpenVideoAsync(new("",0,item.Title,item.Cover,"",0,"","",CourseId:long.Parse(item.Id)));else if(Uri.TryCreate(item.Url,UriKind.Absolute,out var uri)&&uri.Scheme is "https" or "http")ShowNoteWebPage(uri,item.Title);};
        async Task Load(bool reset=false)
        {if(ct.IsCancellationRequested)return;try{if(reset){Selection(false);state.Offset=0;}empty.Visibility=Visibility.Collapsed;Busy.IsActive=controller.Items.Count==0;await controller.LoadAsync(ct,reset);if(ct.IsCancellationRequested)return;message.Text="暂无内容";empty.Visibility=controller.Items.Count==0?Visibility.Visible:Visibility.Collapsed;Update();}catch(OperationCanceledException){}catch(Exception ex){if(!ct.IsCancellationRequested){message.Text=Friendly(ex);empty.Visibility=Visibility.Visible;}}finally{if(!ct.IsCancellationRequested)Busy.IsActive=false;}}
        reload.Click+=async(_,_)=>await Load(true);pull.RefreshRequested+=async(_,args)=>{var deferral=args.GetDeferral();try{await Load(true);}finally{deferral.Complete();}};grid.ContainerContentChanging+=(sender,args)=>{if(!args.InRecycleQueue&&args.ItemIndex==controller.Items.Count-1&&controller.HasMore&&!controller.Loading)_=Load();};
        grid.Loaded+=(_,_)=>{Reflow();if(FindScroll(grid) is {} scroll){scroll.ChangeView(null,state.Offset,null,true);scroll.ViewChanged+=(_,_)=>state.Offset=scroll.VerticalOffset;}};host.Content=page;empty.Visibility=controller.Items.Count==0?Visibility.Visible:Visibility.Collapsed;if(!controller.Ready)await Load();
    }
    private void ShowNoteWebPage(Uri uri,string title,bool remember=true)
    {
        BeginSourceRoute(title,remember);_restoreSourcePage=()=>{ShowNoteWebPage(uri,title,false);return Task.CompletedTask;};var web=new WebView2{Source=uri};_activeNoteWeb=web;ShowPage(web);
    }
    private WebView2? _activeNoteWeb;
    private void ShowCoverMenu(OtherFavorite item)
    {
        var menu=new MenuFlyout();var save=new MenuFlyoutItem{Text="保存封面"};save.Click+=async(_,_)=>{try{if(item.CoverUri is {} uri){var picker=new Windows.Storage.Pickers.FileSavePicker{SuggestedFileName="cover"};WinRT.Interop.InitializeWithWindow.Initialize(picker,WinRT.Interop.WindowNative.GetWindowHandle(this));picker.FileTypeChoices.Add("图片",[".jpg"]);if(await picker.PickSaveFileAsync() is {} file){using var http=new HttpClient();using var response=await http.GetAsync(uri,HttpCompletionOption.ResponseHeadersRead,_pageLoad.Token);response.EnsureSuccessStatusCode();await using var source=await response.Content.ReadAsStreamAsync(_pageLoad.Token);await using var target=await file.OpenStreamForWriteAsync();target.SetLength(0);await source.CopyToAsync(target,_pageLoad.Token);Tip("保存成功");}}}catch(OperationCanceledException){}catch(Exception ex){Report(ex);}};menu.Items.Add(save);menu.ShowAt(PageContent);
    }
}
