using System.Collections.Specialized;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Windows.Foundation;

namespace PiliPiliNEXT.Controls;

// utils/waterfall.dart: source ceil-based columns, shortest-column placement and 4px gaps.
// Only viewport/cache-range elements are realized; earlier rows retain scalar heights.
public sealed class MasonryLayout:VirtualizingLayout
{
    public double MaximumItemWidth{get;set;}=480;
    public double Spacing{get;set;}=4;
    public bool SingleColumn{get;set;}
    public int RealizedCount=>_active.Count;
    private readonly Dictionary<int,double> _heights=[];
    private readonly List<(UIElement Element,Rect Bounds)> _active=[];
    private double _itemWidth;
    protected override void OnItemsChangedCore(VirtualizingLayoutContext context,object source,NotifyCollectionChangedEventArgs args)
    {
        if(args.Action!=NotifyCollectionChangedAction.Add||args.NewStartingIndex<context.ItemCount-(args.NewItems?.Count??0))_heights.Clear();
        InvalidateMeasure();
    }
    protected override Size MeasureOverride(VirtualizingLayoutContext context,Size availableSize)
    {
        var width=double.IsFinite(availableSize.Width)?Math.Max(1,availableSize.Width):Math.Max(1,MaximumItemWidth);
        var columns=SingleColumn?1:Math.Max(1,(int)Math.Ceiling(width/(Math.Max(100,MaximumItemWidth)+Spacing)));
        var itemWidth=SingleColumn?Math.Min(width,MaximumItemWidth):(width-Spacing*(columns-1))/columns;
        if(Math.Abs(itemWidth-_itemWidth)>.5){_heights.Clear();_itemWidth=itemWidth;}
        var viewport=context.RealizationRect;var top=double.IsFinite(viewport.Y)?Math.Max(0,viewport.Y):0;var bottom=top+(double.IsFinite(viewport.Height)&&viewport.Height>0?viewport.Height:900);
        var count=context.ItemCount;var bounds=new Rect[count];var measured=new Dictionary<int,UIElement>();var positions=new double[columns];
        for(var pass=0;pass<3;pass++)
        {
            Array.Clear(positions);var changed=false;
            for(var index=0;index<count;index++)
            {
                var column=0;for(var candidate=1;candidate<columns;candidate++)if(positions[candidate]<positions[column])column=candidate;
                var height=_heights.GetValueOrDefault(index,320);var rect=new Rect(SingleColumn?(width-itemWidth)/2:column*(itemWidth+Spacing),positions[column],itemWidth,height);
                if(rect.Bottom>=top&&rect.Y<=bottom&&measured.Count<180)
                {
                    var element=context.GetOrCreateElementAt(index);measured[index]=element;element.Measure(new(itemWidth,double.PositiveInfinity));var actual=Math.Max(1,element.DesiredSize.Height);
                    if(Math.Abs(actual-height)>.5){_heights[index]=height=actual;changed=true;}rect.Height=height;
                }
                bounds[index]=rect;positions[column]=rect.Bottom+Spacing;
            }
            if(!changed)break;
        }
        _active.Clear();foreach(var (index,element) in measured)
        {
            if(index<count&&bounds[index].Bottom>=top&&bounds[index].Y<=bottom)_active.Add((element,bounds[index]));else context.RecycleElement(element);
        }
        return new(width,count==0?0:Math.Max(0,positions.Max()-Spacing));
    }
    protected override Size ArrangeOverride(VirtualizingLayoutContext context,Size finalSize)
    {foreach(var (element,bounds) in _active)element.Arrange(bounds);return finalSize;}
}
