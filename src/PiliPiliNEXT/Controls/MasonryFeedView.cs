using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;

namespace PiliPiliNEXT.Controls;

public sealed class MasonryFeedView:UserControl
{
    public ScrollViewer Scroll{get;}=new(){HorizontalScrollMode=ScrollMode.Disabled,HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled,VerticalScrollBarVisibility=ScrollBarVisibility.Auto};
    public ItemsRepeater Repeater{get;}=new();
    public MasonryLayout Masonry{get;}=new();
    private readonly ContentControl _header=new(){HorizontalContentAlignment=HorizontalAlignment.Stretch};
    private readonly ContentControl _footer=new(){HorizontalContentAlignment=HorizontalAlignment.Stretch};
    public object? Header{get=>_header.Content;set=>_header.Content=value;}
    public object? Footer{get=>_footer.Content;set=>_footer.Content=value;}
    public object? ItemsSource{get=>Repeater.ItemsSource;set=>Repeater.ItemsSource=value;}
    public object? ItemTemplate{get=>Repeater.ItemTemplate;set=>Repeater.ItemTemplate=value;}
    public event EventHandler<object>? ItemInvoked;
    public event EventHandler<object>? ItemContextRequested;
    public event EventHandler? LoadMoreRequested;
    public MasonryFeedView()
    {
        Repeater.Layout=Masonry;var content=new StackPanel();content.Children.Add(_header);content.Children.Add(Repeater);content.Children.Add(_footer);content.Children.Add(new Border{Height=100});Scroll.Content=content;Content=Scroll;
        object? FindItem(object origin)
        {
            if(origin is not DependencyObject element)return null;object? data=null;
            while(element is not null&&element!=Repeater){if(element is ButtonBase)return null;if(element is FrameworkElement{DataContext:{} candidate})data=candidate;element=VisualTreeHelper.GetParent(element);}return element==Repeater?data:null;
        }
        Repeater.Tapped+=(_,args)=>{if(FindItem(args.OriginalSource) is {} item){ItemInvoked?.Invoke(this,item);args.Handled=true;}};
        Repeater.RightTapped+=(_,args)=>{if(FindItem(args.OriginalSource) is {} item){ItemContextRequested?.Invoke(this,item);args.Handled=true;}};
        Repeater.Holding+=(_,args)=>{if(args.HoldingState==Microsoft.UI.Input.HoldingState.Started&&FindItem(args.OriginalSource) is {} item){ItemContextRequested?.Invoke(this,item);args.Handled=true;}};
        Repeater.KeyDown+=(_,args)=>{if(args.Key is Windows.System.VirtualKey.Enter or Windows.System.VirtualKey.Space&&FindItem(args.OriginalSource) is {} item){ItemInvoked?.Invoke(this,item);args.Handled=true;}};
        Repeater.ElementPrepared+=(_,args)=>{if(args.Index==Repeater.ItemsSourceView.Count-1)LoadMoreRequested?.Invoke(this,EventArgs.Empty);};
        Scroll.ViewChanged+=(_,_)=>{if(Scroll.ScrollableHeight-Scroll.VerticalOffset<Math.Max(200,Scroll.ViewportHeight))LoadMoreRequested?.Invoke(this,EventArgs.Empty);};
    }
}
