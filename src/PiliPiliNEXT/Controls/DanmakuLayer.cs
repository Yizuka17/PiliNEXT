using Microsoft.UI.Composition;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Hosting;
using Microsoft.UI.Xaml.Media;
using PiliPiliNEXT.Core;

namespace PiliPiliNEXT.Controls;

// Layout and collision rules from canvas_danmaku. Composition only moves already
// measured elements; it does not control Canvas layout coordinates.
public sealed class DanmakuLayer : Canvas
{
    private sealed record Active(FrameworkElement Visual,int Track,bool Moving,double Width,double Start,double End);
    private readonly List<Active> _active=[];
    private List<Danmaku> _items=[];
    private int _next;
    private double _last=-1,_lineHeight=32,_rate=1;
    private bool _paused;
    private DanmakuPreferences? _preferences;
    public double FontSize{get;set;}=22;
    // Kept for compatibility with callers. Eco mode must not change lane geometry.
    public double Density{get;set;}=1;
    public double DurationSeconds{get;set;}=7;
    public double StaticDurationSeconds{get;set;}=4;
    public double LineHeight{get;set;}=1.6;
    public double Area{get;set;}=.5;
    public double PlaybackRate
    {
        get=>_rate;
        set
        {
            var rate=Math.Clamp(value,.1,5);if(Math.Abs(rate-_rate)<.001)return;
            _rate=rate;foreach(var active in _active.Where(x=>x.Moving))Animate(active,_last);
        }
    }
    public int TextWeight{get;set;}=6;
    public bool HideScroll{get;set;}
    public bool HideTop{get;set;}
    public bool HideBottom{get;set;}
    public bool HideColored{get;set;}
    public bool StaticToScroll{get;set;}
    public int MinimumWeight{get;set;}
    public double StrokeWidth{get;set;}=2.5;
    public bool FixedVelocity{get;set;}
    public bool MassiveMode{get;set;}
    public DanmakuLayer()
    {
        SizeChanged+=(_,_)=>{Clip=new RectangleGeometry{Rect=new(0,0,Math.Max(0,ActualWidth),Math.Max(0,ActualHeight))};var at=_last;if(at>=0)Seek(at);};
    }
    private TextBlock TextFor(string value,Windows.UI.Color color)=>new(){Text=value,FontSize=FontSize,FontWeight=new Windows.UI.Text.FontWeight{Weight=(ushort)((TextWeight+1)*100)},Foreground=new SolidColorBrush(color),TextWrapping=TextWrapping.NoWrap,IsHitTestVisible=false};
    public void Configure(DanmakuPreferences value)
    {
        if(_preferences==value)return;
        _preferences=value;FontSize=value.FontSize;Area=value.Area;DurationSeconds=value.Duration;StaticDurationSeconds=value.StaticDuration;LineHeight=value.LineHeight;TextWeight=value.FontWeight;HideScroll=value.HideScroll;HideTop=value.HideTop;HideBottom=value.HideBottom;HideColored=value.HideColored;StaticToScroll=value.StaticToScroll;MinimumWeight=value.MinimumWeight;StrokeWidth=value.StrokeWidth;FixedVelocity=value.FixedVelocity;MassiveMode=value.MassiveMode;
        var sample=TextFor("弹幕",Microsoft.UI.Colors.White);sample.Measure(new(double.PositiveInfinity,double.PositiveInfinity));
        _lineHeight=Math.Max(sample.DesiredSize.Height+StrokeWidth,FontSize*LineHeight);
        var at=_last;if(at>=0)Seek(at);
    }
    public void Load(List<Danmaku> items){Clear();_items=items;_next=0;}
    private int LowerBound(double at,bool exclusive=false)
    {var lo=0;var hi=_items.Count;while(lo<hi){var mid=(lo+hi)/2;if(_items[mid].Time<at||exclusive&&_items[mid].Time==at)lo=mid+1;else hi=mid;}return lo;}
    public void ReplaceUpcoming(List<Danmaku> items,double position)
    {_items=items;_next=_last<0?LowerBound(Math.Max(0,position-.1)):LowerBound(_last,true);}
    private void Remove(Active item)
    {
        if(item.Moving)ElementCompositionPreview.GetElementVisual(item.Visual).StopAnimation("Translation.X");
        Children.Remove(item.Visual);
    }
    public void Clear()
    {foreach(var item in _active)Remove(item);_active.Clear();_last=-1;}
    public void Seek(double position){Clear();_next=LowerBound(Math.Max(0,position));_last=position;}
    private void Animate(Active item,double at)
    {
        var visual=ElementCompositionPreview.GetElementVisual(item.Visual);
        visual.StopAnimation("Translation.X");
        var start=DanmakuTrackPolicy.ScrollX(ActualWidth,item.Width,at-item.Start,item.End-item.Start);
        var animation=visual.Compositor.CreateScalarKeyFrameAnimation();
        animation.Duration=TimeSpan.FromSeconds(Math.Max(.01,(item.End-at)/_rate));
        animation.InsertKeyFrame(0,(float)start);
        animation.InsertKeyFrame(1,(float)-item.Width,visual.Compositor.CreateLinearEasingFunction());
        visual.StartAnimation("Translation.X",animation);
        if(_paused)visual.TryGetAnimationController("Translation.X")?.Pause();
    }
    private FrameworkElement MakeVisual(TextBlock text,double width,double height)
    {
        if(StrokeWidth<=0)return text;
        // Native text approximation of the source paragraph outline.
        // Keep a single animated container rather than animating each glyph layer.
        var canvas=new Canvas{Width=width,Height=height,IsHitTestVisible=false};
        var radius=StrokeWidth/2;
        foreach(var (dx,dy) in new[]{(-radius,0d),(radius,0d),(0d,-radius),(0d,radius)})
        {var outline=TextFor(text.Text,Microsoft.UI.Colors.Black);SetLeft(outline,radius+dx);SetTop(outline,radius+dy);canvas.Children.Add(outline);}
        SetLeft(text,radius);SetTop(text,radius);canvas.Children.Add(text);return canvas;
    }
    public void Tick(double position)
    {
        if(Visibility!=Visibility.Visible||ActualWidth<20||ActualHeight<1)return;
        if(_last>=0&&(position<_last-.1||position>_last+2))Seek(position);
        _last=position;
        for(var i=_active.Count-1;i>=0;i--)if(_active[i].End<=position){Remove(_active[i]);_active.RemoveAt(i);}
        var tracks=DanmakuTrackPolicy.TrackCount(ActualHeight,Area,_lineHeight);
        while(_next<_items.Count&&_items[_next].Time<=position)
        {
            var item=_items[_next++];
            if(position-item.Time>.6||item.Weight<MinimumWeight||tracks==0||_active.Count>=512||item.Mode==7)continue;
            // Source DmUtils.getPosition: only 4/5 are fixed; all other normal modes scroll RTL.
            var moving=item.Mode is not (4 or 5);var bottom=item.Mode==4;
            if(moving&&HideScroll||bottom&&HideBottom||item.Mode==5&&HideTop)continue;
            var color=HideColored?Microsoft.UI.Colors.White:Windows.UI.Color.FromArgb(255,(byte)(item.Color>>16),(byte)(item.Color>>8),(byte)item.Color);
            var text=TextFor(item.Count>1?item.Text+" ×"+item.Count:item.Text,color);
            text.Measure(new(double.PositiveInfinity,double.PositiveInfinity));
            var width=text.DesiredSize.Width+StrokeWidth;var height=text.DesiredSize.Height+StrokeWidth;
            if(width<=0)continue;
            int FindScroll()=>DanmakuTrackPolicy.FindTrack(tracks,bottom,index=>
            {
                var prev=_active.LastOrDefault(x=>x.Moving&&x.Track==index);
                return prev is null||DanmakuTrackPolicy.CanScroll(ActualWidth,DanmakuTrackPolicy.ScrollX(ActualWidth,prev.Width,position-prev.Start,prev.End-prev.Start),prev.Width,width,FixedVelocity);
            });
            var track=moving?FindScroll():DanmakuTrackPolicy.FindTrack(tracks,bottom,index=>!_active.Any(x=>!x.Moving&&x.Track==index));
            if(!moving&&StaticToScroll&&(track<0||width>ActualWidth)){if(HideScroll)continue;moving=true;track=FindScroll();}
            if(track<0&&moving&&MassiveMode)track=Random.Shared.Next(tracks);
            if(track<0)continue;
            var element=MakeVisual(text,width,height);
            SetTop(element,track*_lineHeight);SetLeft(element,moving?0:DanmakuTrackPolicy.StaticX(ActualWidth,width));
            if(moving)ElementCompositionPreview.SetIsTranslationEnabled(element,true);
            Children.Add(element);
            var duration=moving?DanmakuTrackPolicy.ScrollDuration(ActualWidth,width,DurationSeconds,FixedVelocity):StaticDurationSeconds;
            var active=new Active(element,track,moving,width,position,position+duration);_active.Add(active);
            if(moving)Animate(active,position);
        }
    }
    public void PushLive(List<Danmaku> incoming,double position)
    {
        _items=incoming;_next=0;Tick(position);
    }
    public void SetPaused(bool paused)
    {
        if(_paused==paused)return;_paused=paused;
        foreach(var item in _active.Where(x=>x.Moving))
        {var controller=ElementCompositionPreview.GetElementVisual(item.Visual).TryGetAnimationController("Translation.X");if(paused)controller?.Pause();else controller?.Resume();}
    }
}
