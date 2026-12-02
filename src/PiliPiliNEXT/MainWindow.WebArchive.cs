using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using PiliPiliNEXT.Core;
using PiliPiliNEXT.Controls;
namespace PiliPiliNEXT;
public sealed partial class MainWindow
{
    private async Task ShowWebArchiveAsync(long mid,string name,MemberCollection? collection=null,bool remember=true,int initialPage=1,int initialSort=0,ArchiveTag? initialTag=null)
    {
        BeginSourceRoute(collection?.Name??name+"的投稿",remember);var ct=_pageLoad.Token;
        var panel=MemberExtraPage("共 0 视频",out var status,out var refresh,out var list,out var more);list.ItemTemplate=(DataTemplate)Root.Resources["HorizontalVideoTemplate"];more.Visibility=Visibility.Collapsed;
        var head=new StackPanel{Spacing=8};var toolbar=new StackPanel{Orientation=Orientation.Horizontal,Spacing=6};head.Children.Add(toolbar);list.Header=head;
        var sort=new ComboBox{ItemsSource=collection is null?new[]{"最新发布","最多播放","最多收藏"}:new[]{"倒序","正序"},SelectedIndex=initialSort};
        var prev=new Button{Content="上一页"};var number=new Button{Content="1 / 1"};var next=new Button{Content="下一页"};toolbar.Children.Add(sort);toolbar.Children.Add(prev);toolbar.Children.Add(number);toolbar.Children.Add(next);
        var tags=new ComboBox{HorizontalAlignment=HorizontalAlignment.Stretch,Visibility=Visibility.Collapsed};head.Children.Add(tags);
        ArchiveTag[] categories=[];ArchiveTag? tag=initialTag;int page=Math.Max(1,initialPage),pages=1,generation=0;bool populating=false;
        _restoreSourcePage=()=>ShowWebArchiveAsync(mid,name,collection,false,page,sort.SelectedIndex,tag);
        async Task Load(int requested)
        {
            if(ct.IsCancellationRequested)return;var version=++generation;refresh.IsEnabled=prev.IsEnabled=next.IsEnabled=number.IsEnabled=false;
            status.Text="正在加载…";
            try
            {
                var selected=sort.SelectedIndex;var data=collection is null?await _api.WebArchiveAsync(mid,requested,selected,tag,ct):await _api.WebCollectionAsync(mid,collection,requested,selected==1,ct);
                if(ct.IsCancellationRequested||version!=generation)return;page=requested;pages=data.Total>=0?(int)Math.Clamp((data.Total+29)/30,1,int.MaxValue):requested+(data.Items.Length==30?1:0);
                if(collection is null&&data.Tags.Length>0)
                {
                    categories=new[]{new ArchiveTag(0,"","全部类型",0)}.Concat(data.Tags).ToArray();populating=true;tags.ItemsSource=categories.Select(x=>x.Name+(x.Count>0?" "+x.Count:"")).ToArray();tags.SelectedIndex=Math.Max(0,Array.FindIndex(categories,x=>x.Tid==(tag?.Tid??0)&&x.Special==(tag?.Special??"")));tags.Visibility=Visibility.Visible;populating=false;
                }
                list.ItemsSource=data.Items;status.Text=data.Total>=0?"共 "+data.Total+" 视频":data.Items.Length+" 个视频";number.Content=page+" / "+pages;FindScroll(list)?.ChangeView(null,0,null,true);
            }
            catch(OperationCanceledException){}catch(Exception ex){if(!ct.IsCancellationRequested&&version==generation)status.Text=Friendly(ex);}
            finally{if(!ct.IsCancellationRequested&&version==generation){refresh.IsEnabled=number.IsEnabled=true;prev.IsEnabled=page>1;next.IsEnabled=page<pages;}}
        }
        sort.SelectionChanged+=async(_,_)=>await Load(1);tags.SelectionChanged+=async(_,_)=>{if(!populating&&tags.SelectedIndex>=0&&tags.SelectedIndex<categories.Length){tag=categories[tags.SelectedIndex];await Load(1);}};
        prev.Click+=async(_,_)=>await Load(Math.Max(1,page-1));next.Click+=async(_,_)=>await Load(Math.Min(pages,page+1));refresh.Click+=async(_,_)=>await Load(page);
        number.Click+=async(_,_)=>{var input=new NumberBox{Minimum=1,Maximum=pages,Value=page,SpinButtonPlacementMode=NumberBoxSpinButtonPlacementMode.Compact};var dialog=new ContentDialog{Title="跳至",Content=input,PrimaryButtonText="确定",CloseButtonText="取消",XamlRoot=Root.XamlRoot};if(await dialog.ShowAsync()==ContentDialogResult.Primary&&!ct.IsCancellationRequested&&double.IsFinite(input.Value))await Load((int)Math.Clamp(input.Value,1,pages));};
        list.ItemClick+=async(_,args)=>{if(args.ClickedItem is VideoCard video&&!ct.IsCancellationRequested)await OpenVideoAsync(video);};
        var pull=new RefreshContainer{Content=panel};pull.RefreshRequested+=async(_,args)=>{var deferral=args.GetDeferral();try{await Load(page);}finally{deferral.Complete();}};ShowPage(pull);await Load(page);
    }
    private async Task ShowMemberCollectionsAsync(long mid,string name,bool remember=true)
    {
        BeginSourceRoute("合集与系列",remember);_restoreSourcePage=()=>ShowMemberCollectionsAsync(mid,name,false);var ct=_pageLoad.Token;
        var panel=MemberExtraPage("合集与系列",out var status,out var refresh,out var list,out var more);var page=1;bool loading=false,hasMore=true;var seen=new HashSet<(bool,long)>();
        async Task Load(bool reset)
        {
            if(loading||ct.IsCancellationRequested||(!reset&&!hasMore))return;loading=true;refresh.IsEnabled=more.IsEnabled=false;
            if(reset){page=1;seen.Clear();list.Items.Clear();hasMore=true;}
            try{var data=await _api.WebCollectionsAsync(mid,page,ct);ct.ThrowIfCancellationRequested();foreach(var item in data.Items)
            {
                if(!seen.Add((item.Season,item.Id)))continue;var row=new Grid{Padding=new(8),ColumnSpacing=10,Tag=item};row.ColumnDefinitions.Add(new(){Width=new(116)});row.ColumnDefinitions.Add(new(){Width=new(1,GridUnitType.Star)});
                if(item.Cover.Length>0)row.Children.Add(new ViewportImage{Url=item.Cover,Width=112,Height=70,DecodeWidth=224,CornerRadius=new(6)});
                var labels=new StackPanel{Spacing=5};labels.Children.Add(Text(item.Name,16));labels.Children.Add(Text((item.Season?"合集":"系列")+" · "+item.Total+" 视频",13));Grid.SetColumn(labels,1);row.Children.Add(labels);list.Items.Add(row);
            }hasMore=data.Items.Length>0&&(data.Total<0?data.Items.Length>=10:page*10L<data.Total);page++;status.Text=list.Items.Count==0?"暂无合集与系列":"";more.Content=hasMore?"加载更多":"没有更多";}
            catch(OperationCanceledException){}catch(Exception ex){if(!ct.IsCancellationRequested)status.Text=Friendly(ex);}finally{loading=false;if(!ct.IsCancellationRequested){refresh.IsEnabled=true;more.IsEnabled=hasMore;}}
        }
        list.ItemClick+=async(_,args)=>{if(args.ClickedItem is Grid{Tag:MemberCollection item}&&!ct.IsCancellationRequested)await ShowWebArchiveAsync(mid,name,item);};refresh.Click+=async(_,_)=>await Load(true);more.Click+=async(_,_)=>await Load(false);list.ContainerContentChanging+=(sender,args)=>{if(!args.InRecycleQueue&&args.ItemIndex>=list.Items.Count-2&&!loading&&hasMore)_=Load(false);};ShowPage(panel);await Load(true);
    }
}
