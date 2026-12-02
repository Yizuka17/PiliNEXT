using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using Microsoft.UI.Xaml.Media;
using PiliPiliNEXT.Core;
using System.Globalization;
using System.Text.RegularExpressions;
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
        var portrait=Root.ActualWidth<720;
        void Layout()
        {
            var narrow=(layout.ActualWidth>0?layout.ActualWidth:Root.ActualWidth)<720;
            if(narrow){layout.ColumnDefinitions[0].Width=new(1,GridUnitType.Star);layout.ColumnDefinitions[1].Width=new(0);layout.ColumnDefinitions[2].Width=new(0);Grid.SetColumn(host,0);list.Visibility=list.SelectedIndex<0?Visibility.Visible:Visibility.Collapsed;host.Visibility=list.SelectedIndex<0?Visibility.Collapsed:Visibility.Visible;divider.Visibility=Visibility.Collapsed;}
            else{layout.ColumnDefinitions[0].Width=new(4,GridUnitType.Star);layout.ColumnDefinitions[1].Width=new(1);layout.ColumnDefinitions[2].Width=new(6,GridUnitType.Star);Grid.SetColumn(host,2);list.Visibility=host.Visibility=divider.Visibility=Visibility.Visible;if(list.SelectedIndex<0)list.SelectedIndex=0;}
            portrait=narrow;
        }
        list.SelectionChanged+=(_,_)=>{if(list.SelectedIndex<0){PageTitle.Text="设置";host.Content=null;}else{var title=categories[list.SelectedIndex].Title;PageTitle.Text=title;host.Content=BuildSettingsCategory(title);}if(portrait)Layout();};
        _settingsBack=()=>{if(!portrait||list.SelectedIndex<0)return false;list.SelectedIndex=-1;return true;};
        layout.SizeChanged+=(_,_)=>Layout();
        var root=new Grid();root.RowDefinitions.Add(new(){Height=GridLength.Auto});root.RowDefinitions.Add(new(){Height=new(1,GridUnitType.Star)});var find=AsyncButton("搜索",()=>ShowSettingsSearchAsync());find.Margin=new(12,4,12,8);find.HorizontalAlignment=HorizontalAlignment.Stretch;root.Children.Add(find);Grid.SetRow(layout,1);root.Children.Add(layout);ShowPage(root);if(Root.ActualWidth>=720)list.SelectedIndex=0;Layout();
    }
    private async Task ShowSettingsSearchAsync(bool remember=true,string initial="")
    {
        BeginSourceRoute("设置搜索",remember);var ct=_pageLoad.Token;
        var query=new TextBox{PlaceholderText="搜索设置",Text=initial};_restoreSourcePage=()=>ShowSettingsSearchAsync(false,query.Text);
        var root=new Grid{Padding=new(12),RowSpacing=8};root.RowDefinitions.Add(new(){Height=GridLength.Auto});root.RowDefinitions.Add(new(){Height=new(1,GridUnitType.Star)});root.Children.Add(query);
        var results=new StackPanel{Spacing=12};var scroll=Scroller(results);Grid.SetRow(scroll,1);root.Children.Add(scroll);
        var categories=new[]{"其它设置","弹幕设置","评论设置","动态设置","隐私设置","推荐流设置","音视频设置","播放器设置","外观设置"};
        var timer=DispatcherQueue.CreateTimer();timer.Interval=TimeSpan.FromMilliseconds(250);timer.IsRepeating=false;
        string Label(UIElement element)=>element switch{ToggleSwitch t=>t.Header?.ToString()??"",NumberBox n=>n.Header?.ToString()??"",ComboBox c=>c.Header?.ToString()??"",TextBox b=>b.Header?.ToString()??"",Slider s=>s.Header?.ToString()??"",Button b=>b.Content?.ToString()??"",CheckBox b=>b.Content?.ToString()??"",TextBlock t=>t.Text,StackPanel panel=>string.Join(" ",panel.Children.Select(Label)),_=>""};
        void Render()
        {
            if(ct.IsCancellationRequested)return;
            results.Children.Clear();var term=query.Text.Trim();if(term.Length==0){results.Children.Add(Text("搜索设置名称",13));return;}
            var count=0;
            foreach(var category in categories)
            {
                if(BuildSettingsCategory(category) is not ScrollViewer{Content:StackPanel source})continue;
                var items=source.Children.ToArray();var selected=new HashSet<int>();
                for(var i=0;i<items.Length;i++)
                {
                    var label=Label(items[i]);
                    if(label.Length==0||!(label.Contains(term,StringComparison.OrdinalIgnoreCase)||category.Contains(term,StringComparison.OrdinalIgnoreCase)))continue;
                    selected.Add(i);
                    // Keep the original apply/save command paired with its editor.
                    if(items[i] is TextBox&&i+1<items.Length&&items[i+1] is Button)selected.Add(i+1);
                    if(items[i] is Button&&i>0&&items[i-1] is TextBox)selected.Add(i-1);
                }
                if(selected.Count==0)continue;
                var section=new StackPanel{Spacing=8,Padding=new(8)};var heading=Text(category,14);heading.FontWeight=Microsoft.UI.Text.FontWeights.SemiBold;section.Children.Add(heading);
                source.Children.Clear();
                foreach(var i in selected.Order()){section.Children.Add(items[i]);count++;}
                results.Children.Add(section);
            }
            if(count==0)results.Children.Add(Text("没有匹配的设置",13));
        }
        timer.Tick+=(_,_)=>Render();query.TextChanged+=(_,_)=>{timer.Stop();if(!ct.IsCancellationRequested)timer.Start();};
        root.Unloaded+=(_,_)=>timer.Stop();ShowPage(root);query.Focus(FocusState.Programmatic);Render();await Task.CompletedTask;
    }
    private Func<bool>? _settingsBack;
    private UIElement BuildSettingsCategory(string title)
    {
        var stack=new StackPanel{Spacing=16,Padding=new(20,16,20,40)};
        var backup=_store.Backup;
        void Save(string key){InvalidateSettingsCache(key);_store.Save();}
        void Group(string label){var heading=Text(label,14);heading.FontWeight=Microsoft.UI.Text.FontWeights.SemiBold;stack.Children.Add(heading);}
        void Note(string label){var note=Text(label,12);note.TextWrapping=TextWrapping.Wrap;note.Opacity=.7;stack.Children.Add(note);}
        void Switch(string label,string key,bool fallback=true)
        {var toggle=new ToggleSwitch{Header=label,IsOn=backup.Bool(key,fallback)};toggle.Toggled+=(_,_)=>{backup.Set(key,toggle.IsOn);Save(key);};stack.Children.Add(toggle);}
        void Choice(string label,string key,(int Id,string Label)[] options,int fallback,bool video=false)
        {
            var target=video?backup.Video:backup.Settings;var current=(int)Math.Clamp(target.Double(key,fallback),int.MinValue,int.MaxValue);
            var combo=new ComboBox{Header=label,HorizontalAlignment=HorizontalAlignment.Stretch};
            foreach(var option in options)combo.Items.Add(new ComboBoxItem{Content=option.Label,Tag=option.Id});
            if(!options.Any(x=>x.Id==current))combo.Items.Add(new ComboBoxItem{Content="当前值："+current,Tag=current});
            combo.SelectedItem=combo.Items.OfType<ComboBoxItem>().FirstOrDefault(x=>(int)x.Tag==current);
            combo.SelectionChanged+=(_,_)=>{if(combo.SelectedItem is ComboBoxItem{Tag:int id}){target[key]=id;Save(key);}};stack.Children.Add(combo);
        }
        void EnumChoice(string label,string key,string[] options,int fallback=0,bool video=false)=>Choice(label,key,options.Select((x,i)=>(i,x)).ToArray(),fallback,video);
        void Number(string label,string key,double fallback,double min,double max,double step=1,bool video=false)
        {
            var target=video?backup.Video:backup.Settings;var original=target.Double(key,fallback);
            var box=new NumberBox{Header=label,Minimum=min,Maximum=max,SmallChange=step,LargeChange=step*5,Value=Math.Clamp(original,min,max),SpinButtonPlacementMode=NumberBoxSpinButtonPlacementMode.Compact};
            box.ValueChanged+=(_,e)=>{if(!double.IsFinite(e.NewValue))return;var value=Math.Clamp(e.NewValue,min,max);if(step==1)target[key]=(int)Math.Round(value);else target[key]=Math.Round(value,3);Save(key);};stack.Children.Add(box);
        }
        void Pattern(string label,string key)
        {
            var box=new TextBox{Header=label,Text=backup.Text(key),PlaceholderText="正则表达式，留空关闭过滤"};var apply=new Button{Content="应用过滤规则"};apply.Click+=(_,_)=>{try{if(box.Text.Length>0)_=new Regex(box.Text,RegexOptions.IgnoreCase,TimeSpan.FromMilliseconds(100));backup.Set(key,box.Text);Save(key);Tip("已保存");}catch(ArgumentException){Tip("正则表达式无效，未保存");}};stack.Children.Add(box);stack.Children.Add(apply);
        }
        switch(title)
        {
            case "隐私设置":
                stack.Children.Add(AsyncButton("空间设置",()=>ShowSpaceSettingsAsync()));stack.Children.Add(AsyncButton("黑名单管理",ShowBlacklistAsync));stack.Children.Add(AsyncButton("切换账号",ShowAccountModesAsync));break;
            case "外观设置":
                stack.Children.Add(AsyncButton("选择应用主题",()=>ShowColorSettingsAsync()));stack.Children.Add(AsyncButton("App字体设置",()=>ShowFontSettingsAsync()));stack.Children.Add(AsyncButton("屏幕帧率设置",()=>ShowDisplayModeAsync()));stack.Children.Add(AsyncButton("导航栏编辑",()=>ShowBarSettingsAsync()));
                var theme=new ComboBox{Header="主题",HorizontalAlignment=HorizontalAlignment.Stretch};foreach(var label in new[]{"浅色","深色","跟随系统"})theme.Items.Add(label);theme.SelectedIndex=(int)_store.Backup.Number("themeMode",2);theme.SelectionChanged+=(_,_)=>{_store.Backup.Set("themeMode",theme.SelectedIndex);_store.Save();};stack.Children.Add(theme);
                var labelsToggle=new ToggleSwitch{Header="隐藏侧栏文字",IsOn=_store.Backup.Bool("hideSideBarLabel")};labelsToggle.Toggled+=(_,_)=>{_store.Backup.Set("hideSideBarLabel",labelsToggle.IsOn);_store.Save();RailColumn.Width=new(labelsToggle.IsOn?80:130);foreach(var panel in RailDestinations.Children.OfType<ToggleButton>().Select(x=>x.Content).OfType<StackPanel>())if(panel.Children[1] is TextBlock text)text.Visibility=labelsToggle.IsOn?Visibility.Collapsed:Visibility.Visible;};stack.Children.Add(labelsToggle);
                Switch("改用侧边栏","useSideBar",false);Switch("视频播放页使用深色主题","darkVideoPage",false);Switch("纯黑主题","isPureBlackTheme",false);Switch("显示粉丝勋章","showMedal");Switch("展示头像/评论/动态装饰","showDecorate");Switch("动态页启用瀑布流","dynamicsWaterfallFlow",Root.ActualWidth>Root.ActualHeight);EnumChoice("动态页UP主显示位置","upPanelPosition",["顶部","左侧常驻","右侧常驻","左侧抽屉","右侧抽屉"],1);Switch("动态页显示所有已关注UP主","dynamicsShowAllFollowedUp",false);Switch("动态页展开正在直播UP列表","expandDynLivePanel",false);
                Number("推荐视频卡片宽度 (dp)","recommendCardWidth",240,180,600,10);Number("其他列表宽度 (dp)","smallCardWidth",240,160,600,10);
                var material=new ComboBox{Header="窗口材质",HorizontalAlignment=HorizontalAlignment.Stretch};var materials=new[]{"Mica","MicaAlt","Acrylic","Solid"};foreach(var label in new[]{"Mica","Mica Alt","Acrylic","纯色"})material.Items.Add(label);material.SelectedIndex=Math.Max(0,Array.IndexOf(materials,_store.Text("material","Mica")));material.SelectionChanged+=(_,_)=>_store.Set("material",materials[material.SelectedIndex]);stack.Children.Add(material);
                var strength=new Slider{Header="材质强度",Minimum=0,Maximum=100,StepFrequency=1,Value=_store.Number("materialStrength",65)};strength.ValueChanged+=(_,e)=>{_store.Preferences["materialStrength"]=e.NewValue;_store.Preferences["materialSystemDefault"]=false;ApplyAppearance();_appearanceSave??=DispatcherQueue.CreateTimer();_appearanceSave.IsRepeating=false;_appearanceSave.Interval=TimeSpan.FromMilliseconds(250);_appearanceSave.Stop();_appearanceSave.Tick-=SaveAppearance;_appearanceSave.Tick+=SaveAppearance;_appearanceSave.Start();};stack.Children.Add(strength);stack.Children.Add(ActionButton("恢复系统默认",()=>{strength.Value=65;_store.Set("materialSystemDefault",true);}));
                var motion=new ToggleSwitch{Header="控件动效",IsOn=_store.Bool("animations",true)};motion.Toggled+=(_,_)=>_store.Set("animations",motion.IsOn);stack.Children.Add(motion);break;
            case "播放器设置":
                Group("播放");Switch("自动播放","autoPlayEnable",false);Switch("上报播放记录","enableHeart",true);Switch("提前初始化播放器","preInitPlayer",false);Switch("视频页显示相关视频","showRelatedVideo");Switch("自动全屏","enableAutoEnter",false);Switch("自动退出全屏","enableAutoExit");Switch("最小化时暂停/还原时播放","pauseOnMinimize",false);Switch("画中画不加载弹幕","pipNoDanmaku",false);Switch("全屏显示锁定按钮","showFsLockBtn");EnumChoice("播放顺序","playRepeat",SourceSettings.RepeatLabels,0,true);
                Number("默认播放速度 (x)","playSpeedDefault",1,.25,5,.05,true);Number("长按播放速度 (x)","longPressSpeedDefault",3,.25,5,.05,true);Switch("长按自动按当前倍速的两倍播放","enableAutoLongPressSpeed",false);
                var speedList=new TextBox{Header="倍速列表（逗号分隔）",Text=string.Join(", ",SourceSettings.Speeds(backup).Select(x=>x.ToString(CultureInfo.InvariantCulture)))};stack.Children.Add(speedList);stack.Children.Add(ActionButton("保存倍速列表",()=>{var tokens=speedList.Text.Split(new[]{',','，',' '},StringSplitOptions.RemoveEmptyEntries);if(tokens.Length==0||tokens.Any(x=>!double.TryParse(x,NumberStyles.Float,CultureInfo.InvariantCulture,out var v)||!double.IsFinite(v)||v<.25||v>5)){Tip("请输入 0.25–5 范围内的倍速");return;}backup.Video["speedsList"]=new JsonArray(tokens.Select(x=>double.Parse(x,CultureInfo.InvariantCulture)).Distinct().Order().Select(x=>(JsonNode?)JsonValue.Create(x)).ToArray());Save("speedsList");}));
                Group("手势");Switch("启用键盘控制","keyboardControl");Switch("双击快退/快进","enableQuickDouble");Number("双击快进/快退时长 (秒)","fastForBackwardDuration",10,1,120);Switch("左右侧滑动调节亮度/音量","enableSlideVolumeBrightness");Switch("滚轮调节音量","enableScrollVolume");Switch("中间滑动进入/退出全屏","enableSlideFS");Switch("全屏手势反向","fullScreenGestureReverse",false);Switch("启用双指缩小视频","enableShrinkVideoSize",true);Switch("滑动快进/快退使用相对时长","useRelativeSlide",false);Number("滑动快进/快退时长（秒或百分比）","sliderDuration",90,1,600);Switch("延长播放控件显示时间","enableLongShowControl",false);EnumChoice("自动启用字幕","subtitlePreferenceV2",["默认不显示字幕","优先选择非AI字幕","跳过AI字幕","静音时允许AI字幕"],0);EnumChoice("底部进度条","btmProgressBehavior",["始终展示","始终隐藏","仅全屏时展示","仅全屏时隐藏"],0);Switch("高能进度条","showDmChart",false);Switch("分段信息","showViewPoints",true);Switch("拖动进度预览","showSeekPreview",true);Switch("全屏显示截图按钮","showFsScreenshotBtn",true);Group("跳过片段");Switch("启用 SponsorBlock","enableSponsorBlock",false);Switch("跳过提示","blockToast",true);Number("最短跳过片段时长（秒）","blockLimit",0,0,600,.5);EnumChoice("番剧片头片尾","pgcSkipType",SponsorBlock.Modes,1);
                var server=new TextBox{Header="SponsorBlock 服务器",Text=backup.Text("blockServer",SponsorBlock.DefaultServer)};stack.Children.Add(server);stack.Children.Add(ActionButton("保存服务器",()=>{try{_=SponsorBlock.QueryUri(server.Text,"BVfixture",1);backup.Set("blockServer",server.Text.TrimEnd('/'));Save("blockServer");Tip("已保存");}catch(Exception){Tip("请输入有效的 HTTPS 服务器");}}));
                for(var category=0;category<SponsorBlock.Categories.Length;category++){var index=category;var choice=new ComboBox{Header=SponsorBlock.Categories[index].Title,ItemsSource=SponsorBlock.Modes,SelectedIndex=(int)SponsorBlock.Mode(backup,index),HorizontalAlignment=HorizontalAlignment.Stretch};choice.SelectionChanged+=(_,_)=>{if(choice.SelectedIndex<0)return;var modes=Enumerable.Range(0,SponsorBlock.Categories.Length).Select(i=>i==index?choice.SelectedIndex:(int)SponsorBlock.Mode(backup,i)).ToArray();backup.Settings["blockSettings"]=new JsonArray(modes.Select(x=>(JsonNode?)JsonValue.Create(x)).ToArray());Save("blockSettings");};stack.Children.Add(choice);}
                Switch("跳过次数统计跟踪","blockTrack",false);stack.Children.Add(AsyncButton("空降助手设置",()=>ShowSponsorPreferencesAsync()));Note("启用后向所选服务器发送视频 BV/CID，不发送账号 Cookie；提交、投票会使用独立的空降助手用户 ID。原版 mpv 专属功能尚未接入。");break;
            case "音视频设置":
                Choice("默认画质","defaultVideoQa",SourceSettings.VideoQualities,127);
                Choice("默认音质","defaultAudioQa",SourceSettings.AudioQualities,30251);
                Choice("直播默认画质","liveQuality",SourceSettings.LiveQualities,10000);Switch("显示直播滚动弹幕","enableShowLiveDanmaku",true);Switch("显示粉丝牌","showMedal",true);EnumChoice("醒目留言","superChatType",["有效时间内显示","常驻显示","不显示"],0);Switch("全屏显示醒目留言","enableFullScreenSC",true);Number("全屏醒目留言不透明度","fullScreenSCOpacity",1,.1,1,.1);Number("全屏醒目留言缩放","fullScreenSCScale",1,.5,2,.1);
                var codecPanel=new StackPanel{Spacing=6};codecPanel.Children.Add(Text("首选解码格式（按优先级排序）"));var codecs=new ListView{SelectionMode=ListViewSelectionMode.Single,MaxHeight=220};var order=new System.Collections.ObjectModel.ObservableCollection<string>(SourceSettings.Codecs(backup));codecs.ItemsSource=order;codecPanel.Children.Add(codecs);
                var addCodec=new ComboBox{ItemsSource=SourceSettings.CodecNames,SelectedIndex=0};var buttons=new StackPanel{Orientation=Orientation.Horizontal,Spacing=4};buttons.Children.Add(addCodec);
                buttons.Children.Add(ActionButton("添加",()=>{if(addCodec.SelectedItem is string name&&!order.Contains(name))order.Add(name);}));
                buttons.Children.Add(ActionButton("移除",()=>{if(codecs.SelectedItem is string name&&order.Count>1)order.Remove(name);}));
                buttons.Children.Add(ActionButton("上移",()=>{var i=codecs.SelectedIndex;if(i>0){order.Move(i,i-1);codecs.SelectedIndex=i-1;}}));
                buttons.Children.Add(ActionButton("下移",()=>{var i=codecs.SelectedIndex;if(i>=0&&i<order.Count-1){order.Move(i,i+1);codecs.SelectedIndex=i+1;}}));
                codecPanel.Children.Add(new ScrollViewer{Content=buttons,HorizontalScrollMode=ScrollMode.Enabled,HorizontalScrollBarVisibility=ScrollBarVisibility.Hidden,VerticalScrollMode=ScrollMode.Disabled,VerticalScrollBarVisibility=ScrollBarVisibility.Disabled});
                codecPanel.Children.Add(ActionButton("保存解码优先级",()=>{backup.Settings["preferCodecs"]=new JsonArray(order.Select(x=>(JsonNode?)JsonValue.Create(x)).ToArray());Save("preferCodecs");Tip("已保存");}));stack.Children.Add(codecPanel);
                Note("当前为 Windows MediaPlayer 原生播放引擎；画质、音质与格式按可用流回退。硬解、缓冲、CDN、蜂窝网络专属偏好及 mpv 参数尚未实现，原备份字段仍保留。杜比和 Hi-Res 能否播放取决于系统解码支持。");break;
            case "推荐流设置":
                Switch("首页使用 App 端推荐（BiliUWP-Lite）","appRcmd",true);Switch("保留首页推荐刷新","enableSaveLastData",true);
                Group("过滤器");Pattern("标题关键词过滤","banWordForRecommend");Pattern("分区关键词过滤（App 推荐）","banWordForZone");Number("最低点赞率 (%)","minLikeRatioForRecommend",0,0,100);Number("最短视频时长 (秒)","minDurationForRcmd",0,0,86400);Number("最低播放量","minPlayForRcmd",0,0,100000000);Switch("已关注UP豁免推荐过滤","exemptFilterForFollowed");Switch("过滤器也应用于详情页相关视频","applyFilterToRelatedVideos");
                Note("App 推荐按原版 Android 请求及卡片结构接入；当前仅支持普通视频卡片。已关注豁免依赖接口返回关注标记，App 端使用推荐理由。上次看到位置的提示标记尚未实现。");break;
            case "评论设置":
                Switch("记录评论","saveReply",true);Switch("显示视频评论","showVideoReply");Switch("显示番剧评论","showBangumiReply");Number("评论折叠行数（0 不折叠）","replyLengthLimit",6,0,100);Switch("屏蔽带货评论","antiGoodsReply",false);Switch("屏蔽只包含@的评论","blockAtOnlyReply",false);
                var atLimit=new NumberBox{Header="屏蔽评论@数量（0 不限制）",Minimum=0,Maximum=100,Value=Math.Clamp(backup.Number("blockReplyAtCount",0),0,100),SpinButtonPlacementMode=NumberBoxSpinButtonPlacementMode.Compact};atLimit.ValueChanged+=(_,e)=>{if(!double.IsFinite(e.NewValue))return;if(e.NewValue<=0)backup.Settings.Remove("blockReplyAtCount");else backup.Settings["blockReplyAtCount"]=(int)e.NewValue;Save("blockReplyAtCount");};stack.Children.Add(atLimit);
                Pattern("评论关键词过滤","banWordForReply");Switch("评论区搜索关键词","enableWordRe",false);Switch("默认展示评论区","defaultShowComment",false);EnumChoice("评论展示","replySortType",["按时间","按热度"],1);EnumChoice("楼中楼评论展示","reply2SortType",["按时间","按热度"],0);
                Note("评论记录仅保存在本机加密文件中；发评反诈、复制简介过滤尚未移植。");break;
            case "动态设置":
                Switch("显示动态警告/争议信息","showDynDispute",false);Pattern("动态关键词过滤","banWordForDyn");Switch("屏蔽带货动态","antiGoodsDyn",false);Switch("动态/专栏详情页展示底部操作栏","showDynActionBar");EnumChoice("动态展示","defaultDynamicType",["全部","投稿","番剧","专栏"]);Switch("显示动态互动内容","showDynInteraction");Note("动态未读周期检查和发布反诈尚未移植。");break;
            case "弹幕设置":
                Switch("弹幕开关","enableShowDanmaku");Switch("合并弹幕","mergeDanmaku",false);Switch("静态弹幕转滚动","danmakuStatic2Scroll",false);
                Number("弹幕行高","danmakuLineHeight",1.6,1,3,.1);Number("不透明度","danmakuOpacity",1,0,1,.05);Number("字体粗细","danmakuFontWeight",6,0,8);Number("描边宽度","danmakuStrokeWidth",2.5,0,5,.1);Switch("固定滚动速度","danmakuFixedV",false);Switch("海量弹幕","danmakuMassiveMode",false);Number("字体大小","danmakuFontScale",1.4,.2,3,.05);Number("全屏字体大小","danmakuFontScaleFS",1.7,.2,3,.05);Number("滚动弹幕时长","danmakuDuration",7,1,20,.1);Number("静态弹幕时长","danmakuStaticDuration",4,1,20,.1);Number("显示区域","danmakuShowArea",.5,.1,1,.1);Number("智能云屏蔽","danmakuWeight",0,0,11);
                Group("按类型屏蔽");foreach(var (label,id) in new[]{("滚动",2),("顶部",5),("底部",4),("彩色",6)}){var check=new CheckBox{Content=label,IsChecked=backup.Settings["danmakuBlockType"].Items().Any(x=>x.ToString()==id.ToString())};check.Click+=(_,_)=>{var values=backup.Settings["danmakuBlockType"].Items().Select(x=>int.TryParse(x.ToString(),out var v)?v:-1).ToHashSet();if(check.IsChecked==true)values.Add(id);else values.Remove(id);backup.Settings["danmakuBlockType"]=new JsonArray(values.Where(x=>x>=0).Select(x=>(JsonNode?)JsonValue.Create(x)).ToArray());Save("danmakuBlockType");};stack.Children.Add(check);}
                Note("点击弹幕与会员专属彩色渲染尚未完整接入。");break;
            case "关于":
                stack.Children.Add(Text("PiliPiliNEXT",22));stack.Children.Add(AsyncButton("日志",()=>ShowLogsAsync()));stack.Children.Add(Text(typeof(MainWindow).Assembly.GetName().Version?.ToString()??""));stack.Children.Add(AsyncButton("导入设置",()=>ImportBackupAsync(false)));stack.Children.Add(AsyncButton("导出设置",()=>ExportBackupAsync(false)));stack.Children.Add(AsyncButton("导入账户",()=>ImportBackupAsync(true)));stack.Children.Add(AsyncButton("导出账户",()=>ExportBackupAsync(true)));stack.Children.Add(AsyncButton("导出到压缩包",ExportConfigArchiveAsync));stack.Children.Add(AsyncButton("从压缩包导入",ImportConfigArchiveAsync));stack.Children.Add(Text("PiliPili / PiliPlus · GPL-3.0",12));break;
            case "其它设置":
                Switch("显示热门推荐","showHotRcmd",false);Switch("收藏夹播放全部","enablePlayAll");Switch("大家都在搜","enableHotKey");Switch("搜索建议","searchSuggestion");Switch("记录搜索历史","recordSearchHistory");Switch("搜索发现","enableSearchRcmd");Switch("搜索默认词","enableSearchWord",false);Switch("快速收藏","enableQuickFav",false);stack.Children.Add(AsyncButton("选择默认收藏夹",ChooseQuickFavoriteAsync));Switch("展示追番时间表","showPgcTimeline");Switch("使用外部浏览器打开链接","openInBrowser",false);Switch("接入 SMTC","enableSmtc",false);Switch("启用HTTP/2（网页接口）","enableHttp2",false);Number("连接重试次数（只读接口）","retryCount",2,0,5);Number("连接重试间隔 (ms)","retryDelay",500,0,5000);
                var eco=new ToggleSwitch{Header="节能模式",IsOn=_store.Bool("eco",true)};eco.Toggled+=(_,_)=>{_store.Set("eco",eco.IsOn);UpdateSubtitleTimer();DanmakuView.Density=eco.IsOn?.7:1;};stack.Children.Add(eco);break;
            case "WebDAV 设置":
                var address=new TextBox{Header="地址",Text=backup.Text("webdavUri"),PlaceholderText="https://example.com/dav/"};
                var user=new TextBox{Header="用户",Text=backup.Text("webdavUsername")};
                var password=new PasswordBox{Header="密码",Password=backup.Text("webdavPassword")};
                var directory=new TextBox{Header="路径",Text=backup.Text("webdavDirectory","/")};
                stack.Children.Add(address);stack.Children.Add(user);stack.Children.Add(password);stack.Children.Add(directory);
                Note("与原版兼容：路径下的 Pilipili/piliplus_settings_desktop.json。备份文件可能包含 WebDAV 密码等设置字段，不包含账户 Cookie；请使用可信的 HTTPS 服务。");
                var davBusy=false;var davStatus=Text("",12);stack.Children.Add(davStatus);
                async Task Dav(string operation)
                {
                    if(davBusy)return;var ct=_pageLoad.Token;davBusy=true;
                    try
                    {
                        var config=WebDavConfig.Create(address.Text,user.Text,password.Password,directory.Text);
                        if(operation=="恢复"&&!await ConfirmLibraryAsync("恢复设置","将覆盖当前设置与视频偏好，账户数据不变。继续？"))return;
                        if(operation=="备份"&&!await ConfirmLibraryAsync("备份设置","将设置 JSON 上传至配置的 WebDAV 服务，可能包含 WebDAV 密码，并覆盖远端同名备份。继续？"))return;
                        ct.ThrowIfCancellationRequested();using var client=new WebDavSettingsClient(config);
                        if(operation=="保存"){await client.EnsureFolderAsync(ct);ct.ThrowIfCancellationRequested();backup.Set("webdavUri",address.Text);backup.Set("webdavUsername",user.Text);backup.Set("webdavPassword",password.Password);backup.Set("webdavDirectory",directory.Text);_store.Save();}
                        else if(operation=="备份"){backup.Set("webdavUri",address.Text);backup.Set("webdavUsername",user.Text);backup.Set("webdavPassword",password.Password);backup.Set("webdavDirectory",directory.Text);_store.Save();await client.BackupAsync(backup.ExportSettings(),ct);}
                        else{var json=await client.RestoreAsync(ct);ct.ThrowIfCancellationRequested();backup.ImportSettings(json);_store.Save();_feedCache.Clear();InvalidateSettingsCache("defaultDynamicType");ShowOriginalSettings();}
                        if(!ct.IsCancellationRequested){davStatus.Text=operation+"成功";Tip(operation+"成功");}
                    }
                    catch(OperationCanceledException){if(!ct.IsCancellationRequested)davStatus.Text="请求超时，请重试";}
                    catch(Exception ex){if(!ct.IsCancellationRequested)davStatus.Text=ex is FormatException or InvalidOperationException?ex.Message:"WebDAV 请求失败，请检查地址、认证和网络。";}
                    finally{davBusy=false;}
                }
                stack.Children.Add(AsyncButton("保存并检查配置",()=>Dav("保存")));stack.Children.Add(AsyncButton("备份设置",()=>Dav("备份")));stack.Children.Add(AsyncButton("恢复设置",()=>Dav("恢复")));break;
            default:Note("此页尚未完成移植。");break;
        }
        return Scroller(stack);
    }
    private void ReflowCards()=>UpdateVideoGridLayout(VideoGrid.ActualWidth);
    private void InvalidateSettingsCache(string key)
    {
        if(key is "recommendCardWidth" or "smallCardWidth")ReflowCards();
        if(key is "appRcmd" or "enableSaveLastData" or "banWordForZone" or "banWordForRecommend" or "minLikeRatioForRecommend" or "minDurationForRcmd" or "minPlayForRcmd" or "exemptFilterForFollowed" or "applyFilterToRelatedVideos")_feedCache.Clear();
        if(key is "banWordForDyn" or "antiGoodsDyn" or "defaultDynamicType" or "dynamicsShowAllFollowedUp" or "expandDynLivePanel")
        {
            foreach(var state in _dynamicViews.Values)state.Controller.Dispose();_dynamicViews.Clear();_dynamicTab=null;_dynamicShowLive=null;_dynamicPortalReady=false;
        }
        if(key=="useSideBar"||key=="hideSideBarLabel")UpdateShellRoute();
        if(key=="enableSmtc")_playback.Player.CommandManager.IsEnabled=_store.Backup.Bool("enableSmtc");
    }
}
