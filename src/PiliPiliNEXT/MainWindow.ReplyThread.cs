using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using PiliPiliNEXT.Controls;
using PiliPiliNEXT.Core;
using PiliPiliNEXT.Services;

namespace PiliPiliNEXT;

public sealed partial class MainWindow
{
    private sealed class ReplyThreadState(ReplyController controller,ReplyEntry entry,long locate,long dialog)
    {internal readonly ReplyController Controller=controller;internal readonly ReplyEntry First=entry;internal readonly long Locate=locate,Dialog=dialog;internal double Offset;}
    // common_dyn_page.dart::replyReply; video/reply_reply/view.dart::_header,
    // _sortWidget,_replyItem: keep landscape MiniScaffold sheets and portrait route.
    private async Task ShowReplyThreadAsync(ReplyEntry entry,long locate=0,long dialog=0,ReplyThreadState? state=null,bool remember=true)
    {
        state??=new(new(_api,entry.Oid,entry.Type,PreferredReplySort(true),entry.Root>0?entry.Root:entry.Id,dialog,locate),entry,locate,dialog);
        var inPlayer=PlayerPanel.Visibility==Visibility.Visible&&ReferenceEquals(_replySheetHost,CommentsContainer);var side=_replySheetHost is not null&&(inPlayer||Root.ActualWidth>=720&&Root.ActualWidth>Root.ActualHeight);var previousRestore=_restoreSourcePage;var previousContext=_activeReplies;var previousClose=_closeReplySheet;var host=side?_replySheetHost:null;CancellationToken ct;CancellationTokenSource? lifetime=null;
        if(side){previousContext?.Controller.Cancel();lifetime=CancellationTokenSource.CreateLinkedTokenSource(previousContext?.Token??_pageLoad.Token);ct=lifetime.Token;}
        else{BeginSourceRoute("评论详情",remember);ct=_pageLoad.Token;_restoreSourcePage=()=>ShowReplyThreadAsync(entry,locate,dialog,state,false);}
        var page=new Grid();ThemeBinding.Background(page,"ApplicationPageBackgroundThemeBrush");page.RowDefinitions.Add(new(){Height=side?new(45):new(0)});page.RowDefinitions.Add(new(){Height=new(1,GridUnitType.Star)});var bar=new StackPanel{Orientation=Orientation.Horizontal,Spacing=8};page.Children.Add(bar);
        var list=new ListView{ItemsSource=state.Controller.Items,SelectionMode=ListViewSelectionMode.None,HorizontalContentAlignment=HorizontalAlignment.Stretch,ItemTemplate=(DataTemplate)Root.Resources["SourceReplyTemplate"],Padding=new(0,0,0,100)};Grid.SetRow(list,1);var pull=new RefreshContainer{Content=list};Grid.SetRow(pull,1);page.Children.Add(pull);var context=BindReplies(state.Controller,ct,dialog>0?3:2,list);
        var header=new StackPanel();var sortBar=new Grid{Padding=new(12,2.5,6,2.5)};sortBar.ColumnDefinitions.Add(new(){Width=new(1,GridUnitType.Star)});sortBar.ColumnDefinitions.Add(new(){Width=GridLength.Auto});var count=Text("",13);count.VerticalAlignment=VerticalAlignment.Center;sortBar.Children.Add(count);var sort=new Button{Background=null,BorderThickness=new(0),MinHeight=35,FontSize=13};Grid.SetColumn(sort,1);sortBar.Children.Add(sort);header.Children.Add(sortBar);if(dialog>0)sortBar.Visibility=Visibility.Collapsed;list.Header=header;
        var feedback=new StackPanel{Padding=new(16),Spacing=8,HorizontalAlignment=HorizontalAlignment.Center};var status=Text("暂无内容");feedback.Children.Add(status);var retry=new Button{Content="重新加载"};feedback.Children.Add(retry);list.Footer=feedback;var failed=false;var loading=false;
        void Header()
        {
            var first=state.Controller.LastPage?.Root??state.First;if(dialog==0&&header.Children.FirstOrDefault() is not ReplyItemView){var rootView=new ReplyItemView{Item=first,Divider=false};rootView.Requested+=ReplyItem_Requested;ConfigureReply(rootView,context);header.Children.Insert(0,rootView);header.Children.Insert(1,new Border{Height=6,Margin=new(0,10,0,10)});}else if(dialog==0&&header.Children.FirstOrDefault() is ReplyItemView rootViewExisting){rootViewExisting.Item=first;ConfigureReply(rootViewExisting,context);}count.Text="相关回复共"+Json.Count(first.ChildCount)+"条";sort.Content=state.Controller.Sort==ReplySort.Time?"按时间":"按热度";
        }
        context.RefreshHeader=Header;
        async Task Load(bool refresh=false)
        {
            if(ct.IsCancellationRequested||loading||failed&&!refresh)return;loading=true;if(refresh)failed=false;feedback.Visibility=Visibility.Collapsed;
            try{await state.Controller.LoadAsync(ct,refresh);ct.ThrowIfCancellationRequested();Header();feedback.Visibility=state.Controller.Items.Count==0?Visibility.Visible:Visibility.Collapsed;}
            catch(OperationCanceledException){}catch(Exception ex){if(!ct.IsCancellationRequested){failed=true;status.Text=Friendly(ex);feedback.Visibility=Visibility.Visible;}}finally{loading=false;}
        }
        void Close()
        {
            if(host is null)return;state.Controller.Cancel();lifetime?.Cancel();host.Children.Remove(page);lifetime?.Dispose();_activeReplies=previousContext;_closeReplySheet=previousClose;_restoreSourcePage=previousRestore;if(previousClose is null&&_replyMainCompose is {} compose)compose.Visibility=Visibility.Visible;
        }
        if(side)
        {
            var close=IconAction("\uE72B","返回",Close);bar.Children.Add(close);bar.Children.Add(Text(dialog>0?"查看对话":"评论详情",14));host!.Children.Add(page);Grid.SetRowSpan(page,Math.Max(1,host.RowDefinitions.Count));if(!inPlayer&&host.ColumnDefinitions.Count>1)Grid.SetColumn(page,1);Canvas.SetZIndex(page,100);_closeReplySheet=Close;if(_replyMainCompose is {} compose)compose.Visibility=Visibility.Collapsed;
            if(!inPlayer)_restoreSourcePage=async()=>{if(previousRestore is not null)await previousRestore();await ShowReplyThreadAsync(entry,locate,dialog,state);};
        }
        else ShowPage(page);
        sort.Click+=async(_,_)=>{if(loading||state.Controller.LastPage?.Subject.Title=="精选评论")return;try{await state.Controller.ChangeSortAsync(state.Controller.Sort==ReplySort.Time?ReplySort.Hot:ReplySort.Time,ct);if(!ct.IsCancellationRequested)Header();}catch(OperationCanceledException){}catch(Exception ex){if(!ct.IsCancellationRequested){failed=true;status.Text=Friendly(ex);feedback.Visibility=Visibility.Visible;}}};retry.Click+=async(_,_)=>await Load(true);pull.RefreshRequested+=async(_,args)=>{var deferral=args.GetDeferral();try{await Load(true);}finally{deferral.Complete();}};list.ContainerContentChanging+=(sender,args)=>{if(!args.InRecycleQueue&&args.ItemIndex==state.Controller.Items.Count-1&&state.Controller.HasMore&&!loading&&!failed)_=Load();};
        list.Loaded+=(_,_)=>RestoreNativeScroll(list,state.Offset,value=>state.Offset=value,ct);var reply=IconAction("\uE70F","写评论",async()=>await ComposeSourceReplyAsync(context,state.Controller.LastPage?.Root??state.First));reply.Width=reply.Height=56;reply.HorizontalAlignment=HorizontalAlignment.Right;reply.VerticalAlignment=VerticalAlignment.Bottom;reply.Margin=new(0,0,20,20);reply.CornerRadius=new(16);ThemeBinding.Background(reply,"PiliSelectedBrush");Grid.SetRow(reply,1);page.Children.Add(reply);
        if(!state.Controller.Ready)await Load();else Header();if(state.Locate>0&&state.Controller.Items.FirstOrDefault(x=>x.Id==state.Locate) is {} target){await Task.Yield();list.ScrollIntoView(target);}
    }
}
