using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using System.Text.Json.Nodes;
using PiliPiliNEXT.Core;

namespace PiliPiliNEXT;

public sealed partial class MainWindow
{
    private DanmakuRuleSet _danmakuRules=new([]);
    private string _ruleAccount="";
    private CancellationTokenSource? _playerPageLoad;
    private Action? _closePlayerSubPage;
    private Func<DanmakuRule,Task>? _editDanmakuRule,_deleteDanmakuRule;
    private async void EditDanmakuRule_Click(object sender,RoutedEventArgs e){if(sender is Button{Tag:DanmakuRule rule}&&_editDanmakuRule is {} edit)await edit(rule);}
    private async void DeleteDanmakuRule_Click(object sender,RoutedEventArgs e){if(sender is Button{Tag:DanmakuRule rule}&&_deleteDanmakuRule is {} delete)await delete(rule);}
    private void RestoreDanmakuRules()
    {
        var mid=_store.Backup.Mid();if(_ruleAccount==mid)return;_ruleAccount=mid;
        var saved=_store.ReadDanmakuRules();_danmakuRules=saved.Str("mid")==mid?new(saved?["rules"].Items().Select(x=>new DanmakuRule(x.Long("id"),(int)x.Long("type"),x.Str("filter")))??[]):new([]);
    }
    // pages/video/widgets/header_mixin.dart::showSetDanmaku: same option keys, order and reset values.
    private async void DanmakuSettings_Click(object sender,RoutedEventArgs e)
    {
        var content=new StackPanel{Spacing=12,MinWidth=280};var dialog=new ContentDialog{XamlRoot=Root.XamlRoot,Title="弹幕设置",Content=new ScrollViewer{Content=content,MaxHeight=540},CloseButtonText="关闭"};var openRules=false;
        var manage=new Button{Content=$"屏蔽管理({_danmakuRules.Rules.Count})"};manage.Click+=(_,_)=>{openRules=true;dialog.Hide();};
        void Refresh(){DanmakuView.Configure(DanmakuPreferences.From(_store.Backup,_fullScreen));DanmakuView.Opacity=_store.Backup.Number("danmakuOpacity",1);}
        void SliderOption(string label,string key,double min,double max,double step,double fallback)
        {
            var row=new StackPanel{Spacing=4};var heading=new Grid();heading.ColumnDefinitions.Add(new(){Width=new(1,GridUnitType.Star)});heading.ColumnDefinitions.Add(new(){Width=GridLength.Auto});var text=new TextBlock{Text=label,VerticalAlignment=VerticalAlignment.Center};heading.Children.Add(text);var reset=new Button{Content="重置",MinHeight=32};Grid.SetColumn(reset,1);heading.Children.Add(reset);row.Children.Add(heading);
            var slider=new Slider{Minimum=min,Maximum=max,StepFrequency=step,Value=Math.Clamp(_store.Backup.Number(key,fallback),min,max)};slider.ValueChanged+=(_,args)=>{_store.Backup.Set(key,args.NewValue);Refresh();};reset.Click+=(_,_)=>slider.Value=fallback;row.Children.Add(slider);content.Children.Add(row);
        }
        SliderOption("智能云屏蔽","danmakuWeight",0,11,1,0);content.Children.Add(manage);content.Children.Add(Text("按类型屏蔽"));var types=new StackPanel{Orientation=Orientation.Horizontal,Spacing=6};content.Children.Add(types);
        foreach(var (label,type) in new[]{("滚动",2),("顶部",5),("底部",4),("彩色",6)})
        {var value=type;var check=new CheckBox{Content=label,IsChecked=_store.Backup.Settings["danmakuBlockType"].Items().Any(x=>x.ToString()==value.ToString())};check.Click+=(_,_)=>{var blocked=_store.Backup.Settings["danmakuBlockType"].Items().Select(x=>int.TryParse(x.ToString(),out var id)?id:-1).ToHashSet();if(check.IsChecked==true)blocked.Add(value);else blocked.Remove(value);_store.Backup.Settings["danmakuBlockType"]=new JsonArray(blocked.Where(x=>x>=0).Select(x=>(JsonNode?)JsonValue.Create(x)).ToArray());Refresh();};types.Children.Add(check);}
        SliderOption("不透明度","danmakuOpacity",0,1,.01,1);SliderOption("字体粗细","danmakuFontWeight",0,8,1,6);SliderOption("描边宽度","danmakuStrokeWidth",0,5,.1,2.5);
        SliderOption("字体大小","danmakuFontScale",.2,3,.05,1.4);SliderOption("全屏字体大小","danmakuFontScaleFS",.2,3,.05,1.7);
        SliderOption("滚动弹幕时长","danmakuDuration",1,20,.1,7);SliderOption("静态弹幕时长","danmakuStaticDuration",1,20,.1,4);SliderOption("弹幕行高","danmakuLineHeight",1,3,.1,1.6);SliderOption("显示区域","danmakuShowArea",.1,1,.1,.5);
        var staticToScroll=new ToggleSwitch{Header="静态弹幕转滚动",IsOn=_store.Backup.Bool("danmakuStatic2Scroll")};staticToScroll.Toggled+=(_,_)=>{_store.Backup.Set("danmakuStatic2Scroll",staticToScroll.IsOn);Refresh();};content.Children.Add(staticToScroll);
        foreach(var (label,key) in new[]{("滚动弹幕固定速度","danmakuFixedV"),("海量弹幕","danmakuMassiveMode")}){var toggle=new ToggleSwitch{Header=label,IsOn=_store.Backup.Bool(key)};toggle.Toggled+=(_,_)=>{_store.Backup.Set(key,toggle.IsOn);Refresh();};content.Children.Add(toggle);}
        await dialog.ShowAsync();_store.Save();if(openRules)await ShowDanmakuBlockAsync();
    }
    // pages/danmaku_block/view.dart::build,tabViewBuilder,_showAddDialog.
    private async Task ShowDanmakuBlockAsync()
    {
        _playerPageLoad?.Cancel();_playerPageLoad?.Dispose();_playerPageLoad=CancellationTokenSource.CreateLinkedTokenSource(_playerLoad?.Token??_pageLoad.Token);var ct=_playerPageLoad.Token;
        var controller=new DanmakuRuleController(_api);foreach(var rule in _danmakuRules.Rules)controller.Rules.Add(rule);var page=new Grid();page.RowDefinitions.Add(new(){Height=GridLength.Auto});page.RowDefinitions.Add(new(){Height=GridLength.Auto});page.RowDefinitions.Add(new(){Height=new(1,GridUnitType.Star)});
        var header=new StackPanel{Orientation=Orientation.Horizontal,Spacing=12};header.Children.Add(IconAction("\uE72B","返回",()=>_closePlayerSubPage?.Invoke()));header.Children.Add(new TextBlock{Text="弹幕屏蔽",FontSize=20,VerticalAlignment=VerticalAlignment.Center});page.Children.Add(header);
        var tabs=new StackPanel{Orientation=Orientation.Horizontal};Grid.SetRow(tabs,1);page.Children.Add(tabs);var list=new ListView{SelectionMode=ListViewSelectionMode.None,ItemTemplate=(DataTemplate)Root.Resources["DanmakuRuleTemplate"],HorizontalContentAlignment=HorizontalAlignment.Stretch,Padding=new(0,0,0,100)};Grid.SetRow(list,2);page.Children.Add(list);var selected=0;
        _closePlayerSubPage=()=>
        {
            _playerPageLoad?.Cancel();_danmakuRules=new(controller.Rules);var rules=new JsonArray(controller.Rules.Select(x=>(JsonNode?)new JsonObject{["id"]=x.Id,["type"]=x.Type,["filter"]=x.Filter}).ToArray());_store.SaveDanmakuRules(new JsonObject{["mid"]=_ruleAccount,["rules"]=rules});
            PlayerSubPage.Content=null;PlayerSubPage.Visibility=Visibility.Collapsed;PlayerPanel.Visibility=Visibility.Visible;_closePlayerSubPage=null;_editDanmakuRule=null;_deleteDanmakuRule=null;if(!_timelineLive)ApplyCurrentDanmaku(true);DanmakuView.Seek(_timelineLive?_liveClock.Elapsed.TotalSeconds:_playback.Player.PlaybackSession.Position.TotalSeconds);UpdatePlayerTimer();
        };
        var names=new[]{"关键词","正则","用户"};
        async Task Edit(DanmakuRule? rule=null)
        {
            var entry=new TextBox{Text=rule?.Filter??"",PlaceholderText=selected switch{0=>"输入过滤的关键词，其它类别请切换标签页后添加",1=>"输入//之间的正则表达式，无需包含头尾的/",_=>"输入用户UID"},TextWrapping=TextWrapping.Wrap,AcceptsReturn=false};
            var dialog=new ContentDialog{XamlRoot=Root.XamlRoot,Title=(rule is null?"添加新的":"编辑")+names[selected]+"规则",Content=entry,PrimaryButtonText="确定",CloseButtonText="取消"};
            if(await dialog.ShowAsync()!=ContentDialogResult.Primary)return;
            try{await controller.AddAsync(selected,entry.Text,rule,ct);}catch(ArgumentException ex){Tip(ex.Message);}catch(Exception ex){Report(ex);}Refresh();
        }
        void Refresh()
        {
            tabs.Children.Clear();for(var i=0;i<3;i++){var index=i;var tab=new Microsoft.UI.Xaml.Controls.Primitives.ToggleButton{Content=$"{names[i]}({controller.Rules.Count(x=>x.Type==i)})",IsChecked=i==selected,Style=(Style)Application.Current.Resources["PiliTab"]};tab.Click+=(_,_)=>{selected=index;Refresh();};tabs.Children.Add(tab);}
            list.ItemsSource=controller.Rules.Where(x=>x.Type==selected).ToArray();
        }
        _editDanmakuRule=rule=>Edit(rule);_deleteDanmakuRule=async rule=>{if(!await ConfirmLibraryAsync("确定删除该规则？",rule.Filter))return;try{await controller.DeleteAsync(rule,ct);Refresh();}catch(Exception ex){Report(ex);}};
        var add=new Button{Content="＋",Width=56,Height=56,CornerRadius=new(18),HorizontalAlignment=HorizontalAlignment.Right,VerticalAlignment=VerticalAlignment.Bottom,Margin=new(0,0,20,20)};Grid.SetRow(add,2);add.Click+=async(_,_)=>await Edit();page.Children.Add(add);
        PlayerSubPage.Content=page;PlayerSubPage.Visibility=Visibility.Visible;PlayerPanel.Visibility=Visibility.Collapsed;_playerTimer.Stop();DanmakuView.SetPaused(true);Refresh();
        try{await controller.LoadAsync(ct);if(!ct.IsCancellationRequested)Refresh();}catch(OperationCanceledException){}catch(Exception ex){Report(ex);}
    }
}
