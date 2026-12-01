using System.Numerics;
using Microsoft.UI.Composition;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Hosting;
using Microsoft.UI.Xaml.Media;
using PiliPiliNEXT.Core;

namespace PiliPiliNEXT.Controls;

/// <summary>Bounded composition animations; no XAML render loop or per-frame layout.</summary>
public sealed class DanmakuLayer : Canvas
{
    private List<Danmaku> _items = [];
    private int _next;
    private double _last = -1;
    private readonly List<(TextBlock Text, double End, bool Moving)> _active = [];
    private readonly double[] _laneFreeAt = new double[12];
    public double FontSize { get; set; } = 22;
    public double Density { get; set; } = 1;
    public double DurationSeconds { get; set; } = 8;
    public double StaticDurationSeconds{get;set;}=4;
    public double LineHeight{get;set;}=1.6;
    public double Area{get;set;}=.5;
    public double PlaybackRate{get;set;}=1;
    public int TextWeight{get;set;}=6;
    public bool HideScroll{get;set;}
    public bool HideTop{get;set;}
    public bool HideBottom{get;set;}
    public bool HideColored{get;set;}
    public bool StaticToScroll{get;set;}
    public int MinimumWeight{get;set;}
    private bool _paused;
    public void Configure(DanmakuPreferences value){FontSize=value.FontSize;Area=value.Area;DurationSeconds=value.Duration;StaticDurationSeconds=value.StaticDuration;LineHeight=value.LineHeight;TextWeight=value.FontWeight;HideScroll=value.HideScroll;HideTop=value.HideTop;HideBottom=value.HideBottom;HideColored=value.HideColored;StaticToScroll=value.StaticToScroll;MinimumWeight=value.MinimumWeight;}
    public void Load(List<Danmaku> items) { Clear(); _items = items; _next=0; _last=-1; }
    public void ReplaceUpcoming(List<Danmaku> items,double position)
    {_items=items;var index=_items.BinarySearch(new(position,0,0,""),Comparer<Danmaku>.Create((a,b)=>a.Time.CompareTo(b.Time)));_next=index<0?~index:index;while(_next<_items.Count&&_items[_next].Time<=position)_next++;}
    public void Clear()
    {
        foreach (var item in _active) ElementCompositionPreview.GetElementVisual(item.Text).StopAnimation("Offset.X");
        _active.Clear(); Children.Clear(); Array.Fill(_laneFreeAt, 0); _last = -1;
    }
    public void Seek(double position)
    {
        Clear(); var index = _items.BinarySearch(new(position,0,0,""), Comparer<Danmaku>.Create((a,b)=>a.Time.CompareTo(b.Time)));
        _next=index < 0 ? ~index : index; _last = position;
    }
    public void Tick(double position)
    {
        if (Visibility != Visibility.Visible || ActualWidth < 20) return;
        if (_last >= 0 && (position < _last - .4 || position > _last + 2)) Seek(position);
        _last=position;
        for(var i=_active.Count-1;i>=0;i--) if(_active[i].End <= position) { Children.Remove(_active[i].Text); _active.RemoveAt(i); }
        var laneHeight=FontSize*LineHeight;var max = Math.Clamp((int)(ActualHeight * Area / laneHeight), 1, _laneFreeAt.Length);
        while (_next < _items.Count && _items[_next].Time <= position)
        {
            var item=_items[_next++];
            var mode=StaticToScroll&&item.Mode is 4 or 5?1:item.Mode;var moving=mode is 1 or 2 or 3 or 6;
            if(position-item.Time > 1 || item.Weight<MinimumWeight || _active.Count >= max * 3 * Density || mode is not (1 or 2 or 3 or 4 or 5 or 6)||moving&&HideScroll||item.Mode==4&&HideBottom||item.Mode==5&&HideTop) continue;
            var lane=Array.FindIndex(_laneFreeAt,0,max,t=>t<=position); if(lane < 0) continue;
            var color=HideColored?Microsoft.UI.Colors.White:Windows.UI.Color.FromArgb(255,(byte)(item.Color>>16),(byte)(item.Color>>8),(byte)item.Color);
            var text=new TextBlock { Text=item.Count>1?item.Text+" ×"+item.Count:item.Text, FontSize=FontSize, FontWeight=new Windows.UI.Text.FontWeight{Weight=(ushort)((TextWeight+1)*100)}, Foreground=new SolidColorBrush(color), IsHitTestVisible=false, MaxLines=1 };
            text.Measure(new(double.PositiveInfinity, FontSize+10));
            var width=text.DesiredSize.Width;
            SetTop(text,mode==4 ? ActualHeight-(lane+1)*laneHeight : lane*laneHeight);
            Children.Add(text);
            var visual=ElementCompositionPreview.GetElementVisual(text);
            if(moving)
            {
                var animation=visual.Compositor.CreateScalarKeyFrameAnimation(); animation.Duration=TimeSpan.FromSeconds(DurationSeconds/Math.Max(.1,PlaybackRate));
                animation.InsertKeyFrame(0,mode==6?(float)-width:(float)ActualWidth); animation.InsertKeyFrame(1,mode==6?(float)ActualWidth:(float)-width,visual.Compositor.CreateLinearEasingFunction());
                visual.StartAnimation("Offset.X",animation);
                _laneFreeAt[lane]=position+Math.Max(1.5,DurationSeconds*(width+64)/(ActualWidth+width));
            }
            else { SetLeft(text,Math.Max(0,(ActualWidth-width)/2)); _laneFreeAt[lane]=position+StaticDurationSeconds; }
            _active.Add((text,position+(moving ? DurationSeconds:StaticDurationSeconds),moving));
        }
        Clip=new RectangleGeometry { Rect=new(0,0,ActualWidth,ActualHeight) };
    }
    public void SetPaused(bool paused)
    {
        if(_paused==paused)return;_paused=paused;
        foreach(var item in _active.Where(x=>x.Moving)){var controller=ElementCompositionPreview.GetElementVisual(item.Text).TryGetAnimationController("Offset.X");if(paused)controller?.Pause();else controller?.Resume();}
    }
}
