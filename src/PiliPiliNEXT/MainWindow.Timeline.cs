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
    private VideoShot? _seekShot;
    private bool _seekShotRequested,_seekPreviewActive;
    private double _seekPreviewSeconds;
    private string? _seekSpriteUrl;
    private void HideSeekPreview()
    {
        _seekPreviewActive=false;SeekPreview.Visibility=Visibility.Collapsed;SeekSprite.Source=null;_seekSpriteUrl=null;
    }
    private void HideProgressHover()=>ProgressHoverHint.Visibility=Visibility.Collapsed;
    private void ProgressHover(object sender,PointerRoutedEventArgs e)
    {
        if(_closed||_timelineLive||_controlsLocked||_seeking||PlayerControls.Visibility!=Visibility.Visible||e.Pointer.PointerDeviceType!=Microsoft.UI.Input.PointerDeviceType.Mouse){HideProgressHover();return;}
        var point=e.GetCurrentPoint(SeekBar);
        if(point.Properties.IsLeftButtonPressed||point.Properties.IsRightButtonPressed||point.Properties.IsMiddleButtonPressed||_playerPhase!="Opened"){HideProgressHover();return;}
        var total=_playback.Player.PlaybackSession.NaturalDuration.TotalSeconds;var width=SeekBar.ActualWidth;
        if(total<=0||width<=3.5){HideProgressHover();return;}
        var x=point.Position.X;var p=SeekBar.TransformToVisual(VideoSurface).TransformPoint(new Windows.Foundation.Point(0,0));
        var hintWidth=Math.Min(88,width);ProgressHoverHint.Width=hintWidth;
        ProgressHoverHint.Margin=new(Math.Max(0,p.X+Math.Clamp(x-hintWidth/2,0,width-hintWidth)),Math.Max(0,p.Y-26),0,0);
        ProgressHoverText.Text=FormatTime(VideoTimeline.HoverSeconds(x,width,total));ProgressHoverHint.Visibility=Visibility.Visible;
    }
    private void UpdateSeekPreview(double seconds)
    {
        if(_closed||_isHidden||_timelineLive||_offlinePlayback||_details is not {} details||_playerLoad is null||!_store.Backup.Bool("showSeekPreview",true)){HideSeekPreview();return;}
        _seekPreviewActive=true;_seekPreviewSeconds=seconds;
        if(_seekShot is not null){RenderSeekPreview();return;}
        if(_seekShotRequested)return;_seekShotRequested=true;
        var version=_sourceVersion;var cid=_cid;var ct=_playerLoad.Token;
        _=Load();async Task Load()
        {
            try{var result=await _api.VideoShotAsync(details,cid,ct);if(_closed||ct.IsCancellationRequested||version!=_sourceVersion||cid!=_cid||!ReferenceEquals(details,_details))return;_seekShot=result;if(_seekPreviewActive)RenderSeekPreview();}
            catch(OperationCanceledException){}catch(Exception){/* Optional preview must not interrupt seeking. */}
        }
    }
    private void RenderSeekPreview()
    {
        if(!_seekPreviewActive||_isHidden||_seekShot?.At(_seekPreviewSeconds) is not {} frame)return;
        var height=27d*(_fullScreen?4:3);var compatible=VideoSurface.ActualHeight-140;if(compatible>50)height=Math.Min(height,compatible);
        var width=height*frame.Aspect;if(VideoSurface.ActualWidth>0&&width>VideoSurface.ActualWidth*.8){width=VideoSurface.ActualWidth*.8;height=width/frame.Aspect;}
        SeekPreview.Width=width;SeekPreview.Height=height;SeekPreview.Clip=new RectangleGeometry{Rect=new Windows.Foundation.Rect(0,0,width,height)};
        SeekSprite.Width=width*frame.Columns;SeekSprite.Height=height*frame.Rows;
        Canvas.SetLeft(SeekSprite,-width*frame.Column);Canvas.SetTop(SeekSprite,-height*frame.Row);
        if(_seekSpriteUrl!=frame.Url){_seekSpriteUrl=frame.Url;SeekSprite.Source=new Microsoft.UI.Xaml.Media.Imaging.BitmapImage(new Uri(frame.Url)){DecodePixelWidth=Math.Min(4096,(int)Math.Ceiling(_seekShot.Width*frame.Columns))};}
        SeekPreview.Visibility=Visibility.Visible;
    }
    private void ResetTimeline(bool live=false,bool preserveSponsor=false)
    {
        ResetSponsor(preserveSponsor);CancelScreenshotPreview();HideSeekPreview();HideProgressHover();_seekShot=null;_seekShotRequested=false;
        _timelineLive=live;_chapters=[];_trend=[];_lastBufferWidth=-1;_lastBufferRanges=[];
        ChapterStrip.Children.Clear();ChapterStrip.ColumnDefinitions.Clear();ChapterStrip.Visibility=ChapterMenuButton.Visibility=Visibility.Collapsed;
        TrendChart.Children.Clear();TrendChart.Visibility=TrendToggleButton.Visibility=Visibility.Collapsed;
        BufferTrack.Children.Clear();TimelineTracks.Visibility=BufferTrack.Visibility=live?Visibility.Collapsed:Visibility.Visible;SeekBar.Visibility=live?Visibility.Collapsed:Visibility.Visible;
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
        var entries=_chapters;foreach(var chapter in entries){var row=new Grid{ColumnSpacing=10,Padding=new(4,5,4,5)};row.ColumnDefinitions.Add(new(){Width=new(160)});row.ColumnDefinitions.Add(new(){Width=new(1,GridUnitType.Star)});var cover=new PiliPiliNEXT.Controls.ViewportImage{Width=160,Height=100,DecodeWidth=320,Url=chapter.Image};row.Children.Add(cover);var labels=new StackPanel{Spacing=10};Grid.SetColumn(labels,1);row.Children.Add(labels);var title=Text(chapter.Title,15);title.MaxLines=2;title.TextWrapping=TextWrapping.Wrap;title.TextTrimming=TextTrimming.CharacterEllipsis;if(position>=chapter.From&&position<chapter.To){title.FontWeight=Microsoft.UI.Text.FontWeights.Bold;ThemeBinding.Foreground(title,"AccentTextFillColorPrimaryBrush");}labels.Children.Add(title);var time=Text(FormatTime(chapter.From)+" - "+FormatTime(chapter.To),12);time.Opacity=.65;labels.Children.Add(time);list.Items.Add(row);}panel.Children.Add(list);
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
