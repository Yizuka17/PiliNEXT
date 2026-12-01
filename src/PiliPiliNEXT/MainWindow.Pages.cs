using System.Collections.ObjectModel;
using System.Text.Json.Nodes;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Media.Imaging;
using PiliPiliNEXT.Core;
using PiliPiliNEXT.Services;
using QRCoder;
using Windows.Storage;
using Windows.Storage.Pickers;
using Windows.Storage.Streams;
using WinRT.Interop;

namespace PiliPiliNEXT;

public sealed partial class MainWindow
{
    private DispatcherQueueTimer? _appearanceSave;
    private void ShowSettings() => ShowOriginalSettings();
    private void SaveAppearance(DispatcherQueueTimer sender,object args) => _store.Set("materialStrength",_store.Number("materialStrength",65));
    private async Task ImportBackupAsync(bool accounts)
    {
        try
        {
            var picker=new FileOpenPicker();InitializeWithWindow.Initialize(picker,WindowNative.GetWindowHandle(this));picker.FileTypeFilter.Add(".json");
            var file=await picker.PickSingleFileAsync();if(file is null)return;
            var properties=await file.GetBasicPropertiesAsync();if(properties.Size>16*1024*1024)throw new FormatException("备份文件超过 16 MB。");
            var text=await FileIO.ReadTextAsync(file);
            if(accounts)_store.Backup.ImportAccounts(text);else _store.Backup.ImportSettings(text);
            _store.Save();
            if(accounts){await RefreshAccountAsync();ShowMine();}
            else{_feedCache.Clear();InvalidateSettingsCache("defaultDynamicType");ApplyAppearance();ShowOriginalSettings();}
            Tip(accounts?"账户已导入":"设置已导入");
        }
        catch(Exception ex){Report(ex);}
    }
    private async Task ExportBackupAsync(bool accounts)
    {
        try
        {
            var picker=new FileSavePicker();InitializeWithWindow.Initialize(picker,WindowNative.GetWindowHandle(this));picker.FileTypeChoices.Add("JSON",[".json"]);
            picker.SuggestedFileName=$"pilipili_{(accounts?"account":"setting")}_{DateTime.Now:yyyyMMddHHmmss}";
            var file=await picker.PickSaveFileAsync();if(file is null)return;
            _store.Save();await FileIO.WriteTextAsync(file,accounts?_store.Backup.ExportAccounts():_store.Backup.ExportSettings());Tip("已导出");
        }
        catch(Exception ex){Report(ex);}
    }
    private void ShowMine() => ShowOriginalMine();
    private async Task ShowQrAsync()
    {
        _qrLoad?.Cancel();_qrLoad=new();var ct=_qrLoad.Token;
        try
        {
            var qr=await _api.CreateQrAsync(ct);
            using var data=QRCodeGenerator.GenerateQrCode(qr.Url,QRCodeGenerator.ECCLevel.M);
            using var png=new PngByteQRCode(data);var bytes=png.GetGraphic(8);
            using var stream=new InMemoryRandomAccessStream();using(var writer=new DataWriter(stream.GetOutputStreamAt(0))){writer.WriteBytes(bytes);await writer.StoreAsync();}
            var bitmap=new BitmapImage();await bitmap.SetSourceAsync(stream);
            var status=Text("请使用哔哩哔哩客户端扫码");
            var content=new StackPanel{Spacing=16};content.Children.Add(new Image{Source=bitmap,Width=240,Height=240});content.Children.Add(status);
            var dialog=new ContentDialog{XamlRoot=Root.XamlRoot,Title="登录",Content=content,CloseButtonText="取消"};
            dialog.Closed+=(_,_)=>_qrLoad.Cancel();
            async Task Poll()
            {
                try
                {
                    while(!ct.IsCancellationRequested)
                    {
                        await Task.Delay(TimeSpan.FromSeconds(2),ct);var result=await _api.PollQrAsync(qr.Key,ct);
                        var code=result.Long("code");
                        if(code==0){_api.SaveQrAccount(result);_store.Save();dialog.Hide();await RefreshAccountAsync();ShowMine();return;}
                        status.Text=code==86090?"已扫码，请在手机上确认":code==86038?"二维码已过期":"请使用哔哩哔哩客户端扫码";
                        if(code==86038)return;
                    }
                }
                catch(OperationCanceledException){}
                catch(Exception ex){status.Text=Friendly(ex);}
            }
            var poll=Poll();await dialog.ShowAsync();_qrLoad.Cancel();await poll;
        }
        catch(OperationCanceledException){}
        catch(Exception ex){Report(ex);}
    }
    private Task ShowFoldersAsync(){_folder=0;return ShowFavoritesRootAsync();}
    private async Task ShowFollowingAsync()
    {
        var ct=_pageLoad.Token;Busy.IsActive=true;
        try
        {
            var data=await _api.FollowingsAsync(1,ct);ct.ThrowIfCancellationRequested();
            var list=new ListView{SelectionMode=ListViewSelectionMode.None};
            foreach(var user in data["list"].Items())
            {
                var id=user.Long("mid");list.Items.Add(AsyncButton(user.Str("uname"),async()=>await ShowUserAsync(id)));
            }
            ShowPage(list);
        }
        catch(Exception ex){Report(ex);}
        finally{if(!ct.IsCancellationRequested)Busy.IsActive=false;}
    }
    private async Task ShowUserAsync(long mid,bool remember=true)
    {
        if(mid<=0){Tip("无法获取用户 UID");return;}
        BeginSourceRoute("用户投稿",remember);_restoreSourcePage=()=>ShowUserAsync(mid,false);var ct=_pageLoad.Token;Busy.IsActive=true;
        try
        {
            _memberMid=mid;ShowFeed();PageTitle.Text="用户主页";VideoGrid.Header=CreateMemberHeader(mid,ct);
            if(!remember&&_feedCache.TryGetValue(FeedCacheKey,out var cached)){_videos.Clear();foreach(var video in cached.Cards)_videos.Add(video);_page=cached.Page;_hasMore=cached.HasMore;_restoreFeedOffset=cached.Offset;}
            else await LoadFeedAsync(true);
        }
        catch(Exception ex){Report(ex);}
        finally{if(!ct.IsCancellationRequested)Busy.IsActive=false;}
    }
    private Task ShowDynamicsAsync()=>ShowOriginalDynamicsAsync();
}
