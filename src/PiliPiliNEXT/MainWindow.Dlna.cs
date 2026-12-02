using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using PiliPiliNEXT.Core;
namespace PiliPiliNEXT;
public sealed partial class MainWindow
{
    private Action? _closeCastPage;
    private async void Cast_Click(object sender,RoutedEventArgs e)
    {
        if(_closed||_timelineLive||_offlinePlayback||_details is not {} details||_playerLoad is null||_controlsLocked||_closePlayerSubPage is not null){Tip("当前视频不支持投屏");return;}
        var version=_sourceVersion;var cid=_cid;var ct=_playerLoad.Token;
        _playerPageLoad?.Cancel();var request=CancellationTokenSource.CreateLinkedTokenSource(ct);_playerPageLoad=request;var token=request.Token;
        var grid=new Grid{Padding=new(12),RowSpacing=8};grid.RowDefinitions.Add(new(){Height=GridLength.Auto});grid.RowDefinitions.Add(new(){Height=GridLength.Auto});grid.RowDefinitions.Add(new(){Height=new(1,GridUnitType.Star)});
        var header=new Grid{ColumnSpacing=8};header.ColumnDefinitions.Add(new(){Width=GridLength.Auto});header.ColumnDefinitions.Add(new(){Width=new(1,GridUnitType.Star)});header.ColumnDefinitions.Add(new(){Width=GridLength.Auto});
        var back=new Button{Content="返回"};var title=Text("投屏",20);title.VerticalAlignment=VerticalAlignment.Center;var refresh=new Button{Content="重新搜索",IsEnabled=false};
        header.Children.Add(back);Grid.SetColumn(title,1);header.Children.Add(title);Grid.SetColumn(refresh,2);header.Children.Add(refresh);grid.Children.Add(header);
        var status=Text("正在获取投屏地址…",13);status.TextWrapping=TextWrapping.Wrap;Grid.SetRow(status,1);grid.Children.Add(status);
        var devices=new ListView{IsItemClickEnabled=true,SelectionMode=ListViewSelectionMode.None,HorizontalContentAlignment=HorizontalAlignment.Stretch};Grid.SetRow(devices,2);grid.Children.Add(devices);
        DlnaMedia? media=null;DlnaDevice? selected=null;bool searching=false,sending=false;var session=new DlnaSession();
        var closed=false;var active=0;
        bool Current()=>!closed&&!_closed&&!token.IsCancellationRequested&&version==_sourceVersion&&ReferenceEquals(PlayerSubPage.Content,grid);
        void Release(){if(closed&&active==0){session.Dispose();request.Dispose();}}
        void Close()
        {
            if(closed)return;closed=true;_closeCastPage=null;request.Cancel();
            if(ReferenceEquals(_playerPageLoad,request))_playerPageLoad=null;
            if(ReferenceEquals(PlayerSubPage.Content,grid)){PlayerSubPage.Content=null;PlayerSubPage.Visibility=Visibility.Collapsed;_closePlayerSubPage=null;ShowPlayerControls();}
            Release();
        }
        async Task Search()
        {
            if(!Current()||searching||sending)return;searching=true;active++;refresh.IsEnabled=false;
            devices.Items.Clear();selected=null;status.Text="正在搜索局域网设备…";
            try
            {
                if(media is null)media=await _api.CastMediaAsync(details,cid,_resolvedSource?.Quality??80,token);
                if(!Current())return;
                await session.DiscoverAsync(device=>
                {
                    if(!Current())return;
                    var row=new StackPanel{Spacing=3,Padding=new(8),Tag=device};row.Children.Add(Text(device.Name,16));row.Children.Add(Text(device.Key,12));devices.Items.Add(row);
                    if(!sending&&selected is null)status.Text="已发现 "+devices.Items.Count+" 台设备，正在搜索…";
                },token);
                if(Current()&&!sending&&selected is null)status.Text=devices.Items.Count==0?"没有设备，请确认电视与电脑处于同一局域网。":"请选择投屏设备";
            }
            catch(OperationCanceledException){}
            catch(Exception){if(Current())status.Text=media is null?"不支持投屏或取流失败，请重试。":"搜索设备失败，请检查网络后重试。";}
            finally{searching=false;active--;if(Current())refresh.IsEnabled=!sending;Release();}
        }
        back.Click+=(_,_)=>Close();refresh.Click+=async(_,_)=>await Search();
        devices.ItemClick+=async(_,args)=>
        {
            if(!Current()||media is null||sending||args.ClickedItem is not StackPanel{Tag:DlnaDevice device}||selected?.Key==device.Key)return;
            sending=true;active++;refresh.IsEnabled=false;status.Text="正在连接 "+device.Name+"…";
            try
            {
                if(selected is {} previous){try{await session.PauseAsync(previous,token);}catch(OperationCanceledException){throw;}catch(Exception){}}
                token.ThrowIfCancellationRequested();await session.PlayAsync(device,media,token);
                if(Current()){selected=device;foreach(var item in devices.Items.OfType<StackPanel>())item.Opacity=item.Tag is DlnaDevice d&&d.Key==device.Key?1:.7;status.Text="正在投屏："+device.Name;}
            }
            catch(OperationCanceledException){}catch(Exception){if(Current())status.Text="投屏失败，请检查设备是否支持该视频格式。";}
            finally{sending=false;active--;if(Current())refresh.IsEnabled=!searching;Release();}
        };
        grid.Unloaded+=(_,_)=>Close();_closeCastPage=Close;_closePlayerSubPage=Close;PlayerSubPage.Content=grid;PlayerSubPage.Visibility=Visibility.Visible;
        await Search();
    }
}
