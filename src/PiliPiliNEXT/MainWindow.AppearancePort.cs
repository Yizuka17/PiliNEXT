using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using Microsoft.UI.Xaml.Media;
using PiliPiliNEXT.Core;
using PiliPiliNEXT.Services;
using System.Text.Json.Nodes;
using System.Globalization;
using Windows.ApplicationModel.DataTransfer;
namespace PiliPiliNEXT;
public sealed partial class MainWindow
{
    private static Windows.UI.Color AppearanceColor(uint c)=>Windows.UI.Color.FromArgb((byte)(c>>24),(byte)(c>>16),(byte)(c>>8),(byte)c);
    private uint AppearanceSeed()
    {
        if(!_store.Backup.Bool("dynamicColor",true))return AppearancePort.Seed(_store.Backup.Number("customColor"));
        var c=_uiSettings.GetColorValue(Windows.UI.ViewManagement.UIColorType.Accent);return 0xFF000000u|((uint)c.R<<16)|((uint)c.G<<8)|c.B;
    }
    private void ApplyThemePalette()
    {
        var seed=AppearanceSeed();var resources=Application.Current.Resources;
        foreach(var key in new[]{"Light","Dark"})
        {
            if(!resources.ThemeDictionaries.TryGetValue(key,out var value)||value is not ResourceDictionary dict)continue;
            var dark=key=="Dark";var surface=dark?0xFF202020u:0xFFFAFAFAu;
            void Set(string name,uint color){if(dict.TryGetValue(name,out var brush)&&brush is SolidColorBrush b)b.Color=AppearanceColor(color);}
            Set("PiliCardBrush",AppearancePort.Mix(seed,surface,dark?.09:.08));
            Set("PiliSelectedBrush",AppearancePort.Mix(seed,surface,dark?.33:.25));
            Set("PiliMutedBrush",AppearancePort.Mix(seed,dark?0xFFBEBEBEu:0xFF686868u,.15));
            Set("PiliPrimaryBrush",AppearancePort.Mix(seed,dark?0xFFFFFFFFu:0xFF000000u,dark?.72:.65));
        }
    }
    private Task ShowColorSettingsAsync(bool remember=true)
    {
        BeginSourceRoute("选择应用主题",remember);_restoreSourcePage=()=>ShowColorSettingsAsync(false);
        var stack=new StackPanel{Padding=new(16),Spacing=12,MaxWidth=780};var backup=_store.Backup;
        var theme=new ComboBox{Header="主题模式",ItemsSource=new[]{"浅色","深色","跟随系统"},SelectedIndex=(int)Math.Clamp(backup.Number("themeMode",2),0,2),HorizontalAlignment=HorizontalAlignment.Stretch};
        theme.SelectionChanged+=(_,_)=>{backup.Set("themeMode",theme.SelectedIndex);_store.Save();};stack.Children.Add(theme);
        var dynamicColor=new ToggleSwitch{Header="动态取色",IsOn=backup.Bool("dynamicColor",true)};stack.Children.Add(dynamicColor);
        var palette=new Grid{ColumnSpacing=12,RowSpacing=12};for(var i=0;i<4;i++)palette.ColumnDefinitions.Add(new(){Width=new(1,GridUnitType.Star)});
        var chips=new List<Button>();
        Border? card=null;
        void Select(double value){backup.Set("customColor",value);backup.Set("dynamicColor",false);_store.Save();Update();}
        for(var i=0;i<AppearancePort.Colors.Length;i++)
        {
            var index=i;var color=AppearancePort.Colors[index];var row=i/4;while(palette.RowDefinitions.Count<=row)palette.RowDefinitions.Add(new(){Height=GridLength.Auto});
            var content=new StackPanel{Spacing=5,HorizontalAlignment=HorizontalAlignment.Center};content.Children.Add(new Border{Width=50,Height=40,CornerRadius=new(20),Background=new SolidColorBrush(AppearanceColor(color.Color))});content.Children.Add(Text(color.Label,12));
            var button=new Button{Content=content,HorizontalAlignment=HorizontalAlignment.Stretch,HorizontalContentAlignment=HorizontalAlignment.Center};button.Click+=(_,_)=>Select(index);Grid.SetColumn(button,i%4);Grid.SetRow(button,row);palette.Children.Add(button);chips.Add(button);
        }
        stack.Children.Add(palette);
        var custom=new ColorPicker{IsAlphaEnabled=false,IsAlphaSliderVisible=false,IsHexInputVisible=true,Color=AppearanceColor(AppearanceSeed())};
        var use=ActionButton("应用自定义颜色",()=>{var c=custom.Color;Select(0xFF000000u|((uint)c.R<<16)|((uint)c.G<<8)|c.B);});
        stack.Children.Add(new Expander{Header="自定义",Content=new StackPanel{Children={custom,use}}});
        var preview=new StackPanel{Spacing=8};preview.Children.Add(Text("主题预览",16));card=new Border{Background=new SolidColorBrush(AppearanceColor(AppearancePort.Mix(AppearanceSeed(),0xFFFAFAFA,.15))),CornerRadius=new(12),Padding=new(16),Child=Text("推荐视频 · 首页 / 动态 / 我的",15)};preview.Children.Add(card);stack.Children.Add(preview);
        void Update(){foreach(var chip in chips)chip.IsEnabled=!backup.Bool("dynamicColor",true);if(dynamicColor.IsOn!=backup.Bool("dynamicColor",true))dynamicColor.IsOn=backup.Bool("dynamicColor",true);foreach(var (button,i) in chips.Select((x,i)=>(x,i)))button.BorderThickness=new(!dynamicColor.IsOn&&backup.Number("customColor")==i?2:0);if(card is not null)card.Background=new SolidColorBrush(AppearanceColor(AppearancePort.Mix(AppearanceSeed(),Root.ActualTheme==ElementTheme.Dark?0xFF202020u:0xFFFAFAFAu,.2)));}
        dynamicColor.Toggled+=(_,_)=>{backup.Set("dynamicColor",dynamicColor.IsOn);_store.Save();Update();};Update();ShowPage(Scroller(stack));return Task.CompletedTask;
    }
    private int[]? _appliedNavigation;
    private void ApplyNavigationOrder()
    {
        var order=AppearancePort.Navigation(_store.Backup.Settings["navBarSort"]);
        if(_appliedNavigation is not null&&_appliedNavigation.SequenceEqual(order))return;
        _appliedNavigation=order;
        var rail=RailDestinations.Children.OfType<ToggleButton>().ToDictionary(x=>x.Tag?.ToString()??"");
        foreach(var button in rail.Values)button.Visibility=Visibility.Collapsed;
        // Retain the actual named elements; changing order never reconstructs their templates.
        RailDestinations.Children.Clear();foreach(var id in order.Concat(Enumerable.Range(0,3).Except(order))){if(rail.TryGetValue(AppearancePort.Destinations[id],out var button)){button.Visibility=order.Contains(id)?Visibility.Visible:Visibility.Collapsed;RailDestinations.Children.Add(button);}}
        foreach(var button in BottomNavigation.Children.OfType<Button>())
        {
            var id=Array.IndexOf(AppearancePort.Destinations,button.Tag?.ToString());var index=Array.IndexOf(order,id);button.Visibility=index>=0?Visibility.Visible:Visibility.Collapsed;Grid.SetColumn(button,Math.Max(0,index));
        }
        for(var i=0;i<BottomNavigation.ColumnDefinitions.Count;i++)BottomNavigation.ColumnDefinitions[i].Width=i<order.Length?new GridLength(1,GridUnitType.Star):new GridLength(0);
    }
    private Task ShowBarSettingsAsync(bool remember=true)
    {
        BeginSourceRoute("导航栏编辑",remember);_restoreSourcePage=()=>ShowBarSettingsAsync(false);
        var active=AppearancePort.Navigation(_store.Backup.Settings["navBarSort"]);var order=active.Concat(Enumerable.Range(0,3).Except(active)).ToList();var selected=active.ToHashSet();
        var stack=new StackPanel{Spacing=10,Padding=new(16),MaxWidth=600};var list=new StackPanel{Spacing=6};stack.Children.Add(list);
        void Render()
        {
            list.Children.Clear();foreach(var id in order.ToArray())
            {
                var row=new Grid{ColumnSpacing=8};row.ColumnDefinitions.Add(new(){Width=new(1,GridUnitType.Star)});row.ColumnDefinitions.Add(new(){Width=GridLength.Auto});row.ColumnDefinitions.Add(new(){Width=GridLength.Auto});
                var check=new CheckBox{Content=AppearancePort.Destinations[id],IsChecked=selected.Contains(id)};check.Checked+=(_,_)=>selected.Add(id);check.Unchecked+=(_,_)=>selected.Remove(id);row.Children.Add(check);
                var up=ActionButton("上移",()=>{var i=order.IndexOf(id);if(i>0){(order[i],order[i-1])=(order[i-1],order[i]);Render();}});up.IsEnabled=order.IndexOf(id)>0;Grid.SetColumn(up,1);row.Children.Add(up);
                var down=ActionButton("下移",()=>{var i=order.IndexOf(id);if(i<order.Count-1){(order[i],order[i+1])=(order[i+1],order[i]);Render();}});down.IsEnabled=order.IndexOf(id)<order.Count-1;Grid.SetColumn(down,2);row.Children.Add(down);list.Children.Add(row);
            }
        }
        stack.Children.Add(ActionButton("保存",()=>{if(selected.Count==0){Tip("至少保留一个导航项");return;}_store.Backup.Settings["navBarSort"]=new JsonArray(order.Where(selected.Contains).Select(x=>(JsonNode?)JsonValue.Create(x)).ToArray());_store.Save();Tip("保存成功");}));
        stack.Children.Add(ActionButton("重置",()=>{_store.Backup.Settings.Remove("navBarSort");_store.Save();order=[0,1,2];selected=[0,1,2];Render();Tip("已重置");}));Render();ShowPage(Scroller(stack));return Task.CompletedTask;
    }
    private async Task ShowSpaceSettingsAsync(bool remember=true)
    {
        if(_api.Incognito||_store.Backup.Mid()=="0"){Tip("请先登录");return;}
        BeginSourceRoute("空间设置",remember);_restoreSourcePage=()=>ShowSpaceSettingsAsync(false);var ct=_pageLoad.Token;var account=_store.Backup.Mid();
        var stack=new StackPanel{Padding=new(16),Spacing=8,MaxWidth=650};var status=Text("正在加载…");stack.Children.Add(status);ShowPage(Scroller(stack));
        try
        {
            var fields=await _api.SpacePrivacyAsync(ct);ct.ThrowIfCancellationRequested();if(account!=_store.Backup.Mid())return;
            stack.Children.Clear();var changed=new Dictionary<string,int>();var original=fields.Where(x=>x.Value.HasValue).ToDictionary(x=>x.Key,x=>x.Value!.Value);var group=-1;var switches=new List<ToggleSwitch>();
            foreach(var field in fields)
            {
                if(group!=field.Group){group=field.Group;stack.Children.Add(Text(new[]{"公开内容","个人资料","投稿列表"}[group],16));}
                var toggle=new ToggleSwitch{Header=field.Label,IsOn=field.Enabled,IsEnabled=field.Value.HasValue};
                toggle.Toggled+=(_,_)=>{var val=field.Encode(toggle.IsOn);if(original.GetValueOrDefault(field.Key,-1)==val)changed.Remove(field.Key);else changed[field.Key]=val;};switches.Add(toggle);stack.Children.Add(toggle);
            }
            var save=AsyncButton("保存修改",async()=>
            {
                if(ct.IsCancellationRequested||account!=_store.Backup.Mid()||_api.Incognito||changed.Count==0)return;
                var snapshot=original.ToDictionary(x=>x.Key,x=>changed.GetValueOrDefault(x.Key,x.Value));foreach(var toggle in switches)toggle.IsEnabled=false;
                try{await _api.SaveSpacePrivacyAsync(snapshot,ct);if(!ct.IsCancellationRequested&&account==_store.Backup.Mid()){Tip("保存成功");foreach(var kv in snapshot)original[kv.Key]=kv.Value;foreach(var key in changed.Where(x=>original.GetValueOrDefault(x.Key,-1)==x.Value).Select(x=>x.Key).ToArray())changed.Remove(key);}}
                catch(OperationCanceledException){}catch(Exception ex){if(!ct.IsCancellationRequested)Report(ex);}finally{if(!ct.IsCancellationRequested&&account==_store.Backup.Mid())for(var i=0;i<switches.Count;i++)switches[i].IsEnabled=fields[i].Value.HasValue;}
            });stack.Children.Add(save);stack.Children.Add(Text("修改后点击保存，未返回的字段不会写入。",12));
        }
        catch(OperationCanceledException){}catch(Exception){if(!ct.IsCancellationRequested){status.Text="空间设置加载失败";stack.Children.Add(AsyncButton("重试",()=>ShowSpaceSettingsAsync(false)));}}
    }
    private static string LogPath=>Path.Combine(AppStore.Root,"diagnostics.log");
    private void CaptureDiagnostic(Exception ex)
    {
        if(!_store.Backup.Bool("enableLog",true))return;
        try
        {
            Directory.CreateDirectory(AppStore.Root);
            if(File.Exists(LogPath)&&new FileInfo(LogPath).Length>128*1024)File.Delete(LogPath);
            // Do not record exception messages, request URLs, cookies, arguments or user paths.
            var method=ex.TargetSite?.DeclaringType?.FullName+"."+ex.TargetSite?.Name;
            File.AppendAllText(LogPath,DateTimeOffset.Now.ToString("O")+" | "+ex.GetType().Name+" | 0x"+ex.HResult.ToString("X8")+" | "+method+Environment.NewLine);
        }catch{}
    }
    private Task ShowLogsAsync(bool remember=true)
    {
        BeginSourceRoute("日志",remember);_restoreSourcePage=()=>ShowLogsAsync(false);
        var stack=new StackPanel{Padding=new(16),Spacing=10};var enabled=new ToggleSwitch{Header="开启日志",IsOn=_store.Backup.Bool("enableLog",true)};enabled.Toggled+=(_,_)=>{_store.Backup.Set("enableLog",enabled.IsOn);_store.Save();};stack.Children.Add(enabled);
        var info=Text("相关信息\nPiliPiliNEXT "+typeof(MainWindow).Assembly.GetName().Version+"\nWindows "+Environment.OSVersion.Version+" · "+System.Runtime.InteropServices.RuntimeInformation.ProcessArchitecture,14);stack.Children.Add(info);
        var content=new TextBox{IsReadOnly=true,AcceptsReturn=true,TextWrapping=TextWrapping.Wrap,MinHeight=240};
        void Read(){try{content.Text=File.Exists(LogPath)?new FileInfo(LogPath).Length<=256*1024?string.Join(Environment.NewLine,File.ReadLines(LogPath).Reverse().Take(500)):"日志过大，请清空后重试":"暂无日志";}catch{content.Text="日志读取失败";}}
        var actions=new StackPanel{Orientation=Orientation.Horizontal,Spacing=6};actions.Children.Add(ActionButton("刷新",Read));actions.Children.Add(ActionButton("复制日志",()=>{var package=new DataPackage();package.SetText(info.Text+Environment.NewLine+content.Text);Clipboard.SetContent(package);Tip("已复制");}));actions.Children.Add(AsyncButton("清空日志",async()=>{if(await ConfirmLibraryAsync("清空日志","确定删除本地诊断日志？")){try{File.Delete(LogPath);Read();Tip("已清空");}catch(Exception ex){Report(ex);}}}));actions.Children.Add(AsyncButton("错误反馈",async()=>{await Windows.System.Launcher.LaunchUriAsync(new Uri("https://github.com/Yizuka17/PiliNEXT/issues"));}));stack.Children.Add(actions);stack.Children.Add(content);Read();ShowPage(Scroller(stack));return Task.CompletedTask;
    }
}
