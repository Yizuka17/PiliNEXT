using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using System.Text.Json.Nodes;
using PiliPiliNEXT.Core;
using Windows.Storage;
using Windows.Storage.Pickers;
using WinRT.Interop;
namespace PiliPiliNEXT;
public sealed partial class MainWindow
{
    private async Task ExportConfigArchiveAsync()
    {
        if(!await ConfirmLibraryAsync("导出所有数据","压缩包含未加密的账号 Cookie 和设置，请妥善保管。评论和自定义字体暂不包含。"))return;
        try
        {
            var picker=new FileSavePicker();InitializeWithWindow.Initialize(picker,WindowNative.GetWindowHandle(this));picker.FileTypeChoices.Add("ZIP",[".zip"]);picker.SuggestedFileName="piliplus_data_"+DateTime.Now.ToString("yyyyMMddHHmmss");
            var file=await picker.PickSaveFileAsync();if(file is null)return;
            using var buffer=new MemoryStream();ConfigArchive.Export(buffer,_store.Backup,_store.ReadPrivateList("search-history"),typeof(MainWindow).Assembly.GetName().Version?.ToString()??"");
            await FileIO.WriteBytesAsync(file,buffer.ToArray());Tip("已导出");
        }
        catch(Exception ex){Report(ex);}
    }
    private async Task ImportConfigArchiveAsync()
    {
        try
        {
            var picker=new FileOpenPicker();InitializeWithWindow.Initialize(picker,WindowNative.GetWindowHandle(this));picker.FileTypeFilter.Add(".zip");var file=await picker.PickSingleFileAsync();if(file is null)return;
            if((await file.GetBasicPropertiesAsync()).Size>ConfigArchive.Limit)throw new FormatException("数据包过大。");
            using var stream=await file.OpenStreamForReadAsync();var archive=await Task.Run(()=>ConfigArchive.Read(stream));
            var note=archive.Unsupported.Length>0?"\n此归档还包含暂不支持的评论、字体或其他文件，将跳过这些内容。":"";
            if(!await ConfirmLibraryAsync("导入所有数据？","将覆盖设置、黑名单和搜索记录，按原版规则合并账号。"+note))return;
            if(archive.Settings is not null)_store.Backup.ImportSettings(archive.Settings);
            if(archive.Accounts is not null)_store.Backup.ImportAccounts(archive.Accounts);
            if(archive.Blacklist is not null)_store.Backup.Settings["blackMids"]=archive.Blacklist.DeepClone();
            if(archive.Search is not null)_store.SavePrivateList("search-history",archive.Search);
            _store.Save();_feedCache.Clear();InvalidateSettingsCache("defaultDynamicType");await RefreshAccountAsync();ApplyAppearance();ShowOriginalSettings();Tip(archive.Unsupported.Length>0?"已导入支持的数据":"导入成功");
        }
        catch(Exception ex){Report(ex);}
    }
}
