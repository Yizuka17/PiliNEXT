using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using Microsoft.UI.Xaml.Media;
using PiliPiliNEXT.Core;
using System.Text.Json.Nodes;

namespace PiliPiliNEXT;

public sealed partial class MainWindow
{
    // lib/pages/setting/view.dart::_items and landscape Row(flex:4, flex:6).
    private void ShowOriginalSettings()
    {
        Tabs.Visibility=Visibility.Collapsed;Header.Visibility=Visibility.Visible;SearchBox.Visibility=Visibility.Collapsed;BackButton.Visibility=Visibility.Visible;
        var categories=new (string Title,string Subtitle,string Glyph)[]{
            ("隐私设置","账号、黑名单","\uE72E"),("推荐流设置","推荐来源（web/app）、刷新保留内容、过滤器","\uE707"),("音视频设置","画质、音质、解码、缓冲、音频输出等","\uE714"),("播放器设置","双击/长按、全屏、后台播放、弹幕、字幕、底部进度条等","\uE815"),("弹幕设置","点击弹幕、弹幕行高、彩色弹幕、合并弹幕","\uE8F2"),("评论设置","过滤、屏蔽、记录、默认展示等","\uE90A"),("动态设置","过滤、屏蔽、默认展示等","\uE7C1"),("外观设置","横屏适配（平板）、侧栏、列宽、首页、动态红点、主题、字号、图片、帧率等","\uE790"),("其它设置","震动、搜索、收藏、ai、评论、动态、代理、更新检查等","\uEA86"),("WebDAV 设置","","\uE753"),("关于","","\uE946")};
        var layout=new Grid();layout.ColumnDefinitions.Add(new(){Width=new(4,GridUnitType.Star)});layout.ColumnDefinitions.Add(new(){Width=new(1)});layout.ColumnDefinitions.Add(new(){Width=new(6,GridUnitType.Star)});
        var list=new ListView{SelectionMode=ListViewSelectionMode.Single,HorizontalContentAlignment=HorizontalAlignment.Stretch};
        foreach(var category in categories)
        {
            var content=new Grid{Padding=new(12,14,12,14),ColumnSpacing=16};content.ColumnDefinitions.Add(new(){Width=new(24)});content.ColumnDefinitions.Add(new(){Width=new(1,GridUnitType.Star)});content.Children.Add(new FontIcon{Glyph=category.Glyph,FontSize=22});var text=new StackPanel{Spacing=5};text.Children.Add(Text(category.Title,16));var subtitle=Text(category.Subtitle,12);subtitle.Opacity=.6;text.Children.Add(subtitle);Grid.SetColumn(text,1);content.Children.Add(text);list.Items.Add(content);
        }
        layout.Children.Add(list);var divider=new Border{Background=(Brush)Application.Current.Resources["DividerStrokeColorDefaultBrush"]};Grid.SetColumn(divider,1);layout.Children.Add(divider);
        var host=new ContentControl{HorizontalContentAlignment=HorizontalAlignment.Stretch,VerticalContentAlignment=VerticalAlignment.Stretch};Grid.SetColumn(host,2);layout.Children.Add(host);
        list.SelectionChanged+=(_,_)=>{if(list.SelectedIndex<0)return;var title=categories[list.SelectedIndex].Title;PageTitle.Text=title;host.Content=BuildSettingsCategory(title);};
        ShowPage(layout);list.SelectedIndex=0;
    }
    private UIElement BuildSettingsCategory(string title)
    {
        var stack=new StackPanel{Spacing=16,Padding=new(20,16,20,40)};
        void Switch(string label,string key,bool fallback=true)
        {var toggle=new ToggleSwitch{Header=label,IsOn=_store.Backup.Bool(key,fallback)};toggle.Toggled+=(_,_)=>{_store.Backup.Set(key,toggle.IsOn);_store.Save();};stack.Children.Add(toggle);}
        switch(title)
        {
            case "隐私设置":
                stack.Children.Add(AsyncButton("黑名单管理",ShowBlacklistAsync));stack.Children.Add(AsyncButton("切换账号",ShowAccountModesAsync));break;
            case "外观设置":
                var theme=new ComboBox{Header="主题",HorizontalAlignment=HorizontalAlignment.Stretch};foreach(var label in new[]{"浅色","深色","跟随系统"})theme.Items.Add(label);theme.SelectedIndex=(int)_store.Backup.Number("themeMode",2);theme.SelectionChanged+=(_,_)=>{_store.Backup.Set("themeMode",theme.SelectedIndex);_store.Save();};stack.Children.Add(theme);
                var labelsToggle=new ToggleSwitch{Header="隐藏侧栏文字",IsOn=_store.Backup.Bool("hideSideBarLabel")};labelsToggle.Toggled+=(_,_)=>{_store.Backup.Set("hideSideBarLabel",labelsToggle.IsOn);_store.Save();RailColumn.Width=new(labelsToggle.IsOn?80:130);foreach(var panel in RailDestinations.Children.OfType<ToggleButton>().Select(x=>x.Content).OfType<StackPanel>())if(panel.Children[1] is TextBlock text)text.Visibility=labelsToggle.IsOn?Visibility.Collapsed:Visibility.Visible;};stack.Children.Add(labelsToggle);
                var width=new Slider{Header="推荐视频卡片宽度",Minimum=180,Maximum=420,StepFrequency=10,Value=_store.Backup.Number("recommendCardWidth",240)};width.ValueChanged+=(_,e)=>{_store.Backup.Set("recommendCardWidth",e.NewValue);ReflowCards();};stack.Children.Add(width);
                var material=new ComboBox{Header="窗口材质",HorizontalAlignment=HorizontalAlignment.Stretch};var materials=new[]{"Mica","MicaAlt","Acrylic","Solid"};foreach(var label in new[]{"Mica","Mica Alt","Acrylic","纯色"})material.Items.Add(label);material.SelectedIndex=Math.Max(0,Array.IndexOf(materials,_store.Text("material","Mica")));material.SelectionChanged+=(_,_)=>_store.Set("material",materials[material.SelectedIndex]);stack.Children.Add(material);
                var strength=new Slider{Header="材质强度",Minimum=0,Maximum=100,StepFrequency=1,Value=_store.Number("materialStrength",65)};strength.ValueChanged+=(_,e)=>{_store.Preferences["materialStrength"]=e.NewValue;_store.Preferences["materialSystemDefault"]=false;ApplyAppearance();_appearanceSave??=DispatcherQueue.CreateTimer();_appearanceSave.IsRepeating=false;_appearanceSave.Interval=TimeSpan.FromMilliseconds(250);_appearanceSave.Stop();_appearanceSave.Tick-=SaveAppearance;_appearanceSave.Tick+=SaveAppearance;_appearanceSave.Start();};stack.Children.Add(strength);stack.Children.Add(ActionButton("恢复系统默认",()=>{strength.Value=65;_store.Set("materialSystemDefault",true);}));
                var motion=new ToggleSwitch{Header="控件动效",IsOn=_store.Bool("animations",true)};motion.Toggled+=(_,_)=>_store.Set("animations",motion.IsOn);stack.Children.Add(motion);break;
            case "播放器设置":Switch("自动播放","autoPlayEnable",false);Switch("最小化时暂停/还原时播放","pauseOnMinimize",false);Switch("启用键盘控制","keyboardControl");Switch("双击快退/快进","enableQuickDouble");Switch("左右侧滑动调节亮度/音量","enableSlideVolumeBrightness");Switch("滚轮调节音量","enableScrollVolume");Switch("中间滑动进入/退出全屏","enableSlideFS");Switch("全屏手势反向","fullScreenGestureReverse",false);Switch("滑动快进/快退使用相对时长","useRelativeSlide",false);Switch("延长播放控件显示时间","enableLongShowControl",false);break;
            case "音视频设置":
                var quality=new ComboBox{Header="默认视频画质",HorizontalAlignment=HorizontalAlignment.Stretch};foreach(var item in new(int,string)[]{(16,"360P"),(32,"480P"),(64,"720P"),(80,"1080P"),(112,"1080P+"),(116,"1080P60"),(120,"4K")})quality.Items.Add(new ComboBoxItem{Content=item.Item2,Tag=item.Item1});quality.SelectedItem=quality.Items.OfType<ComboBoxItem>().FirstOrDefault(x=>(int)x.Tag==(int)_store.Backup.Number("defaultVideoQa",80));quality.SelectionChanged+=(_,_)=>{if(quality.SelectedItem is ComboBoxItem{Tag:int id}){_store.Backup.Set("defaultVideoQa",id);_store.Save();}};stack.Children.Add(quality);break;
            case "弹幕设置":
                Switch("弹幕开关","enableShowDanmaku");
                var lineHeight=new NumberBox{Header="弹幕行高",Value=_store.Backup.Number("danmakuLineHeight",1.6),Minimum=1,Maximum=3,SmallChange=.1,SpinButtonPlacementMode=NumberBoxSpinButtonPlacementMode.Compact};lineHeight.ValueChanged+=(_,e)=>{if(double.IsFinite(e.NewValue)){_store.Backup.Set("danmakuLineHeight",Math.Round(e.NewValue,1));_store.Save();}};stack.Children.Add(lineHeight);
                Switch("显示会员彩色弹幕","showVipDanmaku");Switch("合并弹幕","mergeDanmaku",false);break;
            case "关于":
                stack.Children.Add(Text("PiliPiliNEXT",22));stack.Children.Add(Text("0.1.1.0"));stack.Children.Add(AsyncButton("导入设置",()=>ImportBackupAsync(false)));stack.Children.Add(AsyncButton("导出设置",()=>ExportBackupAsync(false)));stack.Children.Add(AsyncButton("导入账户",()=>ImportBackupAsync(true)));stack.Children.Add(AsyncButton("导出账户",()=>ExportBackupAsync(true)));stack.Children.Add(Text("PiliPili / PiliPlus · GPL-3.0",12));break;
            case "其它设置":
                Switch("显示热门推荐","showHotRcmd",false);Switch("收藏夹播放全部","enablePlayAll");
                var eco=new ToggleSwitch{Header="节能模式",IsOn=_store.Bool("eco",true)};eco.Toggled+=(_,_)=>{_store.Set("eco",eco.IsOn);_playerTimer.Interval=TimeSpan.FromMilliseconds(eco.IsOn?500:250);DanmakuView.Density=eco.IsOn?.7:1;};stack.Children.Add(eco);break;
            default:stack.Children.Add(Text("此页尚未完成移植。"));break;
        }
        return Scroller(stack);
    }
    private void ReflowCards()=>UpdateVideoGridLayout(VideoGrid.ActualWidth);
    private async Task ShowBlacklistAsync()
    {try{var data=await _api.GetAsync("/x/relation/blacks",new(){["pn"]="1",["ps"]="50"},ct:_pageLoad.Token);var list=new ListView{SelectionMode=ListViewSelectionMode.None};foreach(var user in data["list"].Items())list.Items.Add(Text(user.Str("uname")));if(list.Items.Count==0)list.Items.Add(Text("暂无拉黑用户"));await new ContentDialog{XamlRoot=Root.XamlRoot,Title="黑名单管理",Content=list,CloseButtonText="关闭"}.ShowAsync();}catch(Exception ex){Report(ex);}}
}
