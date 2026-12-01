using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Media.Imaging;
using PiliPiliNEXT.Core;
using Windows.Storage.Pickers;
using WinRT.Interop;

namespace PiliPiliNEXT;

public sealed partial class MainWindow
{
    // pages/fav_create/view.dart::_getFolderInfo,_buildBody,_pickImg.
    private async Task ShowFavoriteEditorAsync(long? id=null)
    {
        BeginSourceRoute(id is null?"创建":"编辑");var ct=_pageLoad.Token;
        var folder=new FavoriteFolder(0,"","","",2);Busy.IsActive=true;
        try{if(id is long mediaId)folder=await _api.FavoriteFolderAsync(mediaId,ct);}catch(Exception ex){if(!ct.IsCancellationRequested)Report(ex);return;}finally{if(!ct.IsCancellationRequested)Busy.IsActive=false;}
        if(ct.IsCancellationRequested)return;
        var body=new StackPanel{Spacing=12,Padding=new(0,0,0,25)};
        var title=new TextBox{Text=folder.Title,PlaceholderText="名称",MaxLength=40,IsReadOnly=id is not null&&folder.IsDefault,FontSize=14,BorderThickness=new(0),Background=null};
        var intro=new TextBox{Text=folder.Intro,PlaceholderText="可填写简介",AcceptsReturn=true,MinHeight=140,MaxLength=400,FontSize=14,TextWrapping=TextWrapping.Wrap,BorderThickness=new(0),Background=null};
        var cover=folder.Cover;var preview=new Image{Width=88,Height=55,Stretch=Stretch.UniformToFill};
        void UpdateCover(){preview.Source=Uri.TryCreate(cover,UriKind.Absolute,out var uri)?new BitmapImage(uri){DecodePixelWidth=176}:null;preview.Visibility=preview.Source is null?Visibility.Collapsed:Visibility.Visible;}UpdateCover();
        Grid Row(string label,FrameworkElement field){var row=new Grid{Padding=new(16,8,16,8),ColumnSpacing=10,Background=(Brush)Application.Current.Resources["PiliCardBrush"]};row.ColumnDefinitions.Add(new(){Width=new(55)});row.ColumnDefinitions.Add(new(){Width=new(1,GridUnitType.Star)});row.Children.Add(new TextBlock{Text=label,FontSize=14,VerticalAlignment=VerticalAlignment.Center});Grid.SetColumn(field,1);row.Children.Add(field);return row;}
        if(id is null||!folder.IsDefault)
        {
            var coverAction=new Button{HorizontalContentAlignment=HorizontalAlignment.Stretch,Content=Row("封面",preview),Padding=new(0),BorderThickness=new(0),HorizontalAlignment=HorizontalAlignment.Stretch};
            async Task Pick()
            {
                var picker=new FileOpenPicker();InitializeWithWindow.Initialize(picker,WindowNative.GetWindowHandle(this));foreach(var extension in new[]{".jpg",".jpeg",".png",".webp"})picker.FileTypeFilter.Add(extension);
                var file=await picker.PickSingleFileAsync();if(file is null||ct.IsCancellationRequested)return;
                coverAction.IsEnabled=false;try{await using var stream=await file.OpenStreamForReadAsync();var uploaded=await _api.UploadFavoriteCoverAsync(stream,file.Name,ct);if(!ct.IsCancellationRequested){cover=uploaded;UpdateCover();}}catch(Exception ex){Report(ex);}finally{coverAction.IsEnabled=true;}
            }
            coverAction.Click+=async(_,_)=>
            {
                if(cover.Length==0){await Pick();return;}
                var options=new MenuFlyout();var replace=new MenuFlyoutItem{Text="替换封面"};replace.Click+=async(_,_)=>await Pick();options.Items.Add(replace);var remove=new MenuFlyoutItem{Text="移除封面"};remove.Click+=(_,_)=>{cover="";UpdateCover();};options.Items.Add(remove);options.ShowAt(coverAction);
            };body.Children.Add(coverAction);
        }
        body.Children.Add(Row("*名称",title));if(id is null||!folder.IsDefault)body.Children.Add(Row("简介",intro));
        var isPublic=new ToggleSwitch{IsOn=folder.IsPublic,HorizontalAlignment=HorizontalAlignment.Right,OnContent="",OffContent=""};body.Children.Add(Row("公开",isPublic));
        var finish=new Button{Content="完成",Margin=new(0,0,16,0)};finish.Click+=async(_,_)=>
        {
            finish.IsEnabled=false;
            try{await _api.SaveFavoriteFolderAsync(folder with{Title=title.Text,Intro=intro.Text,Cover=cover,Attr=isPublic.IsOn?folder.Attr&~1:folder.Attr|1},id is null,ct);InvalidateLibrary(LibraryKind.Folders);InvalidateLibrary(LibraryKind.Favorite);await ReturnToSourceRouteAsync();Tip(id is null?"创建成功":"编辑成功");}
            catch(Exception ex){Report(ex);}finally{finish.IsEnabled=true;}
        };HeaderActions.Children.Add(finish);ShowPage(Scroller(body));title.Loaded+=(_,_)=>title.Focus(FocusState.Programmatic);
    }
    private async Task ReturnToSourceRouteAsync()
    {if(_routes.TryPop(out var state)){SaveFeedState();_feed=state.Feed;_keyword=state.Keyword;_folder=state.Folder;if(state.Restore is {} restore)await restore();else await NavigateAsync(state.Section,false,false);}else await NavigateAsync(_mainSection,false);}
    // pages/fav_folder_sort/view.dart and pages/fav_sort/view.dart: reorder draft; save on 完成.
    private Task ShowFavoriteSortAsync(LibraryController controller)
    {
        var query=controller.Query;var folders=query.Kind==LibraryKind.Folders;
        if(folders&&controller.HasMore){Tip("加载全部收藏夹再排序");return Task.CompletedTask;}
        if(!folders&&controller.Total>1000){Tip("内容太多啦！超过1000不支持排序");return Task.CompletedTask;}
        if(controller.Entries.Count==0)return Task.CompletedTask;
        BeginSourceRoute(folders?"收藏夹排序":"排序: "+PageTitle.Text);var ct=_pageLoad.Token;
        var draft=new FavoriteOrderDraft(controller.Entries,folders);draft.DefaultMoveRejected+=()=>Tip("默认收藏夹不支持排序");
        var list=new ListView{ItemsSource=draft.Items,ItemTemplate=(DataTemplate)Root.Resources["LibraryTemplate"],CanDragItems=true,CanReorderItems=true,AllowDrop=true,ReorderMode=ListViewReorderMode.Enabled,SelectionMode=ListViewSelectionMode.Single,HorizontalContentAlignment=HorizontalAlignment.Stretch};
        list.DragItemsStarting+=(_,args)=>{if(folders&&args.Items.OfType<LibraryEntry>().Any(x=>x.Key==draft.Items[0].Key)){args.Cancel=true;Tip("默认收藏夹不支持排序");}};
        var layout=new Grid();layout.RowDefinitions.Add(new(){Height=new(1,GridUnitType.Star)});layout.RowDefinitions.Add(new(){Height=GridLength.Auto});layout.Children.Add(list);
        var controls=new StackPanel{Orientation=Orientation.Horizontal,Spacing=8,Padding=new(12)};Grid.SetRow(controls,1);layout.Children.Add(controls);
        foreach(var (text,delta) in new[]{("上移",-1),("下移",1)}){var direction=delta;var move=new Button{Content=text};move.Click+=(_,_)=>{var index=list.SelectedIndex;var target=index+direction;if(index<0||target<0||target>=draft.Items.Count)return;draft.Items.Move(index,target);list.SelectedIndex=target;};controls.Children.Add(move);}
        if(!folders){var more=new Button{Content="加载更多"};more.Click+=async(_,_)=>{try{var count=controller.Entries.Count;await controller.LoadMoreAsync(ct);foreach(var entry in controller.Entries.Skip(count))draft.Items.Add(entry);more.IsEnabled=controller.HasMore;}catch(Exception ex){Report(ex);}};controls.Children.Add(more);}
        var finish=new Button{Content="完成",Margin=new(0,0,16,0)};finish.Click+=async(_,_)=>
        {
            finish.IsEnabled=false;
            try{if(draft.Dirty){if(folders)await _api.SortFavoriteFoldersAsync(draft.Items.Select(x=>x.Folder),ct);else await _api.SortFavoriteResourcesAsync(query.Folder,draft.Moves,ct);InvalidateLibrary(query.Kind);}await ReturnToSourceRouteAsync();Tip("排序完成");}
            catch(Exception ex){Report(ex);}finally{finish.IsEnabled=true;}
        };HeaderActions.Children.Add(finish);ShowPage(layout);return Task.CompletedTask;
    }
}
