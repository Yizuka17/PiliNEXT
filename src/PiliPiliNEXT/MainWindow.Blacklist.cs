using System.Text.Json.Nodes;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using Microsoft.UI.Xaml.Input;
using PiliPiliNEXT.Core;
using Windows.ApplicationModel.DataTransfer;
using Windows.Storage;
using Windows.Storage.Pickers;
using WinRT.Interop;

namespace PiliPiliNEXT;
public sealed partial class MainWindow
{
    private void SaveLocalBlacklist(IEnumerable<long> ids)
    {
        var next=ids.Where(x=>x>0).ToHashSet();
        if(LocalBlacklist.Read(_store.Backup).SetEquals(next))return;
        LocalBlacklist.Write(_store.Backup,next);
        _api.ReplyBlockedMids=next;
        _feedCache.Clear();InvalidateSettingsCache("defaultDynamicType");_store.Save();
    }
    private async Task ShowBlacklistAsync()=>await ShowBlacklistRouteAsync(true);
    private async Task ShowBlacklistRouteAsync(bool remember)
    {
        BeginSourceRoute("黑名单管理",remember);_restoreSourcePage=()=>ShowBlacklistRouteAsync(false);var ct=_pageLoad.Token;
        var root=new Grid{RowSpacing=8,Padding=new(8)};
        root.RowDefinitions.Add(new(){Height=GridLength.Auto});root.RowDefinitions.Add(new(){Height=new(1,GridUnitType.Star)});
        var tabs=new StackPanel{Orientation=Orientation.Horizontal,Spacing=6};
        var localTab=new ToggleButton{Content="本地",IsChecked=true,Style=(Style)Application.Current.Resources["PiliTab"]};
        var onlineTab=new ToggleButton{Content="在线",Style=(Style)Application.Current.Resources["PiliTab"]};
        tabs.Children.Add(localTab);tabs.Children.Add(onlineTab);root.Children.Add(tabs);
        var host=new ContentControl{HorizontalContentAlignment=HorizontalAlignment.Stretch,VerticalContentAlignment=VerticalAlignment.Stretch};Grid.SetRow(host,1);root.Children.Add(host);
        var local=new Grid{RowSpacing=8};local.RowDefinitions.Add(new(){Height=new(1,GridUnitType.Star)});local.RowDefinitions.Add(new(){Height=GridLength.Auto});
        var chips=new GridView{SelectionMode=ListViewSelectionMode.None,IsItemClickEnabled=true,HorizontalContentAlignment=HorizontalAlignment.Stretch};
        chips.ItemTemplate=(DataTemplate)Microsoft.UI.Xaml.Markup.XamlReader.Load("""
          <DataTemplate xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation">
            <Border CornerRadius="8" Padding="11,6" Background="{ThemeResource ControlAltFillColorSecondaryBrush}"><TextBlock Text="{Binding}" FontSize="14"/></Border>
          </DataTemplate>
          """);
        chips.ItemsPanel=(ItemsPanelTemplate)Microsoft.UI.Xaml.Markup.XamlReader.Load("<ItemsPanelTemplate xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation'><ItemsWrapGrid Orientation='Horizontal'/></ItemsPanelTemplate>");
        local.Children.Add(chips);
        var actions=new StackPanel{Orientation=Orientation.Horizontal,HorizontalAlignment=HorizontalAlignment.Right,Spacing=8};
        Grid.SetRow(actions,1);local.Children.Add(actions);
        void Render()=>chips.ItemsSource=LocalBlacklist.Read(_store.Backup).ToArray();
        async Task RemoveLocal(long mid)
        {
            if(!await ConfirmLibraryAsync("确定移除该用户？",mid.ToString())||ct.IsCancellationRequested)return;
            var ids=LocalBlacklist.Read(_store.Backup);ids.Remove(mid);SaveLocalBlacklist(ids);Render();
        }
        chips.ItemClick+=async(_,e)=>{if(e.ClickedItem is long mid&&!ct.IsCancellationRequested)await ShowUserAsync(mid);};
        chips.ContainerContentChanging+=(sender,args)=>
        {
            args.ItemContainer.ContextFlyout=null;
            if(args.InRecycleQueue||args.Item is not long mid)return;
            var menu=new MenuFlyout();var remove=new MenuFlyoutItem{Text="移除"};remove.Click+=async(_,_)=>await RemoveLocal(mid);menu.Items.Add(remove);args.ItemContainer.ContextFlyout=menu;
        };
        actions.Children.Add(AsyncButton("添加",async()=>
        {
            var input=new TextBox{Header="UID",InputScope=new InputScope{Names={new InputScopeName(InputScopeNameValue.Number)}}};
            var dialog=new ContentDialog{XamlRoot=Root.XamlRoot,Title="屏蔽用户",Content=input,PrimaryButtonText="确定",CloseButtonText="取消"};
            dialog.PrimaryButtonClick+=(_,args)=>{if(!long.TryParse(input.Text.Trim(),out var id)||id<=0){args.Cancel=true;Tip("请输入有效 UID");}};
            if(await dialog.ShowAsync()!=ContentDialogResult.Primary||ct.IsCancellationRequested)return;
            if(long.TryParse(input.Text.Trim(),out var mid)&&mid>0){var ids=LocalBlacklist.Read(_store.Backup);ids.Add(mid);SaveLocalBlacklist(ids);Render();Tip("屏蔽成功");}
        }));
        var transfer=new Button{Content="导入/导出"};var transferMenu=new MenuFlyout();transfer.Flyout=transferMenu;actions.Children.Add(transfer);
        string Export()=>new JsonArray(LocalBlacklist.Read(_store.Backup).Select(x=>(JsonNode?)JsonValue.Create(x)).ToArray()).ToJsonString(BackupDocument.JsonOptions);
        void Merge(string json)
        {
            var incoming=LocalBlacklist.Parse(json);var ids=LocalBlacklist.Read(_store.Backup);ids.UnionWith(incoming);SaveLocalBlacklist(ids);Render();Tip("导入成功");
        }
        void Option(string label,Func<Task> run)
        {
            var item=new MenuFlyoutItem{Text=label};item.Click+=async(_,_)=>{try{if(!ct.IsCancellationRequested)await run();}catch(OperationCanceledException){}catch(Exception ex){if(!ct.IsCancellationRequested)Report(ex);}};transferMenu.Items.Add(item);
        }
        Option("复制到剪贴板",()=>{var package=new DataPackage();package.SetText(Export());Clipboard.SetContent(package);Tip("已复制");return Task.CompletedTask;});
        Option("从剪贴板导入",async()=>{var data=Clipboard.GetContent();if(!data.Contains(StandardDataFormats.Text))throw new FormatException("剪贴板没有文本。");var json=await data.GetTextAsync();ct.ThrowIfCancellationRequested();Merge(json);});
        Option("导出文件",async()=>{var picker=new FileSavePicker{SuggestedFileName="blackMids"};InitializeWithWindow.Initialize(picker,WindowNative.GetWindowHandle(this));picker.FileTypeChoices.Add("JSON",[".json"]);if(await picker.PickSaveFileAsync() is {} file){ct.ThrowIfCancellationRequested();await FileIO.WriteTextAsync(file,Export());Tip("已导出");}});
        Option("从文件导入",async()=>{var picker=new FileOpenPicker();InitializeWithWindow.Initialize(picker,WindowNative.GetWindowHandle(this));picker.FileTypeFilter.Add(".json");if(await picker.PickSingleFileAsync() is {} file){if((await file.GetBasicPropertiesAsync()).Size>4*1024*1024)throw new FormatException("黑名单文件过大。");var json=await FileIO.ReadTextAsync(file);ct.ThrowIfCancellationRequested();Merge(json);}});
        var pager=new SourceUserPager(async(page,token)=>
        {
            var data=await _api.OnlineBlacklistAsync(page,token);token.ThrowIfCancellationRequested();
            // Source merges loaded online entries into the local set when leaving.
            // Persist on successful page load instead so unexpected exits do not lose them.
            var ids=LocalBlacklist.Read(_store.Backup);ids.UnionWith(data.Items.Select(x=>x.Id));SaveLocalBlacklist(ids);return data;
        });
        MenuFlyout Menu(SourceUserRow row)
        {
            var menu=new MenuFlyout();var remove=new MenuFlyoutItem{Text="移出在线黑名单"};
            remove.Click+=async(_,_)=>{try{if(!await ConfirmLibraryAsync("确定将 "+row.Title+" 移出黑名单？","")||ct.IsCancellationRequested)return;await _api.UnblockUserAsync(row.Id,ct);ct.ThrowIfCancellationRequested();pager.Items.Remove(row);var ids=LocalBlacklist.Read(_store.Backup);ids.Remove(row.Id);SaveLocalBlacklist(ids);Tip("移除成功");}catch(OperationCanceledException){}catch(Exception ex){if(!ct.IsCancellationRequested)Report(ex);}};
            menu.Items.Add(remove);return menu;
        }
        var online=BuildUserList(pager,ct,row=>ShowUserAsync(row.Id),Menu);
        localTab.Click+=(_,_)=>{localTab.IsChecked=true;onlineTab.IsChecked=false;Render();host.Content=local;};
        onlineTab.Click+=async(_,_)=>{localTab.IsChecked=false;onlineTab.IsChecked=true;host.Content=online.Root;if(pager.NextPage==1)await online.Load(false);};
        Render();host.Content=local;ShowPage(root);await Task.CompletedTask;
    }
}
