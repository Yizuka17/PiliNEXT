using System.Globalization;
using System.Text.Json.Nodes;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using PiliPiliNEXT.Core;
namespace PiliPiliNEXT;
public sealed partial class MainWindow
{
    private bool _sponsorWriting;
    private string SponsorUserId()
    {
        var id=_store.Backup.Text("blockUserID");
        if(!SponsorBlock.ValidUserId(id)){id=SponsorBlock.NewUserId();_store.Backup.Set("blockUserID",id);_store.Save();}
        return id;
    }
    private async Task SponsorSegmentActionsAsync(SponsorSegment item,int version)
    {
        var options=new List<string>();if(item.End>0)options.Add(item.Mode==SponsorSkip.ShowOnly?"跳至此片段":"跳过此片段");if(item.Uuid.Length>0){options.Add("赞成票");options.Add("反对票");options.Add("更改类别");}
        if(options.Count==0)return;var choice=new ComboBox{ItemsSource=options,SelectedIndex=0,HorizontalAlignment=HorizontalAlignment.Stretch};
        var dialog=new ContentDialog{Title=SponsorBlock.Categories[item.Category].Title,Content=choice,PrimaryButtonText="确定",CloseButtonText="取消",XamlRoot=Root.XamlRoot};
        if(await dialog.ShowAsync()!=ContentDialogResult.Primary||version!=_sourceVersion||choice.SelectedItem is not string action)return;
        if(action.StartsWith("跳")){SkipSponsor(item,item.Mode!=SponsorSkip.ShowOnly);return;}
        if(_sponsorWriting||_playerLoad is null)return;int? vote=action=="赞成票"?1:action=="反对票"?0:null;int? category=null;
        if(vote is null){var categories=new ComboBox{ItemsSource=SponsorBlock.Categories.Select(x=>x.Title).ToArray(),SelectedIndex=item.Category};var change=new ContentDialog{Title="更改类别",Content=categories,PrimaryButtonText="提交",CloseButtonText="取消",XamlRoot=Root.XamlRoot};if(await change.ShowAsync()!=ContentDialogResult.Primary||version!=_sourceVersion||categories.SelectedIndex<0)return;category=categories.SelectedIndex;}
        if(version!=_sourceVersion||_playerLoad is null)return;var ct=_playerLoad.Token;_sponsorWriting=true;
        try{await SponsorBlock.VoteAsync(_store.Backup,item.Uuid,SponsorUserId(),vote,category,ct);if(!ct.IsCancellationRequested)Tip("投票成功");}
        catch(OperationCanceledException){}catch(Exception){if(!ct.IsCancellationRequested)Tip("投票失败");}finally{_sponsorWriting=false;}
    }
    private async void SponsorSubmit_Click(object sender,RoutedEventArgs e)
    {
        if(_sponsorWriting||_timelineLive||_offlinePlayback||_details is null||_playerLoad is null||_controlsLocked||!_store.Backup.Bool("enableSponsorBlock")){Tip("当前视频不支持提交片段");return;}
        var details=_details;var version=_sourceVersion;var cid=_cid;var part=details.Parts.FirstOrDefault(x=>x.Cid==cid);var bvid=part?.Bvid is {Length:>0} bv?bv:details.Card.Bvid;
        var duration=_playback.Player.PlaybackSession.NaturalDuration.TotalSeconds;if(duration<=0||bvid.Length==0||details.Card.SeasonId>0)return;var ct=_playerLoad.Token;
        var current=_playback.Player.PlaybackSession.Position.TotalSeconds;var panel=new StackPanel{Spacing=8};
        var start=new NumberBox{Header="开始时间（秒）",Value=current,Minimum=0,Maximum=duration,SmallChange=.1};var end=new NumberBox{Header="结束时间（秒）",Value=current,Minimum=0,Maximum=duration,SmallChange=.1};
        var category=new ComboBox{Header="类别",ItemsSource=SponsorBlock.Categories.Select(x=>x.Title).ToArray(),SelectedIndex=0,HorizontalAlignment=HorizontalAlignment.Stretch};
        var action=new ComboBox{Header="类型",HorizontalAlignment=HorizontalAlignment.Stretch};void UpdateActions(){if(category.SelectedIndex<0)return;action.ItemsSource=SponsorBlock.Actions[category.SelectedIndex];action.SelectedIndex=0;}category.SelectionChanged+=(_,_)=>UpdateActions();UpdateActions();
        panel.Children.Add(start);panel.Children.Add(end);panel.Children.Add(category);panel.Children.Add(action);panel.Children.Add(new TextBlock{Text="提交到所选空降助手服务器，请确认片段准确。",TextWrapping=TextWrapping.Wrap});
        var dialog=new ContentDialog{Title="提交片段",Content=panel,PrimaryButtonText="提交",CloseButtonText="取消",XamlRoot=Root.XamlRoot};
        if(await dialog.ShowAsync()!=ContentDialogResult.Primary||ct.IsCancellationRequested||version!=_sourceVersion||action.SelectedItem is not string kind)return;
        var draft=kind=="full"?new SponsorDraft(category.SelectedIndex,0,0,kind):kind=="poi"?new SponsorDraft(category.SelectedIndex,start.Value,start.Value,kind):new SponsorDraft(category.SelectedIndex,start.Value,end.Value,kind);
        if(!SponsorBlock.ValidDraft(draft,duration)){Tip("片段时间无效");return;}_sponsorWriting=true;
        try{await SponsorBlock.SubmitAsync(_store.Backup,bvid,cid,duration,SponsorUserId(),[draft],ct);if(!ct.IsCancellationRequested&&version==_sourceVersion){Tip("提交成功");if(_resolvedSource is {} source){ResetSponsor();await LoadSponsorAsync(details,source,cid,version,ct);}}}
        catch(OperationCanceledException){}catch(Exception){if(!ct.IsCancellationRequested)Tip("提交失败");}finally{_sponsorWriting=false;}
    }
    private async Task ShowSponsorPreferencesAsync(bool remember=true)
    {
        BeginSourceRoute("空降助手",remember);_restoreSourcePage=()=>ShowSponsorPreferencesAsync(false);var ct=_pageLoad.Token;var backup=_store.Backup;
        var panel=new StackPanel{Spacing=10,Padding=new(16),MaxWidth=640};
        var id=new TextBox{Header="用户 ID",Text=SponsorUserId()};var server=new TextBox{Header="服务器地址",Text=backup.Text("blockServer",SponsorBlock.DefaultServer)};
        var status=new TextBlock{Text="服务器状态：未检查",TextWrapping=TextWrapping.Wrap};var info=new TextBlock{Text="您的信息",TextWrapping=TextWrapping.Wrap};
        panel.Children.Add(server);panel.Children.Add(id);panel.Children.Add(ActionButton("随机用户 ID",()=>id.Text=SponsorBlock.NewUserId()));
        panel.Children.Add(ActionButton("保存",()=>{try{_=SponsorBlock.QueryUri(server.Text,"fixture",1);if(!SponsorBlock.ValidUserId(id.Text))throw new FormatException();backup.Set("blockServer",server.Text.TrimEnd('/'));backup.Set("blockUserID",id.Text);_store.Save();Tip("已保存");}catch(Exception){Tip("请输入有效 HTTPS 地址及至少 30 位字母数字 ID");}}));
        panel.Children.Add(status);panel.Children.Add(info);
        panel.Children.Add(AsyncButton("检查服务器状态及您的信息",async()=>{try{var ok=await SponsorBlock.StatusAsync(backup,ct);ct.ThrowIfCancellationRequested();status.Text=ok?"服务器状态：正常":"服务器状态：错误";var data=await SponsorBlock.UserAsync(backup,SponsorUserId(),ct);ct.ThrowIfCancellationRequested();info.Text=$"您提交了 {data.Count} 片段\n您为大家节省了 {data.Views} 片段（{data.Minutes:0.##} 分钟）";}catch(OperationCanceledException){}catch(Exception){if(!ct.IsCancellationRequested)status.Text="服务器请求失败";}}));
        for(var i=0;i<SponsorBlock.Categories.Length;i++)
        {
            var index=i;var color=SponsorBlock.Color(backup,index);var box=new TextBox{Header=SponsorBlock.Categories[index].Title+"颜色（RGB）",Text=(color&0xffffff).ToString("X6")};panel.Children.Add(box);
            box.LostFocus+=(_,_)=>{if(!uint.TryParse(box.Text,NumberStyles.HexNumber,CultureInfo.InvariantCulture,out var rgb)||box.Text.Length!=6)return;var values=Enumerable.Range(0,SponsorBlock.Categories.Length).Select(n=>(JsonNode?)JsonValue.Create(n==index?rgb.ToString("X6"):(SponsorBlock.Color(backup,n)&0xffffff).ToString("X6"))).ToArray();backup.Settings["blockColor"]=new JsonArray(values);_store.Save();};
        }
        ShowPage(new ScrollViewer{Content=panel,HorizontalScrollMode=ScrollMode.Disabled});await Task.CompletedTask;
    }
}
