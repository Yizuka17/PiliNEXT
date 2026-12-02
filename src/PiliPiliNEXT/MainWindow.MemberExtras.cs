using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Controls.Primitives;
using PiliPiliNEXT.Controls;
using PiliPiliNEXT.Core;
using Windows.ApplicationModel.DataTransfer;
using System.Globalization;
using Windows.Storage.Pickers;
using Windows.Storage;
using Windows.Storage.Streams;
using WinRT.Interop;
using Microsoft.UI.Xaml.Media.Imaging;
namespace PiliPiliNEXT;
public sealed partial class MainWindow
{
    private Grid MemberExtraPage(string title,out TextBlock status,out Button refresh,out ListView list,out Button more)
    {
        var panel=new Grid{Padding=new(12),RowSpacing=8,MaxWidth=900};panel.RowDefinitions.Add(new(){Height=GridLength.Auto});panel.RowDefinitions.Add(new(){Height=new(1,GridUnitType.Star)});panel.RowDefinitions.Add(new(){Height=GridLength.Auto});
        var bar=new StackPanel{Orientation=Orientation.Horizontal,Spacing=8};status=Text(title,14);status.TextWrapping=TextWrapping.Wrap;bar.Children.Add(status);refresh=new Button{Content="刷新"};bar.Children.Add(refresh);panel.Children.Add(bar);
        list=new ListView{SelectionMode=ListViewSelectionMode.None,IsItemClickEnabled=true,HorizontalContentAlignment=HorizontalAlignment.Stretch};Grid.SetRow(list,1);panel.Children.Add(list);
        more=new Button{Content="加载更多",HorizontalAlignment=HorizontalAlignment.Center,IsEnabled=false};Grid.SetRow(more,2);panel.Children.Add(more);return panel;
    }
    private async Task ShowMemberGuardAsync(long mid,string name,bool remember=true)
    {
        if(mid<=0)return;BeginSourceRoute(name+"的舰队",remember);_restoreSourcePage=()=>ShowMemberGuardAsync(mid,name,false);var ct=_pageLoad.Token;
        var panel=MemberExtraPage("舰队",out var status,out var refresh,out var list,out var more);
        var top=new Grid{Padding=new(8,12,8,16),ColumnSpacing=8};for(var i=0;i<3;i++)top.ColumnDefinitions.Add(new(){Width=new(1,GridUnitType.Star)});list.Header=top;
        int page=1;bool loading=false,hasMore=true;var seen=new HashSet<long>();
        FrameworkElement Avatar(GuardEntry item,double size)
        {
            var frame=new Grid{Width=size*1.35,Height=size*1.35};
            if(item.Face.Length>0)frame.Children.Add(new ViewportImage{Url=item.Face,Width=size,Height=size,DecodeWidth=(int)(size*2),CornerRadius=new(size/2),HorizontalAlignment=HorizontalAlignment.Center,VerticalAlignment=VerticalAlignment.Center});
            if(item.Pendant.Length>0)frame.Children.Add(new ViewportImage{Url=item.Pendant,Width=size*1.35,Height=size*1.35,DecodeWidth=(int)(size*2.7),IsHitTestVisible=false});
            return frame;
        }
        async Task Load(bool reset)
        {
            if(loading||ct.IsCancellationRequested||(!reset&&!hasMore))return;
            loading=true;refresh.IsEnabled=more.IsEnabled=false;if(reset){page=1;hasMore=true;seen.Clear();list.Items.Clear();top.Children.Clear();}
            try
            {
                var result=await _api.MemberGuardAsync(mid,page,ct);ct.ThrowIfCancellationRequested();
                var index=0;
                if(page==1)
                {
                    for(;index<Math.Min(3,result.Items.Length);index++)
                    {
                        var item=result.Items[index];seen.Add(item.Mid);
                        var column=new StackPanel{Spacing=5,HorizontalAlignment=HorizontalAlignment.Center};column.Children.Add(Avatar(item,index==0?50:42));var label=Text(item.Name,14);label.TextTrimming=TextTrimming.CharacterEllipsis;label.MaxWidth=150;column.Children.Add(label);
                        var button=new Button{Content=column,HorizontalAlignment=HorizontalAlignment.Stretch,HorizontalContentAlignment=HorizontalAlignment.Center};button.Click+=async(_,_)=>{if(!ct.IsCancellationRequested)await ShowUserAsync(item.Mid);};Grid.SetColumn(button,index==0?1:index==1?0:2);top.Children.Add(button);
                    }
                }
                foreach(var item in result.Items.Skip(index))
                {
                    if(!seen.Add(item.Mid))continue;var row=new StackPanel{Orientation=Orientation.Horizontal,Spacing=10,Padding=new(8),Tag=item};row.Children.Add(Avatar(item,32));var label=Text(item.Name,14);label.VerticalAlignment=VerticalAlignment.Center;row.Children.Add(label);list.Items.Add(row);
                }
                page++;hasMore=result.HasMore&&result.Items.Length>0;status.Text=seen.Count==0?"没有舰队成员":"舰队";more.Content=hasMore?"加载更多":"没有更多";
            }
            catch(OperationCanceledException){}catch(Exception){if(!ct.IsCancellationRequested)status.Text="加载失败，请重试";}
            finally{loading=false;if(!ct.IsCancellationRequested){refresh.IsEnabled=true;more.IsEnabled=hasMore;}}
        }
        list.ItemClick+=async(_,args)=>{if(args.ClickedItem is StackPanel{Tag:GuardEntry item}&&!ct.IsCancellationRequested)await ShowUserAsync(item.Mid);};
        refresh.Click+=async(_,_)=>await Load(true);more.Click+=async(_,_)=>await Load(false);list.ContainerContentChanging+=(sender,e)=>{if(!e.InRecycleQueue&&e.ItemIndex==list.Items.Count-1&&hasMore&&!loading)_=Load(false);};ShowPage(panel);await Load(true);
    }
    private async Task ShowMutualAsync(long mid,string name,bool followed,bool remember=true)
    {
        if(_api.Incognito||_store.Backup.Mid()=="0"){Tip("请先登录");return;}
        var title=followed?"也关注了"+name:"我与"+name+"的共同关注";
        BeginSourceRoute(title,remember);_restoreSourcePage=()=>ShowMutualAsync(mid,name,followed,false);var ct=_pageLoad.Token;var account=_store.Backup.Mid();
        var panel=MemberExtraPage(title,out var status,out var refresh,out var list,out var more);int page=1;bool loading=false,hasMore=true;var seen=new HashSet<long>();
        bool Current()=>!ct.IsCancellationRequested&&account==_store.Backup.Mid()&&!_api.Incognito;
        async Task Load(bool reset)
        {
            if(loading||!Current()||(!reset&&!hasMore))return;loading=true;refresh.IsEnabled=more.IsEnabled=false;if(reset){page=1;seen.Clear();list.Items.Clear();hasMore=true;}
            try
            {
                var result=await _api.MutualAsync(mid,page,followed,ct);if(!Current())return;
                if(followed&&result.Total>=0)PageTitle.Text="我关注的"+result.Total+"人也关注了"+name;
                foreach(var item in result.Items)
                {
                    if(!seen.Add(item.Id))continue;var row=new Grid{Tag=item,Padding=new(8),ColumnSpacing=10};row.ColumnDefinitions.Add(new(){Width=new(44)});row.ColumnDefinitions.Add(new(){Width=new(1,GridUnitType.Star)});
                    if(item.Cover.Length>0)row.Children.Add(new ViewportImage{Url=item.Cover,Width=40,Height=40,DecodeWidth=80,CornerRadius=new(20)});
                    var labels=new StackPanel{Spacing=3};labels.Children.Add(Text(item.Title,15));var detail=Text(item.Secondary,12);detail.TextTrimming=TextTrimming.CharacterEllipsis;detail.MaxLines=1;labels.Children.Add(detail);Grid.SetColumn(labels,1);row.Children.Add(labels);list.Items.Add(row);
                }
                page++;hasMore=result.HasMore;status.Text=seen.Count==0?"暂无数据":"";more.Content=hasMore?"加载更多":"没有更多";
            }
            catch(OperationCanceledException){}catch(Exception){if(Current())status.Text="加载失败，请重试";}
            finally{loading=false;if(Current()){refresh.IsEnabled=true;more.IsEnabled=hasMore;}}
        }
        list.ItemClick+=async(_,args)=>{if(args.ClickedItem is Grid{Tag:SourceUserRow item}&&Current())await ShowUserAsync(item.Id);};
        refresh.Click+=async(_,_)=>await Load(true);more.Click+=async(_,_)=>await Load(false);list.ContainerContentChanging+=(sender,e)=>{if(!e.InRecycleQueue&&e.ItemIndex==list.Items.Count-1&&hasMore&&!loading)_=Load(false);};ShowPage(panel);await Load(true);
    }
    private async Task ShowArticleCollectionAsync(long id,bool remember=true)
    {
        if(id<=0)return;BeginSourceRoute("文集",remember);_restoreSourcePage=()=>ShowArticleCollectionAsync(id,false);var ct=_pageLoad.Token;
        var panel=MemberExtraPage("文集",out var status,out var refresh,out var list,out var more);more.Visibility=Visibility.Collapsed;
        bool loading=false;
        async Task Load()
        {
            if(loading||ct.IsCancellationRequested)return;loading=true;refresh.IsEnabled=false;status.Text="加载中…";
            try
            {
                var collection=await _api.ArticleCollectionAsync(id,ct);ct.ThrowIfCancellationRequested();list.Items.Clear();PageTitle.Text=collection.Name;status.Text="";
                var header=new Grid{Padding=new(8,12,8,16),ColumnSpacing=10};header.ColumnDefinitions.Add(new(){Width=GridLength.Auto});header.ColumnDefinitions.Add(new(){Width=new(1,GridUnitType.Star)});
                if(collection.Cover.Length>0)header.Children.Add(new ViewportImage{Url=collection.Cover,Width=91,Height=120,DecodeWidth=182,CornerRadius=new(6)});
                var labels=new StackPanel{Spacing=8};var heading=Text(collection.Name,19);heading.TextWrapping=TextWrapping.Wrap;labels.Children.Add(heading);
                if(collection.Mid>0)labels.Children.Add(AsyncButton(collection.Author,()=>ShowUserAsync(collection.Mid)));
                labels.Children.Add(Text(Json.Count(collection.Count)+"篇专栏 | "+Json.Count(collection.Words)+"个字 | "+Json.Count(collection.Views)+"次阅读",13));
                var date=collection.Updated>0&&collection.Updated<253402300800?DateTimeOffset.FromUnixTimeSeconds(collection.Updated).ToLocalTime().ToString("yyyy-MM-dd",CultureInfo.InvariantCulture):"";
                labels.Children.Add(Text(date+" 更新 | 文集号："+collection.Id,12));labels.Children.Add(AsyncButton("浏览器打开",async()=>{await Windows.System.Launcher.LaunchUriAsync(new Uri("https://www.bilibili.com/read/mobile-readlist/rl"+id));}));Grid.SetColumn(labels,1);header.Children.Add(labels);list.Header=header;
                foreach(var item in collection.Articles)
                {
                    var row=new Grid{Tag=item,Padding=new(8),ColumnSpacing=10};row.ColumnDefinitions.Add(new(){Width=GridLength.Auto});row.ColumnDefinitions.Add(new(){Width=new(1,GridUnitType.Star)});
                    if(item.Cover.Length>0)row.Children.Add(new ViewportImage{Url=item.Cover,Width=144,Height=90,DecodeWidth=288,CornerRadius=new(6)});
                    var details=new StackPanel{Spacing=5};var title=Text(item.Title,15);title.TextWrapping=TextWrapping.Wrap;title.MaxLines=2;details.Children.Add(title);var summary=Text(item.Summary,12);summary.TextTrimming=TextTrimming.CharacterEllipsis;summary.MaxLines=1;details.Children.Add(summary);details.Children.Add(Text(Json.Count(item.Views)+" 阅读 · "+Json.Count(item.Likes)+" 赞 · "+Json.Count(item.Replies)+" 评论",12));Grid.SetColumn(details,1);row.Children.Add(details);list.Items.Add(row);
                }
                if(list.Items.Count==0)status.Text="文集没有专栏";
            }
            catch(OperationCanceledException){}catch(Exception){if(!ct.IsCancellationRequested)status.Text="加载失败，请重试";}
            finally{loading=false;if(!ct.IsCancellationRequested)refresh.IsEnabled=true;}
        }
        list.ItemClick+=async(_,args)=>{if(args.ClickedItem is Grid{Tag:ArticleCollectionEntry item}&&!ct.IsCancellationRequested)await ShowArticleAsync(item.DynamicId.Length>0?item.DynamicId:item.Id.ToString(),item.DynamicId.Length==0);};
        refresh.Click+=async(_,_)=>await Load();ShowPage(panel);await Load();
    }
    private async Task ShowEditProfileAsync(bool remember=true)
    {
        if(_api.Incognito||_store.Backup.Mid()=="0"){Tip("请先登录");return;}
        BeginSourceRoute("账号资料",remember);_restoreSourcePage=()=>ShowEditProfileAsync(false);var ct=_pageLoad.Token;var account=_store.Backup.Mid();
        var stack=new StackPanel{Padding=new(16),Spacing=10,MaxWidth=640};var status=Text("正在加载资料…",14);stack.Children.Add(status);ShowPage(Scroller(stack));bool writing=false;
        bool Current()=>!ct.IsCancellationRequested&&account==_store.Backup.Mid()&&!_api.Incognito;
        async Task Render()
        {
            if(!Current())return;
            try
            {
                var profile=await _api.AccountProfileAsync(ct);if(!Current())return;stack.Children.Clear();
                var avatar=new StackPanel{Spacing=6,HorizontalAlignment=HorizontalAlignment.Center};
                if(profile.Face.Length>0)avatar.Children.Add(new ViewportImage{Url=profile.Face,Width=55,Height=55,DecodeWidth=110,CornerRadius=new(28),HorizontalAlignment=HorizontalAlignment.Center});
                avatar.Children.Add(AsyncButton("更换头像",async()=>
                {
                    if(!Current()||writing)return;writing=true;
                    try
                    {
                        var picker=new FileOpenPicker();InitializeWithWindow.Initialize(picker,WindowNative.GetWindowHandle(this));foreach(var ext in new[]{".jpg",".jpeg",".png",".webp",".bmp"})picker.FileTypeFilter.Add(ext);
                        var file=await picker.PickSingleFileAsync();if(file is null||!Current())return;
                        if((await file.GetBasicPropertiesAsync()).Size>MemberExtras.AvatarLimit){Tip("头像文件过大");return;}
                        var buffer=await FileIO.ReadBufferAsync(file);if(buffer.Length>MemberExtras.AvatarLimit){Tip("头像文件过大");return;}
                        byte[] bytes;using(var reader=DataReader.FromBuffer(buffer)){bytes=new byte[(int)buffer.Length];reader.ReadBytes(bytes);}
                        if(MemberExtras.AvatarType(bytes).Length==0){Tip("请选择有效的图片，不支持 GIF");return;}
                        using var stream=new InMemoryRandomAccessStream();
                        using(var writer=new DataWriter(stream)){writer.WriteBytes(bytes);await writer.StoreAsync();writer.DetachStream();}
                        stream.Seek(0);var decoder=await Windows.Graphics.Imaging.BitmapDecoder.CreateAsync(stream);
                        if(decoder.PixelWidth==0||decoder.PixelHeight==0||(long)decoder.PixelWidth*decoder.PixelHeight>36_000_000){Tip("头像分辨率过大");return;}
                        stream.Seek(0);var preview=new BitmapImage{DecodePixelWidth=360};await preview.SetSourceAsync(stream);
                        if(!Current())return;
                        var image=new Image{Source=preview,Width=240,Height=240,Stretch=Stretch.Uniform};
                        var dialog=new ContentDialog{Title="更换头像",Content=image,PrimaryButtonText="上传",CloseButtonText="取消",XamlRoot=Root.XamlRoot};
                        if(await dialog.ShowAsync()!=ContentDialogResult.Primary||!Current())return;
                        await _api.UpdateAvatarAsync(bytes,ct);if(!Current())return;Tip("修改成功");await RefreshAccountAsync();if(Current())await Render();
                    }
                    catch(OperationCanceledException){}catch(Exception ex){if(Current())Report(ex);}finally{writing=false;}
                }));stack.Children.Add(avatar);
                async Task Edit(string kind,string title,string value)
                {
                    if(!Current()||writing)return;if(kind=="uname"&&profile.Coins<6){Tip("硬币不足");return;}
                    var box=new TextBox{Text=value,MaxLength=kind=="uname"?16:70,AcceptsReturn=kind=="sign",TextWrapping=TextWrapping.Wrap,MinHeight=kind=="sign"?100:32};
                    var sex=new ComboBox{ItemsSource=new[]{"保密","男","女"},SelectedIndex=Math.Clamp(profile.Sex,0,2)};
                    var body=new StackPanel{Spacing=8};if(kind=="uname")body.Children.Add(Text("修改昵称将消耗 6 个硬币。",13));
                    if(kind=="birthday")box.PlaceholderText="yyyy-MM-dd";
                    body.Children.Add(kind=="sex"?(UIElement)sex:box);
                    var dialog=new ContentDialog{Title="修改"+title,Content=body,PrimaryButtonText="确定",CloseButtonText="取消",XamlRoot=Root.XamlRoot};
                    writing=true;
                    try
                    {
                        if(await dialog.ShowAsync()!=ContentDialogResult.Primary||!Current())return;
                        var next=kind=="sex"?sex.SelectedIndex.ToString():box.Text;
                        if(next==value){Tip("与原"+title+"相同");return;}
                        if(!MemberExtras.ValidProfileField(kind,next)){Tip("资料格式无效");return;}
                        await _api.UpdateProfileAsync(kind,next,ct);if(!Current())return;
                        Tip("修改成功");await RefreshAccountAsync();if(Current())await Render();
                    }
                    catch(OperationCanceledException){}catch(Exception ex){if(Current())Report(ex);}finally{writing=false;}
                }
                stack.Children.Add(AsyncButton("昵称    "+profile.Name,()=>Edit("uname","昵称",profile.Name)));
                stack.Children.Add(AsyncButton("性别    "+(profile.Sex==1?"男":profile.Sex==2?"女":"保密"),()=>Edit("sex","性别",profile.Sex.ToString())));
                stack.Children.Add(AsyncButton("出生年月    "+profile.Birthday,()=>Edit("birthday","出生年月",profile.Birthday)));
                stack.Children.Add(AsyncButton("个性签名    "+profile.Sign,()=>Edit("sign","个性签名",profile.Sign)));
                stack.Children.Add(AsyncButton("头像挂件",async()=>{await Windows.System.Launcher.LaunchUriAsync(new Uri("https://www.bilibili.com/h5/mall/pendant/home"));}));
                stack.Children.Add(ActionButton("UID    "+profile.Mid,()=>{var data=new DataPackage();data.SetText(profile.Mid.ToString());Clipboard.SetContent(data);Tip("已复制");}));
                stack.Children.Add(AsyncButton("哔哩哔哩认证",async()=>{await Windows.System.Launcher.LaunchUriAsync(new Uri("https://account.bilibili.com/official/mobile/home"));}));
            }
            catch(OperationCanceledException){}catch(Exception){if(Current()){stack.Children.Clear();stack.Children.Add(Text("账号资料加载失败"));stack.Children.Add(AsyncButton("重试",Render));}}
        }
        await Render();
    }
}
