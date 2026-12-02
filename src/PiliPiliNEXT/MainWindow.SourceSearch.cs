using System.Collections.ObjectModel;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using PiliPiliNEXT.Core;
using PiliPiliNEXT.Controls;
namespace PiliPiliNEXT;
public sealed partial class MainWindow
{
    private async Task ShowTrendingPageAsync(bool remember=true)
    {
        BeginSourceRoute("bilibili热搜",remember);_restoreSourcePage=()=>ShowTrendingPageAsync(false);var ct=_pageLoad.Token;
        var panel=new Grid{MaxWidth=640,Padding=new(12)};panel.RowDefinitions.Add(new(){Height=GridLength.Auto});panel.RowDefinitions.Add(new(){Height=new(1,GridUnitType.Star)});
        var header=new StackPanel{Orientation=Orientation.Horizontal,Spacing=10};header.Children.Add(Text("bilibili热搜",24));var refresh=new Button{Content="刷新"};header.Children.Add(refresh);panel.Children.Add(header);
        var list=new ListView{SelectionMode=ListViewSelectionMode.None,IsItemClickEnabled=true,HorizontalContentAlignment=HorizontalAlignment.Stretch};Grid.SetRow(list,1);panel.Children.Add(list);
        list.ItemClick+=async(_,args)=>{if(args.ClickedItem is Grid{Tag:TrendingWord word})await SubmitSearchAsync(word.Keyword);};
        var busy=false;
        async Task Load()
        {
            if(busy||ct.IsCancellationRequested)return;busy=true;refresh.IsEnabled=false;list.Items.Clear();
            try
            {
                var words=await _api.TrendingWordsAsync(ct);ct.ThrowIfCancellationRequested();var rank=0;
                foreach(var word in words)
                {
                    var row=new Grid{Tag=word,Padding=new(8,10,8,10),ColumnSpacing=10};row.ColumnDefinitions.Add(new(){Width=new(32)});row.ColumnDefinitions.Add(new(){Width=new(1,GridUnitType.Star)});row.ColumnDefinitions.Add(new(){Width=GridLength.Auto});
                    var number=Text(word.Pinned?"↑":(++rank).ToString(),17);number.FontWeight=Microsoft.UI.Text.FontWeights.Bold;number.VerticalAlignment=VerticalAlignment.Center;row.Children.Add(number);
                    var title=Text(word.Name,15);title.TextTrimming=TextTrimming.CharacterEllipsis;title.VerticalAlignment=VerticalAlignment.Center;Grid.SetColumn(title,1);row.Children.Add(title);
                    FrameworkElement? badge=word.Icon.Length>0?new ViewportImage{Url=word.Icon,Width=24,Height=16,DecodeWidth=48}:word.Live?Text("直播中",12):null;
                    if(badge is not null){Grid.SetColumn(badge,2);row.Children.Add(badge);}list.Items.Add(row);
                }
                if(list.Items.Count==0)list.Items.Add(Text("暂无数据"));
            }
            catch(OperationCanceledException){}catch(Exception){if(!ct.IsCancellationRequested)list.Items.Add(Text("热搜加载失败，点击刷新重试"));}
            finally{busy=false;if(!ct.IsCancellationRequested)refresh.IsEnabled=true;}
        }
        refresh.Click+=async(_,_)=>await Load();ShowPage(panel);await Load();
    }
    private Task ShowMemberSearchAsync(long mid,string name,bool remember=true,string initial="")
    {
        BeginSourceRoute("用户搜索",remember);var ct=_pageLoad.Token;var query=new TextBox{PlaceholderText="搜索「"+name+"」的动态、视频",Text=initial};_restoreSourcePage=()=>ShowMemberSearchAsync(mid,name,false,query.Text);
        var page=new Grid{Padding=new(12),RowSpacing=8};for(var i=0;i<4;i++)page.RowDefinitions.Add(new(){Height=i==2?new(1,GridUnitType.Star):GridLength.Auto});
        var input=new Grid{ColumnSpacing=6};input.ColumnDefinitions.Add(new(){Width=new(1,GridUnitType.Star)});input.ColumnDefinitions.Add(new(){Width=GridLength.Auto});input.Children.Add(query);var search=new Button{Content="搜索"};Grid.SetColumn(search,1);input.Children.Add(search);page.Children.Add(input);
        var tabs=new StackPanel{Orientation=Orientation.Horizontal,Spacing=8};var video=new ToggleButton{Content="视频",IsChecked=true};var dynamicTab=new ToggleButton{Content="动态"};tabs.Children.Add(video);tabs.Children.Add(dynamicTab);Grid.SetRow(tabs,1);page.Children.Add(tabs);
        var videos=new ObservableCollection<VideoCard>();var dynamics=new ObservableCollection<DynamicEntry>();
        var videoList=new ListView{ItemsSource=videos,ItemTemplate=(DataTemplate)Root.Resources["HorizontalVideoTemplate"],IsItemClickEnabled=true,SelectionMode=ListViewSelectionMode.None,HorizontalContentAlignment=HorizontalAlignment.Stretch};
        var dynamicList=new ListView{ItemsSource=dynamics,ItemTemplate=(DataTemplate)Root.Resources["DynamicPanelTemplate"],SelectionMode=ListViewSelectionMode.None,HorizontalContentAlignment=HorizontalAlignment.Stretch,Visibility=Visibility.Collapsed};
        videoList.ItemClick+=async(_,args)=>{if(args.ClickedItem is VideoCard card)await OpenVideoAsync(card);};
        var host=new Grid();host.Children.Add(videoList);host.Children.Add(dynamicList);Grid.SetRow(host,2);page.Children.Add(host);
        var footer=new StackPanel{Orientation=Orientation.Horizontal,Spacing=8};var status=Text("搜索「"+name+"」的动态、视频",13);var more=new Button{Content="加载更多",IsEnabled=false};footer.Children.Add(status);footer.Children.Add(more);Grid.SetRow(footer,3);page.Children.Add(footer);
        var version=0;var vp=1;var dp=1;var offset="";var vm=false;var dm=false;var loading=false;var dynamicSelected=false;var word="";CancellationTokenSource? request=null;
        void Render(){video.IsChecked=!dynamicSelected;dynamicTab.IsChecked=dynamicSelected;videoList.Visibility=dynamicSelected?Visibility.Collapsed:Visibility.Visible;dynamicList.Visibility=dynamicSelected?Visibility.Visible:Visibility.Collapsed;more.IsEnabled=!loading&&(dynamicSelected?dm:vm);}
        async Task Load(bool reset)
        {
            if(ct.IsCancellationRequested||(!reset&&loading))return;
            if(reset){request?.Cancel();version++;word=query.Text.Trim();videos.Clear();dynamics.Clear();vp=dp=1;offset="";vm=dm=true;video.Content="视频";dynamicTab.Content="动态";}
            if(word.Length==0){status.Text="请输入关键词";vm=dm=false;Render();return;}
            var v=version;var term=word;using var source=CancellationTokenSource.CreateLinkedTokenSource(ct);request=source;var token=source.Token;loading=true;Render();status.Text="加载中…";
            async Task VideoPage(){var data=await _api.MemberVideoSearchAsync(mid,term,vp,token);if(token.IsCancellationRequested||v!=version)return;foreach(var item in data.Items)videos.Add(item);vp++;vm=data.HasMore;video.Content=data.Total>=0?"视频 "+data.Total:"视频";}
            async Task DynamicPage(){var data=await _api.MemberDynamicSearchAsync(mid,term,dp,offset,token);if(token.IsCancellationRequested||v!=version)return;foreach(var item in data.Items)dynamics.Add(item);dp++;offset=data.Offset;dm=data.HasMore;dynamicTab.Content=data.Total>=0?"动态 "+data.Total:"动态";}
            try{if(reset)await Task.WhenAll(VideoPage(),DynamicPage());else if(dynamicSelected)await DynamicPage();else await VideoPage();if(v==version&&!token.IsCancellationRequested)status.Text="";}
            catch(OperationCanceledException){}catch(Exception){if(v==version&&!token.IsCancellationRequested)status.Text="部分结果加载失败，可重新搜索或重试";}
            finally{if(v==version){loading=false;Render();}if(ReferenceEquals(request,source))request=null;}
        }
        search.Click+=async(_,_)=>await Load(true);query.KeyDown+=async(_,e)=>{if(e.Key==Windows.System.VirtualKey.Enter){e.Handled=true;await Load(true);}};
        video.Click+=(_,_)=>{dynamicSelected=false;Render();};dynamicTab.Click+=(_,_)=>{dynamicSelected=true;Render();};more.Click+=async(_,_)=>await Load(false);
        ShowPage(page);query.Focus(FocusState.Programmatic);if(initial.Length>0)_=Load(true);return Task.CompletedTask;
    }
}
