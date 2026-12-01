using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using PiliPiliNEXT.Controls;
using PiliPiliNEXT.Core;

namespace PiliPiliNEXT;

public sealed partial class MainWindow
{
    private async Task ShowVoteDialogAsync(long id,string dynamicId,CancellationToken ct)
    {
        if(id<=0)return;var vote=await _api.VoteInfoAsync(id,ct);ct.ThrowIfCancellationRequested();
        using var lifetime=CancellationTokenSource.CreateLinkedTokenSource(ct);
        var panel=new VotePanelView(new(_api,vote,long.TryParse(dynamicId,out var dyn)?dyn:0),lifetime.Token);
        var mainContent=new ScrollViewer{Content=panel,HorizontalScrollMode=ScrollMode.Disabled,MaxHeight=Math.Max(200,Root.ActualHeight-200)};
        var dialog=new ContentDialog{XamlRoot=Root.XamlRoot,Content=mainContent,CloseButtonText="关闭"};Func<Task>? afterClose=null;
        dialog.Resources["ContentDialogMaxWidth"]=673d;
        panel.Failed+=(_,ex)=>Report(ex);panel.ImageRequested+=(_,url)=>{afterClose=()=>OpenContentLinkAsync(url);dialog.Hide();};
        panel.FolloweesRequested+=(_,people)=>
        {
            var list=new ListView{ItemsSource=people,SelectionMode=ListViewSelectionMode.None,IsItemClickEnabled=true};
            list.ContainerContentChanging+=(_,args)=>{if(args.InRecycleQueue||args.Item is not FolloweeVote person)return;var row=new Grid{ColumnSpacing=10,Padding=new(0,5,0,5)};row.ColumnDefinitions.Add(new(){Width=GridLength.Auto});row.ColumnDefinitions.Add(new(){Width=new(1,GridUnitType.Star)});row.Children.Add(new Border{Width=40,Height=40,CornerRadius=new(20),Child=new ViewportImage{Url=person.Face,DecodeWidth=80}});var text=new StackPanel{Spacing=3};text.Children.Add(Text(person.Name+" 投给了",13));text.Children.Add(Text(string.Join('、',person.Votes.Select(v=>vote.Choices.FirstOrDefault(x=>x.Id==v)?.Description??"")),13));Grid.SetColumn(text,1);row.Children.Add(text);args.ItemContainer.Content=row;};
            list.ItemClick+=(_,args)=>{if(args.ClickedItem is FolloweeVote person){afterClose=()=>ShowUserAsync(person.Mid);dialog.Hide();}};
            var back=new Button{Content="返回投票"};back.Click+=(_,_)=>{dialog.Title=null;dialog.Content=mainContent;};var content=new StackPanel{Spacing=12};content.Children.Add(back);content.Children.Add(list);dialog.Title="关注的人的投票";dialog.Content=content;
        };
        async Task Followees(){try{if(_api.HasMainAccount){var people=await _api.FolloweeVotesAsync(id,lifetime.Token);lifetime.Token.ThrowIfCancellationRequested();panel.SetFollowees(people);}}catch(OperationCanceledException){}catch{/* Optional source avatar strip must not prevent voting. */}}
        var display=dialog.ShowAsync();var loading=Followees();try{await display;}finally{lifetime.Cancel();await loading;}if(afterClose is not null&&!ct.IsCancellationRequested)await afterClose();
    }
}
