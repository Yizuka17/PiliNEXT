using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Microsoft.Graphics.Canvas.Text;
using PiliPiliNEXT.Core;
using System.Runtime.InteropServices;
using WinRT.Interop;
namespace PiliPiliNEXT;
public sealed partial class MainWindow
{
    private static FontPreference _appTypography=new("",3,1);
    private void ApplyAppTypography()
    {
        var next=FontPreference.From(_store.Backup);if(next==_appTypography)return;_appTypography=next;
        Application.Current.Resources["ContentControlThemeFontFamily"]=new FontFamily(next.Family.Length>0?next.Family:"XamlAutoFontFamily");
        Application.Current.Resources["ControlContentThemeFontSize"]=14d*next.Scale;
        Application.Current.Resources["PiliTextScale"]=next.Scale;
        // Apply to already materialized text only when preference changes; never walk
        // the visual tree on every layout/render frame, and never replace icon fonts.
        ApplyExistingTypography(Root);
    }
    private sealed record OriginalTextStyle(FontFamily Family,double Size,Windows.UI.Text.FontWeight Weight);
    private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<TextBlock,OriginalTextStyle> OriginalText=new();
    private static void ApplyTextTypography(TextBlock text)
    {
        var original=OriginalText.GetValue(text,t=>new(t.FontFamily??new FontFamily("XamlAutoFontFamily"),t.FontSize,t.FontWeight));
        var font=original.Family.Source;
        if(font.Contains("ms-appx:",StringComparison.OrdinalIgnoreCase)||font.Contains("Symbol",StringComparison.OrdinalIgnoreCase)||font.Contains("Icons",StringComparison.OrdinalIgnoreCase)||font.Contains("Awesome",StringComparison.OrdinalIgnoreCase))return;
        text.FontFamily=_appTypography.Family.Length>0?new FontFamily(_appTypography.Family):original.Family;
        text.FontSize=Math.Clamp(original.Size*_appTypography.Scale,8,120);
        text.FontWeight=original.Weight.Weight==400?new Windows.UI.Text.FontWeight{Weight=_appTypography.NativeWeight}:original.Weight;
    }
    private static void ApplyExistingTypography(DependencyObject root)
    {
        var stack=new Stack<DependencyObject>();stack.Push(root);var visited=0;
        while(stack.Count>0&&visited++<5000){var node=stack.Pop();if(node is TextBlock t)ApplyTextTypography(t);for(var i=0;i<VisualTreeHelper.GetChildrenCount(node);i++)stack.Push(VisualTreeHelper.GetChild(node,i));}
    }
    private async Task ShowFontSettingsAsync(bool remember=true)
    {
        BeginSourceRoute("App字体设置",remember);_restoreSourcePage=()=>ShowFontSettingsAsync(false);var ct=_pageLoad.Token;
        var saved=FontPreference.From(_store.Backup);
        var page=new Grid{Padding=new(16),ColumnSpacing=16,RowSpacing=12};page.ColumnDefinitions.Add(new(){Width=new(2,GridUnitType.Star)});page.ColumnDefinitions.Add(new(){Width=new(1,GridUnitType.Star)});page.RowDefinitions.Add(new(){Height=new(1,GridUnitType.Star)});page.RowDefinitions.Add(new(){Height=new(1,GridUnitType.Star)});
        var preview=new TextBlock{Text="abcdefghijklmnopqrstuvwxyz\nABCDEFGHIJKLMNOPQRSTUVWXYZ\n1234567890.:,;'\"(!?)+-*/=\n中国智造，惠及全球\n\n注：部分字体可能无法应用",TextWrapping=TextWrapping.Wrap,HorizontalAlignment=HorizontalAlignment.Center,VerticalAlignment=VerticalAlignment.Center};page.Children.Add(preview);
        var settings=new Grid{RowSpacing=8};settings.RowDefinitions.Add(new(){Height=GridLength.Auto});settings.RowDefinitions.Add(new(){Height=new(1,GridUnitType.Star)});settings.RowDefinitions.Add(new(){Height=GridLength.Auto});Grid.SetColumn(settings,1);page.Children.Add(settings);
        var selected=Text("字体："+(saved.Family.Length>0?saved.Family:"默认"));settings.Children.Add(selected);
        string[] families;try{families=CanvasTextFormat.GetSystemFontFamilies().Where(x=>!string.IsNullOrWhiteSpace(x)).Distinct(StringComparer.OrdinalIgnoreCase).OrderBy(x=>x,StringComparer.CurrentCultureIgnoreCase).ToArray();}catch{families=["Segoe UI","Microsoft YaHei UI","Arial"];}
        var list=new ListView{ItemsSource=new[]{ "默认" }.Concat(families).ToArray(),SelectionMode=ListViewSelectionMode.Single};Grid.SetRow(list,1);settings.Children.Add(list);
        var options=new StackPanel{Spacing=8};Grid.SetRow(options,2);settings.Children.Add(options);
        var weight=new Slider{Header="字重",Minimum=0,Maximum=8,StepFrequency=1,Value=saved.Weight};var scale=new Slider{Header="字号",Minimum=.85,Maximum=1.6,StepFrequency=.05,Value=saved.Scale};options.Children.Add(weight);options.Children.Add(scale);
        var note=Text("可选择 Windows 已安装字体；外部字体请先通过系统安装。",12);options.Children.Add(note);
        void Update(){var family=list.SelectedItem as string??"默认";selected.Text="字体："+family;preview.FontFamily=new FontFamily(family=="默认"?"XamlAutoFontFamily":family);preview.FontWeight=new Windows.UI.Text.FontWeight{Weight=(ushort)((weight.Value+1)*100)};preview.FontSize=14*scale.Value;weight.Header="字重 w"+(int)((weight.Value+1)*100);scale.Header="字号 "+scale.Value.ToString("0.00");}
        list.SelectionChanged+=(_,_)=>Update();weight.ValueChanged+=(_,_)=>Update();scale.ValueChanged+=(_,_)=>Update();list.SelectedIndex=Math.Max(0,Array.FindIndex(families,x=>x==saved.Family)+1);
        var reset=ActionButton("重置",()=>{list.SelectedIndex=0;weight.Value=3;scale.Value=1;Update();});var save=AsyncButton("确定",async()=>{if(ct.IsCancellationRequested)return;new FontPreference(list.SelectedIndex>0?families[list.SelectedIndex-1]:"",(int)weight.Value,scale.Value).Save(_store.Backup);_store.Save();await ReturnToSourceRouteAsync();});var buttons=new StackPanel{Orientation=Orientation.Horizontal,Spacing=8,Children={reset,save}};options.Children.Add(buttons);
        void Layout(){var narrow=page.ActualWidth<720;page.ColumnDefinitions[1].Width=narrow?new(0):new(1,GridUnitType.Star);page.RowDefinitions[1].Height=narrow?new(2,GridUnitType.Star):new(0);Grid.SetRow(settings,narrow?1:0);Grid.SetColumn(settings,narrow?0:1);}
        page.SizeChanged+=(_,_)=>Layout();ShowPage(page);Layout();Update();await Task.CompletedTask;
    }
    private Task ShowDisplayModeAsync(bool remember=true)
    {
        BeginSourceRoute("屏幕帧率设置",remember);_restoreSourcePage=()=>ShowDisplayModeAsync(false);
        var stack=new StackPanel{Padding=new(16),Spacing=12,MaxWidth=680};var current=Text("正在读取当前显示器…",18);stack.Children.Add(current);
        var list=new StackPanel{Spacing=4};stack.Children.Add(list);
        void Read(){list.Children.Clear();try{var result=ReadMonitorModes(WindowNative.GetWindowHandle(this));current.Text=result.Current is {} m?$"当前显示模式：{m.Width} × {m.Height} · {m.Hz} Hz":"无法读取当前显示模式";foreach(var mode in result.Modes)list.Children.Add(Text($"{mode.Width} × {mode.Height} · {mode.Hz} Hz"+(mode==result.Current?"  [系统]":""),14));}catch{current.Text="无法读取显示模式";}}
        stack.Children.Add(Text("Windows 刷新率由系统管理。本页仅显示系统支持的模式，不修改全局显示配置。",13));
        stack.Children.Add(ActionButton("刷新",Read));stack.Children.Add(AsyncButton("打开 Windows 显示设置",async()=>{await Windows.System.Launcher.LaunchUriAsync(new Uri("ms-settings:display"));}));
        Read();ShowPage(Scroller(stack));return Task.CompletedTask;
    }
    private sealed record MonitorMode(uint Width,uint Height,uint Hz);
    [StructLayout(LayoutKind.Sequential,CharSet=CharSet.Unicode)]
    private struct NativeMonitorInfo
    {
        public int Size;public int L,T,R,B,WL,WT,WR,WB;public uint Flags;
        [MarshalAs(UnmanagedType.ByValTStr,SizeConst=32)]public string Device;
    }
    // DEVMODEW fixed public structure size and field offsets. No driver-extra bytes.
    [StructLayout(LayoutKind.Explicit,Size=220)]
    private struct NativeDisplayMode
    {
        [FieldOffset(68)]public ushort Size;
        [FieldOffset(172)]public uint Width;
        [FieldOffset(176)]public uint Height;
        [FieldOffset(184)]public uint Frequency;
    }
    [DllImport("user32.dll")]private static extern IntPtr MonitorFromWindow(IntPtr hwnd,uint flags);
    [DllImport("user32.dll",CharSet=CharSet.Unicode,EntryPoint="GetMonitorInfoW")][return:MarshalAs(UnmanagedType.Bool)]private static extern bool GetNativeMonitorInfo(IntPtr monitor,ref NativeMonitorInfo info);
    [DllImport("user32.dll",CharSet=CharSet.Unicode,EntryPoint="EnumDisplaySettingsW")][return:MarshalAs(UnmanagedType.Bool)]private static extern bool EnumNativeDisplaySettings(string device,int mode,ref NativeDisplayMode info);
    private static (MonitorMode? Current,MonitorMode[] Modes) ReadMonitorModes(IntPtr hwnd)
    {
        var info=new NativeMonitorInfo{Size=Marshal.SizeOf<NativeMonitorInfo>(),Device=""};
        if(!GetNativeMonitorInfo(MonitorFromWindow(hwnd,2),ref info))return (null,[]);
        MonitorMode? Read(int index){var mode=new NativeDisplayMode{Size=220};return EnumNativeDisplaySettings(info.Device,index,ref mode)?new(mode.Width,mode.Height,mode.Frequency):null;}
        var current=Read(-1);var modes=new HashSet<MonitorMode>();for(var i=0;i<512;i++){if(Read(i) is not {} mode)break;if(mode.Hz>1&&mode.Width>0&&mode.Height>0)modes.Add(mode);}
        return (current,modes.Where(x=>current is null||x.Width==current.Width&&x.Height==current.Height).OrderByDescending(x=>x.Hz).ToArray());
    }
}
