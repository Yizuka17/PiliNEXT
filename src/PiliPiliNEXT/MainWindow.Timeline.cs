using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Shapes;
using PiliPiliNEXT.Core;
using PiliPiliNEXT.Services;

namespace PiliPiliNEXT;
public sealed partial class MainWindow
{
    private VideoChapter[] _chapters=[];
    private double[] _trend=[];
    private bool _showChapterStrip=true,_showTrend=true,_timelineLive;
    private double _lastBufferWidth=-1;
    private (double Start,double End)[] _lastBufferRanges=[];
    private void ResetTimeline(bool live=false)
    {
        _timelineLive=live;_chapters=[];_trend=[];_lastBufferWidth=-1;_lastBufferRanges=[];
        ChapterStrip.Children.Clear();ChapterStrip.ColumnDefinitions.Clear();ChapterStrip.Visibility=ChapterMenuButton.Visibility=Visibility.Collapsed;
        TrendChart.Children.Clear();TrendChart.Visibility=TrendToggleButton.Visibility=Visibility.Collapsed;
        BufferTrack.Children.Clear();BufferTrack.Visibility=live?Visibility.Collapsed:Visibility.Visible;SeekBar.Visibility=live?Visibility.Collapsed:Visibility.Visible;
    }
    private async Task LoadTimelineAsync(VideoDetails details,long cid,int version,CancellationToken ct)
    {
        bool Current()=>!_closed&&!ct.IsCancellationRequested&&version==_sourceVersion&&cid==_cid&&ReferenceEquals(details,_details);
        async Task Chapters()
        {
            if(!_store.Backup.Bool("showViewPoints",true))return;
            try{var items=await _api.VideoChaptersAsync(details,cid,ct);if(Current()){_chapters=items;RenderChapterStrip();}}
            catch(OperationCanceledException){}catch(Exception){}
        }
        async Task Trend()
        {
            if(!_store.Backup.Bool("showDmChart"))return;
            try{var values=await _api.VideoTrendAsync(details,cid,ct);if(Current()){_trend=VideoTimeline.NormalizeTrend(values);RenderTrend();}}
            catch(OperationCanceledException){}catch(Exception){}
        }
        await Task.WhenAll(Chapters(),Trend());
    }
    private void RenderChapterStrip()
    {
        ChapterMenuButton.Visibility=_chapters.Length>0?Visibility.Visible:Visibility.Collapsed;
        ChapterStrip.Visibility=_chapters.Length>0&&_showChapterStrip?Visibility.Visible:Visibility.Collapsed;
        ChapterStrip.Children.Clear();ChapterStrip.ColumnDefinitions.Clear();
        var total=_playback.Player.PlaybackSession.NaturalDuration.TotalSeconds;
        if(total<=0)total=_chapters.LastOrDefault()?.To??0;if(total<=0)return;
        var previous=0d;
        foreach(var chapter in _chapters)
        {
            var end=Math.Clamp(chapter.To,previous,total);if(end<=previous)continue;
            var col=ChapterStrip.ColumnDefinitions.Count;ChapterStrip.ColumnDefinitions.Add(new(){Width=new(end-previous,GridUnitType.Star)});previous=end;
            var label=new TextBlock{Text=chapter.Title,FontSize=10,Foreground=new SolidColorBrush(Microsoft.UI.Colors.White),TextTrimming=TextTrimming.CharacterEllipsis,MaxLines=1,HorizontalAlignment=HorizontalAlignment.Center,VerticalAlignment=VerticalAlignment.Center};
            var block=new Border{Child=label,BorderBrush=new SolidColorBrush(Windows.UI.Color.FromArgb(128,0,0,0)),BorderThickness=new(0,0,2,0),Background=new SolidColorBrush(Windows.UI.Color.FromArgb(115,96,96,96))};
            ToolTipService.SetToolTip(block,chapter.Title+" "+FormatTime(chapter.From));Grid.SetColumn(block,col);ChapterStrip.Children.Add(block);
            block.Tapped+=(_,e)=>{if(!_controlsLocked)Seek(chapter.From);e.Handled=true;};
        }
        if(previous<total)ChapterStrip.ColumnDefinitions.Add(new(){Width=new(total-previous,GridUnitType.Star)});
    }
    private void RenderTrend()
    {
        TrendToggleButton.Visibility=_trend.Length>1?Visibility.Visible:Visibility.Collapsed;
        TrendChart.Visibility=_trend.Length>1&&_showTrend?Visibility.Visible:Visibility.Collapsed;
        TrendChart.Children.Clear();if(_trend.Length<2||!_showTrend)return;
        var width=TrendChart.ActualWidth;const double height=12;if(width<=1)return;
        var color=(Brush)Application.Current.Resources["AccentFillColorDefaultBrush"];
        var line=new Polyline{Stroke=color,StrokeThickness=1,IsHitTestVisible=false};
        var fill=new Polygon{Fill=color,Opacity=.4,IsHitTestVisible=false};fill.Points.Add(new(0,height));
        // Bound XAML vertices on large PBP datasets. Keep peaks instead of
        // sampling every Nth value (which could erase short popular moments).
        var count=Math.Min(_trend.Length,Math.Max(2,(int)Math.Ceiling(width)));
        for(var i=0;i<count;i++)
        {
            var start=i*_trend.Length/count;var end=Math.Max(start+1,(i+1)*_trend.Length/count);var peak=0d;
            for(var j=start;j<end;j++)peak=Math.Max(peak,_trend[j]);
            var point=new Windows.Foundation.Point(i*width/(count-1),height*(1-peak));line.Points.Add(point);fill.Points.Add(point);
        }
        fill.Points.Add(new(width,height));TrendChart.Children.Add(fill);TrendChart.Children.Add(line);
    }
    private void TrendChart_SizeChanged(object sender,SizeChangedEventArgs e)=>RenderTrend();
    private void TrendToggle_Click(object sender,RoutedEventArgs e){_showTrend=!_showTrend;RenderTrend();ShowPlayerControls();}
    private async void ChapterMenu_Click(object sender,RoutedEventArgs e)
    {
        if(_chapters.Length==0||_controlsLocked)return;var version=_sourceVersion;var position=_playback.Player.PlaybackSession.Position.TotalSeconds;
        var panel=new StackPanel{Spacing=6};var show=new ToggleSwitch{Header="显示分段信息",IsOn=_showChapterStrip};show.Toggled+=(_,_)=>{if(version==_sourceVersion){_showChapterStrip=show.IsOn;RenderChapterStrip();}};panel.Children.Add(show);
        var list=new ListView{SelectionMode=ListViewSelectionMode.Single,MaxHeight=420,IsItemClickEnabled=true};
        var entries=_chapters;foreach(var chapter in entries){var row=new StackPanel{Spacing=4};var title=Text(chapter.Title,15);if(position>=chapter.From&&position<chapter.To){title.FontWeight=Microsoft.UI.Text.FontWeights.Bold;ThemeBinding.Foreground(title,"AccentTextFillColorPrimaryBrush");}row.Children.Add(title);row.Children.Add(Text(FormatTime(chapter.From)+" - "+FormatTime(chapter.To),12));list.Items.Add(row);}panel.Children.Add(list);
        var dialog=new ContentDialog{XamlRoot=Root.XamlRoot,Title="分段信息",Content=panel,CloseButtonText="关闭"};list.ItemClick+=(_,args)=>{var index=list.Items.IndexOf(args.ClickedItem);if(version==_sourceVersion&&index>=0&&index<entries.Length){Seek(entries[index].From);dialog.Hide();}};
        _transportMenuOpen=true;try{await dialog.ShowAsync();}finally{_transportMenuOpen=false;if(version==_sourceVersion)ShowPlayerControls();}
    }
    private void UpdateBufferedTrack()
    {
        if(_timelineLive||_playerPhase!="Opened"||BufferTrack.ActualWidth<=0||PlayerControls.Visibility!=Visibility.Visible)return;
        try
        {
            var session=_playback.Player.PlaybackSession;var duration=session.NaturalDuration.TotalSeconds;if(duration<=0)return;
            var ranges=session.GetBufferedRanges().Take(128).Select(x=>(Start:Math.Clamp(x.Start.TotalSeconds/duration,0,1),End:Math.Clamp(x.End.TotalSeconds/duration,0,1))).Where(x=>x.End>x.Start).ToArray();
            var width=BufferTrack.ActualWidth;if(Math.Abs(width-_lastBufferWidth)<.5&&ranges.SequenceEqual(_lastBufferRanges))return;
            _lastBufferWidth=width;_lastBufferRanges=ranges;BufferTrack.Children.Clear();
            foreach(var range in ranges){var rect=new Rectangle{Width=(range.End-range.Start)*width,Height=3.5,Fill=new SolidColorBrush(Windows.UI.Color.FromArgb(150,255,255,255))};Canvas.SetLeft(rect,range.Start*width);BufferTrack.Children.Add(rect);}
        }
        catch(Exception){/* native source may not expose buffered ranges */}
    }
    private void RefreshBottomProgress()
    {
        MiniPlaybackProgress.Visibility=PlayerPanel.Visibility==Visibility.Visible&&VideoTimeline.BottomVisible((int)_store.Backup.Number("btmProgressBehavior",0),PlayerControls.Visibility==Visibility.Visible,_fullScreen,_seeking,_timelineLive)?Visibility.Visible:Visibility.Collapsed;
    }
}
