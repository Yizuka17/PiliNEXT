using System.Runtime.CompilerServices;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using PiliPiliNEXT.Controls;
using PiliPiliNEXT.Core;
using PiliPiliNEXT.Services;

namespace PiliPiliNEXT;

public sealed partial class MainWindow
{
    private sealed record ReplyViewContext(ReplyController Controller,CancellationToken Token,int Level=1,ListView? List=null){public Action? RefreshHeader{get;set;}}
    private readonly ConditionalWeakTable<ReplyItemView,ReplyViewContext> _replyViews=new();
    private readonly List<WeakReference<ReplyController>> _replyControllers=[];
    private ReplyViewContext? _activeReplies;
    private Grid? _replySheetHost;
    private UIElement? _replyMainCompose;
    private Action? _closeReplySheet;
    private readonly Dictionary<(long Oid,int Type,long Root,long Parent),string> _replyDrafts=[];
    private void ClearReplySurface()
    {
        while(_closeReplySheet is {} close)close();_replySheetHost=null;_replyMainCompose=null;_activeReplies=null;
    }
    private ReplySort PreferredReplySort(bool child=false)=>_store.Backup.Number(child?"reply2SortType":"replySortType",child?0:1)==0?ReplySort.Time:ReplySort.Hot;
    private ReplyViewContext BindReplies(ReplyController controller,CancellationToken token,int level=1,ListView? list=null)
    {
        _replyControllers.RemoveAll(x=>!x.TryGetTarget(out _));if(!_replyControllers.Any(x=>x.TryGetTarget(out var current)&&ReferenceEquals(current,controller)))_replyControllers.Add(new(controller));
        var context=new ReplyViewContext(controller,token,level,list);_activeReplies=context;if(list is not null)list.Tag=context;return context;
    }
    private void ReplyItem_Loaded(object sender,RoutedEventArgs args)
    {
        if(sender is not ReplyItemView view)return;var parent=VisualTreeHelper.GetParent(view);ReplyViewContext? context=null;
        while(parent is not null){if(parent is ListView{Tag:ReplyViewContext found}){context=found;break;}parent=VisualTreeHelper.GetParent(parent);}context??=_activeReplies;if(context is not null)ConfigureReply(view,context);
    }
    private void ConfigureReply(ReplyItemView view,ReplyViewContext context)
    {
        _replyViews.Remove(view);_replyViews.Add(view,context);view.ReplyLevel=context.Level;view.UpMid=context.Controller.LastPage?.Subject.UpMid??0;view.MaximumLines=(int)_store.Backup.Number("replyLengthLimit",6);view.ShowDecorate=_store.Backup.Bool("showDecorate",true);view.ShowMedal=_store.Backup.Bool("showMedal",true);view.WordLinks=_store.Backup.Bool("enableWordRe");view.VideoDuration=PlayerPanel.Visibility==Visibility.Visible&&_details is not null&&context.Controller.Oid==_details.Card.Aid?(_playback.Player.PlaybackSession.NaturalDuration.TotalSeconds>0?(double?)_playback.Player.PlaybackSession.NaturalDuration.TotalSeconds:null):null;view.Refresh();
    }
    private void UpdateReplyEverywhere(ReplyEntry item)
    {
        foreach(var weak in _replyControllers)if(weak.TryGetTarget(out var controller))controller.Update(item);
        foreach(var pair in _replyViews.ToArray())if(pair.Key.Item?.Id==item.Id)pair.Key.Item=item;
    }
    private async void ReplyItem_Requested(object? sender,ReplyRequest args)
    {
        if(sender is not ReplyItemView view||!_replyViews.TryGetValue(view,out var context)||context.Token.IsCancellationRequested)return;var ct=context.Token;
        try
        {
            switch(args.Action)
            {
                case "user":if(args.Data is long mid)await ShowUserAsync(mid);break;
                case "link":if(args.Data is string link)await OpenContentLinkAsync(link);break;
                case "vote":if(args.Data is long vote)await ShowVoteDialogAsync(vote,"0",ct);break;
                case "seek":if(args.Data is double position&&_playback.Player.Source is not null)Seek(position);break;
                case "thread":await ShowReplyThreadAsync(args.Entry,args.Data is long locate?locate:0);break;
                case "dialog":await ShowReplyThreadAsync(args.Entry,dialog:args.Entry.Dialog);break;
                case "locate-parent":if(context.Controller.Items.FirstOrDefault(x=>x.Id==args.Entry.Parent) is {} parent)context.List?.ScrollIntoView(parent);else Tip("评论可能已被删除");break;
                case "reply":await ComposeSourceReplyAsync(context,args.Entry);break;
                case "images":if(args.Data is ImageSelection selection)await OpenContentLinkAsync(selection.Pictures[selection.Index].Url);break;
                case "emote":if(args.Data is ReplySpan emote)await OpenReplyEmoteAsync(args.Entry,emote);break;
                case "like":case "dislike":view.SetReactionBusy(true);try{var changed=await _api.ReactToReplyAsync(args.Entry,args.Action=="dislike",ct);ct.ThrowIfCancellationRequested();UpdateReplyEverywhere(changed);}finally{view.SetReactionBusy(false);}break;
                case "translate":view.IsHitTestVisible=false;try{var translated=await _api.TranslateReplyAsync(args.Entry,ct);ct.ThrowIfCancellationRequested();UpdateReplyEverywhere(translated);}finally{view.IsHitTestVisible=true;}break;
                case "more":ShowSourceReplyMenu(args.Entry,view,context);break;
            }
        }
        catch(OperationCanceledException){}catch(Exception ex){Report(ex);}
    }
    private async Task OpenReplyEmoteAsync(ReplyEntry entry,ReplySpan span)
    {
        var content=new StackPanel{Spacing=12};content.Children.Add(new Image{Source=new Microsoft.UI.Xaml.Media.Imaging.BitmapImage(new Uri(span.Url)){DecodePixelWidth=320},Width=160,Height=160});content.Children.Add(Text(span.Text));
        var jump=entry.Content.Emotes.GetValueOrDefault(span.Text)?.JumpUrl;var dialog=new ContentDialog{XamlRoot=Root.XamlRoot,Content=content,CloseButtonText="关闭",PrimaryButtonText=string.IsNullOrEmpty(jump)?"":"前往"};if(await dialog.ShowAsync()==ContentDialogResult.Primary&&jump is not null)await OpenContentLinkAsync(jump);
    }
    private void ShowSourceReplyMenu(ReplyEntry item,FrameworkElement anchor,ReplyViewContext context)
    {
        var menu=new MenuFlyout();void Add(string title,Func<Task> run){var option=new MenuFlyoutItem{Text=title};option.Click+=async(_,_)=>{if(context.Token.IsCancellationRequested)return;try{await run();}catch(OperationCanceledException){}catch(Exception ex){Report(ex);}};menu.Items.Add(option);}
        if(long.TryParse(_store.Backup.Mid(),out var owner)&&(owner==item.Mid||owner==context.Controller.LastPage?.Subject.UpMid))Add("删除",async()=>{if(!await ConfirmLibraryAsync("删除评论","确定删除这条评论吗？\n\n"+item.Content.Message))return;await _api.DeleteReplyAsync(item,context.Token);context.Token.ThrowIfCancellationRequested();foreach(var weak in _replyControllers.ToArray())if(weak.TryGetTarget(out var controller)&&controller.Oid==item.Oid&&controller.Type==item.Type)controller.Remove(item.Id);context.RefreshHeader?.Invoke();Tip("删除成功");});
        if(context.Level==1&&owner==context.Controller.LastPage?.Subject.UpMid)Add(item.Flags.IsUpTop?"取消置顶":"置顶",async()=>{await _api.PinReplyAsync(item,context.Token);context.Token.ThrowIfCancellationRequested();UpdateReplyEverywhere(item with{Flags=item.Flags with{IsUpTop=!item.Flags.IsUpTop}});await context.Controller.LoadAsync(context.Token,true);context.RefreshHeader?.Invoke();});
        Add("复制全部",()=>{var data=new Windows.ApplicationModel.DataTransfer.DataPackage();data.SetText(item.Content.Message);Windows.ApplicationModel.DataTransfer.Clipboard.SetContent(data);Tip("已复制");return Task.CompletedTask;});
        Add("复制",async()=>{var text=new TextBox{Text=item.Content.Message,IsReadOnly=true,AcceptsReturn=true,TextWrapping=TextWrapping.Wrap,MaxWidth=380};await new ContentDialog{XamlRoot=Root.XamlRoot,Content=text,CloseButtonText="关闭"}.ShowAsync();});
        Add("举报",()=>{ShowNoteWebPage(new("https://www.bilibili.com/h5/comment/report?oid="+item.Oid+"&pageType="+item.Type+"&rpid="+item.Id+"&platform=android&build=8430300"),"举报");return Task.CompletedTask;});menu.ShowAt(anchor);
    }
    private async Task ComposeSourceReplyAsync(ReplyViewContext context,ReplyEntry? item=null)
    {
        var subject=context.Controller.LastPage?.Subject;if(subject?.InputDisabled==true||subject?.ReadOnly==true){Tip(subject.RootText.Length>0?subject.RootText:"当前评论区不可发送评论");return;}var oid=item?.Oid??context.Controller.Oid;var type=item?.Type??context.Controller.Type;var root=item is null?0:item.Root>0?item.Root:item.Id;var parent=item?.Id??0;var key=(oid,type,root,parent);
        var text=new TextBox{Text=_replyDrafts.GetValueOrDefault(key,""),AcceptsReturn=true,TextWrapping=TextWrapping.Wrap,MinHeight=100,PlaceholderText=item is not null?"回复 @"+item.Author.Name:subject?.RootText is {Length:>0} hint?hint:"发一条友善的评论"};var dialog=new ContentDialog{XamlRoot=Root.XamlRoot,Title="发表评论",Content=text,PrimaryButtonText="发送",CloseButtonText="取消"};var result=await dialog.ShowAsync();if(text.Text.Length>0)_replyDrafts[key]=text.Text;else _replyDrafts.Remove(key);context.Token.ThrowIfCancellationRequested();if(result!=ContentDialogResult.Primary||string.IsNullOrWhiteSpace(text.Text))return;
        ReplyEntry? published;
        try{published=await _api.PublishReplyAsync(oid,type,text.Text,item,context.Token);}
        catch(OperationCanceledException){return;}catch(Exception ex){Report(ex);return;}
        _replyDrafts.Remove(key);if(context.Token.IsCancellationRequested)return;Tip("发送成功");
        if(published is not null)
        {
            var inserted=false;
            foreach(var weak in _replyControllers.ToArray())if(weak.TryGetTarget(out var controller))
            {
                var changed=controller.InsertPublished(published,item);if(ReferenceEquals(controller,context.Controller))inserted=changed;
            }
            context.RefreshHeader?.Invoke();if(inserted)return;
        }
        // The server acknowledged the write even if the returned row cannot be decoded.
        // Refresh rather than issuing the write again.
        try{await context.Controller.LoadAsync(context.Token,true);context.RefreshHeader?.Invoke();}
        catch(OperationCanceledException){}catch(Exception ex){Report(ex);}
    }
}
